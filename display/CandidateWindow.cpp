// SPDX-License-Identifier: GPL-3.0-or-later

#include "../core/Private.h"
#include "CandidateWindow.h"
#include "../core/Globals.h"

#include <windowsx.h>

const WCHAR* CCandidateWindow::WINDOW_CLASS_NAME = L"BornoTSFCandidateWindow";

namespace {

const WCHAR kHint[] = L"↑↓ select   Space/Enter type   Esc cancel";
const WCHAR kPredictHint[] = L"Next word   Tab/↓ pick   Space type   Esc close";
const UINT_PTR kPredictTimer = 0xB0;
const WCHAR kBanglaDigits[] = L"১২৩৪৫৬৭৮৯";

BOOL AppsUseLightTheme()
{
    DWORD v = 1, size = sizeof(v);
    if (RegGetValueW(HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize",
                     L"AppsUseLightTheme", RRF_RT_REG_DWORD, NULL, &v, &size) == ERROR_SUCCESS)
    {
        return v != 0;
    }
    return TRUE;
}

void FillRoundRect(HDC hdc, const RECT& rc, COLORREF color, int radius)
{
    HBRUSH br = CreateSolidBrush(color);
    HPEN pen = CreatePen(PS_SOLID, 1, color);
    HGDIOBJ oldBr = SelectObject(hdc, br);
    HGDIOBJ oldPen = SelectObject(hdc, pen);
    RoundRect(hdc, rc.left, rc.top, rc.right, rc.bottom, radius, radius);
    SelectObject(hdc, oldBr);
    SelectObject(hdc, oldPen);
    DeleteObject(br);
    DeleteObject(pen);
}

// Windows 11 rounded corners, loaded dynamically (no-op on older Windows).
void ApplyRoundedCorners(HWND hwnd)
{
    typedef HRESULT(WINAPI * PFN)(HWND, DWORD, LPCVOID, DWORD);
    static PFN pfn = nullptr;
    static bool tried = false;
    if (!tried)
    {
        tried = true;
        HMODULE h = LoadLibraryW(L"dwmapi.dll");
        if (h) pfn = (PFN)GetProcAddress(h, "DwmSetWindowAttribute");
    }
    if (pfn)
    {
        DWORD pref = 3;   // DWMWCP_ROUNDSMALL
        pfn(hwnd, 33 /* DWMWA_WINDOW_CORNER_PREFERENCE */, &pref, sizeof(pref));
    }
}

int WindowDpi(HWND hwnd)
{
    typedef UINT(WINAPI * PFN)(HWND);
    static PFN pfn = nullptr;
    static bool tried = false;
    if (!tried)
    {
        tried = true;
        HMODULE h = GetModuleHandleW(L"user32.dll");
        if (h) pfn = (PFN)GetProcAddress(h, "GetDpiForWindow");
    }
    if (pfn && hwnd)
    {
        UINT d = pfn(hwnd);
        if (d >= 96) return (int)d;
    }
    HDC hdc = GetDC(hwnd);
    int d = hdc ? GetDeviceCaps(hdc, LOGPIXELSY) : 96;
    if (hdc) ReleaseDC(hwnd, hdc);
    return d >= 96 ? d : 96;
}

} // namespace

CCandidateWindow& CCandidateWindow::GetInstance()
{
    static CCandidateWindow instance;
    return instance;
}

CCandidateWindow::CCandidateWindow()
    : _hwnd(NULL)
    , _selectedIndex(0)
    , _defaultIndex(0)
    , _englishMask(0)
    , _hoverIndex(-1)
    , _visible(false)
    , _trackingMouse(false)
    , _hFontCandidate(NULL)
    , _hFontSmall(NULL)
    , _fontPt(0)
    , _dpi(96)
    , _width(200)
    , _height(150)
    , _rowHeight(30)
    , _footerHeight(22)
    , _padding(6)
    , _predicting(false)
    , _fgAtShow(NULL)
{
}

CCandidateWindow::~CCandidateWindow()
{
    Destroy();
}

BOOL CCandidateWindow::Create(HWND hParent)
{
    if (_hwnd != NULL) return TRUE;

    HINSTANCE hInst = Global::dllInstanceHandle;

    WNDCLASSEXW wc = { 0 };
    wc.cbSize = sizeof(WNDCLASSEXW);
    wc.style = CS_HREDRAW | CS_VREDRAW | CS_DROPSHADOW | CS_IME;
    wc.lpfnWndProc = CCandidateWindow::WndProc;
    wc.hInstance = hInst;
    wc.hCursor = LoadCursor(NULL, IDC_HAND);
    wc.hbrBackground = NULL;
    wc.lpszClassName = WINDOW_CLASS_NAME;

    RegisterClassExW(&wc);

    _hwnd = CreateWindowExW(
        WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE,
        WINDOW_CLASS_NAME,
        L"Borno Candidate Window",
        WS_POPUP,
        0, 0, _width, _height,
        hParent,
        NULL,
        hInst,
        this
    );

    if (!_hwnd) return FALSE;

    ApplyRoundedCorners(_hwnd);
    EnsureFonts();
    return TRUE;
}

void CCandidateWindow::EnsureFonts()
{
    int dpi = WindowDpi(_hwnd);
    int pt = (int)Global::candidateFontSize;
    if (pt < 12 || pt > 28) pt = 16;
    if (_hFontCandidate && dpi == _dpi && pt == _fontPt) return;

    ReleaseFonts();
    _dpi = dpi;
    _fontPt = pt;

    // Nirmala UI ships with Windows 8+ and has good Bangla shaping.
    _hFontCandidate = CreateFontW(-MulDiv(pt, _dpi, 72), 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
        CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_DONTCARE, L"Nirmala UI");
    _hFontSmall = CreateFontW(-MulDiv(9, _dpi, 72), 0, 0, 0, FW_SEMIBOLD, FALSE, FALSE, FALSE,
        DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
        CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_DONTCARE, L"Segoe UI");

    _rowHeight = MulDiv(pt, _dpi, 72) * 17 / 10 + Scale(4);
    _footerHeight = Scale(22);
    _padding = Scale(6);
}

void CCandidateWindow::ReleaseFonts()
{
    if (_hFontCandidate) { DeleteObject(_hFontCandidate); _hFontCandidate = NULL; }
    if (_hFontSmall) { DeleteObject(_hFontSmall); _hFontSmall = NULL; }
}

void CCandidateWindow::Destroy()
{
    if (_hwnd)
    {
        DestroyWindow(_hwnd);
        _hwnd = NULL;
    }
    ReleaseFonts();
    _visible = false;
    _trackingMouse = false;
}

void CCandidateWindow::Show()
{
    if (!_hwnd) Create();
    if (_hwnd && !_candidates.empty())
    {
        RecalculateSize();
        ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        InvalidateRect(_hwnd, NULL, TRUE);
        _visible = true;
    }
}

void CCandidateWindow::Hide()
{
    if (_hwnd && _visible)
    {
        ShowWindow(_hwnd, SW_HIDE);
        _visible = false;
    }
    _hoverIndex = -1;
}

void CCandidateWindow::SetCandidates(const std::vector<std::wstring>& candidates, int selectedIndex, unsigned englishMask)
{
    if (_predicting && _hwnd) KillTimer(_hwnd, kPredictTimer);
    _predicting = false;
    _candidates = candidates;
    if ((int)_candidates.size() > kMaxRows) _candidates.resize(kMaxRows);
    _selectedIndex = (selectedIndex >= 0 && selectedIndex < (int)_candidates.size()) ? selectedIndex : 0;
    _defaultIndex = _selectedIndex;
    _englishMask = englishMask & ((1u << _candidates.size()) - 1);
    _hoverIndex = -1;
    if (_candidates.empty())
    {
        Hide();
    }
    else
    {
        Show();
    }
}

void CCandidateWindow::SetPredictions(const std::vector<std::wstring>& words)
{
    SetCandidates(words, 0, 0);
    if (_candidates.empty()) return;
    _predicting = true;
    _selectedIndex = -1;
    _defaultIndex = -1;
    _fgAtShow = GetForegroundWindow();
    if (_hwnd)
    {
        RecalculateSize();
        InvalidateRect(_hwnd, NULL, FALSE);
        SetTimer(_hwnd, kPredictTimer, 120, NULL);
    }
}

void CCandidateWindow::ClearCandidates()
{
    if (_predicting && _hwnd) KillTimer(_hwnd, kPredictTimer);
    _predicting = false;
    _candidates.clear();
    _selectedIndex = 0;
    _defaultIndex = 0;
    _englishMask = 0;
    Hide();
}

void CCandidateWindow::SetSelectedIndex(int index)
{
    if (index >= 0 && index < (int)_candidates.size())
    {
        _selectedIndex = index;
        if (_hwnd && _visible)
        {
            InvalidateRect(_hwnd, NULL, FALSE);
        }
    }
}

std::wstring CCandidateWindow::GetCandidate(size_t index) const
{
    if (index < _candidates.size())
    {
        return _candidates[index];
    }
    return L"";
}

void CCandidateWindow::SelectNext()
{
    if (!_candidates.empty())
    {
        _selectedIndex = _selectedIndex < 0 ? 0 : (_selectedIndex + 1) % (int)_candidates.size();
        if (_hwnd && _visible) InvalidateRect(_hwnd, NULL, FALSE);
    }
}

void CCandidateWindow::SelectPrev()
{
    if (!_candidates.empty())
    {
        _selectedIndex = _selectedIndex < 0 ? (int)_candidates.size() - 1
                                            : (_selectedIndex - 1 + (int)_candidates.size()) % (int)_candidates.size();
        if (_hwnd && _visible) InvalidateRect(_hwnd, NULL, FALSE);
    }
}

void CCandidateWindow::Move(int x, int y)
{
    if (_hwnd)
    {
        SetWindowPos(_hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }
}

void CCandidateWindow::MoveToComposition(TfEditCookie ec, ITfContext* pContext, ITfComposition* pComposition)
{
    if (!_hwnd) return;

    RECT rcRange = { 0 };
    BOOL foundPos = FALSE;

    if (pContext && pComposition)
    {
        ITfRange* pRangeComp = nullptr;
        if (SUCCEEDED(pComposition->GetRange(&pRangeComp)) && pRangeComp)
        {
            ITfContextView* pView = nullptr;
            if (SUCCEEDED(pContext->GetActiveView(&pView)) && pView)
            {
                BOOL fClipped = FALSE;
                if (SUCCEEDED(pView->GetTextExt(ec, pRangeComp, &rcRange, &fClipped)))
                {
                    if (rcRange.left != 0 || rcRange.bottom != 0)
                    {
                        foundPos = TRUE;
                    }
                }
                pView->Release();
            }
            pRangeComp->Release();
        }
    }

    if (!foundPos && pContext)
    {
        ITfContextView* pView = nullptr;
        if (SUCCEEDED(pContext->GetActiveView(&pView)) && pView)
        {
            TF_SELECTION sel = { 0 };
            ULONG cFetched = 0;
            if (SUCCEEDED(pContext->GetSelection(ec, 0, 1, &sel, &cFetched)) && cFetched > 0 && sel.range)
            {
                BOOL fClipped = FALSE;
                if (SUCCEEDED(pView->GetTextExt(ec, sel.range, &rcRange, &fClipped)))
                {
                    if (rcRange.left != 0 || rcRange.bottom != 0)
                    {
                        foundPos = TRUE;
                    }
                }
                sel.range->Release();
            }
            pView->Release();
        }
    }

    if (!foundPos)
    {
        GUITHREADINFO gti = { 0 };
        gti.cbSize = sizeof(GUITHREADINFO);
        if (GetGUIThreadInfo(0, &gti) && gti.hwndCaret)
        {
            POINT pt = { gti.rcCaret.left, gti.rcCaret.bottom };
            ClientToScreen(gti.hwndCaret, &pt);
            rcRange.left = pt.x;
            rcRange.top = pt.y;
            rcRange.bottom = pt.y + 20;
            foundPos = TRUE;
        }
    }

    if (!foundPos)
    {
        POINT ptCursor = { 0 };
        GetCursorPos(&ptCursor);
        rcRange.left = ptCursor.x;
        rcRange.top = ptCursor.y;
        rcRange.bottom = ptCursor.y + 20;
    }

    int posX = rcRange.left + 2;
    int posY = rcRange.bottom + 4;

    // keep the window on the monitor that holds the caret
    RECT rcWork = { 0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN) };
    POINT anchor = { rcRange.left, rcRange.bottom };
    HMONITOR mon = MonitorFromPoint(anchor, MONITOR_DEFAULTTONEAREST);
    MONITORINFO mi = { sizeof(mi) };
    if (mon && GetMonitorInfoW(mon, &mi)) rcWork = mi.rcWork;

    if (posX + _width > rcWork.right) posX = rcWork.right - _width - 4;
    if (posY + _height > rcWork.bottom) posY = rcRange.top - _height - 4;
    if (posX < rcWork.left) posX = rcWork.left;
    if (posY < rcWork.top) posY = rcWork.top;

    Move(posX, posY);
}

void CCandidateWindow::RecalculateSize()
{
    if (!_hwnd || _candidates.empty()) return;

    EnsureFonts();

    HDC hdc = GetDC(_hwnd);
    HFONT hOldFont = (HFONT)SelectObject(hdc, _hFontCandidate);

    int maxTextWidth = Scale(90);
    for (size_t i = 0; i < _candidates.size(); ++i)
    {
        SIZE sz = { 0 };
        GetTextExtentPoint32W(hdc, _candidates[i].c_str(), (int)_candidates[i].length(), &sz);
        int w = sz.cx + (IsEnglish((int)i) ? Scale(34) : 0);
        if (w > maxTextWidth) maxTextWidth = w;
    }

    SelectObject(hdc, _hFontSmall);
    SIZE szHint = { 0 };
    const WCHAR* hint = _predicting ? kPredictHint : kHint;
    GetTextExtentPoint32W(hdc, hint, (int)wcslen(hint), &szHint);

    SelectObject(hdc, hOldFont);
    ReleaseDC(_hwnd, hdc);

    const int numberCol = Scale(26);
    _width = _padding * 2 + numberCol + maxTextWidth + Scale(14);
    if (_width < szHint.cx + _padding * 2 + Scale(8)) _width = szHint.cx + _padding * 2 + Scale(8);

    int count = (int)_candidates.size();
    _height = _padding * 2 + count * _rowHeight + _footerHeight;

    SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, _width, _height, SWP_NOMOVE | SWP_NOACTIVATE);
}

CCandidateWindow::Palette CCandidateWindow::CurrentPalette() const
{
    BOOL light = TRUE;
    if (Global::candidateTheme == 1) light = TRUE;
    else if (Global::candidateTheme == 2) light = FALSE;
    else light = AppsUseLightTheme();

    if (light)
    {
        return { RGB(0xFF, 0xFF, 0xFF), RGB(0xD5, 0xD9, 0xE2), RGB(0x1F, 0x23, 0x28),
                 RGB(0x25, 0x63, 0xEB), RGB(0xFF, 0xFF, 0xFF), RGB(0xEE, 0xF2, 0xFF),
                 RGB(0x8A, 0x91, 0x9E), RGB(0xDB, 0xE6, 0xFF), RGB(0xDC, 0xFC, 0xE7),
                 RGB(0x16, 0x65, 0x34), RGB(0x8A, 0x91, 0x9E) };
    }
    return { RGB(0x1E, 0x1F, 0x24), RGB(0x3A, 0x3C, 0x45), RGB(0xEC, 0xEC, 0xEE),
             RGB(0x3B, 0x82, 0xF6), RGB(0xFF, 0xFF, 0xFF), RGB(0x2B, 0x2D, 0x35),
             RGB(0x7C, 0x82, 0x95), RGB(0xDB, 0xE6, 0xFF), RGB(0x1F, 0x4D, 0x37),
             RGB(0x86, 0xEF, 0xAC), RGB(0x7C, 0x82, 0x95) };
}

int CCandidateWindow::HitTest(int y) const
{
    int rel = y - _padding;
    if (rel < 0) return -1;
    int idx = rel / _rowHeight;
    if (idx < 0 || idx >= (int)_candidates.size()) return -1;
    return idx;
}

void CCandidateWindow::OnPaint(HWND hwnd)
{
    PAINTSTRUCT ps;
    HDC hdcWin = BeginPaint(hwnd, &ps);

    RECT rcClient;
    GetClientRect(hwnd, &rcClient);

    // double buffer to avoid flicker while typing fast
    HDC hdc = CreateCompatibleDC(hdcWin);
    HBITMAP bmp = CreateCompatibleBitmap(hdcWin, rcClient.right, rcClient.bottom);
    HGDIOBJ oldBmp = SelectObject(hdc, bmp);

    const Palette pal = CurrentPalette();

    HBRUSH hBgBrush = CreateSolidBrush(pal.bg);
    FillRect(hdc, &rcClient, hBgBrush);
    DeleteObject(hBgBrush);

    HPEN hPen = CreatePen(PS_SOLID, 1, pal.border);
    HGDIOBJ hOldPen = SelectObject(hdc, hPen);
    HGDIOBJ hOldBrush = SelectObject(hdc, GetStockObject(NULL_BRUSH));
    Rectangle(hdc, rcClient.left, rcClient.top, rcClient.right, rcClient.bottom);
    SelectObject(hdc, hOldPen);
    SelectObject(hdc, hOldBrush);
    DeleteObject(hPen);

    SetBkMode(hdc, TRANSPARENT);
    const int numberCol = Scale(26);
    int yPos = _padding;

    for (size_t i = 0; i < _candidates.size(); ++i)
    {
        RECT rcItem = { _padding, yPos, rcClient.right - _padding, yPos + _rowHeight };
        const bool isSelected = ((int)i == _selectedIndex);
        const bool isHover = ((int)i == _hoverIndex) && !isSelected;

        if (isSelected) FillRoundRect(hdc, rcItem, pal.selBg, Scale(8));
        else if (isHover) FillRoundRect(hdc, rcItem, pal.hoverBg, Scale(8));

        // row number (Bangla digit) - also the order used by the arrow keys
        SelectObject(hdc, _hFontSmall);
        SetTextColor(hdc, isSelected ? pal.selNumber : pal.number);
        RECT rcNum = { rcItem.left, rcItem.top, rcItem.left + numberCol, rcItem.bottom };
        WCHAR num[2] = { kBanglaDigits[i % 9], 0 };
        DrawTextW(hdc, num, 1, &rcNum, DT_CENTER | DT_SINGLELINE | DT_VCENTER);

        // candidate text
        SelectObject(hdc, _hFontCandidate);
        SetTextColor(hdc, isSelected ? pal.selText : pal.text);
        RECT rcText = { rcItem.left + numberCol, rcItem.top, rcItem.right - Scale(6), rcItem.bottom };
        DrawTextW(hdc, _candidates[i].c_str(), -1, &rcText, DT_LEFT | DT_SINGLELINE | DT_VCENTER | DT_NOPREFIX | DT_END_ELLIPSIS);

        // "EN" tag for the typed English word
        if (IsEnglish((int)i))
        {
            RECT rcTag = { rcItem.right - Scale(34), rcItem.top + (_rowHeight - Scale(16)) / 2,
                           rcItem.right - Scale(6), rcItem.top + (_rowHeight + Scale(16)) / 2 };
            FillRoundRect(hdc, rcTag, pal.tagBg, Scale(6));
            SelectObject(hdc, _hFontSmall);
            SetTextColor(hdc, pal.tagText);
            DrawTextW(hdc, L"EN", 2, &rcTag, DT_CENTER | DT_SINGLELINE | DT_VCENTER);
        }

        yPos += _rowHeight;
    }

    // footer hint
    RECT rcHint = { _padding + Scale(2), yPos, rcClient.right - _padding, rcClient.bottom - Scale(2) };
    SelectObject(hdc, _hFontSmall);
    SetTextColor(hdc, pal.hint);
    DrawTextW(hdc, _predicting ? kPredictHint : kHint, -1, &rcHint, DT_LEFT | DT_SINGLELINE | DT_VCENTER | DT_NOPREFIX);

    BitBlt(hdcWin, 0, 0, rcClient.right, rcClient.bottom, hdc, 0, 0, SRCCOPY);
    SelectObject(hdc, oldBmp);
    DeleteObject(bmp);
    DeleteDC(hdc);

    EndPaint(hwnd, &ps);
}

LRESULT CALLBACK CCandidateWindow::WndProc(HWND hwnd, UINT uMsg, WPARAM wParam, LPARAM lParam)
{
    CCandidateWindow* pThis = nullptr;
    if (uMsg == WM_NCCREATE)
    {
        CREATESTRUCT* pCreate = (CREATESTRUCT*)lParam;
        pThis = (CCandidateWindow*)pCreate->lpCreateParams;
        SetWindowLongPtr(hwnd, GWLP_USERDATA, (LONG_PTR)pThis);
    }
    else
    {
        pThis = (CCandidateWindow*)GetWindowLongPtr(hwnd, GWLP_USERDATA);
    }

    switch (uMsg)
    {
    case WM_PAINT:
        if (pThis) pThis->OnPaint(hwnd);
        return 0;

    case WM_ERASEBKGND:
        return 1;

    case WM_MOUSEACTIVATE:
        // never take focus away from the document
        return MA_NOACTIVATE;

    case WM_MOUSEMOVE:
        if (pThis)
        {
            if (!pThis->_trackingMouse)
            {
                TRACKMOUSEEVENT tme = { sizeof(tme), TME_LEAVE, hwnd, 0 };
                TrackMouseEvent(&tme);
                pThis->_trackingMouse = true;
            }
            int idx = pThis->HitTest(GET_Y_LPARAM(lParam));
            if (idx != pThis->_hoverIndex)
            {
                pThis->_hoverIndex = idx;
                InvalidateRect(hwnd, NULL, FALSE);
            }
        }
        return 0;

    case WM_MOUSELEAVE:
        if (pThis)
        {
            pThis->_trackingMouse = false;
            if (pThis->_hoverIndex != -1)
            {
                pThis->_hoverIndex = -1;
                InvalidateRect(hwnd, NULL, FALSE);
            }
        }
        return 0;

    case WM_LBUTTONDOWN:
        if (pThis)
        {
            int idx = pThis->HitTest(GET_Y_LPARAM(lParam));
            if (idx >= 0)
            {
                pThis->_selectedIndex = idx;
                Global::candidateUserMoved = TRUE;
                InvalidateRect(hwnd, NULL, FALSE);
                if (pThis->_onClick) pThis->_onClick(idx);
            }
        }
        return 0;

    case WM_TIMER:
        // predictions have no composition to end them: close when the user clicks
        // somewhere else or switches window
        if (pThis && wParam == kPredictTimer)
        {
            if (!pThis->_predicting || !pThis->_visible)
            {
                KillTimer(hwnd, kPredictTimer);
                return 0;
            }
            bool close = GetForegroundWindow() != pThis->_fgAtShow;
            if (!close && ((GetAsyncKeyState(VK_LBUTTON) | GetAsyncKeyState(VK_RBUTTON) | GetAsyncKeyState(VK_MBUTTON)) & 0x8000))
            {
                POINT pt; RECT rc;
                GetCursorPos(&pt);
                GetWindowRect(hwnd, &rc);
                close = !PtInRect(&rc, pt);
            }
            if (close)
            {
                Global::predContextValid = FALSE;
                pThis->ClearCandidates();
            }
        }
        return 0;

    case WM_SETCURSOR:
        SetCursor(LoadCursor(NULL, IDC_HAND));
        return TRUE;

    default:
        return DefWindowProcW(hwnd, uMsg, wParam, lParam);
    }
}
