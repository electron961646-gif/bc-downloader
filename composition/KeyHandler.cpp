#include "Private.h"
#include "Globals.h"
#include "EditSession.h"
#include "BornoTSF.h"
#include "CompositionProcessorEngine.h"
#include "../display/CandidateWindow.h"
#include "../suggestion/SuggestionEngine.h"
#include "Settings.h"
#include <algorithm>

BOOL BornoTSF::_IsRangeCovered(TfEditCookie ec, _In_ ITfRange *pRangeTest, _In_ ITfRange *pRangeCover)
{
    LONG lResult = 0;

    if (FAILED(pRangeCover->CompareStart(ec, pRangeTest, TF_ANCHOR_START, &lResult)) 
        || (lResult > 0))
    {
        return FALSE;
    }

    if (FAILED(pRangeCover->CompareEnd(ec, pRangeTest, TF_ANCHOR_END, &lResult)) 
        || (lResult < 0))
    {
        return FALSE;
    }

    return TRUE;
}

VOID BornoTSF::_DeleteCandidateList(BOOL isForce, _In_opt_ ITfContext *pContext)
{
    isForce; pContext;
    if (_pCompositionProcessorEngine) {
        _pCompositionProcessorEngine->PurgeVirtualKey();
    }
    CCandidateWindow::GetInstance().ClearCandidates();
}

HRESULT BornoTSF::_HandleComplete(TfEditCookie ec, _In_ ITfContext *pContext)
{
    _DeleteCandidateList(FALSE, pContext);
    _TerminateComposition(ec, pContext);
    return S_OK;
}

HRESULT BornoTSF::_HandleCancel(TfEditCookie ec, _In_ ITfContext *pContext)
{
    _RemoveDummyCompositionForComposing(ec, _pComposition);
    _DeleteCandidateList(FALSE, pContext);
    _TerminateComposition(ec, pContext);
    return S_OK;
}

HRESULT BornoTSF::_HandleCompositionInput(TfEditCookie ec, _In_ ITfContext *pContext, WCHAR wch)
{
    ITfRange* pRangeComposition = nullptr;
    TF_SELECTION tfSelection;
    ULONG fetched = 0;
    BOOL isCovered = TRUE;

    CCompositionProcessorEngine* pCompositionProcessorEngine = _pCompositionProcessorEngine;

    if (!_IsComposing())
    {
        _StartComposition(pContext);
    }

    if (pContext->GetSelection(ec, TF_DEFAULT_SELECTION, 1, &tfSelection, &fetched) != S_OK || fetched != 1)
    {
        return S_FALSE;
    }

    if (SUCCEEDED(_pComposition->GetRange(&pRangeComposition)))
    {
        isCovered = _IsRangeCovered(ec, tfSelection.range, pRangeComposition);
        pRangeComposition->Release();

        if (!isCovered)
        {
            goto Exit;
        }
    }

    pCompositionProcessorEngine->AddVirtualKey(wch);
    _HandleCompositionInputWorker(pCompositionProcessorEngine, ec, pContext);

Exit:
    tfSelection.range->Release();
    return S_OK;
}

HRESULT BornoTSF::_HandleCompositionInputWorker(_In_ CCompositionProcessorEngine *pCompositionProcessorEngine, TfEditCookie ec, _In_ ITfContext *pContext)
{
    HRESULT hr = S_OK;
    BornoTSFArray<CStringRange> readingStrings;

    pCompositionProcessorEngine->GetReadingStrings(&readingStrings);

    // The layout's own output for everything typed so far (auto-correct applied)
    std::wstring primary;
    for (UINT index = 0; index < readingStrings.Count(); index++)
    {
        CStringRange* pStrRange = readingStrings.GetAt(index);
        if (pStrRange && pStrRange->Get() && pStrRange->GetLength() > 0)
        {
            primary.append(pStrRange->Get(), pStrRange->GetLength());
        }
    }

    std::vector<std::wstring> candidates;
    int selected = 0;
    unsigned englishMask = 0;

    const bool englishMode = !Global::isImeEnabled;   // composing only for English spell suggestions
    const bool isPhonetic = englishMode || Settings::IsPhoneticLayout(Global::currentLayout) != FALSE;
    const DWORD_PTR keyLen = pCompositionProcessorEngine->GetVirtualKeyLength();
    const size_t maxRows = (Global::maxCandidates >= 5 && Global::maxCandidates <= 9) ? Global::maxCandidates : 9;

    auto addEnglish = [&](const std::wstring& w) {
        if (w.empty() || candidates.size() >= maxRows) return;
        if (std::find(candidates.begin(), candidates.end(), w) != candidates.end()) return;
        candidates.push_back(w);
        englishMask |= 1u << (candidates.size() - 1);
    };

    if (keyLen > 0 && englishMode)
    {
        std::wstring rawKeys(pCompositionProcessorEngine->GetVirtualKeys(), keyLen);
        candidates.push_back(rawKeys);
        for (const auto& w : CSuggestionEngine::Instance().EnglishSuggestEx(rawKeys, maxRows - 1, true))
        {
            if (candidates.size() >= maxRows) break;
            if (std::find(candidates.begin(), candidates.end(), w) == candidates.end()) candidates.push_back(w);
        }
    }
    else if (keyLen > 0 && isPhonetic)
    {
        std::wstring rawKeys(pCompositionProcessorEngine->GetVirtualKeys(), keyLen);

        // "\\" escapes and backtick tricks are layout features: don't second-guess them
        const bool literalInput = rawKeys.find(L'\\') != std::wstring::npos;

        std::vector<std::wstring> english;
        if (Global::suggestionEnabled && !literalInput)
        {
            CSuggestionEngine::Converter conv = [pCompositionProcessorEngine](const std::wstring& s) {
                return pCompositionProcessorEngine->ApplyRulesWithoutAutoCorrect(s);
            };
            SuggestionOptions opt;
            opt.phoneticFirst = Global::phoneticFirst != FALSE;
            opt.fuzzy = Global::fuzzyCorrect != FALSE;
            opt.english = Global::englishSuggest != FALSE;
            opt.maxEnglish = 2;
            const size_t enRows = (Global::showEnglishCandidate ? 1 : 0) + (opt.english ? 2 : 0);
            opt.maxWords = maxRows > enRows + 2 ? maxRows - enRows : 3;
            SuggestionResult res = CSuggestionEngine::Instance().Suggest(rawKeys, conv, primary, opt);
            candidates = res.words;
            selected = res.selectedIndex;
            english = res.english;
            // leave room for the English rows that actually came back
            const size_t want = (Global::showEnglishCandidate ? 1 : 0) + english.size();
            while (candidates.size() + want > maxRows && candidates.size() > 3) candidates.pop_back();
            if (selected >= (int)candidates.size()) selected = 0;
        }
        else
        {
            if (!primary.empty()) candidates.push_back(primary);
            std::wstring normalParsed = pCompositionProcessorEngine->ApplyRulesWithoutAutoCorrect(rawKeys);
            if (!normalParsed.empty() && std::find(candidates.begin(), candidates.end(), normalParsed) == candidates.end())
                candidates.push_back(normalParsed);
        }

        if (Global::showEnglishCandidate) addEnglish(rawKeys);
        for (const auto& w : english) addEnglish(w);
    }
    else if (!primary.empty())
    {
        candidates.push_back(primary);
    }

    if (selected < 0 || selected >= (int)candidates.size()) selected = 0;
    Global::candidateUserMoved = FALSE;

    // What is shown inline is the highlighted candidate (like Avro)
    std::wstring display = candidates.empty() ? primary : candidates[selected];
    CStringRange displayRange;
    displayRange.Set(display.c_str(), display.length());
    hr = _AddComposingAndChar(ec, pContext, &displayRange);
    if (FAILED(hr))
    {
        return hr;
    }

    if (isPhonetic && candidates.size() > 1)
    {
        CCandidateWindow::GetInstance().SetCandidates(candidates, selected, englishMask);
        CCandidateWindow::GetInstance().MoveToComposition(ec, pContext, _pComposition);
    }
    else
    {
        CCandidateWindow::GetInstance().ClearCandidates();
    }

    return hr;
}

// Replace the inline composition text with the highlighted candidate.
HRESULT BornoTSF::_HandleCandidatePreview(TfEditCookie ec, _In_ ITfContext *pContext)
{
    if (!_IsComposing()) return S_OK;
    CCandidateWindow& wnd = CCandidateWindow::GetInstance();
    std::wstring text = wnd.GetCandidate((size_t)wnd.GetSelectedIndex());
    if (text.empty()) return S_OK;

    ITfRange* pCompRange = nullptr;
    if (SUCCEEDED(_pComposition->GetRange(&pCompRange)) && pCompRange)
    {
        if (SUCCEEDED(pCompRange->SetText(ec, 0, text.c_str(), (LONG)text.length())))
        {
            _SetCompositionDisplayAttributes(ec, pContext, _gaDisplayAttributeInput);
            ITfRange* pEnd = nullptr;
            if (SUCCEEDED(pCompRange->Clone(&pEnd)) && pEnd)
            {
                pEnd->Collapse(ec, TF_ANCHOR_END);
                TF_SELECTION sel;
                sel.range = pEnd;
                sel.style.ase = TF_AE_NONE;
                sel.style.fInterimChar = FALSE;
                pContext->SetSelection(ec, 1, &sel);
                pEnd->Release();
            }
        }
        pCompRange->Release();
    }
    wnd.MoveToComposition(ec, pContext, _pComposition);
    return S_OK;
}

HRESULT BornoTSF::_HandleCompositionFinalize(TfEditCookie ec, _In_ ITfContext *pContext, BOOL isCandidateList)
{
    isCandidateList;
    if (_IsComposing())
    {
        ULONG fetched = 0;
        TF_SELECTION tfSelection;

        if (FAILED(pContext->GetSelection(ec, TF_DEFAULT_SELECTION, 1, &tfSelection, &fetched)) || fetched != 1)
        {
            return S_FALSE;
        }

        ITfRange* pRangeComposition = nullptr;
        if (SUCCEEDED(_pComposition->GetRange(&pRangeComposition)))
        {
            if (_IsRangeCovered(ec, tfSelection.range, pRangeComposition))
            {
                _EndComposition(pContext);
            }
            pRangeComposition->Release();
        }

        tfSelection.range->Release();
    }

    _HandleCancel(ec, pContext);
    return S_OK;
}

HRESULT BornoTSF::_HandleCompositionConvert(TfEditCookie ec, _In_ ITfContext *pContext)
{
    return _HandleCompositionFinalize(ec, pContext, FALSE);
}

HRESULT BornoTSF::_HandleCandidateSelect(TfEditCookie ec, _In_ ITfContext *pContext, UINT code)
{
    // index
    int index = (int)(code - '1');
    std::wstring selectedStr;

    if (index >= 0 && index < (int)CCandidateWindow::GetInstance().GetCandidateCount())
    {
        selectedStr = CCandidateWindow::GetInstance().GetCandidate((size_t)index);
    }

    if (selectedStr.empty())
    {
        // as it is
        _HandleComplete(ec, pContext);
        return S_OK;
    }

    // selected
    if (_pComposition != nullptr)
    {
        ITfRange* pCompRange = nullptr;
        if (SUCCEEDED(_pComposition->GetRange(&pCompRange)) && pCompRange)
        {
            pCompRange->SetText(ec, 0, selectedStr.c_str(), (LONG)selectedStr.length());
            // mov cursor to end
            pCompRange->Collapse(ec, TF_ANCHOR_END);
            TF_SELECTION sel;
            sel.range = pCompRange;
            sel.style.ase = TF_AE_NONE;
            sel.style.fInterimChar = FALSE;
            pContext->SetSelection(ec, 1, &sel);
            pCompRange->Release();
        }
    }

    // learn the user's choice (only when it differs from what we offered first)
    if (_pCompositionProcessorEngine && Global::isImeEnabled &&
        Settings::IsPhoneticLayout(Global::currentLayout) &&
        !CCandidateWindow::GetInstance().IsEnglish(index))
    {
        DWORD_PTR len = _pCompositionProcessorEngine->GetVirtualKeyLength();
        if (len > 0)
        {
            std::wstring raw(_pCompositionProcessorEngine->GetVirtualKeys(), len);
            if (Global::learnSelections &&
                (index != CCandidateWindow::GetInstance().GetDefaultIndex() || Global::candidateUserMoved))
            {
                CSuggestionEngine::Instance().Learn(raw, selectedStr);
            }
            // a word the dictionary does not know, typed twice, becomes a suggestion
            CSuggestionEngine::Instance().NoteCommitted(raw, selectedStr, Global::autoLearnWords != FALSE);
        }
    }

    // finish
    if (_pCompositionProcessorEngine)
    {
        _pCompositionProcessorEngine->PurgeVirtualKey();
    }

    // clear
    CCandidateWindow::GetInstance().ClearCandidates();
    _TerminateComposition(ec, pContext);

    // forward CandidateCommitKey
    if (Global::CandidateCommitKey != 0)
    {
        UINT vk = Global::CandidateCommitKey;
        Global::CandidateCommitKey = 0;

        INPUT inputs[2] = {};
        inputs[0].type = INPUT_KEYBOARD;
        inputs[0].ki.wVk = (WORD)vk;
        inputs[0].ki.dwFlags = 0;
        inputs[1].type = INPUT_KEYBOARD;
        inputs[1].ki.wVk = (WORD)vk;
        inputs[1].ki.dwFlags = KEYEVENTF_KEYUP;
        SendInput(2, inputs, sizeof(INPUT));
    }

    return S_OK;
}

HRESULT BornoTSF::_HandleCompositionBackspace(TfEditCookie ec, _In_ ITfContext *pContext)
{
    ITfRange* pRangeComposition = nullptr;
    TF_SELECTION tfSelection;
    ULONG fetched = 0;
    BOOL isCovered = TRUE;

    if (!_IsComposing())
    {
        return S_OK;
    }

    if (FAILED(pContext->GetSelection(ec, TF_DEFAULT_SELECTION, 1, &tfSelection, &fetched)) || fetched != 1)
    {
        return S_FALSE;
    }

    if (SUCCEEDED(_pComposition->GetRange(&pRangeComposition)))
    {
        isCovered = _IsRangeCovered(ec, tfSelection.range, pRangeComposition);
        pRangeComposition->Release();

        if (!isCovered)
        {
            goto Exit;
        }
    }

    CCompositionProcessorEngine* pCompositionProcessorEngine = _pCompositionProcessorEngine;
    DWORD_PTR vKeyLen = pCompositionProcessorEngine->GetVirtualKeyLength();

    if (vKeyLen)
    {
        pCompositionProcessorEngine->RemoveVirtualKey(vKeyLen - 1);

        if (pCompositionProcessorEngine->GetVirtualKeyLength())
        {
            _HandleCompositionInputWorker(pCompositionProcessorEngine, ec, pContext);
        }
        else
        {
            _HandleCancel(ec, pContext);
        }
    }

Exit:
    tfSelection.range->Release();
    return S_OK;
}

HRESULT BornoTSF::_HandleCompositionArrowKey(TfEditCookie ec, _In_ ITfContext *pContext, KEYSTROKE_FUNCTION keyFunction)
{
    keyFunction;
    ITfRange* pRangeComposition = nullptr;
    TF_SELECTION tfSelection;
    ULONG fetched = 0;

    if (FAILED(pContext->GetSelection(ec, TF_DEFAULT_SELECTION, 1, &tfSelection, &fetched)) || fetched != 1)
    {
        return S_OK;
    }

    if (FAILED(_pComposition->GetRange(&pRangeComposition)))
    {
        goto Exit;
    }

    pContext->SetSelection(ec, 1, &tfSelection);
    pRangeComposition->Release();

Exit:
    tfSelection.range->Release();
    return S_OK;
}

HRESULT BornoTSF::_HandleCompositionPunctuation(TfEditCookie ec, _In_ ITfContext *pContext, WCHAR wch)
{
    HRESULT hr = S_OK;
    CCompositionProcessorEngine* pCompositionProcessorEngine = _pCompositionProcessorEngine;

    WCHAR punctuation = pCompositionProcessorEngine->GetPunctuation(wch);
    CStringRange punctuationString;
    punctuationString.Set(&punctuation, 1);

    hr = _AddCharAndFinalize(ec, pContext, &punctuationString);
    if (FAILED(hr))
    {
        return hr;
    }

    _HandleCancel(ec, pContext);
    return S_OK;
}

HRESULT BornoTSF::_HandleCompositionDoubleSingleByte(TfEditCookie ec, _In_ ITfContext *pContext, WCHAR wch)
{
    HRESULT hr = S_OK;
    WCHAR fullWidth = Global::FullWidthCharTable[wch - 0x20];
    CStringRange fullWidthString;
    fullWidthString.Set(&fullWidth, 1);

    hr = _AddCharAndFinalize(ec, pContext, &fullWidthString);
    if (FAILED(hr))
    {
        return hr;
    }

    _HandleCancel(ec, pContext);
    return S_OK;
}

HRESULT BornoTSF::_InvokeKeyHandler(_In_ ITfContext *pContext, UINT code, WCHAR wch, DWORD flags, _KEYSTROKE_STATE keyState)
{
    flags;
    CKeyHandlerEditSession* pEditSession = nullptr;
    HRESULT hr = E_FAIL;

    pEditSession = new (std::nothrow) CKeyHandlerEditSession(this, pContext, code, wch, keyState);
    if (pEditSession == nullptr)
    {
        goto Exit;
    }

    hr = pContext->RequestEditSession(_tfClientId, pEditSession, TF_ES_ASYNCDONTCARE | TF_ES_READWRITE, &hr);
    pEditSession->Release();

Exit:
    return hr;
}
