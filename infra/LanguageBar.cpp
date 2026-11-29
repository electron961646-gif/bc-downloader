// SPDX-License-Identifier: GPL-3.0-or-later

#include "Private.h"
#include "BornoTSF.h"

#include "LanguageBar.h"
#include "Globals.h"
#include "Compartment.h"
#include "Settings.h"
#include "resource.h"
#include "storage/RegKey.h"
#include <sstream>
#include <uxtheme.h>
#include <shellapi.h>
#include "CompositionProcessorEngine.h"
#include "../suggestion/SuggestionEngine.h"
#include "../suggestion/PredictionEngine.h"
#include "../display/CandidateWindow.h"
#include "../storage/DictionaryLoader.h"

#pragma comment(lib, "uxtheme.lib")
#pragma comment(lib, "shell32.lib")

INT_PTR CALLBACK AboutDlgProc(HWND hDlg, UINT message, WPARAM wParam, LPARAM lParam)
{
    UNREFERENCED_PARAMETER(lParam);
    switch (message)
    {
    case WM_INITDIALOG:
        EnableThemeDialogTexture(hDlg, ETDT_ENABLETAB);
        return (INT_PTR)TRUE;

    case WM_COMMAND:
        if (LOWORD(wParam) == IDC_BTN_GITHUB)
        {
            ShellExecuteW(NULL, L"open", L"https://github.com/codepotro/bornoTSF", NULL, NULL, SW_SHOWNORMAL);
            return (INT_PTR)TRUE;
        }
        else if (LOWORD(wParam) == IDC_BTN_CHECK_UPDATES)
        {
            ShellExecuteW(NULL, L"open", L"https://codepotro.com/borno/", NULL, NULL, SW_SHOWNORMAL);
            return (INT_PTR)TRUE;
        }
        else if (LOWORD(wParam) == IDOK || LOWORD(wParam) == IDCANCEL)
        {
            EndDialog(hDlg, LOWORD(wParam));
            return (INT_PTR)TRUE;
        }
        break;
    }
    return (INT_PTR)FALSE;
}

static const DWORD kFontSizes[] = { 12, 14, 16, 18, 20, 22, 24 };

INT_PTR CALLBACK SettingsDlgProc(HWND hDlg, UINT message, WPARAM wParam, LPARAM lParam)
{
    UNREFERENCED_PARAMETER(lParam);
    switch (message)
    {
    case WM_INITDIALOG:
    {
        EnableThemeDialogTexture(hDlg, ETDT_ENABLETAB);

        CheckDlgButton(hDlg, IDC_CHK_BORNO_PHONETIC, Settings::IsLayoutEnabled(BORNO_PHONETIC) ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_AVRO_PHONETIC, Settings::IsLayoutEnabled(BORNO_AVRO) ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_KHIPRO, Settings::IsLayoutEnabled(BORNO_KHIPRO) ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_JATIYO, Settings::IsLayoutEnabled(LAYOUT_JATIYO) ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_PROBHAT, Settings::IsLayoutEnabled(LAYOUT_PROBHAT) ? BST_CHECKED : BST_UNCHECKED);

        CheckDlgButton(hDlg, IDC_CHK_PHONETIC_CORRECTION, Settings::GetPhoneticCorrection() ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_TYPING_STYLE, (Settings::GetTypingStyle() == TYPING_STYLE_TRADITIONAL) ? BST_CHECKED : BST_UNCHECKED);

        CheckDlgButton(hDlg, IDC_CHK_SUGGEST, Global::suggestionEnabled ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_LEARN, Global::learnSelections ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_SHOW_EN, Global::showEnglishCandidate ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_PHONETIC_FIRST, Global::phoneticFirst ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_SAME_KB, Global::sameKeyboardAllApps ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_FUZZY, Global::fuzzyCorrect ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_AUTOLEARN, Global::autoLearnWords ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_EN_SUGGEST, Global::englishSuggest ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_EN_MODE, Global::englishModeSuggest ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_BN_DIGITS, Global::banglaDigits ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_DARI, Global::dariForPeriod ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_CAPS, Global::ignoreCapsLock ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, IDC_CHK_NEXTWORD, Global::nextWordPrediction ? BST_CHECKED : BST_UNCHECKED);
        {
            HWND mc = GetDlgItem(hDlg, IDC_CMB_MAXCAND);
            const DWORD rows[] = { 5, 7, 9 };
            int sel = 2;
            for (int i = 0; i < 3; ++i)
            {
                WCHAR buf[8];
                StringCchPrintfW(buf, ARRAYSIZE(buf), L"%u", rows[i]);
                SendMessageW(mc, CB_ADDSTRING, 0, (LPARAM)buf);
                if (rows[i] == Global::maxCandidates) sel = i;
            }
            SendMessageW(mc, CB_SETCURSEL, sel, 0);
        }

        HWND hk = GetDlgItem(hDlg, IDC_CMB_HOTKEY);
        SendMessageW(hk, CB_ADDSTRING, 0, (LPARAM)L"Ctrl + Space");
        SendMessageW(hk, CB_ADDSTRING, 0, (LPARAM)L"F12");
        SendMessageW(hk, CB_ADDSTRING, 0, (LPARAM)L"Ctrl + Alt + B");
        SendMessageW(hk, CB_ADDSTRING, 0, (LPARAM)L"Shift + Space");
        SendMessageW(hk, CB_SETCURSEL, Global::toggleHotkey, 0);

        HWND th = GetDlgItem(hDlg, IDC_CMB_THEME);
        SendMessageW(th, CB_ADDSTRING, 0, (LPARAM)L"Follow Windows");
        SendMessageW(th, CB_ADDSTRING, 0, (LPARAM)L"Light");
        SendMessageW(th, CB_ADDSTRING, 0, (LPARAM)L"Dark");
        SendMessageW(th, CB_SETCURSEL, Global::candidateTheme, 0);

        HWND fs = GetDlgItem(hDlg, IDC_CMB_FONTSIZE);
        int fsSel = 2;
        for (int i = 0; i < (int)ARRAYSIZE(kFontSizes); ++i)
        {
            WCHAR buf[16];
            StringCchPrintfW(buf, ARRAYSIZE(buf), L"%u pt", kFontSizes[i]);
            SendMessageW(fs, CB_ADDSTRING, 0, (LPARAM)buf);
            if (kFontSizes[i] == Global::candidateFontSize) fsSel = i;
        }
        SendMessageW(fs, CB_SETCURSEL, fsSel, 0);
        return (INT_PTR)TRUE;
    }

    case WM_COMMAND:
        if (LOWORD(wParam) == IDC_CHK_BORNO_PHONETIC ||
            LOWORD(wParam) == IDC_CHK_AVRO_PHONETIC ||
            LOWORD(wParam) == IDC_CHK_KHIPRO ||
            LOWORD(wParam) == IDC_CHK_JATIYO ||
            LOWORD(wParam) == IDC_CHK_PROBHAT)
        {
            if (IsDlgButtonChecked(hDlg, IDC_CHK_BORNO_PHONETIC) == BST_UNCHECKED &&
                IsDlgButtonChecked(hDlg, IDC_CHK_AVRO_PHONETIC) == BST_UNCHECKED &&
                IsDlgButtonChecked(hDlg, IDC_CHK_KHIPRO) == BST_UNCHECKED &&
                IsDlgButtonChecked(hDlg, IDC_CHK_JATIYO) == BST_UNCHECKED &&
                IsDlgButtonChecked(hDlg, IDC_CHK_PROBHAT) == BST_UNCHECKED)
            {
                CheckDlgButton(hDlg, LOWORD(wParam), BST_CHECKED);
            }
        }
        else if (LOWORD(wParam) == IDC_BTN_CLEAR_LEARNED)
        {
            if (MessageBoxW(hDlg, L"Forget every word choice and word pair Borno has learned?", L"BornoTSF",
                            MB_YESNO | MB_ICONQUESTION) == IDYES)
            {
                CSuggestionEngine::Instance().ClearLearned();
                CPredictionEngine::Instance().ClearLearned();
            }
            return (INT_PTR)TRUE;
        }
        else if (LOWORD(wParam) == IDC_BTN_EDIT_AC)
        {
            Settings::EditAutoCorrect();
            return (INT_PTR)TRUE;
        }
        else if (LOWORD(wParam) == IDC_BTN_DATA_FOLDER)
        {
            Settings::OpenDataFolder();
            return (INT_PTR)TRUE;
        }
        else if (LOWORD(wParam) == IDC_BTN_TUTORIAL)
        {
            Settings::OpenTutorial();
            return (INT_PTR)TRUE;
        }
        else if (LOWORD(wParam) == IDOK)
        {
            BOOL showBorno = (IsDlgButtonChecked(hDlg, IDC_CHK_BORNO_PHONETIC) == BST_CHECKED);
            BOOL showAvro = (IsDlgButtonChecked(hDlg, IDC_CHK_AVRO_PHONETIC) == BST_CHECKED);
            BOOL showKhipro = (IsDlgButtonChecked(hDlg, IDC_CHK_KHIPRO) == BST_CHECKED);
            BOOL showJatiyo = (IsDlgButtonChecked(hDlg, IDC_CHK_JATIYO) == BST_CHECKED);
            BOOL showProbhat = (IsDlgButtonChecked(hDlg, IDC_CHK_PROBHAT) == BST_CHECKED);

            if (!showBorno && !showAvro && !showKhipro && !showJatiyo && !showProbhat)
            {
                showBorno = TRUE;
                CheckDlgButton(hDlg, IDC_CHK_BORNO_PHONETIC, BST_CHECKED);
            }

            Settings::SetLayoutEnabled(BORNO_PHONETIC, showBorno);
            Settings::SetLayoutEnabled(BORNO_AVRO, showAvro);
            Settings::SetLayoutEnabled(BORNO_KHIPRO, showKhipro);
            Settings::SetLayoutEnabled(LAYOUT_JATIYO, showJatiyo);
            Settings::SetLayoutEnabled(LAYOUT_PROBHAT, showProbhat);

            if (!Settings::IsLayoutEnabled(Settings::GetCurrentLayout()))
            {
                if (showBorno) Settings::SetCurrentLayout(BORNO_PHONETIC);
                else if (showAvro) Settings::SetCurrentLayout(BORNO_AVRO);
                else if (showKhipro) Settings::SetCurrentLayout(BORNO_KHIPRO);
                else if (showJatiyo) Settings::SetCurrentLayout(LAYOUT_JATIYO);
                else if (showProbhat) Settings::SetCurrentLayout(LAYOUT_PROBHAT);
            }

            Settings::SetPhoneticCorrection(IsDlgButtonChecked(hDlg, IDC_CHK_PHONETIC_CORRECTION) == BST_CHECKED);
            Settings::SetTypingStyle((IsDlgButtonChecked(hDlg, IDC_CHK_TYPING_STYLE) == BST_CHECKED) ? TYPING_STYLE_TRADITIONAL : TYPING_STYLE_NORMAL);

            Global::suggestionEnabled = IsDlgButtonChecked(hDlg, IDC_CHK_SUGGEST) == BST_CHECKED;
            Global::learnSelections = IsDlgButtonChecked(hDlg, IDC_CHK_LEARN) == BST_CHECKED;
            Global::showEnglishCandidate = IsDlgButtonChecked(hDlg, IDC_CHK_SHOW_EN) == BST_CHECKED;
            Global::phoneticFirst = IsDlgButtonChecked(hDlg, IDC_CHK_PHONETIC_FIRST) == BST_CHECKED;

            LRESULT hk = SendDlgItemMessageW(hDlg, IDC_CMB_HOTKEY, CB_GETCURSEL, 0, 0);
            if (hk >= 0 && hk <= 3) Global::toggleHotkey = (DWORD)hk;
            LRESULT th = SendDlgItemMessageW(hDlg, IDC_CMB_THEME, CB_GETCURSEL, 0, 0);
            if (th >= 0 && th <= 2) Global::candidateTheme = (DWORD)th;
            LRESULT fs = SendDlgItemMessageW(hDlg, IDC_CMB_FONTSIZE, CB_GETCURSEL, 0, 0);
            if (fs >= 0 && fs < (LRESULT)ARRAYSIZE(kFontSizes)) Global::candidateFontSize = kFontSizes[fs];

            Global::sameKeyboardAllApps = IsDlgButtonChecked(hDlg, IDC_CHK_SAME_KB) == BST_CHECKED;
            Global::fuzzyCorrect = IsDlgButtonChecked(hDlg, IDC_CHK_FUZZY) == BST_CHECKED;
            Global::autoLearnWords = IsDlgButtonChecked(hDlg, IDC_CHK_AUTOLEARN) == BST_CHECKED;
            Global::englishSuggest = IsDlgButtonChecked(hDlg, IDC_CHK_EN_SUGGEST) == BST_CHECKED;
            Global::englishModeSuggest = IsDlgButtonChecked(hDlg, IDC_CHK_EN_MODE) == BST_CHECKED;
            Global::banglaDigits = IsDlgButtonChecked(hDlg, IDC_CHK_BN_DIGITS) == BST_CHECKED;
            Global::dariForPeriod = IsDlgButtonChecked(hDlg, IDC_CHK_DARI) == BST_CHECKED;
            Global::ignoreCapsLock = IsDlgButtonChecked(hDlg, IDC_CHK_CAPS) == BST_CHECKED;
            Global::nextWordPrediction = IsDlgButtonChecked(hDlg, IDC_CHK_NEXTWORD) == BST_CHECKED;
            {
                const DWORD rows[] = { 5, 7, 9 };
                LRESULT mc = SendDlgItemMessageW(hDlg, IDC_CMB_MAXCAND, CB_GETCURSEL, 0, 0);
                if (mc >= 0 && mc < 3) Global::maxCandidates = rows[mc];
            }

            Settings::SaveToRegistry();
            Settings::ApplyInputScope();
            CDictionaryLoader::GetInstance().LoadDictionary();   // pick up auto-correct edits

            extern BOOL UpdateProfileRegistration(REFGUID guidProfile, BOOL enable);
            UpdateProfileRegistration(Global::BornoTSFGuidProfile, showBorno);
            UpdateProfileRegistration(Global::GuidProfileAvroPhonetic, showAvro);
            UpdateProfileRegistration(Global::GuidProfileKhipro, showKhipro);
            UpdateProfileRegistration(Global::GuidProfileJatiyo, showJatiyo);
            UpdateProfileRegistration(Global::GuidProfileProbhat, showProbhat);

            EndDialog(hDlg, IDOK);
            return (INT_PTR)TRUE;
        }
        else if (LOWORD(wParam) == IDC_BTN_GET_BORNO)
        {
            ShellExecuteW(NULL, L"open", L"https://codepotro.com/borno/", NULL, NULL, SW_SHOWNORMAL);
            return (INT_PTR)TRUE;
        }
        else if (LOWORD(wParam) == IDC_BTN_ABOUT)
        {
            DialogBoxW(Global::dllInstanceHandle, MAKEINTRESOURCEW(IDD_ABOUT), hDlg, AboutDlgProc);
            return (INT_PTR)TRUE;
        }
        else if (LOWORD(wParam) == IDCANCEL)
        {
            EndDialog(hDlg, IDCANCEL);
            return (INT_PTR)TRUE;
        }
        break;
    }
    return (INT_PTR)FALSE;
}


HWND CLangBarItemButton::_GetFocusedContextWindow() {
  HWND hwnd = NULL;
  ITfDocumentMgr *pDocMgr;
  if (_pThreadMgr->GetFocus(&pDocMgr) == S_OK && pDocMgr != NULL) {
    ITfContext *pContext;
    if (pDocMgr->GetTop(&pContext) == S_OK && pContext != NULL) {
      ITfContextView *pContextView;
      if (pContext->GetActiveView(&pContextView) == S_OK &&
          pContextView != NULL) {
        pContextView->GetWnd(&hwnd);
        pContextView->Release();
      }
      pContext->Release();
    }
    pDocMgr->Release();
  }

  if (hwnd == NULL) {
    HWND hwndForeground = GetForegroundWindow();
    if (GetWindowThreadProcessId(hwndForeground, NULL) == GetCurrentThreadId())
      hwnd = hwndForeground;
  }

  return hwnd;
}

void BornoTSF::_UpdateLanguageBarOnSetFocus(_In_ ITfDocumentMgr *pDocMgrFocus)
{
    BOOL needDisableButtons = FALSE;

    if (!pDocMgrFocus) 
    {
        needDisableButtons = TRUE;
    } 
    else 
    {
        IEnumTfContexts* pEnumContext = nullptr;

        if (FAILED(pDocMgrFocus->EnumContexts(&pEnumContext)) || !pEnumContext) 
        {
            needDisableButtons = TRUE;
        } 
        else 
        {
            ULONG fetched = 0;
            ITfContext* pContext = nullptr;

            if (FAILED(pEnumContext->Next(1, &pContext, &fetched)) || fetched != 1) 
            {
                needDisableButtons = TRUE;
            }

            if (!pContext) 
            {
                needDisableButtons = TRUE;
            } 
            else 
            {
                pContext->Release();
            }
        }

        if (pEnumContext) 
        {
            pEnumContext->Release();
        }
    }

    CCompositionProcessorEngine* pCompositionProcessorEngine = _pCompositionProcessorEngine;
    if (pCompositionProcessorEngine)
    {
        pCompositionProcessorEngine->SetLanguageBarStatus(TF_LBI_STATUS_DISABLED, needDisableButtons);
    }
}

CLangBarItemButton::CLangBarItemButton(REFGUID guidLangBar, LPCWSTR description, LPCWSTR tooltip, DWORD onIconIndex, DWORD offIconIndex, BOOL isSecureMode)
{
    _refCount = 1;
    _pThreadMgr = nullptr;
    _pCompartment = nullptr;
    _pCompartmentEventSink = nullptr;
    _isAddedToLanguageBar = FALSE;
    _status = 0;
    _isSecureMode = isSecureMode;
    _pTooltipText = tooltip;

    DllAddRef();

    _tfLangBarItemInfo.clsidService = Global::BornoTSFCLSID;
    _tfLangBarItemInfo.guidItem = guidLangBar;
    _tfLangBarItemInfo.dwStyle = (TF_LBI_STYLE_BTN_BUTTON | TF_LBI_STYLE_SHOWNINTRAY);
    _tfLangBarItemInfo.ulSort = 0;
    StringCchCopy(_tfLangBarItemInfo.szDescription, ARRAYSIZE(_tfLangBarItemInfo.szDescription), description);

    _pLangBarItemSink = nullptr;
    _onIconIndex = onIconIndex;
    _offIconIndex = offIconIndex;
}

CLangBarItemButton::~CLangBarItemButton()
{
    DllRelease();
}

STDAPI CLangBarItemButton::QueryInterface(REFIID riid, _Outptr_ void **ppvObj)
{
    if (ppvObj == nullptr)
    {
        return E_INVALIDARG;
    }

    *ppvObj = nullptr;

    if (IsEqualIID(riid, IID_IUnknown) ||
        IsEqualIID(riid, IID_ITfLangBarItem))
    {
        *ppvObj = (ITfLangBarItem *)this;
    }
    else if (IsEqualIID(riid, IID_ITfLangBarItemButton))
    {
        *ppvObj = (ITfLangBarItemButton *)this;
    }
    else if (IsEqualIID(riid, IID_ITfSource))
    {
        *ppvObj = (ITfSource *)this;
    }

    if (*ppvObj)
    {
        AddRef();
        return S_OK;
    }

    return E_NOINTERFACE;
}

STDAPI_(ULONG) CLangBarItemButton::AddRef()
{
    return ++_refCount;
}

STDAPI_(ULONG) CLangBarItemButton::Release()
{
    LONG cr = --_refCount;

    assert(_refCount >= 0);

    if (_refCount == 0)
    {
        delete this;
    }

    return cr;
}

STDAPI CLangBarItemButton::GetInfo(_Out_ TF_LANGBARITEMINFO *pInfo)
{
    if (pInfo == nullptr)
    {
        return E_INVALIDARG;
    }

    *pInfo = _tfLangBarItemInfo;

    return S_OK;
}

STDAPI CLangBarItemButton::GetStatus(_Out_ DWORD *pdwStatus)
{
    if (pdwStatus == nullptr)
    {
        return E_INVALIDARG;
    }

    *pdwStatus = _status;

    return S_OK;
}

static BOOL IsSystemLightTheme()
{
    DWORD dwLightTheme = 0;
    DWORD dwSize = sizeof(dwLightTheme);
    LONG lResult = RegGetValueW(
        HKEY_CURRENT_USER,
        L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize",
        L"SystemUsesLightTheme",
        RRF_RT_REG_DWORD,
        NULL,
        &dwLightTheme,
        &dwSize);

    if (lResult == ERROR_SUCCESS)
    {
        return (dwLightTheme != 0);
    }
    return FALSE;
}

static HICON CreateLayoutIcon(DWORD layoutId, BOOL english = FALSE)
{
    BOOL isLight = IsSystemLightTheme();
    UINT resId = IDI_ICON_BORNO_DARK;

    switch (layoutId)
    {
    case BORNO_PHONETIC:
        resId = isLight ? IDI_ICON_BORNO_LIGHT : IDI_ICON_BORNO_DARK;
        break;
    case BORNO_AVRO:
        resId = isLight ? IDI_ICON_AVRO_LIGHT : IDI_ICON_AVRO_DARK;
        break;
    case BORNO_KHIPRO:
        resId = isLight ? IDI_ICON_KHIPRO_LIGHT : IDI_ICON_KHIPRO_DARK;
        break;
    case LAYOUT_JATIYO:
        resId = isLight ? IDI_ICON_JATIYO_LIGHT : IDI_ICON_JATIYO_DARK;
        break;
    case LAYOUT_PROBHAT:
        resId = isLight ? IDI_ICON_PROBHAT_LIGHT : IDI_ICON_PROBHAT_DARK;
        break;
    default:
        resId = isLight ? IDI_ICON_BORNO_LIGHT : IDI_ICON_BORNO_DARK;
        break;
    }

    int cx = GetSystemMetrics(SM_CXSMICON);
    int cy = GetSystemMetrics(SM_CYSMICON);

    if (cx <= 0) cx = 16;
    if (cy <= 0) cy = 16;

    HICON hIcon = NULL;
    if (!english)
    {
        hIcon = (HICON)LoadImage(
            Global::dllInstanceHandle,
            MAKEINTRESOURCE(resId),
            IMAGE_ICON,
            cx,
            cy,
            LR_DEFAULTCOLOR);

        if (hIcon != NULL)
        {
            return hIcon;
        }
    }

    HDC hdcScreen = GetDC(NULL);
    if (!hdcScreen) return NULL;
    HDC hdcMem = CreateCompatibleDC(hdcScreen);
    if (!hdcMem) {
        ReleaseDC(NULL, hdcScreen);
        return NULL;
    }

    BITMAPINFO bmi = { 0 };
    bmi.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
    bmi.bmiHeader.biWidth = cx;
    bmi.bmiHeader.biHeight = -cy;
    bmi.bmiHeader.biPlanes = 1;
    bmi.bmiHeader.biBitCount = 32;
    bmi.bmiHeader.biCompression = BI_RGB;

    void* pBits = NULL;
    HBITMAP hbmpColor = CreateDIBSection(hdcMem, &bmi, DIB_RGB_COLORS, &pBits, NULL, 0);
    if (!hbmpColor || !pBits) {
        DeleteDC(hdcMem);
        ReleaseDC(NULL, hdcScreen);
        return NULL;
    }

    ZeroMemory(pBits, cx * cy * 4);

    HBITMAP hOldBmp = (HBITMAP)SelectObject(hdcMem, hbmpColor);

    LPCWSTR label = L"বর্ণ";
    switch (layoutId)
    {
    case BORNO_PHONETIC: label = L"বর্ণ"; break;
    case BORNO_AVRO:     label = L"অভ্র"; break;
    case BORNO_KHIPRO:   label = L"ক্ষিপ্র"; break;
    case LAYOUT_JATIYO:   label = L"জাতীয়"; break;
    case LAYOUT_PROBHAT:  label = L"প্রভাত"; break;
    default:             label = L"বর্ণ"; break;
    }
    if (english) label = L"EN";

    COLORREF textColor = isLight ? RGB(32, 32, 32) : RGB(255, 255, 255);

    SetBkMode(hdcMem, TRANSPARENT);
    SetTextColor(hdcMem, textColor);

    int fontHeight = english ? -((cy * 62) / 100) : -((cy * 55) / 100);

    HFONT hFont = CreateFontW(
        fontHeight, 0, 0, 0, FW_BOLD, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
        CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_DONTCARE, L"Segoe UI");

    if (!hFont) {
        hFont = CreateFontW(
            fontHeight, 0, 0, 0, FW_BOLD, FALSE, FALSE, FALSE,
            DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
            CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_DONTCARE, L"Nirmala UI");
    }

    HFONT hOldFont = (HFONT)SelectObject(hdcMem, hFont);
    RECT rect = { 0, 0, cx, cy };
    DrawTextW(hdcMem, label, -1, &rect, DT_CENTER | DT_VCENTER | DT_SINGLELINE);
    SelectObject(hdcMem, hOldFont);
    DeleteObject(hFont);

    DWORD* pPixels = (DWORD*)pBits;
    for (int i = 0; i < cx * cy; i++) {
        if ((pPixels[i] & 0x00FFFFFF) != 0) {
            pPixels[i] |= 0xFF000000;
        }
    }

    SelectObject(hdcMem, hOldBmp);
    DeleteDC(hdcMem);
    ReleaseDC(NULL, hdcScreen);

    HBITMAP hbmpMask = CreateBitmap(cx, cy, 1, 1, NULL);

    ICONINFO ii = { 0 };
    ii.fIcon = TRUE;
    ii.hbmColor = hbmpColor;
    ii.hbmMask = hbmpMask;

    hIcon = CreateIconIndirect(&ii);

    DeleteObject(hbmpColor);
    DeleteObject(hbmpMask);

    return hIcon;
}

STDAPI CLangBarItemButton::GetIcon(_Out_ HICON *phIcon)
{
    if (phIcon == nullptr)
    {
        return E_INVALIDARG;
    }

    *phIcon = CreateLayoutIcon(Settings::GetCurrentLayout(), !Global::isImeEnabled);

    return (*phIcon != nullptr) ? S_OK : E_FAIL;
}

STDAPI CLangBarItemButton::GetText(_Out_ BSTR *pbstrText)
{
    if (pbstrText == nullptr)
    {
        return E_INVALIDARG;
    }

    if (!Global::isImeEnabled)
    {
        *pbstrText = SysAllocString(L"English");
        return (*pbstrText == nullptr) ? E_OUTOFMEMORY : S_OK;
    }

    LPCWSTR text = L"বর্ণ";
    switch (Settings::GetCurrentLayout())
    {
    case BORNO_PHONETIC:
        text = L"বর্ণ";
        break;
    case BORNO_AVRO:
        text = L"অভ্র";
        break;
    case BORNO_KHIPRO:
        text = L"ক্ষিপ্র";
        break;
    case LAYOUT_JATIYO:
        text = L"জাতীয়";
        break;
    case LAYOUT_PROBHAT:
        text = L"প্রভাত";
        break;
    default:
        text = L"বর্ণ";
        break;
    }

    *pbstrText = SysAllocString(text);
    return (*pbstrText == nullptr) ? E_OUTOFMEMORY : S_OK;
}

STDAPI CLangBarItemButton::AdviseSink(__RPC__in REFIID riid, __RPC__in_opt IUnknown *punk, __RPC__out DWORD *pdwCookie)
{
    if (pdwCookie == nullptr)
    {
        return E_INVALIDARG;
    }

    *pdwCookie = 0;

    if (!IsEqualIID(riid, IID_ITfLangBarItemSink))
    {
        return CONNECT_E_CANNOTCONNECT;
    }

    if (_pLangBarItemSink != nullptr)
    {
        return CONNECT_E_ADVISELIMIT;
    }

    if (punk == nullptr)
    {
        return E_INVALIDARG;
    }

    if (punk->QueryInterface(IID_ITfLangBarItemSink, (void **)&_pLangBarItemSink) != S_OK)
    {
        _pLangBarItemSink = nullptr;
        return E_NOINTERFACE;
    }

    *pdwCookie = _cookie;

    return S_OK;
}

STDAPI CLangBarItemButton::UnadviseSink(DWORD dwCookie)
{
    if (dwCookie != _cookie)
    {
        return CONNECT_E_NOCONNECTION;
    }

    if (_pLangBarItemSink == nullptr)
    {
        return CONNECT_E_NOCONNECTION;
    }

    _pLangBarItemSink->Release();
    _pLangBarItemSink = nullptr;

    return S_OK;
}

HRESULT CLangBarItemButton::_AddItem(_In_ ITfThreadMgr *pThreadMgr)
{
    HRESULT hr = S_OK;
    ITfLangBarItemMgr* pLangBarItemMgr = nullptr;

    if (_isAddedToLanguageBar)
    {
        return S_OK;
    }

    if (SUCCEEDED(pThreadMgr->QueryInterface(IID_ITfLangBarItemMgr, (void **)&pLangBarItemMgr)))
    {
        hr = pLangBarItemMgr->AddItem(this);
        if (SUCCEEDED(hr))
        {
            _isAddedToLanguageBar = TRUE;
            _pThreadMgr = pThreadMgr;
            _pThreadMgr->AddRef();
        }

        pLangBarItemMgr->Release();
    }

    return hr;
}

HRESULT CLangBarItemButton::_RemoveItem(_In_ ITfThreadMgr *pThreadMgr)
{
    HRESULT hr = S_OK;
    ITfLangBarItemMgr* pLangBarItemMgr = nullptr;

    if (!_isAddedToLanguageBar)
    {
        return S_OK;
    }

    if (SUCCEEDED(pThreadMgr->QueryInterface(IID_ITfLangBarItemMgr, (void **)&pLangBarItemMgr)))
    {
        hr = pLangBarItemMgr->RemoveItem(this);
        if (SUCCEEDED(hr))
        {
            _isAddedToLanguageBar = FALSE;
            if (_pThreadMgr)
            {
                _pThreadMgr->Release();
                _pThreadMgr = nullptr;
            }
        }

        pLangBarItemMgr->Release();
    }

    return hr;
}

BOOL CLangBarItemButton::_RegisterCompartment(_In_ ITfThreadMgr *pThreadMgr, TfClientId tfClientId, REFGUID guidCompartment)
{
    _pCompartment = new (std::nothrow) CCompartment(pThreadMgr, tfClientId, guidCompartment);
    if (_pCompartment == nullptr)
    {
        return FALSE;
    }

    _pCompartmentEventSink = new (std::nothrow) CCompartmentEventSink(_CompartmentCallback, this);
    if (_pCompartmentEventSink == nullptr)
    {
        delete _pCompartment;
        _pCompartment = nullptr;
        return FALSE;
    }

    _pCompartmentEventSink->_Advise(pThreadMgr, guidCompartment);

    return TRUE;
}

BOOL CLangBarItemButton::_UnregisterCompartment(_In_ ITfThreadMgr *pThreadMgr)
{
    pThreadMgr;

    if (_pCompartmentEventSink)
    {
        _pCompartmentEventSink->_Unadvise();
        delete _pCompartmentEventSink;
        _pCompartmentEventSink = nullptr;
    }

    if (_pCompartment)
    {
        delete _pCompartment;
        _pCompartment = nullptr;
    }

    return TRUE;
}

void CLangBarItemButton::CleanUp()
{
    if (_pThreadMgr)
    {
        _UnregisterCompartment(_pThreadMgr);
        _RemoveItem(_pThreadMgr);
    }
}

void CLangBarItemButton::SetStatus(DWORD dwStatus, BOOL fSet)
{
    BOOL isChange = FALSE;

    if (fSet)
    {
        if (!(_status & dwStatus))
        {
            _status |= dwStatus;
            isChange = TRUE;
        }
    }
    else
    {
        if (_status & dwStatus)
        {
            _status &= ~dwStatus;
            isChange = TRUE;
        }
    }

    if (isChange && _pLangBarItemSink) 
    {
        _pLangBarItemSink->OnUpdate(TF_LBI_STATUS | TF_LBI_ICON);
    }
}

void CLangBarItemButton::UpdateIcon()
{
    if (_pLangBarItemSink)
    {
        _pLangBarItemSink->OnUpdate(TF_LBI_STATUS | TF_LBI_ICON | TF_LBI_TEXT | TF_LBI_TOOLTIP);
    }
}

STDAPI CLangBarItemButton::Show(BOOL fShow)
{
    fShow;
    if (_pLangBarItemSink)
    {
        _pLangBarItemSink->OnUpdate(TF_LBI_STATUS);
    }
    return S_OK;
}

STDAPI CLangBarItemButton::GetTooltipString(_Out_ BSTR *pbstrToolTip)
{
    if (pbstrToolTip == nullptr) return E_INVALIDARG;
    *pbstrToolTip = SysAllocString(Global::isImeEnabled
        ? L"বাংলা — ক্লিক করুন: English | রাইট-ক্লিক: মেনু"
        : L"English — click: বাংলা | right-click: menu");
    return (*pbstrToolTip == nullptr) ? E_OUTOFMEMORY : S_OK;
}

void UpdateLayoutCheckmarks(HMENU hPopupMenu, int currentLayout) {
    auto setCheck = [&](int menuId, int expectedLayout) {
      UINT checkState =
          (currentLayout == expectedLayout) ? MF_CHECKED : MF_UNCHECKED;
      ::CheckMenuItem(hPopupMenu, menuId, MF_BYCOMMAND | checkState);
    };

    setCheck(ID_PHONETICLAYOUT_BORNOPHONETIC, BORNO_PHONETIC);
    setCheck(ID_PHONETICLAYOUT_KHIPRO, BORNO_KHIPRO);
    setCheck(ID_PHONETICLAYOUT_AVROPHONETIC, BORNO_AVRO);
    setCheck(ID_KEYBOARDLAYOUT_PROBHAT, LAYOUT_PROBHAT);
    setCheck(ID_KEYBOARDLAYOUT_JATIYO, LAYOUT_JATIYO);
}

void CLangBarItemButton::loadRefresh() 
{
}

static void ToggleModeFromUI()
{
    if (BornoTSF* tsf = BornoTSF::GetActiveInstance())
    {
        tsf->ToggleInputMode();
    }
    else
    {
        Global::isImeEnabled = !Global::isImeEnabled;
        Settings::WriteBanglaMode(Global::isImeEnabled);
    }
}

static void SetModeFromUI(BOOL bangla)
{
    if (BornoTSF* tsf = BornoTSF::GetActiveInstance())
    {
        tsf->SetInputMode(bangla, TRUE);
    }
    else
    {
        Global::isImeEnabled = bangla;
        Settings::WriteBanglaMode(bangla);
    }
}

static LPCWSTR HotkeyName()
{
    switch (Global::toggleHotkey)
    {
    case 1: return L"F12";
    case 2: return L"Ctrl+Alt+B";
    case 3: return L"Shift+Space";
    default: return L"Ctrl+Space";
    }
}

// Build the right-click menu in code so Bangla labels need no resource code page.
static HMENU BuildBornoMenu()
{
    HMENU menu = CreatePopupMenu();
    if (!menu) return NULL;

    std::wstring bn = std::wstring(L"বাংলা (Bangla)\t") + HotkeyName();
    std::wstring en = std::wstring(L"English\t") + HotkeyName();
    AppendMenuW(menu, MF_STRING | (Global::isImeEnabled ? MF_CHECKED : 0), MENU_ITEM_ID_MODE_BANGLA, bn.c_str());
    AppendMenuW(menu, MF_STRING | (!Global::isImeEnabled ? MF_CHECKED : 0), MENU_ITEM_ID_MODE_ENGLISH, en.c_str());
    AppendMenuW(menu, MF_STRING | (Global::sameKeyboardAllApps ? MF_CHECKED : 0), MENU_ITEM_ID_SAME_KB,
                L"নতুন অ্যাপ/ট্যাবেও এই কিবোর্ড রাখো (Keep keyboard in all apps)");
    AppendMenuW(menu, MF_SEPARATOR, 0, NULL);

    HMENU layouts = CreatePopupMenu();
    DWORD cur = Settings::GetCurrentLayout();
    auto addLayout = [&](UINT id, DWORD layout, LPCWSTR name) {
        if (!Settings::IsLayoutEnabled(layout)) return;
        AppendMenuW(layouts, MF_STRING | (cur == layout ? MF_CHECKED : 0), id, name);
    };
    addLayout(ID_PHONETICLAYOUT_BORNOPHONETIC, BORNO_PHONETIC, L"বর্ণ ফোনেটিক (Borno Phonetic)");
    addLayout(ID_PHONETICLAYOUT_AVROPHONETIC, BORNO_AVRO, L"অভ্র ফোনেটিক (Avro Phonetic)");
    addLayout(ID_PHONETICLAYOUT_KHIPRO, BORNO_KHIPRO, L"ক্ষিপ্র (Khipro)");
    if (Settings::IsLayoutEnabled(LAYOUT_JATIYO) || Settings::IsLayoutEnabled(LAYOUT_PROBHAT))
        AppendMenuW(layouts, MF_SEPARATOR, 0, NULL);
    addLayout(ID_KEYBOARDLAYOUT_JATIYO, LAYOUT_JATIYO, L"জাতীয় (Jatiyo / National)");
    addLayout(ID_KEYBOARDLAYOUT_PROBHAT, LAYOUT_PROBHAT, L"প্রভাত (Probhat)");
    AppendMenuW(menu, MF_POPUP, (UINT_PTR)layouts, L"কিবোর্ড লেআউট (Keyboard Layout)");
    AppendMenuW(menu, MF_SEPARATOR, 0, NULL);

    const UINT phon = Settings::IsPhoneticLayout(cur) ? 0 : MF_GRAYED;
    AppendMenuW(menu, MF_STRING | phon | (Global::suggestionEnabled ? MF_CHECKED : 0), MENU_ITEM_ID_SUGGEST, L"শব্দ সাজেশন (Word suggestions)");
    AppendMenuW(menu, MF_STRING | phon | (Global::learnSelections ? MF_CHECKED : 0), MENU_ITEM_ID_LEARN, L"আমার বাছাই মনে রাখো (Learn my choices)");
    AppendMenuW(menu, MF_STRING | phon | (Global::fuzzyCorrect ? MF_CHECKED : 0), MENU_ITEM_ID_FUZZY, L"ভুল বানান ঠিক করো (Correct typos)");
    AppendMenuW(menu, MF_STRING | phon | (Global::showEnglishCandidate ? MF_CHECKED : 0), MENU_ITEM_ID_SHOW_EN, L"ইংরেজি শব্দও দেখাও (Show English word)");
    AppendMenuW(menu, MF_STRING | phon | (Global::englishSuggest ? MF_CHECKED : 0), MENU_ITEM_ID_EN_SUGGEST, L"ইংরেজি বানান সাজেশন (English spelling)");
    AppendMenuW(menu, MF_STRING | (Global::englishModeSuggest ? MF_CHECKED : 0), MENU_ITEM_ID_EN_MODE, L"English মোডেও সাজেশন (beta)");
    AppendMenuW(menu, MF_STRING | (Global::nextWordPrediction ? MF_CHECKED : 0), MENU_ITEM_ID_NEXTWORD, L"পরের শব্দ সাজেশন (Next word prediction)");
    AppendMenuW(menu, MF_SEPARATOR, 0, NULL);

    AppendMenuW(menu, MF_STRING, MENU_ITEM_ID_LEARN_AVRO, L"অভ্র শিখুন — পাঠ ও অনুশীলন (Learn Avro)");
    AppendMenuW(menu, MF_STRING, MENU_ITEM_ID_TUTORIAL, L"টিউটোরিয়াল ও কিম্যাপ (Tutorial)");
    AppendMenuW(menu, MF_STRING, MENU_ITEM_ID_SETTINGS, L"সেটিংস (Settings)...");
    AppendMenuW(menu, MF_STRING, MENU_ITEM_ID_KEYMAP, L"Online keymap");
    AppendMenuW(menu, MF_SEPARATOR, 0, NULL);
    AppendMenuW(menu, MF_STRING, MENU_ITEM_ID_ABOUT, L"About BornoTSF");
    return menu;
}

STDAPI CLangBarItemButton::OnClick(TfLBIClick click, POINT pt, _In_ const RECT *prcArea) {
    prcArea;

    // Left click = switch Bangla <-> English (like Avro and Microsoft IMEs).
    if (click == TF_LBI_CLK_LEFT) {
        ToggleModeFromUI();
        if (_pLangBarItemSink) _pLangBarItemSink->OnUpdate(TF_LBI_STATUS | TF_LBI_ICON | TF_LBI_TEXT | TF_LBI_TOOLTIP);
        return S_OK;
    }

    if (click == TF_LBI_CLK_RIGHT) {
        HWND hwnd = _GetFocusedContextWindow();
        if (hwnd == NULL) {
            hwnd = GetForegroundWindow();
        }

        HMENU hPopupMenu = BuildBornoMenu();
        if (hPopupMenu == NULL) {
            return E_FAIL;
        }

        UINT selectedId = TrackPopupMenuEx(
            hPopupMenu, TPM_RETURNCMD | TPM_NONOTIFY | TPM_RIGHTBUTTON, pt.x, pt.y, hwnd, NULL);

        DestroyMenu(hPopupMenu);

        if (selectedId != 0) {
            this->OnMenuSelect(selectedId);
        }
    }

    return S_OK;
}

STDAPI CLangBarItemButton::InitMenu(_In_ ITfMenu *pMenu)
{
    pMenu;
    return S_OK;
}

STDAPI CLangBarItemButton::OnMenuSelect(UINT wID)
{
    switch (wID) {
        case MENU_ITEM_ID_MODE_BANGLA:
            SetModeFromUI(TRUE);
            break;
        case MENU_ITEM_ID_MODE_ENGLISH:
            SetModeFromUI(FALSE);
            break;
        case ID_PHONETICLAYOUT_KHIPRO:
            Settings::SetCurrentLayout(BORNO_KHIPRO);
            SetModeFromUI(TRUE);
            break;
        case ID_PHONETICLAYOUT_BORNOPHONETIC:
            Settings::SetCurrentLayout(BORNO_PHONETIC);
            SetModeFromUI(TRUE);
            break;
        case ID_PHONETICLAYOUT_AVROPHONETIC:
            Settings::SetCurrentLayout(BORNO_AVRO);
            SetModeFromUI(TRUE);
            break;
        case ID_KEYBOARDLAYOUT_JATIYO:
            Settings::SetCurrentLayout(LAYOUT_JATIYO);
            SetModeFromUI(TRUE);
            break;
        case ID_KEYBOARDLAYOUT_PROBHAT:
            Settings::SetCurrentLayout(LAYOUT_PROBHAT);
            SetModeFromUI(TRUE);
            break;
        case MENU_ITEM_ID_SUGGEST:
            Global::suggestionEnabled = !Global::suggestionEnabled;
            Settings::SaveToRegistry();
            break;
        case MENU_ITEM_ID_LEARN:
            Global::learnSelections = !Global::learnSelections;
            Settings::SaveToRegistry();
            break;
        case MENU_ITEM_ID_SHOW_EN:
            Global::showEnglishCandidate = !Global::showEnglishCandidate;
            Settings::SaveToRegistry();
            break;
        case MENU_ITEM_ID_TUTORIAL:
            Settings::OpenTutorial();
            break;
        case MENU_ITEM_ID_FUZZY:
            Global::fuzzyCorrect = !Global::fuzzyCorrect;
            Settings::SaveToRegistry();
            break;
        case MENU_ITEM_ID_NEXTWORD:
            Global::nextWordPrediction = !Global::nextWordPrediction;
            if (!Global::nextWordPrediction && CCandidateWindow::GetInstance().IsPredicting())
                CCandidateWindow::GetInstance().ClearCandidates();
            Settings::SaveToRegistry();
            break;
        case MENU_ITEM_ID_EN_SUGGEST:
            Global::englishSuggest = !Global::englishSuggest;
            Settings::SaveToRegistry();
            break;
        case MENU_ITEM_ID_EN_MODE:
            Global::englishModeSuggest = !Global::englishModeSuggest;
            Settings::SaveToRegistry();
            break;
        case MENU_ITEM_ID_SAME_KB:
            Global::sameKeyboardAllApps = !Global::sameKeyboardAllApps;
            Settings::SaveToRegistry();
            Settings::ApplyInputScope();
            break;
        case MENU_ITEM_ID_LEARN_AVRO:
            Settings::OpenDoc(L"Avro-Shikhun.html");
            break;
        case MENU_ITEM_ID_SETTINGS: {
            DialogBoxW(Global::dllInstanceHandle, MAKEINTRESOURCEW(IDD_SETTINGS), GetActiveWindow(), SettingsDlgProc);
            break;
        }
        case MENU_ITEM_ID_KEYMAP: {
               ShellExecuteW(NULL, L"open", L"https://borno.codepotro.com/docs/guide/keyboard-layouts.html?src=BornoTSF", NULL, NULL, SW_SHOWNORMAL);
            break;
        }
        case MENU_ITEM_ID_GET_BORNO: {
            ShellExecuteW(NULL, L"open", L"https://codepotro.com/borno/", NULL, NULL, SW_SHOWNORMAL);
            break;
        }
        case MENU_ITEM_ID_ABOUT: {
            DialogBoxW(Global::dllInstanceHandle, MAKEINTRESOURCEW(IDD_ABOUT), GetActiveWindow(), AboutDlgProc);
            break;
        }
    }
    if (_pLangBarItemSink)
    {
        _pLangBarItemSink->OnUpdate(TF_LBI_STATUS | TF_LBI_ICON | TF_LBI_TEXT | TF_LBI_TOOLTIP);
    }
    return S_OK;
}

HRESULT CLangBarItemButton::_CompartmentCallback(_In_ void *pv, REFGUID guidCompartment)
{
    guidCompartment;
    CLangBarItemButton* pLangBarItemButton = (CLangBarItemButton*)pv;
    if (pLangBarItemButton && pLangBarItemButton->_pLangBarItemSink)
    {
        pLangBarItemButton->_pLangBarItemSink->OnUpdate(TF_LBI_STATUS | TF_LBI_ICON | TF_LBI_TEXT | TF_LBI_TOOLTIP);
    }
    return S_OK;
}
