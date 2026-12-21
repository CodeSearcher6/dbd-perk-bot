using SkiaSharp;

namespace DBDPerkBot.Utils;

/// <summary>Єдина персиково-помаранчева палітра для ембедів і картинок.</summary>
public static class BotStyle
{
    // Ембеди Discord
    public static readonly Discord.Color Embed = new(0xFF, 0x8A, 0x4C);

    // Картинки
    public static readonly SKColor BgTop = new(0x24, 0x15, 0x0F);
    public static readonly SKColor BgBottom = new(0x0F, 0x09, 0x07);
    public static readonly SKColor Peach = new(0xFF, 0xC8, 0xA2);
    public static readonly SKColor PeachLight = new(0xFF, 0xE6, 0xD3);
    public static readonly SKColor Orange = new(0xFF, 0x8A, 0x4C);
    public static readonly SKColor OrangeDeep = new(0xF2, 0x5C, 0x1F);
    public static readonly SKColor CardFill = new(0x2B, 0x1A, 0x12);
    public static readonly SKColor CardFillDark = new(0x1A, 0x10, 0x0B);
    public static readonly SKColor Ink = new(0x2A, 0x12, 0x06);

    /// <summary>Текстова смужка прогресу для ембедів: ▰▰▰▱▱</summary>
    public static string ProgressBar(int value, int total, int width = 12)
    {
        if (total <= 0) return new string('▱', width);
        int filled = (int)Math.Floor((double)value / total * width); // повна лише на 100%
        filled = Math.Clamp(filled, 0, width);
        return new string('▰', filled) + new string('▱', width - filled);
    }
}
