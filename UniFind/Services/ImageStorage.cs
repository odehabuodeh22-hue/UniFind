using SkiaSharp;

namespace UniFind.Services;

public sealed class ImageStorage
{
    public const int MaxBytes = 5 * 1024 * 1024;
    private const long MaxPixels = 50_000_000;
    private const int MaxSide = 1280;

    public async Task<string> SaveAsync(Stream input, string uploadsFolder, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (!input.CanRead) throw new InvalidDataException("تعذّر قراءة ملف الصورة.");

        // Stop as soon as the limit is crossed. CopyToAsync followed by a size check
        // allowed an oversized request to consume unbounded memory before rejection.
        using var ms = new MemoryStream(Math.Min(MaxBytes, 64 * 1024));
        var buffer = new byte[64 * 1024];
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, MaxBytes - ms.Length + 1)), ct)) > 0)
        {
            if (ms.Length + read > MaxBytes)
                throw new InvalidDataException("حجم الصورة غير مقبول (الحد 5MB).");
            await ms.WriteAsync(buffer.AsMemory(0, read), ct);
        }

        if (ms.Length == 0) throw new InvalidDataException("ملف الصورة فارغ.");
        var bytes = ms.ToArray();
        if (!HasImageMagicBytes(bytes)) throw new InvalidDataException("الملف ليس صورة صالحة.");

        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data) ?? throw new InvalidDataException("تعذّر قراءة الصورة.");
        if (codec.Info.Width <= 0 || codec.Info.Height <= 0 ||
            (long)codec.Info.Width * codec.Info.Height > MaxPixels)
            throw new InvalidDataException("أبعاد الصورة كبيرة جداً.");

        using var bitmap = SKBitmap.Decode(codec) ?? throw new InvalidDataException("تعذّر قراءة الصورة.");
        using var source = SKImage.FromBitmap(bitmap);

        var origin = codec.EncodedOrigin;
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
                          or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        int width = swap ? bitmap.Height : bitmap.Width;
        int height = swap ? bitmap.Width : bitmap.Height;
        var scale = Math.Min(1f, MaxSide / (float)Math.Max(width, height));

        using var surface = SKSurface.Create(new SKImageInfo(
            Math.Max(1, (int)Math.Round(width * scale)),
            Math.Max(1, (int)Math.Round(height * scale))))
            ?? throw new InvalidDataException("تعذّر معالجة الصورة.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Scale(scale);
        canvas.Concat(OrientationMatrix(origin, bitmap.Width, bitmap.Height));
        canvas.DrawImage(source, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

        using var result = surface.Snapshot();
        using var jpeg = result.Encode(SKEncodedImageFormat.Jpeg, 85)
            ?? throw new InvalidDataException("تعذّر تحويل الصورة.");

        Directory.CreateDirectory(uploadsFolder);
        var fileName = $"{Guid.NewGuid():N}.jpg";
        var destination = Path.Combine(uploadsFolder, fileName);
        var temporary = destination + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, jpeg.ToArray(), ct);
            File.Move(temporary, destination);
            return fileName;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static SKMatrix OrientationMatrix(SKEncodedOrigin origin, int w, int h) => origin switch
    {
        SKEncodedOrigin.TopRight    => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.BottomLeft  => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.LeftTop     => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop    => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
        SKEncodedOrigin.LeftBottom  => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
        _ => SKMatrix.Identity
    };

    public void Delete(string? relativePath, string uploadsFolder)
    {
        if (string.IsNullOrWhiteSpace(relativePath) ||
            !relativePath.StartsWith("/upload/", StringComparison.Ordinal)) return;

        var fileName = relativePath["/upload/".Length..];
        if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName)) return;

        var root = Path.GetFullPath(uploadsFolder);
        var candidate = Path.GetFullPath(Path.Combine(root, fileName));
        if (!candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !string.Equals(candidate, root, StringComparison.Ordinal)) return;
        if (File.Exists(candidate)) File.Delete(candidate);
    }

    private static bool HasImageMagicBytes(byte[] b)
    {
        if (b.Length < 12) return false;
        var jpeg = b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF;
        var png = b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47;
        var webp = b[0] == 0x52 && b[1] == 0x49 && b[2] == 0x46 && b[3] == 0x46 &&
                   b[8] == 0x57 && b[9] == 0x45 && b[10] == 0x42 && b[11] == 0x50;
        return jpeg || png || webp;
    }
}
