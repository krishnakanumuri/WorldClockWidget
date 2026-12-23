using System.Runtime.InteropServices;

namespace WindowsTimeWidget;

internal static unsafe class Native
{
    internal const uint WM_DESTROY = 2, WM_SIZE = 5, WM_PAINT = 15, WM_CLOSE = 16,
        WM_ERASEBKGND = 20, WM_SETTINGCHANGE = 26, WM_TIMECHANGE = 30,
        WM_COMMAND = 0x111, WM_TIMER = 0x113, WM_VSCROLL = 0x115,
        WM_KEYDOWN = 0x100, WM_LBUTTONDOWN = 0x201, WM_LBUTTONDBLCLK = 0x203,
        WM_MOUSEWHEEL = 0x20A, WM_CONTEXTMENU = 0x7B, WM_DPICHANGED = 0x2E0,
        WM_POWERBROADCAST = 0x218;
    internal const uint WM_NULL = 0, WM_NCCALCSIZE = 0x83, WM_NCHITTEST = 0x84,
        WM_NCPAINT = 0x85, WM_NCACTIVATE = 0x86,
        WM_GETMINMAXINFO = 0x24, WM_DRAWITEM = 0x2B, WM_EXITSIZEMOVE = 0x232;
    internal const uint WM_APP = 0x8000;
    internal const uint EVENT_SYSTEM_FOREGROUND = 3, EVENT_OBJECT_REORDER = 0x8004,
        WINEVENT_SKIPOWNPROCESS = 2;
    internal const int OBJID_CLIENT = -4;
    internal const uint WM_CTLCOLORBTN = 0x135, WM_CTLCOLORSTATIC = 0x138;
    internal const uint WS_POPUP = 0x80000000, WS_VISIBLE = 0x10000000,
        WS_CHILD = 0x40000000, WS_TABSTOP = 0x10000, WS_BORDER = 0x800000,
        WS_VSCROLL = 0x200000, WS_CAPTION = 0xC00000, WS_SYSMENU = 0x80000,
        WS_CLIPCHILDREN = 0x02000000;
    internal const uint DT_LEFT = 0, DT_RIGHT = 2, DT_VCENTER = 4,
        DT_SINGLELINE = 0x20, DT_NOPREFIX = 0x800, DT_END_ELLIPSIS = 0x8000;
    internal const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOZORDER = 4, SWP_FRAMECHANGED = 0x20,
        SWP_NOACTIVATE = 0x10, SWP_NOOWNERZORDER = 0x200;
    internal const uint GW_HWNDPREV = 3;
    internal const int GWL_EXSTYLE = -20, WS_EX_TOPMOST = 0x8;
    internal const uint LB_ADDSTRING = 0x180, LB_DELETESTRING = 0x182,
        LB_RESETCONTENT = 0x184, LB_SETCURSEL = 0x186, LB_GETCURSEL = 0x188,
        LB_SETTOPINDEX = 0x197;

    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { internal int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Size { internal int Width, Height; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        internal int Left, Top, Right, Bottom;
        internal Rect(int left, int top, int right, int bottom) =>
            (Left, Top, Right, Bottom) = (left, top, right, bottom);
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct WindowClass
    {
        internal uint Style;
        internal nint Procedure;
        internal int ClassExtra, WindowExtra;
        internal nint Instance, Icon, Cursor, Background;
        internal string? MenuName;
        internal string ClassName;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Message
    {
        internal nint Window;
        internal uint Id;
        internal nuint WParam;
        internal nint LParam;
        internal uint Time;
        internal Point Point;
        internal uint Private;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Paint
    {
        internal nint Dc;
        internal int Erase;
        internal Rect Area;
        internal int Restore, IncUpdate;
        internal fixed byte Reserved[32];
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct ScrollInfo
    {
        internal uint Size, Mask;
        internal int Min, Max;
        internal uint Page;
        internal int Position, TrackPosition;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct MonitorInfo
    {
        internal uint Size;
        internal Rect Monitor, Work;
        internal uint Flags;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct MinMaxInfo
    {
        internal Point Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Margins { internal int Left, Right, Top, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct DrawItem
    {
        internal uint Type, Id, ItemId, Action, State;
        internal nint Window, Dc;
        internal Rect Bounds;
        internal nuint Data;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapInfo
    {
        internal uint Size;
        internal int Width, Height;
        internal ushort Planes, BitCount;
        internal uint Compression, ImageSize;
        internal int XPixelsPerMeter, YPixelsPerMeter;
        internal uint ColorsUsed, ColorsImportant;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct IconInfo
    {
        internal int IsIcon;
        internal uint XHotspot, YHotspot;
        internal nint Mask, Color;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct NotifyIconData
    {
        internal uint Size;
        internal nint Window;
        internal uint Id, Flags, CallbackMessage;
        internal nint Icon;
        internal fixed char Tip[128];
        internal uint State, StateMask;
        internal fixed char Info[256];
        internal uint TimeoutOrVersion;
        internal fixed char InfoTitle[64];
        internal uint InfoFlags;
        internal Guid GuidItem;
        internal nint BalloonIcon;
    }

    [DllImport("kernel32", CharSet = CharSet.Unicode)] internal static extern nint GetModuleHandleW(string? name);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern ushort RegisterClassW(ref WindowClass value);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern nint CreateWindowExW(uint exStyle, string className, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32")] internal static extern nint DefWindowProcW(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32")] internal static extern int GetMessageW(out Message message, nint window, uint min, uint max);
    [DllImport("user32")] internal static extern int TranslateMessage(ref Message message);
    [DllImport("user32")] internal static extern nint DispatchMessageW(ref Message message);
    [DllImport("user32")] internal static extern int IsDialogMessageW(nint window, ref Message message);
    [DllImport("user32")] internal static extern void PostQuitMessage(int exitCode);
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern uint RegisterWindowMessageW(string message);
    [DllImport("user32")] internal static extern int PostMessageW(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32")] internal static extern int DestroyWindow(nint window);
    [DllImport("user32")] internal static extern int ShowWindow(nint window, int command);
    [DllImport("user32")] internal static extern int SetForegroundWindow(nint window);
    [DllImport("user32")] internal static extern int EnableWindow(nint window, [MarshalAs(UnmanagedType.Bool)] bool enabled);
    [DllImport("user32")] internal static extern nint SetFocus(nint window);
    [DllImport("user32")] internal static extern int GetDlgCtrlID(nint window);
    [DllImport("user32")] internal static extern uint GetSysColor(int index);
    [DllImport("user32")] internal static extern nint GetSysColorBrush(int index);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern nint SendMessageW(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("user32", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")] internal static extern nint SendText(nint window, uint message, nuint wParam, string text);
    [DllImport("user32")] internal static extern nuint SetTimer(nint window, nuint id, uint milliseconds, nint callback);
    [DllImport("user32")] internal static extern int KillTimer(nint window, nuint id);
    [DllImport("user32")] internal static extern int InvalidateRect(nint window, Rect* rect, int erase);
    [DllImport("user32")] internal static extern int UpdateWindow(nint window);
    [DllImport("user32")] internal static extern int GetClientRect(nint window, out Rect rect);
    [DllImport("user32")] internal static extern nint GetDC(nint window);
    [DllImport("user32")] internal static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32")] internal static extern int GetWindowRect(nint window, out Rect rect);
    [DllImport("user32")] internal static extern nint BeginPaint(nint window, out Paint paint);
    [DllImport("user32")] internal static extern int EndPaint(nint window, ref Paint paint);
    [DllImport("user32")] internal static extern int FillRect(nint dc, ref Rect rect, nint brush);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern int DrawTextW(nint dc, char* text, int length, ref Rect rect, uint format);
    [DllImport("user32")] internal static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("user32", SetLastError = true)]
    internal static extern nint CreateIconIndirect(ref IconInfo info);
    [DllImport("user32")] internal static extern int DestroyIcon(nint icon);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern int MessageBoxW(nint parent, string text, string title, uint type);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern int SetWindowTextW(nint window, string text);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern int GetWindowTextW(nint window, char* text, int max);
    [DllImport("user32")] internal static extern int GetWindowTextLengthW(nint window);
    [DllImport("user32")] internal static extern uint GetDpiForWindow(nint window);
    [DllImport("user32")] internal static extern uint GetDpiForSystem();
    [DllImport("user32")] internal static extern int SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32")] internal static extern int ReleaseCapture();
    [DllImport("user32")] internal static extern int IsIconic(nint window);
    [DllImport("user32")] internal static extern int IsWindowVisible(nint window);
    [DllImport("user32")] internal static extern nint GetForegroundWindow();
    [DllImport("user32")] internal static extern nint GetShellWindow();
    [DllImport("user32")] internal static extern nint GetDesktopWindow();
    [DllImport("user32")] internal static extern nint GetWindow(nint window, uint command);
    [DllImport("user32", EntryPoint = "GetWindowLongPtrW")]
    internal static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32", CharSet = CharSet.Unicode)]
    internal static extern int GetClassNameW(nint window, char* name, int maximum);
    [DllImport("user32")] internal static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32")]
    internal static extern nint SetWinEventHook(uint eventMin, uint eventMax, nint module,
        nint callback, uint processId, uint threadId, uint flags);
    [DllImport("user32")] internal static extern int UnhookWinEvent(nint hook);
    [DllImport("user32")] internal static extern int GetCursorPos(out Point point);
    [DllImport("user32")] internal static extern nint CreatePopupMenu();
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern int AppendMenuW(nint menu, uint flags, nuint id, string text);
    [DllImport("user32")] internal static extern int TrackPopupMenu(nint menu, uint flags, int x, int y, int reserved, nint window, nint rect);
    [DllImport("user32")] internal static extern int DestroyMenu(nint menu);
    [DllImport("user32")] internal static extern int SetScrollInfo(nint window, int bar, ref ScrollInfo info, int redraw);
    [DllImport("user32")] internal static extern int GetScrollInfo(nint window, int bar, ref ScrollInfo info);
    [DllImport("user32")] internal static extern nint MonitorFromRect(ref Rect rect, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] internal static extern int GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32")] internal static extern int AdjustWindowRectExForDpi(ref Rect rect, uint style, int menu, uint exStyle, uint dpi);
    [DllImport("gdi32")] internal static extern nint CreateSolidBrush(uint color);
    [DllImport("gdi32", SetLastError = true)]
    internal static extern nint CreateDIBSection(nint dc, ref BitmapInfo info, uint usage,
        out nint bits, nint section, uint offset);
    [DllImport("gdi32", SetLastError = true)]
    internal static extern nint CreateBitmap(int width, int height, uint planes, uint bitsPerPixel, byte* bits);
    [DllImport("gdi32", CharSet = CharSet.Unicode)] internal static extern nint CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeout, uint charset, uint precision, uint clipPrecision, uint quality, uint pitch, string face);
    [DllImport("gdi32")] internal static extern int DeleteObject(nint value);
    [DllImport("gdi32")] internal static extern nint SelectObject(nint dc, nint value);
    [DllImport("gdi32")] internal static extern uint SetTextColor(nint dc, uint color);
    [DllImport("gdi32")] internal static extern uint SetBkColor(nint dc, uint color);
    [DllImport("gdi32")] internal static extern int SetBkMode(nint dc, int mode);
    [DllImport("gdi32", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int GetTextExtentPoint32W(nint dc, char* text, int length, out Size size);
    [DllImport("gdi32")] internal static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] internal static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32")] internal static extern int DeleteDC(nint dc);
    [DllImport("gdi32")] internal static extern int BitBlt(nint destination, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
    [DllImport("gdi32")] internal static extern int SaveDC(nint dc);
    [DllImport("gdi32")] internal static extern int RestoreDC(nint dc, int saved);
    [DllImport("gdi32")] internal static extern int IntersectClipRect(nint dc, int left, int top, int right, int bottom);
    [DllImport("dwmapi")] internal static extern int DwmSetWindowAttribute(nint window, uint attribute, ref int value, uint size);
    [DllImport("dwmapi")] internal static extern int DwmExtendFrameIntoClientArea(nint window, ref Margins margins);
    [DllImport("shell32", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool Shell_NotifyIconW(uint message, ref NotifyIconData data);
}
