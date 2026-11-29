// SPDX-License-Identifier: GPL-3.0-or-later
//
// BornoTSF dictionary suggestion engine.
//
// Phonetic (roman) input is converted to an Avro-style regular expression and
// matched against a Bangla word list, the hits are ranked by edit distance to
// the phonetic output, Bangla suffixes are attached (amar+ke -> আমারকে) and the
// user's previous choices are remembered.
//
// The regex grammar, the suffix table and the word list come from Avro
// Keyboard via OpenBangla Keyboard 1.5.1 (dual licensed MPL-2.0 / GPL-3.0).
// The algorithm follows OpenBangla's PhoneticSuggestion / RegexParser.

#pragma once

#include <cstdint>
#include <functional>
#include <list>
#include <mutex>
#include <string>
#include <unordered_map>
#include <vector>

struct SuggestionResult
{
    std::vector<std::wstring> words;   // Bangla candidates, best first
    int selectedIndex = 0;             // index the user picked last time (or 0)
    std::wstring englishWord;          // raw typed text (shown as the "EN" candidate)
};

class CSuggestionEngine
{
public:
    using Converter = std::function<std::wstring(const std::wstring&)>;

    static CSuggestionEngine& Instance();

    // Files. Call once before use; missing files simply disable that feature.
    void SetDictionaryPath(const std::wstring& path);
    void SetUserDataPath(const std::wstring& path);   // learned choices (TSV, UTF-8)

    // raw          : what the user typed (roman), e.g. "amarke"
    // toBangla     : the active phonetic layout's converter (Borno or Avro)
    // primary      : the layout's own output for raw (with auto-correct applied)
    // phoneticFirst: true -> keep the layout's own output in first place
    // maxWords     : maximum number of Bangla candidates
    SuggestionResult Suggest(const std::wstring& raw, const Converter& toBangla,
                             const std::wstring& primary, bool phoneticFirst,
                             size_t maxWords);

    // Remember that `word` was chosen for `raw`.
    void Learn(const std::wstring& raw, const std::wstring& word);
    void ClearLearned();

    bool IsDictionaryLoaded();
    size_t WordCount();

    // Exposed for tests.
    std::wstring BuildRegex(const std::wstring& roman) const;
    std::vector<std::wstring> SearchDictionary(const std::wstring& roman);

private:
    CSuggestionEngine();
    CSuggestionEngine(const CSuggestionEngine&) = delete;
    CSuggestionEngine& operator=(const CSuggestionEngine&) = delete;

    // All words of a table live in one buffer to keep per-process memory low.
    struct Table
    {
        std::wstring buf;
        std::vector<uint32_t> offs;   // start offset of each word; word i ends at offs[i+1]
        size_t Count() const { return offs.empty() ? 0 : offs.size() - 1; }
    };
    int Bonus(const std::wstring& w) const;

    void EnsureLoaded();
    void LoadDictionaryFile();
    void LoadUserData();
    void SaveUserData();

    const std::vector<std::wstring>& CachedSearch(const std::wstring& key);
    void SplitPadding(const std::wstring& in, std::wstring& begin, std::wstring& middle, std::wstring& end) const;
    std::wstring JoinSuffix(const std::wstring& base, const std::wstring& suffix) const;
    std::wstring LearnedFor(const std::wstring& middle);

    std::mutex _mutex;
    bool _loadTried = false;
    bool _userLoaded = false;
    std::wstring _dictPath;
    std::wstring _userPath;

    std::unordered_map<std::wstring, Table> _tables;
    std::unordered_map<wchar_t, std::vector<std::wstring>> _prefixTables;
    std::unordered_map<std::wstring, std::wstring> _suffix;
    std::unordered_map<std::wstring, unsigned char> _bonus;   // word frequency bonus 1..7
    size_t _wordCount = 0;

    // small LRU cache of dictionary searches
    std::unordered_map<std::wstring, std::vector<std::wstring>> _cache;
    std::list<std::wstring> _cacheOrder;

    std::unordered_map<std::wstring, std::wstring> _learned;
};
