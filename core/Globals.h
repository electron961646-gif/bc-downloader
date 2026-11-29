// SPDX-License-Identifier: GPL-3.0-or-later

#pragma once

#include <string>
#include "Private.h"
#include "Define.h"
#include "BornoTSFBaseStructure.h"

void DllAddRef();
void DllRelease();

namespace Global {
//---------------------------------------------------------------------
// inline
//---------------------------------------------------------------------

inline void SafeRelease(_In_ IUnknown *punk)
{
    if (punk != nullptr)
    {
        punk->Release();
    }
}

//---------------------------------------------------------------------
// extern
//---------------------------------------------------------------------
extern HINSTANCE dllInstanceHandle;

extern LONG dllRefCount;

extern BOOL phoneticCorrection;
extern DWORD typingStyle;
extern DWORD currentLayout;

extern std::wstring enabledLayouts;

// --- Borno Pro settings (HKCU\Software\BornoTSF) ---
extern BOOL suggestionEnabled;      // dictionary word suggestions (phonetic layouts)
extern BOOL learnSelections;        // remember the candidate the user picks
extern BOOL showEnglishCandidate;   // offer the typed English word in the list
extern BOOL phoneticFirst;          // keep the layout's own output first
extern DWORD candidateTheme;        // 0 = follow Windows, 1 = light, 2 = dark
extern DWORD toggleHotkey;          // 0 = Ctrl+Space, 1 = F12, 2 = Ctrl+Alt+B, 3 = Shift+Space
extern BOOL sameKeyboardAllApps;
extern BOOL englishSuggest;         // English spelling suggestions next to Bangla words
extern BOOL fuzzyCorrect;           // typo tolerant Bangla suggestions
extern BOOL autoLearnWords;         // unknown words typed twice join the user's dictionary
extern BOOL englishModeSuggest;     // spelling suggestions while in English mode (beta)
extern BOOL ignoreCapsLock;         // Caps Lock does not change phonetic letters
extern BOOL banglaDigits;           // 1 -> ১ in phonetic layouts
extern BOOL dariForPeriod;          // . -> । in phonetic layouts
extern DWORD maxCandidates;         // rows in the suggestion window (5..9)    // keep the chosen keyboard when switching/opening apps
extern DWORD candidateFontSize;     // candidate text size in points (12..28)
extern BOOL candidateUserMoved;     // user moved the highlight (arrows/mouse) in this word
extern BOOL nextWordPrediction;     // show likely next words after Space
extern std::wstring predContext;    // last Bangla word written (for next-word prediction)
extern BOOL predContextValid;       // predContext is right before the caret (only a space between)
extern BOOL predAwaitSpace;         // a word was just clicked in: the next Space opens predictions



extern CRITICAL_SECTION CS;


extern const CLSID BornoTSFCLSID;
extern const CLSID BornoTSFGuidProfile;
extern const GUID GuidProfileAvroPhonetic;
extern const GUID GuidProfileKhipro;
extern const GUID GuidProfileJatiyo;
extern const GUID GuidProfileProbhat;
extern const CLSID BornoTSFGuidImeModePreserveKey;

LRESULT CALLBACK ThreadKeyboardProc(int nCode, WPARAM wParam, LPARAM lParam);
BOOL CheckModifiers(UINT uModCurrent, UINT uMod);
BOOL UpdateModifiers(WPARAM wParam, LPARAM lParam);

extern USHORT ModifiersValue;
extern BOOL IsShiftKeyDownOnly;
extern BOOL IsControlKeyDownOnly;
extern BOOL IsAltKeyDownOnly;
extern UINT CandidateCommitKey; 
extern BOOL isImeEnabled; //toggle 8/1/26 — TRUE = Bangla, FALSE = English (shared across apps via registry "BanglaMode")

extern const WCHAR FullWidthCharTable[];

extern const GUID BornoTSFGuidLangBarIMEMode;

extern const GUID BornoTSFGuidDisplayAttributeInput;
extern const GUID BornoTSFGuidDisplayAttributeConverted;

extern const WCHAR UnicodeByteOrderMark;

extern const WCHAR ImeModeDescription[];
extern const int ImeModeOnIcoIndex;
extern const int ImeModeOffIcoIndex;

extern const WCHAR LangbarImeModeDescription[];
}