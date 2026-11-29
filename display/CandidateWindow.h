// SPDX-License-Identifier: GPL-3.0-or-later

#pragma once

#include <windows.h>
#include <ole2.h>
#include <msctf.h>
#include <functional>
#include <vector>
#include <string>

interface ITfContext;
interface ITfComposition;

// Borno candidate (suggestion) window.
//  - keyboard: Up/Down/Tab move, Space/Enter commit (handled in KeyEventSink)
//  - mouse   : hover highlights a row, a left click commits that row
//  - light / dark theme (follows Windows by default), DPI aware, numbered rows,
//    the typed English word is marked with an "EN" tag
class CCandidateWindow
{
public:
    static CCandidateWindow& GetInstance();

    CCandidateWindow();
    ~CCandidateWindow();

    BOOL Create(HWND hParent = NULL);
    void Destroy();

    void Show();
    void Hide();
    BOOL IsVisible() const { return _visible; }

    void SetCandidates(const std::vector<std::wstring>& candidates, int selectedIndex = 0, unsigned englishMask = 0);
    void ClearCandidates();

    // Next-word predictions: nothing is highlighted until Tab/Down, so Space and
    // Enter keep working normally. Hidden again when the user clicks elsewhere.
    void SetPredictions(const std::vector<std::wstring>& words);
    bool IsPredicting() const { return _predicting && _visible; }
    void SetSelectedIndex(int index);
    int GetSelectedIndex() const { return _selectedIndex; }
    int GetDefaultIndex() const { return _defaultIndex; }
    bool IsEnglish(int index) const { return index >= 0 && index < 32 && (_englishMask & (1u << index)) != 0; }
    size_t GetCandidateCount() const { return _candidates.size(); }
    std::wstring GetCandidate(size_t index) const;

    void Move(int x, int y);
    void MoveToComposition(TfEditCookie ec, ITfContext* pContext, ITfComposition* pComposition);

    void SelectNext();
    void SelectPrev();

    // Called with the row index when the user clicks a candidate.
    void SetClickHandler(std::function<void(int)> handler) { _onClick = std::move(handler); }

    static const int kMaxRows = 9;

private:
    struct Palette
    {
        COLORREF bg, border, text, selBg, selText, hoverBg, number, selNumber, tagBg, tagText, hint;
    };

    static LRESULT CALLBACK WndProc(HWND hwnd, UINT uMsg, WPARAM wParam, LPARAM lParam);
    void OnPaint(HWND hwnd);
    void RecalculateSize();
    void EnsureFonts();
    void ReleaseFonts();
    Palette CurrentPalette() const;
    int HitTest(int y) const;
    int Scale(int v) const { return MulDiv(v, _dpi, 96); }

    HWND _hwnd;
    std::vector<std::wstring> _candidates;
    int _selectedIndex;
    int _defaultIndex;
    unsigned _englishMask;
    int _hoverIndex;
    bool _visible;
    bool _trackingMouse;

    HFONT _hFontCandidate;
    HFONT _hFontSmall;
    int _fontPt;
    int _dpi;

    int _width;
    int _height;
    int _rowHeight;
    int _footerHeight;
    int _padding;

    std::function<void(int)> _onClick;
    bool _predicting;
    HWND _fgAtShow;

    static const WCHAR* WINDOW_CLASS_NAME;
};
