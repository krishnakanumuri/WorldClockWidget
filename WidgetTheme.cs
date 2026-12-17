namespace WindowsTimeWidget;

internal readonly record struct WidgetTheme(
    uint Background, uint Clock, uint Place, uint Date, uint TimeZone, uint Heading, uint Divider, bool Glass)
{
    internal static readonly string[] Names = ["Glass", "Midnight", "Ocean", "Forest", "Light"];

    internal static WidgetTheme For(string name) => name switch
    {
        "Glass" => new(Rgb(19, 25, 36), Rgb(236, 242, 250), Rgb(236, 242, 250),
            Rgb(149, 166, 188), Rgb(104, 210, 192), Rgb(104, 210, 192), Rgb(42, 53, 69), true),
        "Midnight" => new(Rgb(18, 20, 30), Rgb(245, 247, 255), Rgb(207, 218, 238),
            Rgb(141, 160, 184), Rgb(167, 139, 250), Rgb(192, 167, 255), Rgb(49, 48, 70), false),
        "Ocean" => new(Rgb(9, 34, 48), Rgb(230, 248, 255), Rgb(183, 232, 250),
            Rgb(134, 185, 206), Rgb(82, 211, 223), Rgb(104, 223, 246), Rgb(34, 77, 96), false),
        "Forest" => new(Rgb(17, 35, 29), Rgb(239, 250, 241), Rgb(201, 236, 214),
            Rgb(149, 185, 164), Rgb(136, 215, 165), Rgb(164, 230, 183), Rgb(44, 62, 53), false),
        "Light" => new(Rgb(245, 247, 251), Rgb(25, 35, 50), Rgb(35, 50, 70),
            Rgb(91, 106, 126), Rgb(22, 119, 102), Rgb(21, 98, 151), Rgb(217, 225, 233), false),
        _ => throw new ArgumentException("Unknown widget theme.", nameof(name))
    };

    private static uint Rgb(byte r, byte g, byte b) => (uint)(r | g << 8 | b << 16);
}
