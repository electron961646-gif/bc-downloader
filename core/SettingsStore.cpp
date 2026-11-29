// SPDX-License-Identifier: GPL-3.0-or-later
//
// Registry persistence and well-known paths for BornoTSF settings.

#include "Private.h"
#include "Globals.h"
#include "Settings.h"
#include "RegKey.h"
#include "../suggestion/SuggestionEngine.h"
#include "../suggestion/PredictionEngine.h"

#include <ShlObj.h>
#include <shellapi.h>

namespace {

const WCHAR kKey[] = L"Software\\BornoTSF";

DWORD ReadDword(CRegKey& key, LPCWSTR name, DWORD def)
{
    DWORD v = 0;
    return (key.QueryDWORDValue(name, v) == ERROR_SUCCESS) ? v : def;
}

std::wstring KnownFolder(int csidl)
{
    WCHAR path[MAX_PATH] = { 0 };
    if (SUCCEEDED(SHGetFolderPathW(NULL, csidl, NULL, 0, path))) return path;
    return L"";
}

BOOL FileExists(const std::wstring& p)
{
    DWORD a = GetFileAttributesW(p.c_str());
    return (a != INVALID_FILE_ATTRIBUTES) && !(a & FILE_ATTRIBUTE_DIRECTORY);
}

DWORD Clamp(DWORD v, DWORD lo, DWORD hi) { return v < lo ? lo : (v > hi ? hi : v); }

} // namespace

namespace Settings {

void LoadFromRegistry()
{
    CRegKey key;
    if (key.Open(HKEY_CURRENT_USER, kKey, KEY_READ) != ERROR_SUCCESS)
    {
        Global::phoneticCorrection = TRUE;
        Global::typingStyle = TYPING_STYLE_NORMAL;
        Global::enabledLayouts = L"1,2,3,5,6";
        return;
    }

    Global::phoneticCorrection = ReadDword(key, L"PhoneticCorrection", 1) != 0;
    Global::typingStyle = ReadDword(key, L"TypingStyle", TYPING_STYLE_NORMAL);

    WCHAR szLayouts[512] = { 0 };
    ULONG cchLayouts = ARRAYSIZE(szLayouts);
    if (key.QueryStringValue(L"EnabledLayouts", szLayouts, &cchLayouts) == ERROR_SUCCESS && cchLayouts > 0)
    {
        Global::enabledLayouts = szLayouts;
    }

    Global::suggestionEnabled    = ReadDword(key, L"Suggestions", 1) != 0;
    Global::learnSelections      = ReadDword(key, L"LearnSelections", 1) != 0;
    Global::showEnglishCandidate = ReadDword(key, L"ShowEnglishCandidate", 1) != 0;
    Global::phoneticFirst        = ReadDword(key, L"PhoneticFirst", 0) != 0;
    Global::candidateTheme       = Clamp(ReadDword(key, L"CandidateTheme", 0), 0, 2);
    Global::toggleHotkey         = Clamp(ReadDword(key, L"ToggleHotkey", 0), 0, 3);
    Global::candidateFontSize    = Clamp(ReadDword(key, L"CandidateFontSize", 16), 12, 28);
    Global::sameKeyboardAllApps  = ReadDword(key, L"SameKeyboardAllApps", 1) != 0;
    Global::englishSuggest       = ReadDword(key, L"EnglishSuggestions", 1) != 0;
    Global::fuzzyCorrect         = ReadDword(key, L"FuzzyCorrection", 1) != 0;
    Global::autoLearnWords       = ReadDword(key, L"AutoLearnWords", 1) != 0;
    Global::englishModeSuggest   = ReadDword(key, L"EnglishModeSuggest", 0) != 0;
    Global::ignoreCapsLock       = ReadDword(key, L"IgnoreCapsLock", 1) != 0;
    Global::banglaDigits         = ReadDword(key, L"BanglaDigits", 1) != 0;
    Global::dariForPeriod        = ReadDword(key, L"DariForPeriod", 1) != 0;
    Global::maxCandidates        = Clamp(ReadDword(key, L"MaxCandidates", 9), 5, 9);
    Global::nextWordPrediction   = ReadDword(key, L"NextWordPrediction", 1) != 0;
    Global::isImeEnabled         = ReadDword(key, L"BanglaMode", 1) != 0;
}

void SaveToRegistry()
{
    CRegKey key;
    if (key.Create(HKEY_CURRENT_USER, kKey) != ERROR_SUCCESS) return;
    key.SetStringValue(L"EnabledLayouts", Global::enabledLayouts.c_str());
    key.SetDWORDValue(L"PhoneticCorrection", Global::phoneticCorrection ? 1 : 0);
    key.SetDWORDValue(L"TypingStyle", Global::typingStyle);
    key.SetDWORDValue(L"Suggestions", Global::suggestionEnabled ? 1 : 0);
    key.SetDWORDValue(L"LearnSelections", Global::learnSelections ? 1 : 0);
    key.SetDWORDValue(L"ShowEnglishCandidate", Global::showEnglishCandidate ? 1 : 0);
    key.SetDWORDValue(L"PhoneticFirst", Global::phoneticFirst ? 1 : 0);
    key.SetDWORDValue(L"CandidateTheme", Global::candidateTheme);
    key.SetDWORDValue(L"ToggleHotkey", Global::toggleHotkey);
    key.SetDWORDValue(L"CandidateFontSize", Global::candidateFontSize);
    key.SetDWORDValue(L"SameKeyboardAllApps", Global::sameKeyboardAllApps ? 1 : 0);
    key.SetDWORDValue(L"EnglishSuggestions", Global::englishSuggest ? 1 : 0);
    key.SetDWORDValue(L"FuzzyCorrection", Global::fuzzyCorrect ? 1 : 0);
    key.SetDWORDValue(L"AutoLearnWords", Global::autoLearnWords ? 1 : 0);
    key.SetDWORDValue(L"EnglishModeSuggest", Global::englishModeSuggest ? 1 : 0);
    key.SetDWORDValue(L"IgnoreCapsLock", Global::ignoreCapsLock ? 1 : 0);
    key.SetDWORDValue(L"BanglaDigits", Global::banglaDigits ? 1 : 0);
    key.SetDWORDValue(L"DariForPeriod", Global::dariForPeriod ? 1 : 0);
    key.SetDWORDValue(L"MaxCandidates", Global::maxCandidates);
    key.SetDWORDValue(L"NextWordPrediction", Global::nextWordPrediction ? 1 : 0);
}

#ifndef SPI_GETTHREADLOCALINPUTSETTINGS
#define SPI_GETTHREADLOCALINPUTSETTINGS 0x104E
#endif
#ifndef SPI_SETTHREADLOCALINPUTSETTINGS
#define SPI_SETTHREADLOCALINPUTSETTINGS 0x104F
#endif

void ApplyInputScope()
{
    BOOL perApp = FALSE;
    if (!SystemParametersInfoW(SPI_GETTHREADLOCALINPUTSETTINGS, 0, &perApp, 0)) return;
    const BOOL wantPerApp = Global::sameKeyboardAllApps ? FALSE : TRUE;
    if ((perApp ? TRUE : FALSE) != wantPerApp)
    {
        SystemParametersInfoW(SPI_SETTHREADLOCALINPUTSETTINGS, 0, (PVOID)(INT_PTR)wantPerApp,
                              SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
    }
}

BOOL ReadBanglaMode()
{
    CRegKey key;
    if (key.Open(HKEY_CURRENT_USER, kKey, KEY_READ) != ERROR_SUCCESS) return Global::isImeEnabled;
    return ReadDword(key, L"BanglaMode", Global::isImeEnabled ? 1 : 0) != 0;
}

void WriteBanglaMode(BOOL bangla)
{
    CRegKey key;
    if (key.Create(HKEY_CURRENT_USER, kKey) == ERROR_SUCCESS)
    {
        key.SetDWORDValue(L"BanglaMode", bangla ? 1 : 0);
    }
}

std::wstring DataDir() { return KnownFolder(CSIDL_COMMON_APPDATA) + L"\\BornoTSF"; }
std::wstring UserDir() { return KnownFolder(CSIDL_APPDATA) + L"\\BornoTSF"; }

std::wstring DictionaryPath()
{
    std::wstring user = UserDir() + L"\\dictionaries\\words.txt";
    if (FileExists(user)) return user;
    return DataDir() + L"\\dictionaries\\words.txt";
}

std::wstring LearnedWordsPath() { return UserDir() + L"\\learned-words.tsv"; }
std::wstring UserWordsPath() { return UserDir() + L"\\user-words.txt"; }
std::wstring UserBigramsPath() { return UserDir() + L"\\user-bigrams.txt"; }

std::wstring BigramsPath()
{
    std::wstring user = UserDir() + L"\\dictionaries\\bigrams.txt";
    if (FileExists(user)) return user;
    return DataDir() + L"\\dictionaries\\bigrams.txt";
}

std::wstring EnglishWordsPath()
{
    std::wstring user = UserDir() + L"\\dictionaries\\english.txt";
    if (FileExists(user)) return user;
    return DataDir() + L"\\dictionaries\\english.txt";
}

std::wstring UserAutoCorrectPath() { return UserDir() + L"\\dictionaries\\ac.json"; }

void ConfigureSuggestionEngine()
{
    CSuggestionEngine& e = CSuggestionEngine::Instance();
    e.SetDictionaryPath(DictionaryPath());
    e.SetUserDataPath(LearnedWordsPath());
    e.SetUserWordsPath(UserWordsPath());
    e.SetEnglishPath(EnglishWordsPath());
    CPredictionEngine& p = CPredictionEngine::Instance();
    p.SetBasePath(BigramsPath());
    p.SetUserPath(UserBigramsPath());
}

// Opens the user's auto-correct list in Notepad (copying the shared one first if needed).
void EditAutoCorrect()
{
    std::wstring user = UserAutoCorrectPath();
    if (!FileExists(user))
    {
        CreateDirectoryW(UserDir().c_str(), NULL);
        CreateDirectoryW((UserDir() + L"\\dictionaries").c_str(), NULL);
        CopyFileW((DataDir() + L"\\dictionaries\\ac.json").c_str(), user.c_str(), TRUE);
    }
    ShellExecuteW(NULL, L"open", L"notepad.exe", (L"\"" + user + L"\"").c_str(), NULL, SW_SHOWNORMAL);
}

void OpenDataFolder()
{
    CreateDirectoryW(UserDir().c_str(), NULL);
    ShellExecuteW(NULL, L"explore", UserDir().c_str(), NULL, NULL, SW_SHOWNORMAL);
}

std::wstring TutorialPath()
{
    std::wstring p = DataDir() + L"\\docs\\BornoTSF-Tutorial.html";
    return FileExists(p) ? p : L"";
}

void OpenDoc(LPCWSTR fileName, LPCWSTR anchor)
{
    std::wstring local = DataDir() + L"\\docs\\" + fileName;
    if (FileExists(local))
    {
        // ShellExecute drops "#anchor" on plain paths, so build a file:// URL.
        std::wstring url = L"file:///" + local;
        for (auto& c : url) if (c == L'\\') c = L'/';
        if (anchor && *anchor) { url += L"#"; url += anchor; }
        HINSTANCE h = ShellExecuteW(NULL, L"open", url.c_str(), NULL, NULL, SW_SHOWNORMAL);
        if ((INT_PTR)h > 32) return;
        ShellExecuteW(NULL, L"open", local.c_str(), NULL, NULL, SW_SHOWNORMAL);
        return;
    }
    ShellExecuteW(NULL, L"open", L"https://borno.codepotro.com/docs/guide/keyboard-layouts.html?src=BornoTSF", NULL, NULL, SW_SHOWNORMAL);
}

void OpenTutorial(LPCWSTR anchor)
{
    OpenDoc(L"BornoTSF-Tutorial.html", anchor);
}

} // namespace Settings
