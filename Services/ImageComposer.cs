using DBDPerkBot.Models;
using DBDPerkBot.Services;
using SkiaSharp;

namespace DBDPerkBot;

/// <summary>
/// Малює картинку білду / перків персонажа. Використовує SkiaSharp (MIT):
/// без ліцензійних ключів, працює на Windows і Linux.
/// </summary>
public class ImageComposer
{
    private const int Card = 256;
    private const int Gap = 48;
    private const int Pad = 32;
    private const int Top = 96;
    private const int Bottom = 74;
    private const int IconMax = 224;

    private readonly PerkStore _store;
    private readonly string _missingLog;
    private readonly SKTypeface _typeface;

    public ImageComposer(PerkStore store)
    {
        _store = store;
        _missingLog = Path.Combine(AppContext.BaseDirectory, "missing_icons.txt");

        // Шрифт: assets/Fonts/Impact.ttf, інакше системний Impact, інакше стандартний жирний.
        var localFontPath = Path.Combine(AppContext.BaseDirectory, "assets", "Fonts", "Impact.ttf");
        _typeface = (File.Exists(localFontPath) ? SKTypeface.FromFile(localFontPath) : null)
            ?? SKFontManager.Default.MatchFamily("Impact", SKFontStyle.Bold)
            ?? SKTypeface.FromFamilyName(null, SKFontStyle.Bold)
            ?? SKTypeface.Default;
    }

    public Task<Stream> ComposeAsync(List<Perk> perks, string mode)
        => ComposeCardsAsync(perks, ModeTitles.Get(mode));

    public Task<Stream> ComposeCharacterPerksAsync(string characterName, List<Perk> perks)
        => ComposeCardsAsync(perks, characterName);

    private async Task<Stream> ComposeCardsAsync(List<Perk> perks, string title)
    {
        int cardsWidth = perks.Count * Card + Math.Max(0, perks.Count - 1) * Gap;
        int width = Math.Max(1100, cardsWidth + Pad * 2);
        int height = Top + Card + Bottom;

        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(new SKColor(10, 10, 10));

        DrawTitle(canvas, width, title);
        ApplyVignette(canvas, width, height);

        using var labelFont = new SKFont(_typeface, 22);
        using var labelPaint = new SKPaint { Color = SKColors.White, IsAntialias = true };

        int x = (width - cardsWidth) / 2;
        for (int i = 0; i < perks.Count; i++)
        {
            await DrawPerkCardAsync(canvas, perks[i], x, Top);
            DrawTextTop(canvas, $"{i + 1}. {perks[i].Name}", x + Card / 2f, Top + Card + 12, labelFont, labelPaint);
            x += Card + Gap;
        }

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        var ms = new MemoryStream();
        data.SaveTo(ms);
        ms.Position = 0;
        return ms;
    }

    /// <summary>Малює текст по центру, де y — верх тексту (а не базова лінія).</summary>
    private static void DrawTextTop(SKCanvas canvas, string text, float centerX, float top, SKFont font, SKPaint paint)
        => canvas.DrawText(text, centerX, top - font.Metrics.Ascent, SKTextAlign.Center, font, paint);

    private void DrawTitle(SKCanvas canvas, int width, string text)
    {
        using (var band = new SKPaint { Color = new SKColor(45, 0, 80, 220) })
            canvas.DrawRect(0, 0, width, 60, band);

        using var font = new SKFont(_typeface, 52);
        using var paint = new SKPaint { IsAntialias = true };
        float cx = width / 2f;
        const float top = 5;

        // м'яке світіння
        for (int i = 0; i < 6; i++)
        {
            paint.Color = new SKColor(180, 100, 255, (byte)(90 - i * 12));
            DrawTextTop(canvas, text, cx + i - 2, top + i - 2, font, paint);
        }

        paint.Color = SKColor.Parse("#C77BFF");
        DrawTextTop(canvas, text, cx, top, font, paint);
    }

    private static void ApplyVignette(SKCanvas canvas, int w, int h)
    {
        var center = new SKPoint(w / 2f, h / 2f);
        float maxDist = MathF.Sqrt(center.X * center.X + center.Y * center.Y);

        // Затемнення росте від центру і досягає максимуму на ~70% відстані до кута.
        using var shader = SKShader.CreateRadialGradient(
            center, maxDist / 1.4f,
            new[] { new SKColor(0, 0, 0, 0), new SKColor(0, 0, 0, 140) },
            new[] { 0f, 1f },
            SKShaderTileMode.Clamp);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, w, h, paint);
    }

    private async Task DrawPerkCardAsync(SKCanvas canvas, Perk perk, int x, int y)
    {
        using (var bg = new SKPaint { Color = new SKColor(25, 25, 25) })
            canvas.DrawRect(x, y, Card, Card, bg);

        using var icon = await LoadIconAsync(perk);
        if (icon != null)
        {
            float ratio = Math.Min((float)IconMax / icon.Width, (float)IconMax / icon.Height);
            float newW = icon.Width * ratio;
            float newH = icon.Height * ratio;
            float ox = x + (Card - newW) / 2f;
            float oy = y + (Card - newH) / 2f + 4;

            using var img = SKImage.FromBitmap(icon);
            canvas.DrawImage(img, SKRect.Create(ox, oy, newW, newH),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }
        else
        {
            // заглушка, якщо іконки немає
            float ox = x + (Card - IconMax) / 2f;
            float oy = y + (Card - IconMax) / 2f + 4;
            using var fill = new SKPaint { Color = new SKColor(40, 40, 40) };
            using var border = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Stroke, StrokeWidth = 3 };
            canvas.DrawRect(ox, oy, IconMax, IconMax, fill);
            canvas.DrawRect(ox + 1, oy + 1, IconMax - 2, IconMax - 2, border);
        }

        using var stroke = new SKPaint { Style = SKPaintStyle.Stroke, IsAntialias = true };

        // фіолетове світіння рамки
        stroke.StrokeWidth = 2.5f;
        for (int i = 0; i < 6; i++)
        {
            stroke.Color = new SKColor(180, 80, 255, (byte)(120 - i * 18));
            canvas.DrawRect(x + i, y + i, Card - 2 * i - 1, Card - 2 * i - 1, stroke);
        }

        // золотистий внутрішній контур
        stroke.StrokeWidth = 1.8f;
        for (int i = 0; i < 4; i++)
        {
            stroke.Color = new SKColor(255, 210, 80, (byte)(90 - i * 20));
            int o = i + 2;
            canvas.DrawRect(x + o, y + o, Card - o * 2 - 1, Card - o * 2 - 1, stroke);
        }

        stroke.StrokeWidth = 4;
        stroke.Color = new SKColor(160, 0, 255);
        canvas.DrawRect(x, y, Card - 1, Card - 1, stroke);
    }

    private async Task<SKBitmap?> LoadIconAsync(Perk perk)
    {
        var path = _store.ResolveIcon(perk.IconPath);
        if (path != null && File.Exists(path))
        {
            var bmp = SKBitmap.Decode(path);
            if (bmp != null)
                return bmp;
        }

        try { await File.AppendAllTextAsync(_missingLog, $"{DateTime.Now} | {perk.IconPath} ({perk.Name})\n"); } catch { }
        return null;
    }
}
