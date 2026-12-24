using SkiaSharp;

namespace TurkceYama.Gorsel;

/// <summary>PNG/JPG/WebP/BMP dosyalarını düz RGBA'ya çözer ve aynı biçimde geri yazar.</summary>
public static class ResimDosyasi
{
    public static (int, int)? Olcu(byte[] v) { using var d = SKData.CreateCopy(v); using var c = SKCodec.Create(d); return c == null ? null : (c.Info.Width, c.Info.Height); }
    public static byte[] Coz(byte[] v)
    {
        using var d = SKData.CreateCopy(v); using var c = SKCodec.Create(d) ?? throw new InvalidDataException("resim okunamadı");
        var i = new SKImageInfo(c.Info.Width, c.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul); using var b = new SKBitmap(i);
        var r = c.GetPixels(i, b.GetPixels()); if (r is not (SKCodecResult.Success or SKCodecResult.IncompleteInput)) throw new InvalidDataException("resim çözülemedi: " + r);
        return b.GetPixelSpan().ToArray();
    }
    public static SKBitmap Bitmap(byte[] rgba, int en, int boy)
    {
        var b = new SKBitmap(new SKImageInfo(en, boy, SKColorType.Rgba8888, SKAlphaType.Unpremul)); System.Runtime.InteropServices.Marshal.Copy(rgba, 0, b.GetPixels(), en * boy * 4); return b;
    }
    public static byte[] Kodla(byte[] rgba, int en, int boy, string uzanti)
    {
        using var b = Bitmap(rgba, en, boy); using var p = b.PeekPixels(); uzanti = uzanti.TrimStart('.').ToLowerInvariant();
        using var d = uzanti switch { "jpg" or "jpeg" => p.Encode(SKEncodedImageFormat.Jpeg, 95), "webp" => p.Encode(new SKWebpEncoderOptions(SKWebpEncoderCompression.Lossless, 60)), "bmp" => null, _ => p.Encode(SKEncodedImageFormat.Png, 100) };
        return d != null ? d.ToArray() : Bmp(rgba, en, boy);
    }
    static byte[] Bmp(byte[] v, int en, int boy)
    {
        var m = new MemoryStream(); var w = new BinaryWriter(m); int satir = en * 4; w.Write((byte)'B'); w.Write((byte)'M'); w.Write(54 + satir * boy); w.Write(0); w.Write(54); w.Write(40); w.Write(en); w.Write(boy); w.Write((short)1); w.Write((short)32); w.Write(0); w.Write(satir * boy); w.Write(2835); w.Write(2835); w.Write(0); w.Write(0);
        for (int y = boy - 1; y >= 0; y--) for (int x = 0; x < en; x++) { int o = (y * en + x) * 4; w.Write(v[o + 2]); w.Write(v[o + 1]); w.Write(v[o]); w.Write(v[o + 3]); }
        return m.ToArray();
    }
}
