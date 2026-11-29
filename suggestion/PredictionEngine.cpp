// SPDX-License-Identifier: GPL-3.0-or-later

#include "PredictionEngine.h"

#include <algorithm>
#include <cstdio>
#include <cstdlib>
#include <cstring>

#ifdef _WIN32
#include <windows.h>
#endif

namespace {

std::string ToUtf8(const std::wstring& w)
{
    std::string out;
    out.reserve(w.size() * 3);
    for (size_t i = 0; i < w.size(); ++i)
    {
        unsigned int cp = (unsigned int)w[i];
        if (sizeof(wchar_t) == 2 && cp >= 0xD800 && cp <= 0xDBFF && i + 1 < w.size())
        {
            unsigned int lo = (unsigned int)w[i + 1];
            if (lo >= 0xDC00 && lo <= 0xDFFF) { cp = 0x10000 + ((cp - 0xD800) << 10) + (lo - 0xDC00); ++i; }
        }
        if (cp < 0x80) out.push_back((char)cp);
        else if (cp < 0x800) { out.push_back((char)(0xC0 | (cp >> 6))); out.push_back((char)(0x80 | (cp & 0x3F))); }
        else if (cp < 0x10000) { out.push_back((char)(0xE0 | (cp >> 12))); out.push_back((char)(0x80 | ((cp >> 6) & 0x3F))); out.push_back((char)(0x80 | (cp & 0x3F))); }
        else { out.push_back((char)(0xF0 | (cp >> 18))); out.push_back((char)(0x80 | ((cp >> 12) & 0x3F))); out.push_back((char)(0x80 | ((cp >> 6) & 0x3F))); out.push_back((char)(0x80 | (cp & 0x3F))); }
    }
    return out;
}

std::wstring FromUtf8(const char* s, size_t len)
{
    std::wstring out;
    out.reserve(len);
    size_t i = 0;
    while (i < len)
    {
        unsigned char c = (unsigned char)s[i];
        unsigned int cp; int extra;
        if (c < 0x80) { cp = c; extra = 0; }
        else if ((c >> 5) == 0x6) { cp = c & 0x1F; extra = 1; }
        else if ((c >> 4) == 0xE) { cp = c & 0x0F; extra = 2; }
        else if ((c >> 3) == 0x1E) { cp = c & 0x07; extra = 3; }
        else { ++i; continue; }
        if (extra > 0 && i + extra >= len) break;
        ++i;
        for (int k = 0; k < extra; ++k, ++i) cp = (cp << 6) | ((unsigned char)s[i] & 0x3F);
        if (sizeof(wchar_t) == 2 && cp > 0xFFFF)
        {
            cp -= 0x10000;
            out.push_back((wchar_t)(0xD800 + (cp >> 10)));
            out.push_back((wchar_t)(0xDC00 + (cp & 0x3FF)));
        }
        else out.push_back((wchar_t)cp);
    }
    return out;
}

FILE* OpenFile(const std::wstring& path, const char* mode)
{
#ifdef _WIN32
    std::wstring wmode(mode, mode + strlen(mode));
    FILE* f = nullptr;
    if (_wfopen_s(&f, path.c_str(), wmode.c_str()) != 0) return nullptr;
    return f;
#else
    return fopen(ToUtf8(path).c_str(), mode);
#endif
}

bool ReadWholeFile(const std::wstring& path, std::string& out)
{
    FILE* f = OpenFile(path, "rb");
    if (!f) return false;
    char buf[65536];
    size_t n;
    while ((n = fread(buf, 1, sizeof(buf), f)) > 0) out.append(buf, n);
    fclose(f);
    return true;
}

void EnsureParentDir(const std::wstring& path)
{
#ifdef _WIN32
    size_t pos = path.find_last_of(L"\\/");
    if (pos == std::wstring::npos) return;
    std::wstring dir = path.substr(0, pos);
    for (size_t i = 3; i <= dir.size(); ++i)
        if (i == dir.size() || dir[i] == L'\\' || dir[i] == L'/') CreateDirectoryW(dir.substr(0, i).c_str(), NULL);
#else
    (void)path;
#endif
}

bool IsBanglaWord(const std::wstring& w)
{
    if (w.empty() || w.size() > 40) return false;
    for (wchar_t c : w)
    {
        if (c >= 0x09E6 && c <= 0x09EF) return false;   // numbers are not words to predict from
        if (!((c >= 0x0980 && c <= 0x09FF) || c == 0x200C || c == 0x200D)) return false;
    }
    return true;
}

} // namespace

CPredictionEngine& CPredictionEngine::Instance()
{
    static CPredictionEngine e;
    return e;
}

void CPredictionEngine::SetBasePath(const std::wstring& path)
{
    std::lock_guard<std::mutex> lock(_mutex);
    if (path != _basePath) { _basePath = path; _baseTried = false; }
}

void CPredictionEngine::SetUserPath(const std::wstring& path)
{
    std::lock_guard<std::mutex> lock(_mutex);
    if (path != _userPath) { _userPath = path; _userTried = false; }
}

void CPredictionEngine::EnsureLoaded()
{
    if (!_baseTried)
    {
        _baseTried = true;
        _data.clear();
        _lines.clear();
        if (!_basePath.empty() && ReadWholeFile(_basePath, _data))
        {
            size_t pos = 0;
            while (pos < _data.size())
            {
                size_t nl = _data.find('\n', pos);
                if (nl == std::string::npos) nl = _data.size();
                size_t end = nl;
                if (end > pos && _data[end - 1] == '\r') --end;
                if (end > pos && _data[pos] != '#') _lines.emplace_back((uint32_t)pos, (uint32_t)end);
                pos = nl + 1;
            }
            // file is written sorted; sort again so a hand edited file still works
            std::sort(_lines.begin(), _lines.end(), [this](const auto& a, const auto& b) {
                size_t ta = _data.find('\t', a.first), tb = _data.find('\t', b.first);
                return _data.compare(a.first, std::min<size_t>(ta, a.second) - a.first,
                                     _data, b.first, std::min<size_t>(tb, b.second) - b.first) < 0;
            });
        }
    }
    if (!_userTried)
    {
        _userTried = true;
        _user.clear();
        std::string u;
        if (!_userPath.empty() && ReadWholeFile(_userPath, u))
        {
            std::wstring all = FromUtf8(u.data(), u.size());
            size_t pos = 0;
            while (pos < all.size())
            {
                size_t nl = all.find(L'\n', pos);
                if (nl == std::wstring::npos) nl = all.size();
                std::wstring line = all.substr(pos, nl - pos);
                if (!line.empty() && line.back() == L'\r') line.pop_back();
                size_t tab = line.find(L'\t');
                if (tab != std::wstring::npos && tab > 0 && tab + 1 < line.size() && line[0] != L'#')
                    ++_user[line.substr(0, tab)][line.substr(tab + 1)];
                pos = nl + 1;
            }
        }
    }
}

bool CPredictionEngine::FindBaseLine(const std::string& key, size_t& start, size_t& end) const
{
    size_t lo = 0, hi = _lines.size();
    while (lo < hi)
    {
        size_t mid = (lo + hi) / 2;
        size_t s = _lines[mid].first, e = _lines[mid].second;
        size_t tab = _data.find('\t', s);
        if (tab == std::string::npos || tab > e) tab = e;
        int c = _data.compare(s, tab - s, key);
        if (c == 0) { start = tab + 1; end = e; return true; }
        if (c < 0) lo = mid + 1; else hi = mid;
    }
    return false;
}

std::vector<std::wstring> CPredictionEngine::Predict(const std::wstring& prev, size_t maxCount)
{
    std::vector<std::wstring> out;
    if (!IsBanglaWord(prev) || maxCount == 0) return out;

    std::lock_guard<std::mutex> lock(_mutex);
    EnsureLoaded();

    // 1) what this user wrote after the word, most often first
    auto u = _user.find(prev);
    if (u != _user.end())
    {
        std::vector<std::pair<uint32_t, std::wstring>> mine;
        for (const auto& kv : u->second) mine.emplace_back(kv.second, kv.first);
        std::sort(mine.begin(), mine.end(), [](const auto& a, const auto& b) { return a.first > b.first; });
        for (const auto& m : mine)
        {
            if (out.size() >= maxCount) break;
            out.push_back(m.second);
        }
    }

    // 2) shipped data: "next count|next count|..."
    size_t s = 0, e = 0;
    if (out.size() < maxCount && FindBaseLine(ToUtf8(prev), s, e))
    {
        while (s < e && out.size() < maxCount)
        {
            size_t bar = _data.find('|', s);
            if (bar == std::string::npos || bar > e) bar = e;
            size_t sp = _data.rfind(' ', bar);
            if (sp == std::string::npos || sp < s) sp = bar;
            std::wstring w = FromUtf8(_data.data() + s, sp - s);
            if (!w.empty() && std::find(out.begin(), out.end(), w) == out.end()) out.push_back(w);
            s = bar + 1;
        }
    }
    return out;
}

void CPredictionEngine::Learn(const std::wstring& prev, const std::wstring& next)
{
    if (!IsBanglaWord(prev) || !IsBanglaWord(next)) return;
    std::lock_guard<std::mutex> lock(_mutex);
    EnsureLoaded();
    ++_user[prev][next];
    if (_userPath.empty()) return;
    EnsureParentDir(_userPath);
    FILE* f = OpenFile(_userPath, "ab");
    if (!f) return;
    std::string line = ToUtf8(prev) + "\t" + ToUtf8(next) + "\n";
    fwrite(line.data(), 1, line.size(), f);
    fclose(f);
}

void CPredictionEngine::ClearLearned()
{
    std::lock_guard<std::mutex> lock(_mutex);
    _user.clear();
    _userTried = true;
    if (_userPath.empty()) return;
    FILE* f = OpenFile(_userPath, "wb");
    if (f) fclose(f);
}
