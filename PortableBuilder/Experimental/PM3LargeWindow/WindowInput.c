#include <windows.h>
#include <string.h>

#if GAME_GENERATION != 3
static BOOL CALLBACK find_game(HWND window, LPARAM context)
{
    DWORD owner = 0;
    GetWindowThreadProcessId(window, &owner);
    if (owner == GetCurrentProcessId() &&
        GetPropW(window, L"PMC123.LargeWindow.Canvas")) {
        *(HWND *)context = window;
        return FALSE;
    }
    return TRUE;
}
#endif

static HWND game_window(void)
{
#if GAME_GENERATION == 3
    HWND window = FindWindowA("PM3JP_WIN95_CLASS004", NULL);
    DWORD owner = 0;
    GetWindowThreadProcessId(window, &owner);
    return owner == GetCurrentProcessId() ? window : NULL;
#else
    static HWND window = NULL;
    static DWORD last_search = 0;
    DWORD now = GetTickCount();
    if (!IsWindow(window) && now - last_search >= 100) {
        last_search = now;
        window = NULL;
        EnumWindows(find_game, (LPARAM)&window);
    }
    return window;
#endif
}

static HWND hosted_canvas(HWND game)
{
    return game ? (HWND)GetPropW(game, L"PMC123.LargeWindow.Canvas") : NULL;
}

#ifdef PM3_GAMEPLAY_EXPERIMENT
typedef void (__cdecl *Pm3Opcode)(void);
static Pm3Opcode original_jump_if_zero;
static HWND market_game;

static void __cdecl market_jump_if_zero(void)
{
    const BYTE *image = (const BYTE *)GetModuleHandleW(NULL);
    const BYTE *script = *(const BYTE * const *)(image + 0x76878);
    const BYTE **cursor = (const BYTE **)(image + 0x7687c);
    static const BYTE market_result[] = {
        0x03, 1, 1, 100, 0, 0x5e, 0x0a, 1, 4, 0x33,
        0x12, 0x1a, 0, 1, 1, 0, 3, 3, 0x20, 4, 9, 3,
        1, 1, 0, 3, 0x0d, 0x20, 4, 9, 0x0d, 1, 1, 0, 9, 0x0a
    };
    // Keep the original random draw. Only the market day's result branch changes.
    if (script == image + 0x778e0 && *cursor == script + 0x5e70 &&
        hosted_canvas(market_game) && GetPropW(market_game, L"PMC123.GameplayLab.MarketSuccess") &&
        memcmp(*cursor - 10, market_result, sizeof market_result) == 0) {
        *cursor += 3;
        return;
    }
    original_jump_if_zero();
}

static void connect_market_option(HWND game, HWND canvas)
{
    if (!canvas || market_game == game || GetWindowThreadProcessId(game, NULL) != GetCurrentThreadId())
        return;

    BYTE *image = (BYTE *)GetModuleHandleW(NULL);
    Pm3Opcode *slot = (Pm3Opcode *)(image + 0x3f38c) + 0x12;
    if (*slot == (Pm3Opcode)(image + 0x1b8b)) {
        DWORD previous;
        if (!VirtualProtect(slot, sizeof *slot, PAGE_READWRITE, &previous))
            return;
        original_jump_if_zero = *slot;
        *slot = market_jump_if_zero;
        DWORD ignored;
        VirtualProtect(slot, sizeof *slot, previous, &ignored);
    }
    if (*slot == market_jump_if_zero) {
        market_game = game;
        SetPropW(game, L"PMC123.GameplayLab.MarketReady", (HANDLE)(UINT_PTR)1);
    }
}

static void refresh_gold(HWND game, HWND canvas)
{
    if (!canvas || GetWindowThreadProcessId(game, NULL) != GetCurrentThreadId())
        return;

    const BYTE *image = (const BYTE *)GetModuleHandleW(NULL);
    if (RemovePropW(game, L"PMC123.GameplayLab.RefreshHome")) {
        const BYTE *home = image + 0x1389;
        if (home[0] == 0xe9 && home[1] == 0xaa && home[2] == 0x68 &&
            home[3] == 0 && home[4] == 0) {
            ((void (__cdecl *)(void))home)();
            RemovePropW(game, L"PMC123.GameplayLab.RefreshGold");
            return;
        }
    }
    if (!RemovePropW(game, L"PMC123.GameplayLab.RefreshGold"))
        return;
    const BYTE *refresh = image + 0x121c;
    if (refresh[0] == 0xe9 && refresh[1] == 0xd8 &&
        refresh[2] == 0x6b && refresh[3] == 0 && refresh[4] == 0)
        ((void (__cdecl *)(void))refresh)();
}
#endif

HWND WINAPI Pm3Foreground(void)
{
    HWND foreground = GetForegroundWindow();
    HWND game = game_window();
    HWND canvas = hosted_canvas(game);
    if (canvas && GetAncestor(canvas, GA_ROOT) == foreground)
        return game;
    return foreground;
}

BOOL WINAPI Pm3Cursor(LPPOINT point)
{
    if (!GetCursorPos(point))
        return FALSE;
    HWND game = game_window();
    HWND canvas = hosted_canvas(game);
#ifdef PM3_GAMEPLAY_EXPERIMENT
    connect_market_option(game, canvas);
    refresh_gold(game, canvas);
#endif
    if (!canvas || GetAncestor(canvas, GA_ROOT) != GetForegroundWindow())
        return TRUE;
    ULONG_PTR pinned_point = (ULONG_PTR)GetPropW(game, L"PMC123.LargeWindow.PressedPoint");
    if (pinned_point) {
        --pinned_point;
        point->x = (LONG)(pinned_point & 65535);
        point->y = (LONG)(pinned_point >> 16);
        return ClientToScreen(game, point);
    }
    RECT area, source;
    if (!GetClientRect(canvas, &area) || !GetClientRect(game, &source) || !ScreenToClient(canvas, point))
        return FALSE;
    const int scaled_width = MulDiv(area.bottom, source.right, source.bottom);
    const int width = scaled_width < area.right ? scaled_width : area.right;
    const int scaled_height = MulDiv(width, source.bottom, source.right);
    const int height = scaled_height < area.bottom ? scaled_height : area.bottom;
    const int x = point->x - (area.right - width) / 2;
    const int y = point->y - (area.bottom - height) / 2;
    if (width && height && x >= 0 && x < width && y >= 0 && y < height) {
        point->x = x * source.right / width;
        point->y = y * source.bottom / height;
    } else {
        point->x = -1;
        point->y = -1;
    }
    return ClientToScreen(game, point);
}

LONG WINAPI Pm3Display(DEVMODEA *mode, DWORD flags)
{
    if (hosted_canvas(game_window()))
        return mode ? DISP_CHANGE_BADMODE : DISP_CHANGE_SUCCESSFUL;
    return ChangeDisplaySettingsA(mode, flags);
}

DWORD WINAPI HostedMessagePos(void)
{
    HWND game = game_window();
    HWND canvas = hosted_canvas(game);
    POINT point;
    if (canvas && GetAncestor(canvas, GA_ROOT) == GetForegroundWindow() && Pm3Cursor(&point))
        return (DWORD)MAKELPARAM(point.x, point.y);
    return GetMessagePos();
}

SHORT WINAPI HostedKeyState(int key)
{
    if (key == VK_LBUTTON || key == VK_RBUTTON) {
        HWND game = game_window();
        HWND canvas = hosted_canvas(game);
        if (canvas && GetAncestor(canvas, GA_ROOT) == GetForegroundWindow()) {
            int button = (int)(INT_PTR)GetPropW(game, L"PMC123.LargeWindow.MouseButton");
            return button == key ? (SHORT)0x8000 : 0;
        }
    }
    return GetKeyState(key);
}

BOOL WINAPI HostedSetForeground(HWND target)
{
    HWND game = game_window();
    HWND canvas = hosted_canvas(game);
    if (target == game && canvas && IsWindow(canvas))
        return TRUE;
    return SetForegroundWindow(target);
}
