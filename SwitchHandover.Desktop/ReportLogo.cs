using SkiaSharp;

namespace SwitchHandover.Desktop;

/// <summary>Turns a picture the user picks into a small PNG for report covers (same way as Network Health Reporter).</summary>
public static class ReportLogo
{
    const int MaxWidth = 440, MaxHeight = 140, MaxSide = 8000;
    const long MaxFileBytes = 20 * 1024 * 1024;

    /// <summary>The logo as PNG, without its transparent margin; null when the file is not a usable picture.</summary>
    public static byte[]? FromFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length <= MaxFileBytes ? Normalize(File.ReadAllBytes(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The logo from the settings file; null when it was changed by hand and is no longer valid.</summary>
    public static byte[]? FromText(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64)) return null;
        try { return Normalize(Convert.FromBase64String(base64)); }
        catch (FormatException) { return null; }
    }

    public static byte[]? Normalize(byte[] raw)
    {
        using var data = SKData.CreateCopy(raw);
        using (var codec = SKCodec.Create(data))
            if (codec is null || codec.Info.Width is < 1 or > MaxSide || codec.Info.Height is < 1 or > MaxSide) return null;
        using var picture = Decode(data);
        if (picture is null || VisiblePart(picture) is not { } part) return null;
        double scale = Math.Min(1, Math.Min((double)MaxWidth / part.Width, (double)MaxHeight / part.Height));
        var size = new SKImageInfo(Math.Max(1, (int)Math.Round(part.Width * scale)), Math.Max(1, (int)Math.Round(part.Height * scale)), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(size);
        if (surface is null) return null;
        using var paint = new SKPaint { IsAntialias = true, FilterQuality = SKFilterQuality.High };
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.DrawBitmap(picture, part, new SKRect(0, 0, size.Width, size.Height), paint);
        using var image = surface.Snapshot();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png?.ToArray();
    }

    /// <summary>The whole picture; null when the file is cut off or damaged.</summary>
    static SKBitmap? Decode(SKData data)
    {
        using var codec = SKCodec.Create(data);
        var picture = new SKBitmap(new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        if (codec.GetPixels(picture.Info, picture.GetPixels()) == SKCodecResult.Success) return picture;
        picture.Dispose();
        return null;
    }

    /// <summary>The picture without fully transparent edges; null when nothing is visible.</summary>
    static SKRectI? VisiblePart(SKBitmap picture)
    {
        var pixels = picture.Pixels;
        int left = picture.Width, top = picture.Height, right = -1, bottom = -1;
        for (int y = 0, i = 0; y < picture.Height; y++)
            for (int x = 0; x < picture.Width; x++, i++)
            {
                if (pixels[i].Alpha <= 10) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = y;
            }
        return right < 0 ? null : new SKRectI(left, top, right + 1, bottom + 1);
    }
}
