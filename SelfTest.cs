using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace WindowsTimeWidget;

internal static class SelfTest
{
    internal static int Run()
    {
        try
        {
            Assert(Marshal.SizeOf<Native.NotifyIconData>() == 976,
                "notification icon data matches the 64-bit Windows structure size");
            nint clockIcon = Program.CreateClockIcon();
            Assert(Native.DestroyIcon(clockIcon) != 0, "custom clock icon can be created and released");
            TestDesktopWindowOrder();
            DateTime sample = new(2026, 12, 17, 15, 4, 9);
            Assert(sample.ToString("HH:mm:ss", CultureInfo.InvariantCulture) == "15:04:09", "24-hour format");
            Assert(sample.ToString("hh:mm:ss tt", CultureInfo.InvariantCulture) == "03:04:09 PM", "12-hour format");
            WidgetSettings.ValidateFormat("HH:mm:ss");
            WidgetSettings.ValidateFormat("hh:mm:ss tt");
            WidgetSettings.ValidateFormat("ddd H:mm:ss");
            MustReject(() => WidgetSettings.ValidateFormat("%"), "invalid custom format");
            MustReject(() => WidgetSettings.ValidateFormat(""), "empty custom format");
            MustReject(() => new WidgetSettings().Validate(), "empty places");
            MustReject(() => new WidgetSettings { Places = [new("", "UTC")] }.Validate(), "empty label");
            MustReject(() => new WidgetSettings { Places = [new("Broken", "not-a-zone")] }.Validate(), "unknown zone");
            foreach ((int time, int place, int details) in new[]
            {
                (9, 13, 10), (73, 13, 10), (23, 7, 10), (23, 49, 10), (23, 13, 7), (23, 13, 33)
            })
            {
                WidgetSettings invalid = WidgetSettings.Defaults();
                invalid.TimeFontSize = time;
                invalid.PlaceFontSize = place;
                invalid.DetailsFontSize = details;
                MustReject(invalid.Validate, "out-of-range font size");
            }
            WidgetSettings invalidLayout = WidgetSettings.Defaults();
            invalidLayout.Layout = "Diagonal";
            MustReject(invalidLayout.Validate, "unknown layout");
            Assert(WidgetTheme.Names.Length == 5, "exactly five built-in themes");
            foreach (string name in WidgetTheme.Names)
            {
                WidgetSettings themed = WidgetSettings.Defaults();
                themed.Theme = name;
                themed.Validate();
                _ = WidgetTheme.For(name);
                WidgetSettings copy = JsonSerializer.Deserialize(
                    JsonSerializer.Serialize(themed, SettingsJsonContext.Default.WidgetSettings),
                    SettingsJsonContext.Default.WidgetSettings)
                    ?? throw new InvalidOperationException("Theme settings returned null.");
                Assert(copy.Theme == name, "theme persists with settings");
            }
            WidgetSettings invalidTheme = WidgetSettings.Defaults();
            invalidTheme.Theme = "Unknown";
            MustReject(invalidTheme.Validate, "unknown theme");
            WidgetSettings singlePlace = new()
            {
                Places = [new("India", "India Standard Time")],
                Layout = "Horizontal"
            };
            singlePlace.FitToLayout(72);
            singlePlace.Validate();
            Assert(singlePlace.Width >= 240 && singlePlace.Height >= 72 + singlePlace.CardHeight,
                "one-place horizontal layout can be saved and fits its card");
            singlePlace.FitToLayout(72, 106);
            singlePlace.Validate();
            Assert(singlePlace.Width >= 240, "measured narrow horizontal card remains saveable");
            WidgetSettings legacy = JsonSerializer.Deserialize(
                """{"Places":[{"Label":"India","TimeZoneId":"India Standard Time"}],"TimeFormat":"HH:mm:ss"}""",
                SettingsJsonContext.Default.WidgetSettings)
                ?? throw new InvalidOperationException("Legacy settings returned null.");
            legacy.Validate();
            Assert(legacy.Layout == "Vertical" && legacy.TimeFontSize == 23 &&
                legacy.PlaceFontSize == 13 && legacy.DetailsFontSize == 10 && legacy.Theme == "Glass" &&
                !legacy.RunAtStartup && !legacy.KeepVisibleOnShowDesktop,
                "legacy settings retain compact glass appearance and default minimize behavior");

            var zones = TimeZoneInfo.GetSystemTimeZones();
            using RegistryKey key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Time Zones")
                ?? throw new InvalidOperationException("Windows time zone registry key missing.");
            string[] installed = key.GetSubKeyNames();
            Assert(installed.Length == zones.Count, "every Windows time zone is listed");
            foreach (string id in installed)
                Assert(zones.Any(zone => zone.Id == id), $"Windows time zone {id}");

            DateTime utc = new(2026, 12, 17, 0, 0, 0, DateTimeKind.Utc);
            Assert(TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById("India Standard Time"))
                == new DateTime(2026, 12, 17, 5, 30, 0), "half-hour offset");
            Assert(TimeZoneInfo.ConvertTimeFromUtc(utc, TimeZoneInfo.FindSystemTimeZoneById("Nepal Standard Time"))
                == new DateTime(2026, 12, 17, 5, 45, 0), "quarter-hour offset");
            TimeZoneInfo eastern = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
            DateTime before = new(2026, 11, 1, 5, 30, 0, DateTimeKind.Utc);
            DateTime after = before.AddHours(1);
            Assert(TimeZoneInfo.ConvertTimeFromUtc(before, eastern).Hour == 1 &&
                TimeZoneInfo.ConvertTimeFromUtc(after, eastern).Hour == 1, "DST repeated hour");
            Assert(eastern.GetUtcOffset(before) == TimeSpan.FromHours(-4) &&
                eastern.GetUtcOffset(after) == TimeSpan.FromHours(-5), "DST offsets use UTC instant");
            DateTime spring = new(2026, 3, 8, 6, 59, 59, DateTimeKind.Utc);
            Assert(TimeZoneInfo.ConvertTimeFromUtc(spring, eastern).Hour == 1 &&
                TimeZoneInfo.ConvertTimeFromUtc(spring.AddSeconds(1), eastern).Hour == 3, "DST spring gap");
            TimeZoneInfo india = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
            Assert(TimeZoneInfo.ConvertTimeFromUtc(new(2026, 12, 17, 23, 0, 0, DateTimeKind.Utc), india).Day == 18,
                "date rollover");

            WidgetSettings settings = WidgetSettings.Defaults();
            settings.Places.Add(new("Custom label \u65e5\u672c", "Tokyo Standard Time"));
            settings.TimeFormat = "hh:mm:ss tt";
            settings.AlwaysOnTop = true;
            settings.X = -800;
            settings.Y = 120;
            settings.Width = 421 * 96.0 / 144;
            settings.Height = 481 * 96.0 / 144;
            settings.TimeFontSize = 32;
            settings.PlaceFontSize = 16;
            settings.DetailsFontSize = 12;
            settings.Layout = "Horizontal";
            settings.RunAtStartup = true;
            settings.KeepVisibleOnShowDesktop = true;
            string json = JsonSerializer.Serialize(settings, SettingsJsonContext.Default.WidgetSettings);
            WidgetSettings restored = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.WidgetSettings)
                ?? throw new InvalidOperationException("Settings roundtrip returned null.");
            restored.Validate();
            Assert(restored.Places.SequenceEqual(settings.Places) && restored.TimeFormat == settings.TimeFormat &&
                restored.AlwaysOnTop && restored.X == -800 && restored.Y == 120 &&
                Math.Round(restored.Width * 144 / 96) == 421 && Math.Round(restored.Height * 144 / 96) == 481,
                "settings roundtrip preserves names, order, format, topmost, dimensions and negative monitor coordinates");
            Assert(restored.IsHorizontal && restored.TimeFontSize == 32 &&
                restored.PlaceFontSize == 16 && restored.DetailsFontSize == 12 &&
                restored.RunAtStartup && restored.KeepVisibleOnShowDesktop,
                "settings roundtrip preserves layout, font sizes, startup and Show Desktop preferences");
            Console.WriteLine($"PASS: formats, validation, all {zones.Count} Windows zones, fractional offsets, DST, dates, settings, fonts, layouts, five themes.");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FAIL: {ex}");
            return 1;
        }
    }

    private static void TestDesktopWindowOrder()
    {
        nint taskbar = 0, desktop = 0, widget = 0;
        const uint flags = Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER;
        try
        {
            taskbar = Native.CreateWindowExW(0x80, "Static", "", Native.WS_POPUP, 0, 0, 1, 1, 0, 0, 0, 0);
            desktop = Native.CreateWindowExW(0x80, "Static", "", Native.WS_POPUP, 0, 0, 1, 1, 0, 0, 0, 0);
            widget = Native.CreateWindowExW(0x80, "Static", "", Native.WS_POPUP, 0, 0, 1, 1, 0, 0, 0, 0);
            Assert(taskbar != 0 && desktop != 0 && widget != 0, "create desktop ordering test windows");
            Assert(Native.SetWindowPos(desktop, taskbar, 0, 0, 0, 0, flags) != 0 &&
                Native.SetWindowPos(widget, desktop, 0, 0, 0, 0, flags) != 0,
                "arrange desktop ordering test windows");
            Program.PlaceAboveDesktop(widget, desktop);
            Assert(Native.GetWindow(desktop, Native.GW_HWNDPREV) == widget &&
                Native.GetWindow(widget, Native.GW_HWNDPREV) == taskbar &&
                (Native.GetWindowLongPtrW(widget, Native.GWL_EXSTYLE).ToInt64() & Native.WS_EX_TOPMOST) == 0,
                "widget moves immediately above desktop but stays below taskbar and non-topmost");
            Program.PlaceAboveDesktop(widget, desktop);
            Assert(Native.GetWindow(desktop, Native.GW_HWNDPREV) == widget &&
                Native.GetWindow(widget, Native.GW_HWNDPREV) == taskbar,
                "repeated desktop notifications do not reorder the widget");

            Assert(Native.SetWindowPos(desktop, (nint)(-1), 0, 0, 0, 0, flags) != 0,
                "make test desktop topmost");
            Program.PlaceAboveDesktop(widget, desktop);
            Assert((Native.GetWindowLongPtrW(widget, Native.GWL_EXSTYLE).ToInt64() & Native.WS_EX_TOPMOST) == 0,
                "topmost desktop does not promote a non-topmost widget");
        }
        finally
        {
            if (widget != 0) Native.DestroyWindow(widget);
            if (desktop != 0) Native.DestroyWindow(desktop);
            if (taskbar != 0) Native.DestroyWindow(taskbar);
        }
    }

    private static void Assert(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException(name);
    }

    private static void MustReject(Action action, string name)
    {
        try { action(); }
        catch (Exception ex) when (ex is FormatException or IOException or InvalidDataException or ArgumentException or TimeZoneNotFoundException)
        {
            return;
        }
        throw new InvalidOperationException($"Expected rejection: {name}");
    }
}
