using DBDPerkBot.Models;
using DBDPerkBot.Services;
using DBDPerkBot.Utils;
using SkiaSharp;

namespace DBDPerkBot;

/// <summary>
/// Малює картинку білду / перків персонажа в персиково-помаранчевому стилі.
/// SkiaSharp (MIT): без ліцензійних ключів, працює на Windows і Linux.
/// Шрифт Montserrat (SIL OFL) лежить в assets/Fonts.
/// </summary>
public class ImageComposer
{
    private const int Card = 240;
    private const int Gap = 44;
    private const int Pad = 48;
    private const int Top = 112;
    private const int Bottom = 84;
    private const int IconMax = 200;
    private const float Radius = 26;

    private readonly PerkStore _store;
    private readonly string _missingLog;
    private readonly SKTypeface _titleFace;
    private readonly SKTypeface _labelFace;

    public ImageComposer(PerkStore store)
    {
        _store = store;
        _missingLog = Path.Combine(AppContext.BaseDirectory, "missing_icons.txt");

        var fonts = Path.Combine(AppContext.BaseDirectory, "assets", "Fonts");
        _titleFace = LoadFont(Path.Combine(fonts, "Montserrat-ExtraBold.ttf"), SKFontStyle.Bold);
        _labelFace = LoadFont(Path.Combine(fonts, "Montserrat-Bold.ttf"), SKFontStyle.Bold);
    }

    // Читаємо шрифт у пам'ять: SKTypeface.FromFile тримає файл відкритим, поки бот працює, і нова збірка не може його замінити
    private static SKTypeface LoadFont(string path, SKFontStyle fallbackStyle)
        => (File.Exists(path) ? SKTypeface.FromData(SKData.CreateCopy(File.ReadAllBytes(path))) : null)
           ?? SKTypeface.FromFamilyName("Segoe UI", fallbackStyle)
           ?? SKTypeface.Default;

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

        DrawBackground(canvas, width, height);
        DrawTitle(canvas, width, title);

        int x = (width - cardsWidth) / 2;
        for (int i = 0; i < perks.Count; i++)
        {
            await DrawPerkCardAsync(canvas, perks[i], i + 1, x, Top);
            DrawLabel(canvas, perks[i].Name, x + Card / 2f, Top + Card + 22, Card + Gap - 12);
            x += Card + Gap;
        }

        DrawWatermark(canvas, width, height);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);

        var ms = new MemoryStream();
        data.SaveTo(ms);
        ms.Position = 0;
        return ms;
    }

    // ---------- Фон і заголовок ----------

    private static void DrawBackground(SKCanvas canvas, int w, int h)
    {
        using (var bg = new SKPaint())
        {
            bg.Shader = SKShader.CreateLinearGradient(
                new SKPoint(0, 0), new SKPoint(0, h),
                new[] { BotStyle.BgTop, BotStyle.BgBottom }, null, SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 0, w, h, bg);
        }

        // тепле світіння за картками
        using var glow = new SKPaint();
        glow.Shader = SKShader.CreateRadialGradient(
            new SKPoint(w / 2f, Top + Card / 2f), w * 0.55f,
            new[] { BotStyle.Orange.WithAlpha(46), BotStyle.Orange.WithAlpha(0) }, null, SKShaderTileMode.Clamp);
        canvas.DrawRect(0, 0, w, h, glow);
    }

    private void DrawTitle(SKCanvas canvas, int width, string text)
    {
        text = text.Replace('_', ' ').ToUpperInvariant();

        using var font = new SKFont(_titleFace, 44) { Subpixel = true };
        FitFont(font, text, width - Pad * 2, 28);

        float textWidth = font.MeasureText(text);
        float cx = width / 2f;
        float baseline = 64;

        // м'яка тінь-світіння
        using (var shadow = new SKPaint { IsAntialias = true, Color = BotStyle.OrangeDeep.WithAlpha(150) })
        {
            shadow.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 8);
            canvas.DrawText(text, cx, baseline + 2, SKTextAlign.Center, font, shadow);
        }

        using (var fill = new SKPaint { IsAntialias = true })
        {
            fill.Shader = SKShader.CreateLinearGradient(
                new SKPoint(cx - textWidth / 2, 0), new SKPoint(cx + textWidth / 2, 0),
                new[] { BotStyle.PeachLight, BotStyle.Peach, BotStyle.Orange }, new[] { 0f, 0.45f, 1f },
                SKShaderTileMode.Clamp);
            canvas.DrawText(text, cx, baseline, SKTextAlign.Center, font, fill);
        }

        // акцентна лінія під заголовком
        using var accent = new SKPaint { IsAntialias = true };
        accent.Shader = SKShader.CreateLinearGradient(
            new SKPoint(cx - 60, 0), new SKPoint(cx + 60, 0),
            new[] { BotStyle.Peach, BotStyle.OrangeDeep }, null, SKShaderTileMode.Clamp);
        canvas.DrawRoundRect(SKRect.Create(cx - 60, baseline + 16, 120, 5), 2.5f, 2.5f, accent);
    }

    // ---------- Картка перка ----------

    private async Task DrawPerkCardAsync(SKCanvas canvas, Perk perk, int number, int x, int y)
    {
        var rect = SKRect.Create(x, y, Card, Card);
        var rrect = new SKRoundRect(rect, Radius);

        // світіння під карткою
        using (var glow = new SKPaint { IsAntialias = true, Color = BotStyle.Orange.WithAlpha(90) })
        {
            glow.MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 14);
            canvas.DrawRoundRect(rrect, glow);
        }

        using (var fill = new SKPaint { IsAntialias = true })
        {
            fill.Shader = SKShader.CreateLinearGradient(
                new SKPoint(x, y), new SKPoint(x, y + Card),
                new[] { BotStyle.CardFill, BotStyle.CardFillDark }, null, SKShaderTileMode.Clamp);
            canvas.DrawRoundRect(rrect, fill);
        }

        using var icon = await LoadIconAsync(perk);
        if (icon != null)
        {
            float ratio = Math.Min((float)IconMax / icon.Width, (float)IconMax / icon.Height);
            float newW = icon.Width * ratio;
            float newH = icon.Height * ratio;
            using var img = SKImage.FromBitmap(icon);
            canvas.DrawImage(img, SKRect.Create(x + (Card - newW) / 2f, y + (Card - newH) / 2f, newW, newH),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }
        else
        {
            using var q = new SKFont(_titleFace, 96);
            using var qp = new SKPaint { IsAntialias = true, Color = BotStyle.Peach.WithAlpha(110) };
            canvas.DrawText("?", x + Card / 2f, y + Card / 2f + 34, SKTextAlign.Center, q, qp);
        }

        // градієнтна рамка
        using (var border = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3.5f })
        {
            border.Shader = SKShader.CreateLinearGradient(
                new SKPoint(x, y), new SKPoint(x + Card, y + Card),
                new[] { BotStyle.PeachLight, BotStyle.Orange, BotStyle.OrangeDeep }, new[] { 0f, 0.5f, 1f },
                SKShaderTileMode.Clamp);
            var inset = new SKRoundRect(SKRect.Inflate(rect, -1.75f, -1.75f), Radius - 1.75f);
            canvas.DrawRoundRect(inset, border);
        }

        DrawNumberBadge(canvas, number, x + 26, y + 26);
    }

    private void DrawNumberBadge(SKCanvas canvas, int number, float cx, float cy)
    {
        const float r = 17;
        using (var fill = new SKPaint { IsAntialias = true })
        {
            fill.Shader = SKShader.CreateLinearGradient(
                new SKPoint(cx - r, cy - r), new SKPoint(cx + r, cy + r),
                new[] { BotStyle.Peach, BotStyle.Orange }, null, SKShaderTileMode.Clamp);
            canvas.DrawCircle(cx, cy, r, fill);
        }

        using var font = new SKFont(_titleFace, 18);
        using var ink = new SKPaint { IsAntialias = true, Color = BotStyle.Ink };
        var m = font.Metrics;
        canvas.DrawText(number.ToString(), cx, cy - (m.Ascent + m.Descent) / 2, SKTextAlign.Center, font, ink);
    }

    private void DrawLabel(SKCanvas canvas, string text, float cx, float top, float maxWidth)
    {
        using var font = new SKFont(_labelFace, 21) { Subpixel = true };
        FitFont(font, text, maxWidth, 13);
        using var paint = new SKPaint { IsAntialias = true, Color = BotStyle.PeachLight };
        canvas.DrawText(text, cx, top - font.Metrics.Ascent, SKTextAlign.Center, font, paint);
    }

    private void DrawWatermark(SKCanvas canvas, int w, int h)
    {
        using var font = new SKFont(_labelFace, 13);
        using var paint = new SKPaint { IsAntialias = true, Color = BotStyle.Peach.WithAlpha(90) };
        canvas.DrawText("ADA BONG", w - 18, h - 14, SKTextAlign.Right, font, paint);
    }

    /// <summary>Зменшує шрифт, поки текст не влізе в ширину.</summary>
    private static void FitFont(SKFont font, string text, float maxWidth, float minSize)
    {
        while (font.Size > minSize && font.MeasureText(text) > maxWidth)
            font.Size -= 1;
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
