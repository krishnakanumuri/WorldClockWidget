using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.Win32;
using static WindowsTimeWidget.Native;

namespace WindowsTimeWidget;

internal static unsafe class Program
{
    private const string ClassName = "WindowsTimeWidget.NativeClock";
    private const string SettingsClassName = "WindowsTimeWidget.Settings";
    private const uint TrayCallbackMessage = WM_APP + 1;
    private const uint DesktopForegroundMessage = WM_APP + 2;
    private const uint TrayIconId = 1;
    private static WidgetTheme theme = WidgetTheme.For("Glass");
    private static nint window, settingsWindow, instance, backgroundBrush, dividerBrush;
    private static nint normalFont, timeFont, smallFont, headingFont, chromeFont, settingsFont;
    private static nint settingsButton, closeButton;
    private static WidgetSettings settings = new();
    private static TimeZoneInfo[] selectedZones = [];
    private static int dpi = 96, scroll, contentExtent;
    private static int cardWidth;
    private static DateTime measuredDate;
    private static bool suspended;
    private static bool glass;
    private static bool trayIconAdded;
    private static nint clockIcon;
    private static nint desktopForegroundHook, desktopReorderHook;
    private static uint taskbarCreatedMessage;
    private const int HeaderHeight = 48, FooterHeight = 24;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Contains("--self-test"))
            return SelfTest.Run();

        using Mutex singleInstance = new(true, @"Local\WindowsTimeWidget.NativeClock", out bool created);
        if (!created)
        {
            MessageBoxW(0, "Windows Time Widget is already running on your desktop.",
                "Windows Time Widget", 0x40);
            return 0;
        }

        try
        {
            try { settings = WidgetSettings.Load(); }
            catch (Exception ex) when (IsSettingsError(ex))
            {
                MessageBoxW(0, $"Cannot load settings:\n{ex.Message}\n\nFile: {WidgetSettings.FilePath}\n\n" +
                    "Defaults will be shown. The existing file is kept until you explicitly save settings.",
                    "Windows Time Widget", 0x30);
                settings = WidgetSettings.Defaults();
                preserveUnreadableSettings = true;
            }
            ResolveZones();
            theme = WidgetTheme.For(settings.Theme);
            instance = GetModuleHandleW(null);
            clockIcon = CreateClockIcon();
            taskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");
            if (taskbarCreatedMessage == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Register TaskbarCreated message");
            Register(ClassName, (nint)(delegate* unmanaged[Stdcall]<nint, uint, nuint, nint, nint>)&WindowProc, 0);
            Register(SettingsClassName, (nint)(delegate* unmanaged[Stdcall]<nint, uint, nuint, nint, nint>)&SettingsProc,
                (nint)6);
            dpi = (int)GetDpiForSystem();
            CreateFonts();
            backgroundBrush = CreateSolidBrush(theme.Background);
            dividerBrush = CreateSolidBrush(theme.Divider);
            Rect initial = new(settings.X ?? 100, settings.Y ?? 100, (settings.X ?? 100) + S(420),
                (settings.Y ?? 100) + S(500));
            MonitorInfo monitor = WorkArea(initial);
            int height = Math.Min(S(settings.Height > 0 ? settings.Height :
                HeaderHeight + FooterHeight + (settings.IsHorizontal ? settings.CardHeight :
                    settings.Places.Count * settings.RowHeight)),
                monitor.Work.Bottom - monitor.Work.Top - S(32));
            int width = Math.Min(S(settings.Width), monitor.Work.Right - monitor.Work.Left);
            int x = settings.X ?? monitor.Work.Right - width - S(24);
            int y = settings.Y ?? monitor.Work.Top + S(40);
            x = Math.Clamp(x, monitor.Work.Left, Math.Max(monitor.Work.Left, monitor.Work.Right - width));
            y = Math.Clamp(y, monitor.Work.Top, Math.Max(monitor.Work.Top, monitor.Work.Bottom - height));
            window = CreateWindowExW(0x80, ClassName, "Windows Time Widget",
                WS_POPUP | 0x40000 | WS_SYSMENU | WS_CLIPCHILDREN,
                x, y, width, height, 0, 0, instance, 0);
            CheckHandle(window, "Create clock window");
            dpi = (int)GetDpiForWindow(window);
            CreateFonts();
            width = Math.Min(S(settings.Width), monitor.Work.Right - monitor.Work.Left);
            height = Math.Min(S(settings.Height > 0 ? settings.Height :
                HeaderHeight + FooterHeight + (settings.IsHorizontal ? settings.CardHeight :
                    settings.Places.Count * settings.RowHeight)),
                monitor.Work.Bottom - monitor.Work.Top - S(32));
            x = Math.Clamp(x, monitor.Work.Left, Math.Max(monitor.Work.Left, monitor.Work.Right - width));
            y = Math.Clamp(y, monitor.Work.Top, Math.Max(monitor.Work.Top, monitor.Work.Bottom - height));
            SetWindowPos(window, 0, x, y, width, height, SWP_NOZORDER | SWP_NOACTIVATE);
            settingsButton = Child(window, "BUTTON", "Settings", 100, 0, 0, 0, 0, 0xB);
            closeButton = Child(window, "BUTTON", "Close", 101, 0, 0, 0, 0, 0xB);
            LayoutMain();
            ApplyGlass();
            ApplyTopmost();
            AddTrayIcon();
            desktopForegroundHook = ListenForDesktopEvent(EVENT_SYSTEM_FOREGROUND);
            desktopReorderHook = ListenForDesktopEvent(EVENT_OBJECT_REORDER);
            ShowWindow(window, 5);
            ArmTimer();

            int result;
            while ((result = GetMessageW(out Message message, 0, 0, 0)) > 0)
            {
                if (settingsWindow != 0 && IsDialogMessageW(settingsWindow, ref message) != 0)
                    continue;
                TranslateMessage(ref message);
                DispatchMessageW(ref message);
            }
            if (result == -1)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "The Windows message loop failed.");
            return fatalError ? 1 : 0;
        }
        catch (Exception ex)
        {
            ReportFatal(ex);
            return 1;
        }
        finally
        {
            if (desktopForegroundHook != 0) UnhookWinEvent(desktopForegroundHook);
            if (desktopReorderHook != 0) UnhookWinEvent(desktopReorderHook);
            RemoveTrayIcon();
            if (clockIcon != 0) DestroyIcon(clockIcon);
            DeleteFonts();
            if (settingsFont != 0) DeleteObject(settingsFont);
            if (backgroundBrush != 0) DeleteObject(backgroundBrush);
            if (dividerBrush != 0) DeleteObject(dividerBrush);
        }
    }

    private static bool fatalError, preserveUnreadableSettings;
    private static bool IsSettingsError(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException or SecurityException or InvalidOperationException
        or System.Text.Json.JsonException or FormatException or ArgumentException
        or TimeZoneNotFoundException or InvalidTimeZoneException;

    private const string StartupValueName = "Windows Time Widget";
    private const string StartupRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private static void ApplyStartup(bool runAtStartup)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(StartupRegistryPath, writable: true)
            ?? throw new InvalidOperationException("Could not open the per-user startup registry key.");
        if (runAtStartup)
        {
            string executable = Environment.ProcessPath
                ?? throw new InvalidOperationException("Could not determine the widget executable path.");
            key.SetValue(StartupValueName, $"\"{executable}\"", RegistryValueKind.String);
        }
        else
            key.DeleteValue(StartupValueName, throwOnMissingValue: false);
    }

    private static int S(double value) => (int)Math.Round(value * dpi / 96.0);
    private static int D(int value) => (int)Math.Round(value * settingsDpi / 96.0);
    private static void CheckHandle(nint handle, string action)
    {
        if (handle == 0) throw new Win32Exception(Marshal.GetLastWin32Error(), action);
    }

    private static void Register(string name, nint procedure, nint background)
    {
        WindowClass wc = new()
        {
            Style = 8, Procedure = procedure, Instance = instance,
            Cursor = LoadCursorW(0, (nint)32512), Icon = clockIcon,
            Background = background, ClassName = name
        };
        if (RegisterClassW(ref wc) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Register window class");
    }

    internal static nint CreateClockIcon()
    {
        const int size = 32, samples = 4;
        Span<uint> pixels = stackalloc uint[size * size];
        Span<byte> mask = stackalloc byte[size * size / 8];
        mask.Fill(0xFF);
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int alpha = 0, red = 0, green = 0, blue = 0;
            for (int sy = 0; sy < samples; sy++)
            for (int sx = 0; sx < samples; sx++)
            {
                double dx = (x + (sx + 0.5) / samples) * 2 / size - 1;
                double dy = (y + (sy + 0.5) / samples) * 2 / size - 1;
                double radius = dx * dx + dy * dy;
                if (radius > 0.92 * 0.92) continue;
                uint color = radius > 0.75 * 0.75 ? 0x38BDF8u : 0x0F172Au;
                if (OnHand(dx, dy, 0, -0.50) || OnHand(dx, dy, 0.34, 0))
                    color = 0xFFFFFF;
                alpha += 255;
                red += (int)(color >> 16);
                green += (int)((color >> 8) & 255);
                blue += (int)(color & 255);
            }
            const int count = samples * samples;
            int index = y * size + x;
            pixels[index] = (uint)((alpha / count << 24) | (red / count << 16) |
                (green / count << 8) | blue / count);
            if (alpha != 0) mask[index / 8] &= (byte)~(0x80 >> (x % 8));
        }
        BitmapInfo bitmapInfo = new()
        {
            Size = (uint)sizeof(BitmapInfo), Width = size, Height = -size, Planes = 1, BitCount = 32
        };
        nint colorBitmap = CreateDIBSection(0, ref bitmapInfo, 0, out nint bits, 0, 0);
        CheckHandle(colorBitmap, "Create clock icon bitmap");
        nint maskBitmap = 0;
        try
        {
            // A top-down 32-bit DIB preserves premultiplied alpha on light and dark trays.
            pixels.CopyTo(new Span<uint>((void*)bits, pixels.Length));
            fixed (byte* andBits = mask)
                maskBitmap = CreateBitmap(size, size, 1, 1, andBits);
            CheckHandle(maskBitmap, "Create clock icon mask");
            IconInfo iconInfo = new() { IsIcon = 1, Color = colorBitmap, Mask = maskBitmap };
            nint icon = CreateIconIndirect(ref iconInfo);
            CheckHandle(icon, "Create clock icon");
            return icon;
        }
        finally
        {
            if (maskBitmap != 0) DeleteObject(maskBitmap);
            DeleteObject(colorBitmap);
        }

        static bool OnHand(double x, double y, double endX, double endY)
        {
            double position = Math.Clamp((x * endX + y * endY) / (endX * endX + endY * endY), 0, 1);
            double dx = x - position * endX, dy = y - position * endY;
            return dx * dx + dy * dy <= 0.075 * 0.075;
        }
    }

    private static void ResolveZones() =>
        selectedZones = settings.Places.Select(p => TimeZoneInfo.FindSystemTimeZoneById(p.TimeZoneId)).ToArray();

    private static nint Font(int pixels, int weight, int fontDpi) =>
        CreateFontW(-pixels * fontDpi / 96, 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");

    private static void CreateFonts()
    {
        DeleteFonts();
        normalFont = Font(settings.PlaceFontSize, 600, dpi);
        timeFont = Font(settings.TimeFontSize, 400, dpi);
        smallFont = Font(settings.DetailsFontSize, 400, dpi);
        headingFont = Font(11, 600, dpi);
        chromeFont = Font(10, 400, dpi);
        cardWidth = MeasureCardWidth(settings, normalFont, timeFont, smallFont);
        measuredDate = DateTime.Now.Date;
    }

    private static int MeasureCardWidth(WidgetSettings options)
    {
        nint place = Font(options.PlaceFontSize, 600, dpi);
        nint clock = Font(options.TimeFontSize, 400, dpi);
        nint details = Font(options.DetailsFontSize, 400, dpi);
        try { return MeasureCardWidth(options, place, clock, details); }
        finally
        {
            if (place != 0) DeleteObject(place);
            if (clock != 0) DeleteObject(clock);
            if (details != 0) DeleteObject(details);
        }
    }

    private static int MeasureCardWidth(WidgetSettings options, nint place, nint clock, nint details)
    {
        CheckHandle(place, "Create place font");
        CheckHandle(clock, "Create clock font");
        CheckHandle(details, "Create details font");
        nint dc = GetDC(window);
        CheckHandle(dc, "Get text measurement DC");
        nint oldFont = SelectObject(dc, place);
        try
        {
            int width = 0;
            foreach (Place item in options.Places)
                width = Math.Max(width, TextWidth(dc, place, item.Label));
            width = Math.Max(width, TextWidth(dc, details, "UTC+14:00"));
            width = Math.Max(width, TextWidth(dc, details, "UTC-14:00"));
            Span<char> text = stackalloc char[256];
            DateTime today = DateTime.Now.Date;
            for (int day = -2; day <= 2; day++)
            {
                DateTime date = today.AddDays(day);
                date.TryFormat(text, out int count, "ddd, dd MMM", CultureInfo.CurrentCulture);
                width = Math.Max(width, TextWidth(dc, details, text[..count]));
                for (int hour = 11; hour <= 23; hour += 12)
                {
                    DateTime sample = date.AddHours(hour).AddMinutes(58).AddSeconds(58);
                    if (!sample.TryFormat(text, out count, options.TimeFormat, CultureInfo.CurrentCulture))
                        throw new FormatException("The time format is too long to display.");
                    width = Math.Max(width, TextWidth(dc, clock, text[..count]));
                }
            }
            return width + S(24);
        }
        finally
        {
            SelectObject(dc, oldFont);
            ReleaseDC(window, dc);
        }
    }

    private static int TextWidth(nint dc, nint font, ReadOnlySpan<char> text)
    {
        SelectObject(dc, font);
        fixed (char* pointer = text)
        {
            if (GetTextExtentPoint32W(dc, pointer, text.Length, out Native.Size size) == 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Measure clock text");
            return size.Width;
        }
    }

    private static void DeleteFonts()
    {
        if (normalFont != 0) DeleteObject(normalFont);
        if (timeFont != 0) DeleteObject(timeFont);
        if (smallFont != 0) DeleteObject(smallFont);
        if (headingFont != 0) DeleteObject(headingFont);
        if (chromeFont != 0) DeleteObject(chromeFont);
        normalFont = timeFont = smallFont = headingFont = chromeFont = 0;
    }

    private static MonitorInfo WorkArea(Rect rect)
    {
        MonitorInfo info = new() { Size = (uint)sizeof(MonitorInfo) };
        if (GetMonitorInfoW(MonitorFromRect(ref rect, 2), ref info) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Get monitor work area");
        return info;
    }

    private static nint Child(nint parent, string type, string text, int id,
        int x, int y, int width, int height, uint extra = 0)
    {
        nint control = CreateWindowExW(type == "EDIT" || type == "LISTBOX" ? 0x200u : 0,
            type, text, WS_CHILD | WS_VISIBLE | (type == "STATIC" ? 0 : WS_TABSTOP) | extra,
            x, y, width, height, parent, id, instance, 0);
        CheckHandle(control, $"Create {type} control");
        SendMessageW(control, 0x30, (nuint)(parent == window ? chromeFont : settingsFont), 1);
        return control;
    }

    private static void LayoutMain()
    {
        if (window == 0) return;
        GetClientRect(window, out Rect client);
        if (settingsButton != 0)
        {
            SetWindowPos(settingsButton, 0, client.Right - S(67), S(10), S(28), S(26), SWP_NOZORDER);
            SetWindowPos(closeButton, 0, client.Right - S(37), S(10), S(26), S(26), SWP_NOZORDER);
            SendMessageW(settingsButton, 0x30, (nuint)chromeFont, 1);
            SendMessageW(closeButton, 0x30, (nuint)chromeFont, 1);
        }
        contentExtent = settings.Places.Count * (settings.IsHorizontal ? cardWidth : S(settings.RowHeight));
        scroll = Math.Clamp(scroll, 0, Math.Max(0, contentExtent - ViewportLength(client)));
        InvalidateRect(window, null, 0);
    }

    private static int ViewportLength(Rect client) => Math.Max(1, settings.IsHorizontal ?
        client.Right : client.Bottom - S(HeaderHeight + FooterHeight));

    private static void ApplyGlass()
    {
        int enabled = settings.Theme == "Light" ? 0 : 1, rounded = 2, backdrop = theme.Glass ? 3 : 1;
        int borderColor = unchecked((int)0xFFFFFFFE); // DWMWA_COLOR_NONE: custom chrome owns the border.
        _ = DwmSetWindowAttribute(window, 20, ref enabled, sizeof(int));
        _ = DwmSetWindowAttribute(window, 33, ref rounded, sizeof(int));
        _ = DwmSetWindowAttribute(window, 34, ref borderColor, sizeof(int));
        glass = DwmSetWindowAttribute(window, 38, ref backdrop, sizeof(int)) == 0 && theme.Glass;
        Margins margins = new() { Left = glass ? -1 : 0 };
        if (DwmExtendFrameIntoClientArea(window, ref margins) != 0 && glass)
            glass = false;
        if (backgroundBrush != 0) DeleteObject(backgroundBrush);
        backgroundBrush = CreateSolidBrush(glass ? 0u : theme.Background);
        if (dividerBrush != 0) DeleteObject(dividerBrush);
        dividerBrush = CreateSolidBrush(theme.Divider);
        SetWindowPos(window, 0, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        InvalidateRect(window, null, 0);
    }

    private static void ArmTimer()
    {
        KillTimer(window, 1);
        if (suspended || IsIconic(window) != 0 || IsWindowVisible(window) == 0) return;
        uint delay = (uint)(1000 - DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond % 1000);
        if (measuredDate != DateTime.Now.Date)
        {
            cardWidth = MeasureCardWidth(settings, normalFont, timeFont, smallFont);
            measuredDate = DateTime.Now.Date;
            LayoutMain();
        }
        if (SetTimer(window, 1, delay, 0) == 0)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Start clock timer");
    }

    private static void RefreshClocks()
    {
        GetClientRect(window, out Rect area);
        area.Top = S(HeaderHeight);
        area.Bottom -= S(FooterHeight);
        InvalidateRect(window, &area, 0);
    }

    private static void ApplyTopmost() => SetWindowPos(window, settings.AlwaysOnTop ? (nint)(-1) : (nint)(-2),
        0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

    private static nint ListenForDesktopEvent(uint eventId)
    {
        nint hook = SetWinEventHook(eventId, eventId, 0,
            (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, int, int, uint, uint, void>)&DesktopEventProc,
            0, 0, WINEVENT_SKIPOWNPROCESS);
        if (hook == 0)
            throw new InvalidOperationException("Could not listen for Show Desktop changes.");
        return hook;
    }

    private static bool IsShellDesktop(nint hwnd)
    {
        nint shell = GetShellWindow();
        if (hwnd == 0 || shell == 0) return false;
        if (hwnd == shell) return true;
        Span<char> name = stackalloc char[32];
        int length;
        fixed (char* pointer = name)
            length = GetClassNameW(hwnd, pointer, name.Length);
        if (!name[..length].SequenceEqual("WorkerW")) return false;
        GetWindowThreadProcessId(hwnd, out uint process);
        GetWindowThreadProcessId(shell, out uint shellProcess);
        return process != 0 && process == shellProcess;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void DesktopEventProc(nint hook, uint eventId, nint hwnd,
        int objectId, int childId, uint threadId, uint timestamp)
    {
        if (!settings.KeepVisibleOnShowDesktop) return;
        if (eventId == EVENT_OBJECT_REORDER)
        {
            if (hwnd != GetDesktopWindow() || objectId != OBJID_CLIENT || childId != 0) return;
            hwnd = GetForegroundWindow();
        }
        if (IsShellDesktop(hwnd))
            PostMessageW(window, DesktopForegroundMessage, 0, hwnd);
    }

    private static void KeepVisibleAboveDesktop(nint desktop)
    {
        if (!settings.KeepVisibleOnShowDesktop || GetForegroundWindow() != desktop ||
            !IsShellDesktop(desktop) || IsWindowVisible(window) == 0 || IsIconic(window) != 0)
            return;

        PlaceAboveDesktop(window, desktop);
    }

    internal static void PlaceAboveDesktop(nint widget, nint desktop)
    {
        nint previous = GetWindow(desktop, GW_HWNDPREV);
        for (nint current = previous; current != 0; current = GetWindow(current, GW_HWNDPREV))
            if (current == widget) return;

        bool widgetTopmost = (GetWindowLongPtrW(widget, GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) != 0;
        bool desktopTopmost = (GetWindowLongPtrW(desktop, GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) != 0;
        if (desktopTopmost && !widgetTopmost) return;

        // Stay in the existing band instead of promoting the widget over other windows.
        nint insertAfter = previous;
        if (!widgetTopmost && previous != 0 &&
            (GetWindowLongPtrW(previous, GWL_EXSTYLE).ToInt64() & WS_EX_TOPMOST) != 0)
            insertAfter = (nint)(-2); // Top of the non-topmost band.
        if (SetWindowPos(widget, insertAfter, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER) == 0)
            throw new InvalidOperationException("Could not keep the widget above the desktop.");
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint WindowProc(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        try
        {
            switch (message)
            {
                case WM_NCCALCSIZE: return 0;
                case WM_NCPAINT: return 0;
                case WM_NCACTIVATE: return 1;
                case WM_NCHITTEST:
                    GetWindowRect(hwnd, out Rect hitBounds);
                    int hitX = (short)(lParam.ToInt64() & 0xFFFF);
                    int hitY = (short)((lParam.ToInt64() >> 16) & 0xFFFF);
                    int edge = S(6);
                    bool left = hitX < hitBounds.Left + edge, right = hitX >= hitBounds.Right - edge;
                    bool top = hitY < hitBounds.Top + edge, bottom = hitY >= hitBounds.Bottom - edge;
                    if (top) return left ? 13 : right ? 14 : 12;
                    if (bottom) return left ? 16 : right ? 17 : 15;
                    if (left) return 10;
                    if (right) return 11;
                    return 1;
                case WM_GETMINMAXINFO:
                    MinMaxInfo* limits = (MinMaxInfo*)lParam;
                    limits->MinTrackSize = new()
                    {
                        X = S(240),
                        Y = S(Math.Max(140, HeaderHeight + FooterHeight +
                            (settings.IsHorizontal ? settings.CardHeight : settings.RowHeight)))
                    };
                    return 0;
                case WM_ERASEBKGND: return 1;
                case WM_PAINT: PaintClock(hwnd); return 0;
                case WM_DRAWITEM:
                    DrawItem* item = (DrawItem*)lParam;
                    if (item->Id is 100 or 101)
                    {
                        FillRect(item->Dc, ref item->Bounds, backgroundBrush);
                        SetBkMode(item->Dc, 1);
                        Text(item->Dc, item->Id == 100 ? "..." : "x", headingFont,
                            (item->State & 1) != 0 ? theme.Heading : theme.Date, item->Bounds, 1);
                        return 1;
                    }
                    break;
                case WM_TIMER:
                    if (wParam == 1) { ArmTimer(); RefreshClocks(); }
                    return 0;
                case WM_SIZE:
                    if (hwnd == window) { LayoutMain(); ArmTimer(); }
                    return 0;
                case DesktopForegroundMessage:
                    KeepVisibleAboveDesktop(lParam);
                    return 0;
                case TrayCallbackMessage:
                    switch ((uint)lParam)
                    {
                        case 0x0202: ShowWidget(); break;
                        case 0x0203: ShowWidget(); break;
                        case 0x0205:
                        case WM_CONTEXTMENU: ContextMenu(fromTray: true); break;
                    }
                    return 0;
                case WM_TIMECHANGE:
                case WM_SETTINGCHANGE:
                    TimeZoneInfo.ClearCachedData();
                    ResolveZones();
                    ApplyGlass();
                    RefreshClocks();
                    return 0;
                case WM_POWERBROADCAST:
                    if (wParam == 4) { suspended = true; KillTimer(window, 1); }
                    else if (wParam is 7 or 18) { suspended = false; ArmTimer(); RefreshClocks(); }
                    return 1;
                case WM_DPICHANGED:
                    dpi = (int)(wParam & 0xFFFF);
                    CreateFonts();
                    Rect target = *(Rect*)lParam;
                    SetWindowPos(hwnd, 0, target.Left, target.Top, target.Right - target.Left,
                        target.Bottom - target.Top, SWP_NOZORDER | SWP_NOACTIVATE);
                    LayoutMain();
                    return 0;
                case WM_COMMAND:
                    if ((wParam & 0xFFFF) == 100) OpenSettings();
                    else if ((wParam & 0xFFFF) == 101) SendMessageW(hwnd, WM_CLOSE, 0, 0);
                    return 0;
                case WM_LBUTTONDBLCLK: OpenSettings(); return 0;
                case WM_LBUTTONDOWN:
                    ReleaseCapture();
                    SendMessageW(hwnd, 0xA1, 2, 0);
                    return 0;
                case WM_CONTEXTMENU: ContextMenu(); return 0;
                case WM_KEYDOWN:
                    if (wParam is 0x0D or 0x20 || wParam == 0x53) OpenSettings();
                    else if (wParam is 0x26 or 0x25)
                        ScrollTo(scroll - (settings.IsHorizontal ? cardWidth : S(settings.RowHeight)));
                    else if (wParam is 0x28 or 0x27)
                        ScrollTo(scroll + (settings.IsHorizontal ? cardWidth : S(settings.RowHeight)));
                    else if (wParam == 0x24) ScrollTo(0);
                    else if (wParam == 0x23) ScrollTo(contentExtent);
                    return 0;
                case WM_MOUSEWHEEL:
                    int delta = (short)(wParam >> 16);
                    ScrollTo(scroll - delta * (settings.IsHorizontal ? cardWidth : S(settings.RowHeight)) / 240);
                    return 0;
                case WM_VSCROLL:
                    ScrollInfo si = new() { Size = (uint)sizeof(ScrollInfo), Mask = 0x10 };
                    GetScrollInfo(hwnd, 1, ref si);
                    int position = (int)(wParam & 0xFFFF) switch
                    {
                        0 => scroll - S(settings.RowHeight), 1 => scroll + S(settings.RowHeight),
                        2 => scroll - S(settings.RowHeight * 3), 3 => scroll + S(settings.RowHeight * 3),
                        4 or 5 => si.TrackPosition, 6 => 0, 7 => contentExtent, _ => scroll
                    };
                    ScrollTo(position);
                    return 0;
                case WM_EXITSIZEMOVE:
                    SavePlacement(hwnd);
                    return 0;
                case WM_CLOSE:
                    if (settingsWindow != 0) { SetForegroundWindow(settingsWindow); return 0; }
                    SavePlacement(hwnd);
                    DestroyWindow(hwnd);
                    return 0;
                case WM_DESTROY:
                    KillTimer(hwnd, 1);
                    RemoveTrayIcon();
                    PostQuitMessage(0);
                    return 0;
            }
            if (message == taskbarCreatedMessage && taskbarCreatedMessage != 0)
            {
                AddTrayIcon();
                return 0;
            }
            return DefWindowProcW(hwnd, message, wParam, lParam);
        }
        catch (Exception ex)
        {
            ReportFatal(ex);
            PostQuitMessage(1);
            return 0;
        }
    }

    private static void ReportFatal(Exception ex)
    {
        fatalError = true;
        MessageBoxW(window, $"{ex.GetType().Name}: {ex.Message}", "Windows Time Widget - error", 0x10);
    }

    private static void SavePlacement(nint hwnd)
    {
        GetWindowRect(hwnd, out Rect bounds);
        settings.X = bounds.Left;
        settings.Y = bounds.Top;
        settings.Width = (bounds.Right - bounds.Left) * 96.0 / dpi;
        settings.Height = (bounds.Bottom - bounds.Top) * 96.0 / dpi;
        try { if (!preserveUnreadableSettings) settings.Save(); }
        catch (Exception ex) when (IsSettingsError(ex))
        {
            MessageBoxW(hwnd, $"Could not save window position and size:\n{ex.Message}", "Windows Time Widget", 0x10);
        }
    }

    private static void ScrollTo(int position)
    {
        GetClientRect(window, out Rect client);
        int max = Math.Max(0, contentExtent - ViewportLength(client));
        int next = Math.Clamp(position, 0, max);
        if (next == scroll) return;
        scroll = next;
        RefreshClocks();
    }

    private static void ContextMenu(bool fromTray = false)
    {
        nint menu = CreatePopupMenu();
        CheckHandle(menu, "Create context menu");
        try
        {
            if (fromTray)
            {
                AppendMenuW(menu, 0, 4, "Show widget");
                AppendMenuW(menu, 0x800, 0, "");
            }
            AppendMenuW(menu, 0, 1, "Settings...");
            AppendMenuW(menu, settings.AlwaysOnTop ? 8u : 0, 2, "Always on top");
            AppendMenuW(menu, 0x800, 0, "");
            if (!fromTray)
            {
                AppendMenuW(menu, 0, 5, "Hide to tray");
                AppendMenuW(menu, 0x800, 0, "");
            }
            AppendMenuW(menu, 0, 3, "Exit");
            GetCursorPos(out Point point);
            SetForegroundWindow(window);
            int command = TrackPopupMenu(menu, 0x100 | 2, point.X, point.Y, 0, window, 0);
            PostMessageW(window, WM_NULL, 0, 0);
            if (command == 1) OpenSettings();
            else if (command == 2)
            {
                bool previous = settings.AlwaysOnTop;
                settings.AlwaysOnTop = !previous;
                try
                {
                    if (preserveUnreadableSettings)
                        throw new InvalidDataException("Open Settings and save explicitly before replacing the unreadable file.");
                    settings.Save();
                    ApplyTopmost();
                }
                catch (Exception ex) when (IsSettingsError(ex))
                {
                    settings.AlwaysOnTop = previous;
                    MessageBoxW(window, $"Could not save settings:\n{ex.Message}", "Windows Time Widget", 0x10);
                }
            }
            else if (command == 3) SendMessageW(window, WM_CLOSE, 0, 0);
            else if (command == 4) ShowWidget();
            else if (command == 5) HideToTray();
        }
        finally { DestroyMenu(menu); }
    }

    private static void AddTrayIcon()
    {
        NotifyIconData data = new()
        {
            Size = (uint)sizeof(NotifyIconData),
            Window = window,
            Id = TrayIconId,
            Flags = 1 | 2 | 4,
            CallbackMessage = TrayCallbackMessage,
            Icon = clockIcon
        };
        char* tip = data.Tip;
        "Windows Time Widget".AsSpan().CopyTo(new Span<char>(tip, 128));
        if (!Shell_NotifyIconW(0, ref data))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Add notification-area icon");
        trayIconAdded = true;
    }

    private static void RemoveTrayIcon()
    {
        if (!trayIconAdded) return;
        NotifyIconData data = new()
        {
            Size = (uint)sizeof(NotifyIconData),
            Window = window,
            Id = TrayIconId
        };
        Shell_NotifyIconW(2, ref data);
        trayIconAdded = false;
    }

    private static void ShowWidget()
    {
        ShowWindow(window, 9);
        SetForegroundWindow(window);
        ArmTimer();
        RefreshClocks();
    }

    private static void HideToTray()
    {
        if (settingsWindow != 0)
        {
            SetForegroundWindow(settingsWindow);
            return;
        }
        KillTimer(window, 1);
        ShowWindow(window, 0);
    }

    private static void Text(nint dc, ReadOnlySpan<char> text, nint font, uint color, Rect rect, uint align = DT_LEFT)
    {
        SelectObject(dc, font);
        SetTextColor(dc, color);
        fixed (char* pointer = text)
            DrawTextW(dc, pointer, text.Length, ref rect,
                align | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX | DT_END_ELLIPSIS);
    }

    private static void PaintClock(nint hwnd)
    {
        nint output = BeginPaint(hwnd, out Paint paint);
        GetClientRect(hwnd, out Rect client);
        nint dc = CreateCompatibleDC(output);
        nint bitmap = CreateCompatibleBitmap(output, Math.Max(1, client.Right), Math.Max(1, client.Bottom));
        nint previousBitmap = SelectObject(dc, bitmap);
        nint previousFont = SelectObject(dc, normalFont);
        try
        {
            FillRect(dc, ref client, backgroundBrush);
            SetBkMode(dc, 1);
            Text(dc, "WORLD CLOCKS", headingFont, theme.Heading, new(S(16), S(9), client.Right - S(76), S(39)));
            int saved = SaveDC(dc);
            IntersectClipRect(dc, 0, S(HeaderHeight), client.Right, client.Bottom - S(FooterHeight));
            DateTime utc = DateTime.UtcNow;
            Span<char> buffer = stackalloc char[256];
            int itemExtent = settings.IsHorizontal ? cardWidth : S(settings.RowHeight);
            int start = Math.Max(0, scroll / itemExtent);
            int end = Math.Min(settings.Places.Count, (scroll + ViewportLength(client)) / itemExtent + 2);
            for (int i = start; i < end; i++)
            {
                Rect labelRect, timeRect, dateRect, offsetRect, divider;
                if (settings.IsHorizontal)
                {
                    int left = i * itemExtent - scroll;
                    int top = S(HeaderHeight);
                    int timeTop = top + S(settings.PlaceFontSize + 12);
                    int dateTop = timeTop + S(settings.TimeFontSize + 12);
                    int offsetTop = dateTop + S(settings.DetailsFontSize + 8);
                    labelRect = new(left + S(12), top + S(3), left + itemExtent - S(12),
                        top + S(settings.PlaceFontSize + 11));
                    timeRect = new(left + S(12), timeTop, left + itemExtent - S(12), dateTop);
                    dateRect = new(left + S(12), dateTop, left + itemExtent - S(12), offsetTop);
                    offsetRect = new(left + S(12), offsetTop, left + itemExtent - S(12),
                        offsetTop + S(settings.DetailsFontSize + 8));
                    divider = new(left + itemExtent - 1, top + S(8), left + itemExtent,
                        Math.Min(top + S(settings.CardHeight - 8), client.Bottom - S(FooterHeight + 4)));
                }
                else
                {
                    int top = S(HeaderHeight) + i * itemExtent - scroll;
                    int split = client.Right * 43 / 100;
                    int line = S(settings.PrimaryLineHeight);
                    int detailsBottom = top + line + S(settings.DetailsFontSize + 7);
                    labelRect = new(S(16), top + S(3), split - S(4), top + line - S(5));
                    timeRect = new(split, top, client.Right - S(16), top + line);
                    dateRect = new(S(16), top + line - S(4), split, detailsBottom);
                    offsetRect = new(split, top + line - S(1), client.Right - S(16), detailsBottom);
                    divider = new(S(16), top + itemExtent - S(8), client.Right - S(16),
                        top + itemExtent - S(8) + 1);
                }
                TimeZoneInfo zone = selectedZones[i];
                DateTime local = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
                Text(dc, settings.Places[i].Label, normalFont, theme.Place, labelRect);
                if (local.TryFormat(buffer, out int count, settings.TimeFormat, CultureInfo.CurrentCulture))
                    Text(dc, buffer[..count], timeFont, theme.Clock, timeRect,
                        settings.IsHorizontal ? DT_LEFT : DT_RIGHT);
                local.TryFormat(buffer, out int dateCount, "ddd, dd MMM", CultureInfo.CurrentCulture);
                Text(dc, buffer[..dateCount], smallFont, theme.Date, dateRect);
                TimeSpan offset = zone.GetUtcOffset(utc);
                int minutes = (int)Math.Abs(offset.TotalMinutes);
                if (buffer.TryWrite(CultureInfo.InvariantCulture,
                    $"UTC{(offset < TimeSpan.Zero ? '-' : '+')}{minutes / 60:00}:{minutes % 60:00}", out int offsetCount))
                    Text(dc, buffer[..offsetCount], smallFont, theme.TimeZone, offsetRect,
                        settings.IsHorizontal ? DT_LEFT : DT_RIGHT);
                FillRect(dc, ref divider, dividerBrush);
            }
            int viewport = ViewportLength(client);
            if (contentExtent > viewport)
            {
                int inset = S(settings.IsHorizontal ? 16 : 4);
                int track = Math.Max(1, viewport - inset * 2);
                int thumbLength = Math.Min(track, Math.Max(S(20), track * viewport / contentExtent));
                int thumbPosition = inset + (track - thumbLength) * scroll / Math.Max(1, contentExtent - viewport);
                Rect thumb = settings.IsHorizontal ?
                    new(thumbPosition, client.Bottom - S(FooterHeight + 3),
                        thumbPosition + thumbLength, client.Bottom - S(FooterHeight + 1)) :
                    new(client.Right - S(5), S(HeaderHeight) + thumbPosition,
                        client.Right - S(3), S(HeaderHeight) + thumbPosition + thumbLength);
                FillRect(dc, ref thumb, dividerBrush);
            }
            RestoreDC(dc, saved);
            Text(dc, "Right-click for options", chromeFont, theme.Date,
                new(S(16), client.Bottom - S(22), client.Right - S(12), client.Bottom - S(3)));
            BitBlt(output, paint.Area.Left, paint.Area.Top, paint.Area.Right - paint.Area.Left,
                paint.Area.Bottom - paint.Area.Top, dc, paint.Area.Left, paint.Area.Top, 0xCC0020);
        }
        finally
        {
            SelectObject(dc, previousFont);
            SelectObject(dc, previousBitmap);
            DeleteObject(bitmap);
            DeleteDC(dc);
            EndPaint(hwnd, ref paint);
        }
    }

    private static int settingsDpi = 96;
    private static List<Place> draft = [];
    private static TimeZoneInfo[] allZones = [];
    private static readonly List<TimeZoneInfo> filteredZones = [];
    private static readonly Dictionary<int, nint> controls = [];
    private static nint Control(int id) => controls[id];
    private static int Selection(int id) => (int)SendMessageW(Control(id), LB_GETCURSEL, 0, 0);
    private static string ControlText(int id)
    {
        nint handle = Control(id);
        int length = GetWindowTextLengthW(handle);
        Span<char> buffer = length < 512 ? stackalloc char[length + 1] : new char[length + 1];
        fixed (char* pointer = buffer)
        {
            int copied = GetWindowTextW(handle, pointer, buffer.Length);
            return new string(buffer[..copied]);
        }
    }

    private static void OpenSettings()
    {
        if (IsIconic(window) != 0 || IsWindowVisible(window) == 0)
            ShowWidget();
        if (settingsWindow != 0) { SetForegroundWindow(settingsWindow); return; }
        draft = [.. settings.Places];
        allZones = TimeZoneInfo.GetSystemTimeZones().ToArray();
        GetWindowRect(window, out Rect owner);
        MonitorInfo monitor = WorkArea(owner);
        settingsDpi = (int)GetDpiForWindow(window);
        settingsFont = Font(14, 400, settingsDpi);
        const uint style = WS_CAPTION | WS_SYSMENU | WS_CLIPCHILDREN;
        Rect size = new(0, 0, D(760), D(672));
        AdjustWindowRectExForDpi(ref size, style, 0, 0x10000, (uint)settingsDpi);
        int width = size.Right - size.Left, height = size.Bottom - size.Top;
        settingsWindow = CreateWindowExW(0x10000, SettingsClassName, "World clocks - Settings",
            style, Math.Max(monitor.Work.Left, (monitor.Work.Left + monitor.Work.Right - width) / 2),
            Math.Max(monitor.Work.Top, (monitor.Work.Top + monitor.Work.Bottom - height) / 2),
            width, height, window, 0, instance, 0);
        CheckHandle(settingsWindow, "Create settings window");

        AddControl("STATIC", "Your places (display order)", 200, 20, 16, 276, 22);
        AddControl("LISTBOX", "", 201, 20, 44, 276, 244, 1 | 0x100000 | WS_VSCROLL);
        AddControl("BUTTON", "Remove", 202, 20, 300, 86, 30);
        AddControl("BUTTON", "Up", 203, 114, 300, 86, 30);
        AddControl("BUTTON", "Down", 204, 208, 300, 88, 30);
        AddControl("STATIC", "Place name", 205, 20, 346, 276, 22);
        AddControl("EDIT", "", 206, 20, 372, 188, 28, 0x80);
        SendMessageW(Control(206), 0xC5, 80, 0);
        AddControl("BUTTON", "Rename", 207, 216, 370, 80, 30);
        AddControl("STATIC", "All Windows time zones - search name or ID", 210, 320, 16, 420, 22);
        AddControl("EDIT", "", 211, 320, 44, 420, 28, 0x80);
        SendMessageW(Control(211), 0xC5, 160, 0);
        AddControl("LISTBOX", "", 212, 320, 80, 420, 250, 1 | 0x100000 | WS_VSCROLL);
        AddControl("STATIC", "", 213, 320, 340, 420, 22);
        AddControl("BUTTON", "Add selected time zone", 214, 320, 370, 220, 30);
        AddControl("STATIC", "Time format", 220, 20, 422, 116, 22);
        AddControl("COMBOBOX", "", 221, 140, 418, 220, 180, 2 | WS_VSCROLL | 0x40);
        SendText(Control(221), 0x143, 0, "HH:mm:ss");
        SendText(Control(221), 0x143, 0, "hh:mm:ss tt");
        SendText(Control(221), 0x143, 0, "H:mm:ss");
        SendText(Control(221), 0x143, 0, "h:mm:ss tt");
        SendMessageW(Control(221), 0x141, 80, 0);
        SetWindowTextW(Control(221), settings.TimeFormat);
        AddControl("STATIC", "24h: HH:mm:ss   |   12h: hh:mm:ss tt\nOr type a custom .NET date/time format.", 222,
            380, 418, 360, 42);
        AddControl("STATIC", "Layout", 230, 20, 470, 116, 24);
        AddControl("COMBOBOX", "", 231, 140, 466, 220, 100, 3 | WS_VSCROLL);
        SendText(Control(231), 0x143, 0, "Vertical");
        SendText(Control(231), 0x143, 0, "Horizontal");
        SendMessageW(Control(231), 0x14E, settings.IsHorizontal ? 1u : 0u, 0);
        AddControl("STATIC", "Theme", 232, 380, 470, 60, 24);
        AddControl("COMBOBOX", "", 233, 444, 466, 296, 150, 3 | WS_VSCROLL);
        foreach (string name in WidgetTheme.Names)
            SendText(Control(233), 0x143, 0, name);
        SendMessageW(Control(233), 0x14E, (nuint)Array.IndexOf(WidgetTheme.Names, settings.Theme), 0);
        AddControl("STATIC", "Font sizes (DPI-scaled pixels)", 240, 20, 512, 250, 22);
        AddFontSize("Time", 241, 242, 280, settings.TimeFontSize, [14, 18, 23, 28, 36, 48, 60, 72]);
        AddFontSize("Places", 243, 244, 440, settings.PlaceFontSize, [8, 10, 13, 16, 20, 24, 32, 48]);
        AddFontSize("Details", 245, 246, 600, settings.DetailsFontSize, [8, 10, 12, 14, 18, 24, 32]);
        AddControl("STATIC", "Sizes: Time 10-72 | Places 8-48 | Details 8-32", 247,
            20, 546, 720, 22);
        AddControl("BUTTON", "Always on top", 223, 20, 580, 160, 26, 3);
        SendMessageW(Control(223), 0xF1, settings.AlwaysOnTop ? 1u : 0u, 0);
        AddControl("BUTTON", "Run at startup", 224, 200, 580, 160, 26, 3);
        SendMessageW(Control(224), 0xF1, settings.RunAtStartup ? 1u : 0u, 0);
        AddControl("BUTTON", "Keep visible when using Show Desktop", 225, 380, 580, 360, 26, 3);
        SendMessageW(Control(225), 0xF1, settings.KeepVisibleOnShowDesktop ? 1u : 0u, 0);
        AddControl("BUTTON", "Save", 1, 544, 624, 92, 32, 1);
        AddControl("BUTTON", "Cancel", 2, 648, 624, 92, 32);
        RefreshPlaces(0);
        FilterZones();
        EnableWindow(window, false);
        ShowWindow(settingsWindow, 5);
        SetForegroundWindow(settingsWindow);
        SetFocus(Control(211));
    }

    private static void AddFontSize(string label, int labelId, int comboId, int x, int value, int[] presets)
    {
        AddControl("STATIC", label, labelId, x, 512, 54, 24);
        AddControl("COMBOBOX", "", comboId, x + 56, 506, 80, 180, 2 | WS_VSCROLL);
        foreach (int preset in presets)
            SendText(Control(comboId), 0x143, 0, preset.ToString(CultureInfo.InvariantCulture));
        SendMessageW(Control(comboId), 0x141, 3, 0);
        SetWindowTextW(Control(comboId), value.ToString(CultureInfo.InvariantCulture));
    }

    private static int ReadFontSize(int id, string label)
    {
        if (!int.TryParse(ControlText(id), NumberStyles.None, CultureInfo.InvariantCulture, out int size))
            throw new InvalidDataException($"Enter a whole number for the {label} font size.");
        return size;
    }

    private static void AddControl(string type, string text, int id, int x, int y, int width, int height, uint extra = 0)
    {
        controls.Add(id, Child(settingsWindow, type, text, id, D(x), D(y), D(width), D(height), extra));
        controlLayouts.Add(id, (x, y, width, height));
    }

    private static void RefreshPlaces(int selection)
    {
        SendMessageW(Control(201), 0xB, 0, 0);
        SendMessageW(Control(201), LB_RESETCONTENT, 0, 0);
        foreach (Place place in draft)
            SendText(Control(201), LB_ADDSTRING, 0, place.Label);
        SendMessageW(Control(201), LB_SETCURSEL, (nuint)Math.Clamp(selection, -1, draft.Count - 1), 0);
        SendMessageW(Control(201), 0xB, 1, 0);
        InvalidateRect(Control(201), null, 1);
        SelectPlace();
    }

    private static void SelectPlace()
    {
        int index = Selection(201);
        SetWindowTextW(Control(206), index >= 0 ? draft[index].Label : "");
    }

    private static void FilterZones()
    {
        string query = ControlText(211).Trim();
        filteredZones.Clear();
        SendMessageW(Control(212), 0xB, 0, 0);
        SendMessageW(Control(212), LB_RESETCONTENT, 0, 0);
        foreach (TimeZoneInfo zone in allZones)
            if (zone.DisplayName.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                zone.Id.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                filteredZones.Add(zone);
                SendText(Control(212), LB_ADDSTRING, 0, zone.DisplayName);
            }
        if (filteredZones.Count > 0) SendMessageW(Control(212), LB_SETCURSEL, 0, 0);
        SendMessageW(Control(212), 0xB, 1, 0);
        InvalidateRect(Control(212), null, 1);
        SetWindowTextW(Control(213), $"{filteredZones.Count} of {allZones.Length} Windows time zones");
    }

    private static void SaveSettings()
    {
        try
        {
            GetWindowRect(window, out Rect bounds);
            WidgetSettings next = new()
            {
                Places = [.. draft],
                TimeFormat = ControlText(221),
                Layout = ControlText(231),
                Theme = ControlText(233),
                TimeFontSize = ReadFontSize(242, "time"),
                PlaceFontSize = ReadFontSize(244, "places"),
                DetailsFontSize = ReadFontSize(246, "details"),
                AlwaysOnTop = SendMessageW(Control(223), 0xF0, 0, 0) == 1,
                RunAtStartup = SendMessageW(Control(224), 0xF0, 0, 0) == 1,
                KeepVisibleOnShowDesktop = SendMessageW(Control(225), 0xF0, 0, 0) == 1,
                X = bounds.Left, Y = bounds.Top,
                Width = (bounds.Right - bounds.Left) * 96.0 / dpi,
                Height = (bounds.Bottom - bounds.Top) * 96.0 / dpi
            };
            next.Validate();
            bool layoutChanged = next.Layout != settings.Layout;
            MonitorInfo monitor = WorkArea(bounds);
            int measuredWidth = MeasureCardWidth(next);
            if (layoutChanged)
                next.FitToLayout(HeaderHeight + FooterHeight, measuredWidth * 96.0 / dpi);
            next.Height = Math.Max(next.Height, Math.Max(140, HeaderHeight + FooterHeight +
                (next.IsHorizontal ? next.CardHeight : next.RowHeight)));
            int width = Math.Min(S(next.Width), monitor.Work.Right - monitor.Work.Left - S(16));
            int height = Math.Min(S(next.Height), monitor.Work.Bottom - monitor.Work.Top - S(16));
            int x = Math.Clamp(bounds.Left, monitor.Work.Left, Math.Max(monitor.Work.Left, monitor.Work.Right - width));
            int y = Math.Clamp(bounds.Top, monitor.Work.Top, Math.Max(monitor.Work.Top, monitor.Work.Bottom - height));
            next.Width = width * 96.0 / dpi;
            next.Height = height * 96.0 / dpi;
            next.X = x;
            next.Y = y;
            bool previousStartup = settings.RunAtStartup;
            try
            {
                ApplyStartup(next.RunAtStartup);
                next.Save();
            }
            catch
            {
                try { ApplyStartup(previousStartup); }
                catch { }
                throw;
            }
            settings = next;
            theme = WidgetTheme.For(settings.Theme);
            preserveUnreadableSettings = false;
            ResolveZones();
            scroll = 0;
            CreateFonts();
            ApplyGlass();
            SetWindowPos(window, 0, x, y, width, height, SWP_NOZORDER | SWP_NOACTIVATE);
            LayoutMain();
            CloseSettings();
            ApplyTopmost();
            UpdateWindow(window);
        }
        catch (Exception ex) when (IsSettingsError(ex))
        {
            MessageBoxW(settingsWindow, $"Settings were not saved:\n{ex.Message}", "World clocks - Settings", 0x10);
        }
    }

    private static void CloseSettings()
    {
        EnableWindow(window, true);
        DestroyWindow(settingsWindow);
        settingsWindow = 0;
        controls.Clear();
        controlLayouts.Clear();
        draft = [];
        allZones = [];
        filteredZones.Clear();
        DeleteObject(settingsFont);
        settingsFont = 0;
        SetForegroundWindow(window);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint SettingsProc(nint hwnd, uint message, nuint wParam, nint lParam)
    {
        try
        {
            if (message == WM_CTLCOLORSTATIC ||
                (message == WM_CTLCOLORBTN &&
                    (GetDlgCtrlID(lParam) is 223 or 224 or 225)))
            {
                nint dc = (nint)wParam;
                SetBkMode(dc, 1);
                SetBkColor(dc, GetSysColor(5));
                SetTextColor(dc, GetSysColor(8));
                return GetSysColorBrush(5);
            }
            if (message == WM_CLOSE) { CloseSettings(); return 0; }
            if (message == WM_DPICHANGED)
            {
                settingsDpi = (int)(wParam & 0xFFFF);
                nint oldFont = settingsFont;
                settingsFont = Font(14, 400, settingsDpi);
                foreach (nint child in controls.Values)
                    SendMessageW(child, 0x30, (nuint)settingsFont, 1);
                Rect target = *(Rect*)lParam;
                SetWindowPos(hwnd, 0, target.Left, target.Top, target.Right - target.Left,
                    target.Bottom - target.Top, SWP_NOZORDER | SWP_NOACTIVATE);
                LayoutSettings();
                DeleteObject(oldFont);
                return 0;
            }
            if (message == WM_COMMAND)
            {
                int id = (int)(wParam & 0xFFFF), notification = (int)(wParam >> 16);
                if (id == 211 && notification == 0x300) { FilterZones(); return 0; }
                if (id == 201 && notification == 1) { SelectPlace(); return 0; }
                if ((id == 212 && notification == 2) || (id == 214 && notification == 0))
                {
                    int index = Selection(212);
                    if (index >= 0)
                    {
                        TimeZoneInfo zone = filteredZones[index];
                        draft.Add(new(zone.Id, zone.Id));
                        RefreshPlaces(draft.Count - 1);
                        SetFocus(Control(206));
                        SendMessageW(Control(206), 0xB1, 0, -1);
                    }
                    return 0;
                }
                if (notification == 0)
                {
                    int index = Selection(201);
                    switch (id)
                    {
                        case 1: SaveSettings(); break;
                        case 2: CloseSettings(); break;
                        case 202:
                            if (index >= 0) { draft.RemoveAt(index); RefreshPlaces(Math.Min(index, draft.Count - 1)); }
                            break;
                        case 203:
                        case 204:
                            int next = index + (id == 203 ? -1 : 1);
                            if (index >= 0 && next >= 0 && next < draft.Count)
                            {
                                (draft[index], draft[next]) = (draft[next], draft[index]);
                                RefreshPlaces(next);
                            }
                            break;
                        case 207:
                            if (index >= 0)
                            {
                                string label = ControlText(206).Trim();
                                if (label.Length == 0)
                                    MessageBoxW(hwnd, "Enter a place name before renaming.", "World clocks - Settings", 0x30);
                                else
                                {
                                    draft[index] = draft[index] with { Label = label };
                                    RefreshPlaces(index);
                                }
                            }
                            break;
                    }
                }
                return 0;
            }
            return DefWindowProcW(hwnd, message, wParam, lParam);
        }
        catch (Exception ex)
        {
            ReportFatal(ex);
            PostQuitMessage(1);
            return 0;
        }
    }

    private static void LayoutSettings()
    {
        foreach (var pair in controlLayouts)
        {
            var r = pair.Value;
            SetWindowPos(Control(pair.Key), 0, D(r.X), D(r.Y), D(r.Width), D(r.Height), SWP_NOZORDER | SWP_NOACTIVATE);
        }
    }

    private static readonly Dictionary<int, (int X, int Y, int Width, int Height)> controlLayouts = [];
}
