// SPDX-License-Identifier: GPL-3.0-or-later

#include "Private.h"
#include "Globals.h"
#include "BornoTSF.h"

#include "Settings.h"
#include "KeyHandlerEditSession.h"
#include "Compartment.h"
#include "CompositionProcessorEngine.h"
#include "../display/CandidateWindow.h"

#define THIRDPARTY_NEXTPAGE  static_cast<WORD>(0xF003)
#define THIRDPARTY_PREVPAGE  static_cast<WORD>(0xF004)

__inline UINT VKeyFromVKPacketAndWchar(UINT vk, WCHAR wch)
{
    UINT vkRet = vk;
    if (LOWORD(vk) == VK_PACKET)
    {
        if (wch == L' ')
        {
            vkRet = VK_SPACE;
        }
        else if ((wch >= L'0') && (wch <= L'9'))
        {
            vkRet = static_cast<UINT>(wch);
        }
        else if ((wch >= L'a') && (wch <= L'z'))
        {
            vkRet = (UINT)(L'A') + ((UINT)(L'z') - static_cast<UINT>(wch));
        }
        else if ((wch >= L'A') && (wch <= L'Z'))
        {
            vkRet = static_cast<UINT>(wch);
        }
        else if (wch == THIRDPARTY_NEXTPAGE)
        {
            vkRet = VK_NEXT;
        }
        else if (wch == THIRDPARTY_PREVPAGE)
        {
            vkRet = VK_PRIOR;
        }
    }
    return vkRet;
}

BOOL BornoTSF::_IsKeyEaten(_In_ ITfContext *pContext, UINT codeIn, _Out_ UINT *pCodeOut, _Out_writes_(1) WCHAR *pwch, _Out_opt_ _KEYSTROKE_STATE *pKeyState)
{
    pContext;
    BOOL isOpen = Global::isImeEnabled;

    if (pKeyState)
    {
        pKeyState->Category = CATEGORY_NONE;
        pKeyState->Function = FUNCTION_NONE;
    }
    if (pwch)
    {
        *pwch = L'\0';
    }

    if (_IsKeyboardDisabled())
    {
        return FALSE;
    }

    // Ctrl fix
    if ((GetKeyState(VK_CONTROL) & 0x8000) || (GetKeyState(VK_LCONTROL) & 0x8000) || (GetKeyState(VK_RCONTROL) & 0x8000))
    {
        return FALSE;
    }

    // Alt + key is a menu/app shortcut, never text
    if (GetKeyState(VK_MENU) & 0x8000)
    {
        return FALSE;
    }

    if (!isOpen)
    {
        if (Global::englishModeSuggest && _pCompositionProcessorEngine)
        {
            return _IsEnglishModeKeyEaten(codeIn, pCodeOut, pwch, pKeyState);
        }
        return FALSE;
    }

    WCHAR wch = ConvertVKey(codeIn);
    *pCodeOut = VKeyFromVKPacketAndWchar(codeIn, wch);

    if (pwch)
    {
        *pwch = wch;
    }

    CCompositionProcessorEngine *pCompositionProcessorEngine = _pCompositionProcessorEngine;

    if (isOpen && pCompositionProcessorEngine)
    {
        if (pCompositionProcessorEngine->IsVirtualKeyNeed(*pCodeOut, pwch, _IsComposing(), pKeyState))
        {
            return TRUE;
        }
    }

    if (pCompositionProcessorEngine && pCompositionProcessorEngine->IsPunctuation(wch))
    {
        if (pKeyState)
        {
            pKeyState->Category = CATEGORY_COMPOSING;
            pKeyState->Function = FUNCTION_PUNCTUATION;
        }
        return TRUE;
    }

    return FALSE;
}

// English mode with spelling suggestions: letters are composed so a suggestion list
// can be shown; anything else finishes the word and goes to the app unchanged.
BOOL BornoTSF::_IsEnglishModeKeyEaten(UINT codeIn, _Out_ UINT *pCodeOut, _Out_writes_(1) WCHAR *pwch, _Out_opt_ _KEYSTROKE_STATE *pKeyState)
{
    WCHAR wch = ConvertVKey(codeIn);
    *pCodeOut = codeIn;
    if (pwch) *pwch = wch;

    const bool composing = _IsComposing() != FALSE;
    const bool letter = (wch >= L'a' && wch <= L'z') || (wch >= L'A' && wch <= L'Z');

    auto set = [&](KEYSTROKE_CATEGORY c, KEYSTROKE_FUNCTION f) {
        if (pKeyState) { pKeyState->Category = c; pKeyState->Function = f; }
    };

    if (letter || (composing && wch == L'\''))
    {
        set(CATEGORY_COMPOSING, FUNCTION_INPUT);
        return TRUE;
    }
    if (!composing) return FALSE;

    switch (codeIn)
    {
    case VK_SHIFT: case VK_LSHIFT: case VK_RSHIFT:
    case VK_CONTROL: case VK_LCONTROL: case VK_RCONTROL:
    case VK_MENU: case VK_LMENU: case VK_RMENU:
    case VK_CAPITAL: case VK_LWIN: case VK_RWIN:
        return FALSE;
    case VK_BACK:
        set(CATEGORY_COMPOSING, FUNCTION_BACKSPACE);
        return TRUE;
    case VK_ESCAPE:
        set(CATEGORY_COMPOSING, FUNCTION_CANCEL);
        return TRUE;
    case VK_LEFT: case VK_RIGHT: case VK_UP: case VK_DOWN:
    case VK_HOME: case VK_END: case VK_PRIOR: case VK_NEXT:
        set(CATEGORY_COMPOSING, FUNCTION_CONVERT);
        return TRUE;
    default:
        // space, Enter, digits, punctuation, Tab...: finish the word, let the key through
        set(CATEGORY_INVOKE_COMPOSITION_EDIT_SESSION, FUNCTION_FINALIZE_TEXTSTORE);
        return FALSE;
    }
}

WCHAR BornoTSF::ConvertVKey(UINT code)
{
    UINT scanCode = MapVirtualKey(code, 0);

    ::BYTE abKbdState[256] = {'\0'};
    if (!GetKeyboardState(abKbdState))
    {
        return 0;
    }

    // Phonetic layouts are case sensitive: a forgotten Caps Lock must not turn t into ট
    if (Global::isImeEnabled && Global::ignoreCapsLock)
    {
        abKbdState[VK_CAPITAL] &= ~0x01;
    }

    static HKL hklUS = LoadKeyboardLayout(L"00000409", KLF_NOTELLSHELL);
    HKL hklToUse = hklUS ? hklUS : GetKeyboardLayout(0);

    WCHAR wch = '\0';
    if (ToUnicodeEx(code, scanCode, abKbdState, &wch, 1, 0, hklToUse) == 1)
    {
        return wch;
    }

    return 0;
}

BOOL BornoTSF::_IsKeyboardDisabled()
{
    ITfDocumentMgr* pDocMgrFocus = nullptr;
    ITfContext* pContext = nullptr;
    BOOL isDisabled = FALSE;

    if (_pThreadMgr != nullptr && SUCCEEDED(_pThreadMgr->GetFocus(&pDocMgrFocus)) && pDocMgrFocus != nullptr)
    {
        CCompartment CompartmentKeyboardDisabled(_pThreadMgr, _tfClientId, GUID_COMPARTMENT_KEYBOARD_DISABLED);
        CompartmentKeyboardDisabled._GetCompartmentBOOL(isDisabled);

        if (!isDisabled)
        {
            CCompartment CompartmentEmptyContext(_pThreadMgr, _tfClientId, GUID_COMPARTMENT_EMPTYCONTEXT);
            CompartmentEmptyContext._GetCompartmentBOOL(isDisabled);
        }

        if (SUCCEEDED(pDocMgrFocus->GetTop(&pContext)) && pContext != nullptr)
        {
            pContext->Release();
        }
        pDocMgrFocus->Release();
    }

    return isDisabled;
}

STDAPI BornoTSF::OnSetFocus(BOOL fForeground)
{
    fForeground;
    return S_OK;
}

// Bangla/English hotkeys other than Ctrl+Space (which is a TSF preserved key).
BOOL BornoTSF::_IsToggleHotkey(WPARAM wParam)
{
    const bool ctrl = (GetKeyState(VK_CONTROL) & 0x8000) != 0;
    const bool alt = (GetKeyState(VK_MENU) & 0x8000) != 0;
    const bool shift = (GetKeyState(VK_SHIFT) & 0x8000) != 0;
    switch (Global::toggleHotkey)
    {
    case 1: return wParam == VK_F12 && !ctrl && !alt && !shift;
    case 2: return wParam == 'B' && ctrl && alt && !shift;
    case 3: return wParam == VK_SPACE && shift && !ctrl && !alt;
    default: return FALSE;
    }
}

namespace {

bool IsModifierKey(WPARAM vk)
{
    switch (vk)
    {
    case VK_SHIFT: case VK_LSHIFT: case VK_RSHIFT:
    case VK_CONTROL: case VK_LCONTROL: case VK_RCONTROL:
    case VK_MENU: case VK_LMENU: case VK_RMENU:
    case VK_CAPITAL: case VK_LWIN: case VK_RWIN:
        return true;
    default:
        return false;
    }
}

bool NoModifiersDown()
{
    return !(GetKeyState(VK_CONTROL) & 0x8000) && !(GetKeyState(VK_MENU) & 0x8000) && !(GetKeyState(VK_SHIFT) & 0x8000);
}

} // namespace

// Space that should commit the word and open next-word predictions although no
// candidate list is showing (single possible word, fixed layouts, clicked-in word).
BOOL BornoTSF::_IsPredictionSpace(WPARAM wParam)
{
    if (wParam != VK_SPACE || !Global::nextWordPrediction || !Global::isImeEnabled) return FALSE;
    if (!NoModifiersDown() || _IsKeyboardDisabled()) return FALSE;
    return (_IsComposing() || Global::predAwaitSpace) ? TRUE : FALSE;
}

// Keys while next-word predictions are showing. Returns TRUE when the key belongs
// to the prediction window; otherwise the window is closed and the key goes on.
BOOL BornoTSF::_TestPredictionKey(WPARAM wParam)
{
    CCandidateWindow& wnd = CCandidateWindow::GetInstance();
    const bool hasSel = wnd.GetSelectedIndex() >= 0;
    const bool ctrlAlt = (GetKeyState(VK_CONTROL) & 0x8000) || (GetKeyState(VK_MENU) & 0x8000);
    if (!ctrlAlt)
    {
        if (wParam == VK_DOWN || wParam == VK_TAB || wParam == VK_ESCAPE) return TRUE;
        if (hasSel && (wParam == VK_UP || wParam == VK_SPACE || wParam == VK_RETURN)) return TRUE;
    }
    wnd.ClearCandidates();
    return FALSE;
}

STDAPI BornoTSF::OnTestKeyDown(ITfContext *pContext, WPARAM wParam, LPARAM lParam, BOOL *pIsEaten)
{
    Global::UpdateModifiers(wParam, lParam);

    if (_IsToggleHotkey(wParam))
    {
        *pIsEaten = TRUE;
        return S_OK;
    }

    if (IsModifierKey(wParam) && CCandidateWindow::GetInstance().IsPredicting())
    {
        *pIsEaten = FALSE;
        return S_OK;
    }

    if (CCandidateWindow::GetInstance().IsPredicting())
    {
        if (_TestPredictionKey(wParam))
        {
            *pIsEaten = TRUE;
            return S_OK;
        }
    }
    else if (!CCandidateWindow::GetInstance().IsVisible() && _IsPredictionSpace(wParam))
    {
        *pIsEaten = TRUE;
        return S_OK;
    }

    if (!IsModifierKey(wParam)) Global::predAwaitSpace = FALSE;

    if (CCandidateWindow::GetInstance().IsVisible())
    {
        if (wParam == VK_UP || wParam == VK_DOWN
            || wParam == VK_TAB || wParam == VK_SPACE || wParam == VK_RETURN)
        {
            *pIsEaten = TRUE;
            return S_OK;
        }
    }

    _KEYSTROKE_STATE KeystrokeState;
    WCHAR wch = '\0';
    UINT code = 0;
    const BOOL wasComposing = _IsComposing();
    *pIsEaten = _IsKeyEaten(pContext, (UINT)wParam, &code, &wch, &KeystrokeState);

    // a key typed straight into the app (Backspace, Enter, punctuation, arrows...)
    // means the last word is no longer right before the caret
    if (!*pIsEaten && !wasComposing && !IsModifierKey(wParam))
    {
        Global::predContextValid = FALSE;
    }

    if (KeystrokeState.Category == CATEGORY_INVOKE_COMPOSITION_EDIT_SESSION)
    {
        KeystrokeState.Category = CATEGORY_COMPOSING;
        _InvokeKeyHandler(pContext, code, wch, (DWORD)lParam, KeystrokeState);
    }

    return S_OK;
}

STDAPI BornoTSF::OnKeyDown(ITfContext *pContext, WPARAM wParam, LPARAM lParam, BOOL *pIsEaten)
{
    Global::UpdateModifiers(wParam, lParam);

    if (_IsToggleHotkey(wParam))
    {
        ToggleInputMode();
        *pIsEaten = TRUE;
        return S_OK;
    }

    CCandidateWindow& wnd = CCandidateWindow::GetInstance();
    if (wnd.IsPredicting())
    {
        if (IsModifierKey(wParam))
        {
            *pIsEaten = FALSE;
            return S_OK;
        }
        const bool hasSel = wnd.GetSelectedIndex() >= 0;
        const bool shift = (GetKeyState(VK_SHIFT) & 0x8000) != 0;
        const bool ctrlAlt = (GetKeyState(VK_CONTROL) & 0x8000) || (GetKeyState(VK_MENU) & 0x8000);
        if (!ctrlAlt && wParam == VK_ESCAPE)
        {
            wnd.ClearCandidates();   // the word is still before the caret: keep learning
            *pIsEaten = TRUE;
            return S_OK;
        }
        if (!ctrlAlt && (wParam == VK_DOWN || (wParam == VK_TAB && !shift)))
        {
            wnd.SelectNext();
            *pIsEaten = TRUE;
            return S_OK;
        }
        if (!ctrlAlt && hasSel && (wParam == VK_UP || (wParam == VK_TAB && shift)))
        {
            wnd.SelectPrev();
            *pIsEaten = TRUE;
            return S_OK;
        }
        if (!ctrlAlt && wParam == VK_TAB)   // Shift+Tab with nothing picked yet
        {
            wnd.SelectPrev();
            *pIsEaten = TRUE;
            return S_OK;
        }
        if (!ctrlAlt && hasSel && (wParam == VK_SPACE || wParam == VK_RETURN))
        {
            InsertPrediction(wnd.GetSelectedIndex(), wParam == VK_SPACE ? L' ' : 0, pContext);
            *pIsEaten = TRUE;
            return S_OK;
        }
        wnd.ClearCandidates();   // anything else: close and handle the key normally
    }
    else if (!wnd.IsVisible() && _IsPredictionSpace(wParam))
    {
        _KEYSTROKE_STATE ks;
        ks.Category = CATEGORY_COMPOSING;
        if (_IsComposing())
        {
            // commit the word as it is, then Space + predictions
            Global::CandidateCommitKey = VK_SPACE;
            ks.Function = FUNCTION_CANDIDATE_SELECT;
            _InvokeKeyHandler(pContext, (UINT)'0', '\0', (DWORD)lParam, ks);   // '0' = no row: take the text as typed
        }
        else
        {
            ks.Function = FUNCTION_PREDICTION_INSERT;
            _InvokeKeyHandler(pContext, 0, L' ', (DWORD)lParam, ks);
        }
        *pIsEaten = TRUE;
        return S_OK;
    }

    if (CCandidateWindow::GetInstance().IsVisible())
    {
        if (wParam == VK_SPACE || wParam == VK_RETURN)
        {
            // commit highlighted candidate, forward triggering key
            int selIdx = CCandidateWindow::GetInstance().GetSelectedIndex();
            UINT selectCode = (UINT)('1' + selIdx);
            Global::CandidateCommitKey = (UINT)wParam; // remember to forward after commit
            _KEYSTROKE_STATE KeystrokeState;
            KeystrokeState.Category = CATEGORY_COMPOSING;
            KeystrokeState.Function = FUNCTION_CANDIDATE_SELECT;
            _InvokeKeyHandler(pContext, selectCode, '\0', (DWORD)lParam, KeystrokeState);
            *pIsEaten = TRUE;
            return S_OK;
        }
        else if (wParam == VK_UP || ((wParam == VK_TAB) && (GetKeyState(VK_SHIFT) & 0x8000)))
        {
            CCandidateWindow::GetInstance().SelectPrev();
            Global::candidateUserMoved = TRUE;
            PreviewSelectedCandidate();
            *pIsEaten = TRUE;
            return S_OK;
        }
        else if (wParam == VK_DOWN || wParam == VK_TAB)
        {
            CCandidateWindow::GetInstance().SelectNext();
            Global::candidateUserMoved = TRUE;
            PreviewSelectedCandidate();
            *pIsEaten = TRUE;
            return S_OK;
        }
    }

    _KEYSTROKE_STATE KeystrokeState;
    WCHAR wch = '\0';
    UINT code = 0;

    *pIsEaten = _IsKeyEaten(pContext, (UINT)wParam, &code, &wch, &KeystrokeState);

    if (*pIsEaten)
    {
        bool needInvokeKeyHandler = true;
        if (code == VK_ESCAPE)
        {
            KeystrokeState.Category = CATEGORY_COMPOSING;
        }

        if ((wch == THIRDPARTY_NEXTPAGE) || (wch == THIRDPARTY_PREVPAGE))
        {
            needInvokeKeyHandler = !((KeystrokeState.Category == CATEGORY_NONE) && (KeystrokeState.Function == FUNCTION_NONE));
        }

        if (needInvokeKeyHandler)
        {
            _InvokeKeyHandler(pContext, code, wch, (DWORD)lParam, KeystrokeState);
        }
    }
    else if (KeystrokeState.Category == CATEGORY_INVOKE_COMPOSITION_EDIT_SESSION)
    {
        KeystrokeState.Category = CATEGORY_COMPOSING;
        _InvokeKeyHandler(pContext, code, wch, (DWORD)lParam, KeystrokeState);
    }

    return S_OK;
}

STDAPI BornoTSF::OnTestKeyUp(ITfContext *pContext, WPARAM wParam, LPARAM lParam, BOOL *pIsEaten)
{
    if (pIsEaten == nullptr)
    {
        return E_INVALIDARG;
    }
    Global::UpdateModifiers(wParam, lParam);
    *pIsEaten = FALSE;
    return S_OK;
}

STDAPI BornoTSF::OnKeyUp(ITfContext *pContext, WPARAM wParam, LPARAM lParam, BOOL *pIsEaten)
{
    Global::UpdateModifiers(wParam, lParam);
    *pIsEaten = FALSE;
    return S_OK;
}

STDAPI BornoTSF::OnPreservedKey(ITfContext *pContext, REFGUID rguid, BOOL *pIsEaten)
{
    pContext;

    if (IsEqualGUID(rguid, Global::BornoTSFGuidImeModePreserveKey))
    {
        if (Global::toggleHotkey != 0)
        {
            // user picked another hotkey: give Ctrl+Space back to the app
            *pIsEaten = FALSE;
            return S_OK;
        }
        ToggleInputMode();
        *pIsEaten = TRUE;
        return S_OK;
    }

    *pIsEaten = FALSE;
    return S_OK;
}

BOOL BornoTSF::_InitKeyEventSink()
{
    ITfKeystrokeMgr* pKeystrokeMgr = nullptr;
    HRESULT hr = S_OK;

    if (FAILED(_pThreadMgr->QueryInterface(IID_ITfKeystrokeMgr, (void **)&pKeystrokeMgr)))
    {
        return FALSE;
    }

    hr = pKeystrokeMgr->AdviseKeyEventSink(_tfClientId, (ITfKeyEventSink *)this, TRUE);

    pKeystrokeMgr->Release();

    return (hr == S_OK);
}

void BornoTSF::_UninitKeyEventSink()
{
    ITfKeystrokeMgr* pKeystrokeMgr = nullptr;

    if (FAILED(_pThreadMgr->QueryInterface(IID_ITfKeystrokeMgr, (void **)&pKeystrokeMgr)))
    {
        return;
    }

    pKeystrokeMgr->UnadviseKeyEventSink(_tfClientId);

    pKeystrokeMgr->Release();
}
