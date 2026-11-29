// SPDX-License-Identifier: GPL-3.0-or-later
//
// Next-word prediction for BornoTSF.
//
// Shipped data (assets/dictionary/bigrams.txt) holds, for ~44k Bangla words, the
// words that most often follow them (built from Bangla Wikipedia + a few
// hand-written conversational pairs). The user's own word pairs are learned as
// they type and always rank first.

#pragma once

#include <cstdint>
#include <mutex>
#include <string>
#include <unordered_map>
#include <utility>
#include <vector>

class CPredictionEngine
{
public:
    static CPredictionEngine& Instance();

    void SetBasePath(const std::wstring& path);   // bigrams.txt
    void SetUserPath(const std::wstring& path);   // user-bigrams.txt (append-only "prev<TAB>next")

    // Words likely to follow `prev`, best first.
    std::vector<std::wstring> Predict(const std::wstring& prev, size_t maxCount);

    // The user wrote `next` right after `prev`.
    void Learn(const std::wstring& prev, const std::wstring& next);
    void ClearLearned();

private:
    CPredictionEngine() = default;
    CPredictionEngine(const CPredictionEngine&) = delete;
    CPredictionEngine& operator=(const CPredictionEngine&) = delete;

    void EnsureLoaded();
    bool FindBaseLine(const std::string& key, size_t& start, size_t& end) const;

    std::mutex _mutex;
    std::wstring _basePath;
    std::wstring _userPath;
    bool _baseTried = false;
    bool _userTried = false;

    std::string _data;                                  // whole bigrams.txt (UTF-8)
    std::vector<std::pair<uint32_t, uint32_t>> _lines;  // [start, end) of each data line, sorted by key

    std::unordered_map<std::wstring, std::unordered_map<std::wstring, uint32_t>> _user;
};
