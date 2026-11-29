// SPDX-License-Identifier: GPL-3.0-or-later
//
// BornoTSF dictionary suggestion engine — see SuggestionEngine.h.
//
// Parts of the algorithm are ported from OpenBangla Keyboard 1.5.1
// (RegexParser.cpp / PhoneticSuggestion.cpp / Database.cpp,
//  Copyright (C) 2015-2018 Muhammad Mominul Huque, dual licensed MPL-2.0 / GPL-3.0),
// which in turn derives from iAvro by Rifat Nabi and ibus-avro by Mehdi Hasan Khan.

#include "SuggestionEngine.h"

#include <algorithm>
#include <cstdio>
#include <cstdlib>
#include <cstring>
#include <cwchar>
#include <cwctype>

#include <boost/regex.hpp>

#ifdef _WIN32
#include <windows.h>
#endif

namespace {

struct RxMatchDef { int type; int scope; const wchar_t* value; int negative; };   // type: 0 prefix, 1 suffix
struct RxRuleDef { const wchar_t* replace; int matchStart; int matchCount; };     // scope: 0 punct, 1 vowel, 2 cons, 3 exact
struct RxPatternDef { const wchar_t* find; const wchar_t* replace; int ruleStart; int ruleCount; };
struct SuffixDef { const wchar_t* roman; const wchar_t* bangla; };

#include "RegexRules.inc"
#include "SuffixTable.inc"

const wchar_t kJoiner[] = L"(্[যবম])?(্?)([ঃঁ]?)";

struct PatternIndex
{
    std::unordered_map<std::wstring, const RxPatternDef*> map;
    size_t maxLen = 0;
    PatternIndex()
    {
        for (const auto& p : kRxPatterns)
        {
            map[p.find] = &p;
            maxLen = std::max(maxLen, wcslen(p.find));
        }
    }
};

const PatternIndex& Patterns()
{
    static PatternIndex idx;
    return idx;
}

bool InSet(const wchar_t* set, wchar_t c)
{
    return c != 0 && wcschr(set, c) != nullptr;
}

bool RxIsVowel(wchar_t c) { return InSet(kRxVowel, (wchar_t)towlower(c)); }
bool RxIsConsonant(wchar_t c) { return InSet(kRxConsonant, (wchar_t)towlower(c)); }
bool RxIsPunctuation(wchar_t c) { return !(RxIsVowel(c) || RxIsConsonant(c)); }

bool BnIsKar(wchar_t c)
{
    switch (c)
    {
    case 0x09BE: case 0x09BF: case 0x09C0: case 0x09C1: case 0x09C2:
    case 0x09C3: case 0x09C4: case 0x09C7: case 0x09C8: case 0x09CB: case 0x09CC:
        return true;
    }
    return false;
}

bool BnIsVowel(wchar_t c)
{
    if (c >= 0x0985 && c <= 0x098C) return true;
    if (c == 0x098F || c == 0x0990 || c == 0x0993 || c == 0x0994 || c == 0x09E1) return true;
    return BnIsKar(c);
}

// Characters that may wrap a word: they are converted separately and the
// dictionary is searched with what is left in the middle.
bool IsPaddingChar(wchar_t c)
{
    static const wchar_t kPad[] = L"-]\\~!@#&*()_=+[{}'\";<>/?|.,:`$%^";
    return InSet(kPad, c);
}

std::wstring Lower(const std::wstring& s)
{
    std::wstring r(s);
    for (auto& c : r) c = (wchar_t)towlower(c);
    return r;
}

size_t Levenshtein(const std::wstring& a, const std::wstring& b)
{
    const size_t n = a.size(), m = b.size();
    if (n == 0) return m;
    if (m == 0) return n;
    std::vector<size_t> prev(m + 1), cur(m + 1);
    for (size_t j = 0; j <= m; ++j) prev[j] = j;
    for (size_t i = 1; i <= n; ++i)
    {
        cur[0] = i;
        for (size_t j = 1; j <= m; ++j)
        {
            size_t cost = (a[i - 1] == b[j - 1]) ? 0 : 1;
            cur[j] = std::min({ prev[j] + 1, cur[j - 1] + 1, prev[j - 1] + cost });
        }
        std::swap(prev, cur);
    }
    return prev[m];
}

// ---- UTF-8 helpers (wchar_t may be UTF-16 on Windows or UTF-32 elsewhere) ----
std::wstring FromUtf8(const char* s, size_t len)
{
    std::wstring out;
    out.reserve(len);
    size_t i = 0;
    while (i < len)
    {
        unsigned char c = (unsigned char)s[i];
        unsigned int cp = 0;
        int extra = 0;
        if (c < 0x80) { cp = c; extra = 0; }
        else if ((c >> 5) == 0x6) { cp = c & 0x1F; extra = 1; }
        else if ((c >> 4) == 0xE) { cp = c & 0x0F; extra = 2; }
        else if ((c >> 3) == 0x1E) { cp = c & 0x07; extra = 3; }
        else { ++i; continue; }
        if (i + extra >= len && extra > 0) break;   // truncated sequence
        ++i;
        for (int k = 0; k < extra && i < len; ++k, ++i) cp = (cp << 6) | ((unsigned char)s[i] & 0x3F);
        if (sizeof(wchar_t) == 2 && cp > 0xFFFF)
        {
            cp -= 0x10000;
            out.push_back((wchar_t)(0xD800 + (cp >> 10)));
            out.push_back((wchar_t)(0xDC00 + (cp & 0x3FF)));
        }
        else
        {
            out.push_back((wchar_t)cp);
        }
    }
    return out;
}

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
            if (lo >= 0xDC00 && lo <= 0xDFFF)
            {
                cp = 0x10000 + ((cp - 0xD800) << 10) + (lo - 0xDC00);
                ++i;
            }
        }
        if (cp < 0x80) out.push_back((char)cp);
        else if (cp < 0x800) { out.push_back((char)(0xC0 | (cp >> 6))); out.push_back((char)(0x80 | (cp & 0x3F))); }
        else if (cp < 0x10000) { out.push_back((char)(0xE0 | (cp >> 12))); out.push_back((char)(0x80 | ((cp >> 6) & 0x3F))); out.push_back((char)(0x80 | (cp & 0x3F))); }
        else { out.push_back((char)(0xF0 | (cp >> 18))); out.push_back((char)(0x80 | ((cp >> 12) & 0x3F))); out.push_back((char)(0x80 | ((cp >> 6) & 0x3F))); out.push_back((char)(0x80 | (cp & 0x3F))); }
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
    // create each component
    for (size_t i = 3; i <= dir.size(); ++i)
    {
        if (i == dir.size() || dir[i] == L'\\' || dir[i] == L'/')
        {
            CreateDirectoryW(dir.substr(0, i).c_str(), NULL);
        }
    }
#else
    (void)path;
#endif
}

} // namespace

// ============================================================================

CSuggestionEngine& CSuggestionEngine::Instance()
{
    static CSuggestionEngine engine;
    return engine;
}

CSuggestionEngine::CSuggestionEngine()
{
    for (const auto& s : kSuffixes) _suffix[s.roman] = s.bangla;

    // First roman letter -> dictionary tables that may contain the word.
    _prefixTables = {
        {L'a', {L"a", L"aa", L"e", L"oi", L"o", L"nya", L"y"}},
        {L'b', {L"b", L"bh"}},
        {L'c', {L"c", L"ch", L"k"}},
        {L'd', {L"d", L"dh", L"dd", L"ddh"}},
        {L'e', {L"i", L"ii", L"e", L"y"}},
        {L'f', {L"ph"}},
        {L'g', {L"g", L"gh", L"j"}},
        {L'h', {L"h"}},
        {L'i', {L"i", L"ii", L"y"}},
        {L'j', {L"j", L"jh", L"z"}},
        {L'k', {L"k", L"kh"}},
        {L'l', {L"l"}},
        {L'm', {L"h", L"m"}},
        {L'n', {L"n", L"nya", L"nga", L"nn"}},
        {L'o', {L"a", L"u", L"uu", L"oi", L"o", L"ou", L"y"}},
        {L'p', {L"p", L"ph"}},
        {L'q', {L"k"}},
        {L'r', {L"rri", L"h", L"r", L"rr", L"rrh"}},
        {L's', {L"s", L"sh", L"ss"}},
        {L't', {L"t", L"th", L"tt", L"tth", L"khandatta"}},
        {L'u', {L"u", L"uu", L"y"}},
        {L'v', {L"bh"}},
        {L'w', {L"o"}},
        {L'x', {L"e", L"k"}},
        {L'y', {L"i", L"y"}},
        {L'z', {L"h", L"j", L"jh", L"z"}},
    };
}

void CSuggestionEngine::SetDictionaryPath(const std::wstring& path)
{
    std::lock_guard<std::mutex> lock(_mutex);
    if (path != _dictPath)
    {
        _dictPath = path;
        _loadTried = false;
    }
}

void CSuggestionEngine::SetUserDataPath(const std::wstring& path)
{
    std::lock_guard<std::mutex> lock(_mutex);
    if (path != _userPath)
    {
        _userPath = path;
        _userLoaded = false;
    }
}

bool CSuggestionEngine::IsDictionaryLoaded()
{
    std::lock_guard<std::mutex> lock(_mutex);
    EnsureLoaded();
    return _wordCount > 0;
}

size_t CSuggestionEngine::WordCount()
{
    std::lock_guard<std::mutex> lock(_mutex);
    EnsureLoaded();
    return _wordCount;
}

void CSuggestionEngine::EnsureLoaded()
{
    if (!_loadTried)
    {
        _loadTried = true;
        LoadDictionaryFile();
    }
    if (!_userLoaded)
    {
        _userLoaded = true;
        LoadUserData();
    }
}

void CSuggestionEngine::LoadDictionaryFile()
{
    _tables.clear();
    _bonus.clear();
    _cache.clear();
    _cacheOrder.clear();
    _wordCount = 0;
    if (_dictPath.empty()) return;

    std::string data;
    if (!ReadWholeFile(_dictPath, data)) return;

    Table* current = nullptr;
    bool freqOnly = false;
    size_t pos = 0;
    if (data.size() >= 3 && (unsigned char)data[0] == 0xEF && (unsigned char)data[1] == 0xBB && (unsigned char)data[2] == 0xBF) pos = 3;
    while (pos < data.size())
    {
        size_t nl = data.find('\n', pos);
        if (nl == std::string::npos) nl = data.size();
        size_t end = nl;
        if (end > pos && data[end - 1] == '\r') --end;
        if (end > pos)
        {
            char first = data[pos];
            if (first == '#')
            {
                // comment
            }
            else if (first == '@')
            {
                if (current && !current->offs.empty()) current->offs.push_back((uint32_t)current->buf.size());
                std::wstring name = FromUtf8(data.data() + pos + 1, end - pos - 1);
                freqOnly = (name == L"~freq");
                current = freqOnly ? nullptr : &_tables[name];
            }
            else
            {
                size_t tab = data.find('\t', pos);
                size_t wordEnd = (tab != std::string::npos && tab < end) ? tab : end;
                std::wstring w = FromUtf8(data.data() + pos, wordEnd - pos);
                if (wordEnd < end)
                {
                    int b = atoi(std::string(data.data() + wordEnd + 1, end - wordEnd - 1).c_str());
                    if (b > 0) _bonus[w] = (unsigned char)std::min(b, 9);
                }
                if (current)
                {
                    current->offs.push_back((uint32_t)current->buf.size());
                    current->buf += w;
                    ++_wordCount;
                }
            }
        }
        pos = nl + 1;
    }
    if (current && !current->offs.empty()) current->offs.push_back((uint32_t)current->buf.size());
    for (auto& t : _tables) { t.second.buf.shrink_to_fit(); t.second.offs.shrink_to_fit(); }
}

int CSuggestionEngine::Bonus(const std::wstring& w) const
{
    auto it = _bonus.find(w);
    return it == _bonus.end() ? 0 : it->second;
}

void CSuggestionEngine::LoadUserData()
{
    _learned.clear();
    if (_userPath.empty()) return;
    std::string data;
    if (!ReadWholeFile(_userPath, data)) return;
    std::wstring all = FromUtf8(data.data(), data.size());
    size_t pos = 0;
    while (pos < all.size())
    {
        size_t nl = all.find(L'\n', pos);
        if (nl == std::wstring::npos) nl = all.size();
        std::wstring line = all.substr(pos, nl - pos);
        if (!line.empty() && line.back() == L'\r') line.pop_back();
        size_t tab = line.find(L'\t');
        if (tab != std::wstring::npos && tab > 0)
        {
            std::wstring key = line.substr(0, tab);
            std::wstring val = line.substr(tab + 1);
            if (val.empty()) _learned.erase(key);
            else _learned[key] = val;
        }
        pos = nl + 1;
    }
}

void CSuggestionEngine::SaveUserData()
{
    if (_userPath.empty()) return;
    EnsureParentDir(_userPath);
    FILE* f = OpenFile(_userPath, "wb");
    if (!f) return;
    for (const auto& kv : _learned)
    {
        std::string line = ToUtf8(kv.first) + "\t" + ToUtf8(kv.second) + "\n";
        fwrite(line.data(), 1, line.size(), f);
    }
    fclose(f);
}

// ---------------------------------------------------------------------------
// Avro regex parser
// ---------------------------------------------------------------------------
std::wstring CSuggestionEngine::BuildRegex(const std::wstring& input) const
{
    std::wstring fixed;
    for (wchar_t c : input)
    {
        if (!InSet(kRxIgnore, c)) fixed.push_back((wchar_t)towlower(c));
    }

    const PatternIndex& idx = Patterns();
    std::wstring output;
    const int len = (int)fixed.size();

    for (int cur = 0; cur < len; ++cur)
    {
        const int start = cur;
        bool matched = false;

        for (int chunkLen = (int)idx.maxLen; chunkLen > 0 && !matched; --chunkLen)
        {
            const int end = start + chunkLen;
            if (end > len) continue;

            auto it = idx.map.find(fixed.substr(start, chunkLen));
            if (it == idx.map.end()) continue;
            const RxPatternDef* pattern = it->second;

            for (int r = 0; r < pattern->ruleCount && !matched; ++r)
            {
                const RxRuleDef& rule = kRxRules[pattern->ruleStart + r];
                bool replace = true;
                for (int m = 0; m < rule.matchCount; ++m)
                {
                    const RxMatchDef& match = kRxMatches[rule.matchStart + m];
                    const bool isSuffix = (match.type == 1);
                    const bool neg = (match.negative != 0);
                    const int chk = isSuffix ? end : start - 1;
                    bool ok = false;
                    switch (match.scope)
                    {
                    case 0: // punctuation
                        ok = (chk < 0 && !isSuffix) || (chk >= len && isSuffix) ||
                             (chk >= 0 && chk < len && RxIsPunctuation(fixed[chk]));
                        break;
                    case 1: // vowel
                        ok = chk >= 0 && chk < len && RxIsVowel(fixed[chk]);
                        break;
                    case 2: // consonant
                        ok = chk >= 0 && chk < len && RxIsConsonant(fixed[chk]);
                        break;
                    case 3: // exact
                    {
                        const int vlen = (int)wcslen(match.value);
                        const int s = isSuffix ? end : start - vlen;
                        const int e = isSuffix ? end + vlen : start;
                        ok = s >= 0 && e <= len && fixed.compare(s, vlen, match.value) == 0;
                        break;
                    }
                    }
                    if (ok == neg) { replace = false; break; }
                }
                if (replace)
                {
                    output += rule.replace;
                    output += kJoiner;
                    cur = end - 1;
                    matched = true;
                }
            }

            if (!matched)
            {
                output += pattern->replace;
                output += kJoiner;
                cur = end - 1;
                matched = true;
            }
        }

        if (!matched)
        {
            output.push_back(fixed[cur]);
        }
    }

    return L"^" + output + L"$";
}

std::vector<std::wstring> CSuggestionEngine::SearchDictionary(const std::wstring& roman)
{
    std::lock_guard<std::mutex> lock(_mutex);
    EnsureLoaded();
    return CachedSearch(Lower(roman));
}

const std::vector<std::wstring>& CSuggestionEngine::CachedSearch(const std::wstring& key)
{
    static const std::vector<std::wstring> kEmpty;

    auto hit = _cache.find(key);
    if (hit != _cache.end()) return hit->second;

    std::vector<std::wstring> result;
    if (!key.empty() && _wordCount > 0)
    {
        auto pt = _prefixTables.find(key[0]);
        if (pt != _prefixTables.end())
        {
            try
            {
                boost::wregex rx(BuildRegex(key), boost::regex::perl);
                const size_t maxLen = key.size() * 3 + 4;
                for (const auto& tableName : pt->second)
                {
                    auto t = _tables.find(tableName);
                    if (t == _tables.end()) continue;
                    const Table& tab = t->second;
                    const wchar_t* base = tab.buf.data();
                    for (size_t i = 0; i < tab.Count(); ++i)
                    {
                        const wchar_t* b = base + tab.offs[i];
                        const wchar_t* e = base + tab.offs[i + 1];
                        if ((size_t)(e - b) > maxLen) continue;
                        if (boost::regex_match(b, e, rx))
                        {
                            std::wstring w(b, e);
                            if (std::find(result.begin(), result.end(), w) == result.end())
                                result.push_back(std::move(w));
                        }
                    }
                }
            }
            catch (...)
            {
                result.clear();
            }
        }
    }

    // LRU bookkeeping
    if (_cacheOrder.size() >= 256)
    {
        _cache.erase(_cacheOrder.front());
        _cacheOrder.pop_front();
    }
    _cacheOrder.push_back(key);
    auto ins = _cache.emplace(key, std::move(result));
    return ins.first->second;
}

void CSuggestionEngine::SplitPadding(const std::wstring& in, std::wstring& begin, std::wstring& middle, std::wstring& end) const
{
    size_t b = 0;
    while (b < in.size() && IsPaddingChar(in[b])) ++b;
    size_t e = in.size();
    while (e > b && IsPaddingChar(in[e - 1])) --e;
    begin = in.substr(0, b);
    middle = in.substr(b, e - b);
    end = in.substr(e);
}

std::wstring CSuggestionEngine::JoinSuffix(const std::wstring& base, const std::wstring& suffix) const
{
    if (base.empty() || suffix.empty()) return base + suffix;
    wchar_t last = base.back();
    wchar_t first = suffix.front();
    if (BnIsVowel(last) && BnIsKar(first)) return base + L"য়" + suffix;
    if (last == L'ৎ') return base.substr(0, base.size() - 1) + L"ত" + suffix;
    if (last == L'ং') return base.substr(0, base.size() - 1) + L"ঙ" + suffix;
    return base + suffix;
}

std::wstring CSuggestionEngine::LearnedFor(const std::wstring& middle)
{
    auto it = _learned.find(middle);
    if (it != _learned.end()) return it->second;

    // Not found: try "<learned base><suffix>" e.g. learned "ami"->"আমি" gives "amio"->"আমিও"
    const std::wstring lower = Lower(middle);
    for (size_t j = 1; j + 1 <= middle.size(); ++j)
    {
        const std::wstring sfx = lower.substr(middle.size() - j);
        auto s = _suffix.find(sfx);
        if (s == _suffix.end()) continue;
        auto b = _learned.find(middle.substr(0, middle.size() - j));
        if (b != _learned.end()) return JoinSuffix(b->second, s->second);
    }
    return L"";
}

SuggestionResult CSuggestionEngine::Suggest(const std::wstring& raw, const Converter& toBangla,
                                            const std::wstring& primary, bool phoneticFirst,
                                            size_t maxWords)
{
    SuggestionResult res;
    res.englishWord = raw;

    std::wstring pb, middle, pe;
    SplitPadding(raw, pb, middle, pe);

    if (middle.empty() || !toBangla)
    {
        if (!primary.empty()) res.words.push_back(primary);
        return res;
    }

    const std::wstring bBegin = pb.empty() ? L"" : toBangla(pb);
    const std::wstring bEnd = pe.empty() ? L"" : toBangla(pe);
    const std::wstring phon = toBangla(middle);
    const std::wstring fullPhon = bBegin + phon + bEnd;

    std::lock_guard<std::mutex> lock(_mutex);
    EnsureLoaded();

    const std::wstring key = Lower(middle);

    // Dictionary words for the whole middle part
    std::vector<std::wstring> pool = CachedSearch(key);

    // Words built from a dictionary base + a Bangla suffix (amar + ke -> আমারকে)
    if (key.size() >= 3)
    {
        int computed = 0;
        for (size_t i = 1; i < key.size(); ++i)
        {
            const std::wstring sfxKey = key.substr(i);
            auto s = _suffix.find(sfxKey);
            if (s == _suffix.end()) continue;
            const std::wstring baseKey = key.substr(0, i);
            if (baseKey.size() < 2) continue;
            if (_cache.find(baseKey) == _cache.end())
            {
                if (computed >= 2) continue;   // keep typing latency low
                ++computed;
            }
            std::vector<std::wstring> bases = CachedSearch(baseKey);
            const std::wstring basePhon = toBangla(middle.substr(0, i));
            std::stable_sort(bases.begin(), bases.end(), [&](const std::wstring& x, const std::wstring& y) {
                return Levenshtein(basePhon, x) < Levenshtein(basePhon, y);
            });
            if (bases.size() > 4) bases.resize(4);
            for (const auto& b : bases)
            {
                std::wstring w = JoinSuffix(b, s->second);
                if (std::find(pool.begin(), pool.end(), w) == pool.end()) pool.push_back(w);
            }
        }
    }

    // Rank by closeness to the phonetic output
    std::vector<std::pair<long, std::wstring>> ranked;
    ranked.reserve(pool.size());
    // Hasanta (্) / joiners are the most common phonetic ambiguity ("dhormo" -> ধর্ম),
    // so compare without them and add only a small cost per difference.
    auto strip = [](const std::wstring& x, long& virama) {
        std::wstring r;
        r.reserve(x.size());
        virama = 0;
        for (wchar_t c : x)
        {
            if (c == 0x09CD) { ++virama; continue; }
            if (c == 0x200C || c == 0x200D) continue;
            r.push_back(c);
        }
        return r;
    };
    long phonVirama = 0;
    const std::wstring phonStripped = strip(phon, phonVirama);

    for (const auto& w : pool)
    {
        // closeness to what was typed, minus a bonus for common words
        long wVirama = 0;
        const std::wstring ws = strip(w, wVirama);
        long d = (long)Levenshtein(phonStripped, ws) * 4
               + std::labs(wVirama - phonVirama)
               + std::labs((long)ws.size() - (long)phonStripped.size());
        d -= Bonus(w);
        // an independent vowel right after a consonant (e.g. "ভএল") is rarely intended
        for (size_t k = 1; k < w.size(); ++k)
        {
            wchar_t c = w[k], p = w[k - 1];
            if (c >= 0x0985 && c <= 0x0994 && p >= 0x0995 && p <= 0x09B9) d += 2;
        }
        ranked.emplace_back(d, w);
    }
    std::stable_sort(ranked.begin(), ranked.end(), [this](const auto& a, const auto& b) {
        if (a.first != b.first) return a.first < b.first;
        return Bonus(a.second) > Bonus(b.second);
    });

    auto add = [&](const std::wstring& w) {
        if (w.empty()) return;
        if (std::find(res.words.begin(), res.words.end(), w) == res.words.end()) res.words.push_back(w);
    };

    const bool autoCorrected = !primary.empty() && primary != fullPhon;

    if (phoneticFirst)
    {
        add(primary);
        add(fullPhon);
        for (const auto& r : ranked) add(bBegin + r.second + bEnd);
    }
    else
    {
        if (autoCorrected) add(primary);
        for (const auto& r : ranked) add(bBegin + r.second + bEnd);
        add(fullPhon);
        add(primary);
    }

    if (maxWords > 0 && res.words.size() > maxWords)
    {
        // never drop the plain phonetic output
        std::vector<std::wstring> keep(res.words.begin(), res.words.begin() + maxWords);
        if (std::find(keep.begin(), keep.end(), fullPhon) == keep.end()) keep.back() = fullPhon;
        res.words.swap(keep);
    }

    // Preselect what the user picked last time for this input
    const std::wstring learned = LearnedFor(middle);
    if (!learned.empty())
    {
        const std::wstring full = bBegin + learned + bEnd;
        auto it = std::find(res.words.begin(), res.words.end(), full);
        if (it == res.words.end())
        {
            res.words.insert(res.words.begin(), full);
            if (maxWords > 0 && res.words.size() > maxWords) res.words.pop_back();
            res.selectedIndex = 0;
        }
        else
        {
            res.selectedIndex = (int)(it - res.words.begin());
        }
    }

    return res;
}

void CSuggestionEngine::Learn(const std::wstring& raw, const std::wstring& word)
{
    std::wstring pb, middle, pe;
    SplitPadding(raw, pb, middle, pe);
    if (middle.empty() || word.empty()) return;

    std::lock_guard<std::mutex> lock(_mutex);
    EnsureLoaded();

    // Store the word without the converted padding (e.g. the trailing "।")
    std::wstring core = word;
    // strip leading/trailing non-Bangla-letter characters that came from padding
    auto isPadOut = [](wchar_t c) {
        return !(c >= 0x0980 && c <= 0x09FF) || c == 0x0964 || c == 0x0965;
    };
    if (!pb.empty()) while (!core.empty() && isPadOut(core.front())) core.erase(core.begin());
    if (!pe.empty()) while (!core.empty() && isPadOut(core.back())) core.pop_back();
    if (core.empty()) return;

    auto it = _learned.find(middle);
    if (it != _learned.end() && it->second == core) return;
    _learned[middle] = core;
    SaveUserData();
}

void CSuggestionEngine::ClearLearned()
{
    std::lock_guard<std::mutex> lock(_mutex);
    _learned.clear();
    _userLoaded = true;
    SaveUserData();
}
