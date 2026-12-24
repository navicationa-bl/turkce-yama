using BCnEncoder.Encoder;
using BCnEncoder.Shared;

namespace TurkceYama.Gorsel;

/// <summary>
/// Oyun dokularının biçimleri. Değişen doku orijinal biçiminde ve mipmap'leriyle geri yazılır; blok sıkıştırmalı dokularda yalnız
/// DEĞİŞEN 4×4 bloklar yeniden kodlanır, resmin geri kalanı bayt bayt aynı kalır (kalite kaybı olmaz, büyük atlaslar saniyeler sürmez).
/// Numaralar Unity'nin TextureFormat değerleridir; diğer motorlar kendi biçimlerini bunlara eşler.
/// </summary>
public static class Doku
{
    public const int Alpha8 = 1, ARGB4444 = 2, RGB24 = 3, RGBA32 = 4, ARGB32 = 5, RGB565 = 7, DXT1 = 10, DXT3 = 11, DXT5 = 12, RGBA4444 = 13, BGRA32 = 14, BC7 = 25, BC4 = 26, BC5 = 27, DXT1C = 28, DXT5C = 29, RG16 = 62, R8 = 63;
    static int Blok(int f) => f switch { DXT1 or BC4 => 8, DXT3 or DXT5 or BC7 or BC5 => 16, _ => 0 };
    static int Piksel(int f) => f switch { Alpha8 or R8 => 1, ARGB4444 or RGB565 or RGBA4444 or RG16 => 2, RGB24 => 3, RGBA32 or ARGB32 or BGRA32 => 4, _ => 0 };
    /// <summary>Bu biçimde geri yazılabilir mi; değilse RGBA32'ye çevrilir.</summary>
    public static bool Yazilabilir(int f) => Blok(f) > 0 || Piksel(f) > 0;
    public static long Boy(int f, int g, int y) => Blok(f) is int b and > 0 ? (long)((g + 3) / 4) * ((y + 3) / 4) * b : (long)g * y * Piksel(f);

    /// <summary>İlk düzeyi RGBA'ya çözer (satır sırası dosyadaki gibi kalır). Çözülemezse null.</summary>
    public static byte[] Coz(byte[] v, int f, int g, int y)
    {
        var r = new byte[g * y * 4]; int n = g * y;
        switch (f)
        {
            case Alpha8: if (v.Length < n) return null; for (int i = 0; i < n; i++) { r[i * 4] = r[i * 4 + 1] = r[i * 4 + 2] = 255; r[i * 4 + 3] = v[i]; } return r;
            case R8: if (v.Length < n) return null; for (int i = 0; i < n; i++) { r[i * 4] = r[i * 4 + 1] = r[i * 4 + 2] = v[i]; r[i * 4 + 3] = 255; } return r;
            case RGBA32: if (v.Length < n * 4) return null; Buffer.BlockCopy(v, 0, r, 0, n * 4); return r;
            case BGRA32: if (v.Length < n * 4) return null; for (int i = 0; i < n * 4; i += 4) { r[i] = v[i + 2]; r[i + 1] = v[i + 1]; r[i + 2] = v[i]; r[i + 3] = v[i + 3]; } return r;
            case ARGB32: if (v.Length < n * 4) return null; for (int i = 0; i < n * 4; i += 4) { r[i] = v[i + 1]; r[i + 1] = v[i + 2]; r[i + 2] = v[i + 3]; r[i + 3] = v[i]; } return r;
            case RGB24: if (v.Length < n * 3) return null; for (int i = 0; i < n; i++) { r[i * 4] = v[i * 3]; r[i * 4 + 1] = v[i * 3 + 1]; r[i * 4 + 2] = v[i * 3 + 2]; r[i * 4 + 3] = 255; } return r;
        }
        try
        {
            var c = AssetsTools.NET.Texture.TextureFile.DecodeManagedData(v, (AssetsTools.NET.Texture.TextureFormat)f, g, y, true); if (c == null || c.Length < n * 4) return null;
            for (int i = 0; i < n * 4; i += 4) (c[i], c[i + 2]) = (c[i + 2], c[i]); return c.Length == n * 4 ? c : c[..(n * 4)];
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or NotSupportedException or OverflowException) { return null; }
    }

    /// <summary>Satırları ters çevirir (Unity dokuları alttan üste saklar).</summary>
    public static byte[] Ters(byte[] r, int g, int y) { var t = new byte[r.Length]; int s = r.Length / y; for (int i = 0; i < y; i++) Buffer.BlockCopy(r, i * s, t, (y - 1 - i) * s, s); return t; }

    /// <summary>Yarı boya indirir; saydam piksellerin rengi kenarlara bulaşmaz.</summary>
    public static byte[] Yarila(byte[] r, int g, int y, out int yg, out int yy)
    {
        yg = Math.Max(1, g / 2); yy = Math.Max(1, y / 2); var t = new byte[yg * yy * 4];
        for (int j = 0; j < yy; j++)
            for (int i = 0; i < yg; i++)
            {
                int a = 0, kr = 0, kg = 0, kb = 0, d = 0, dr = 0, dg = 0, db = 0;
                for (int q = 0; q < 2; q++) for (int p = 0; p < 2; p++) { int o = (Math.Min(y - 1, j * 2 + q) * g + Math.Min(g - 1, i * 2 + p)) * 4, al = r[o + 3]; a += al; kr += r[o] * al; kg += r[o + 1] * al; kb += r[o + 2] * al; dr += r[o]; dg += r[o + 1]; db += r[o + 2]; d++; }
                int h = (j * yg + i) * 4; if (a > 0) { t[h] = (byte)(kr / a); t[h + 1] = (byte)(kg / a); t[h + 2] = (byte)(kb / a); } else { t[h] = (byte)(dr / d); t[h + 1] = (byte)(dg / d); t[h + 2] = (byte)(db / d); } t[h + 3] = (byte)(a / d);
            }
        return t;
    }

    /// <summary>
    /// Yeni resmi dokunun kendi biçiminde yazar. eski: orijinalin çözülmüş hâli (yalnız değişen blokları bulmak için).
    /// Biçim yazılamıyorsa (crunch, mobil) f değişir: DXT1C→DXT1, DXT5C→DXT5, diğerleri RGBA32.
    /// </summary>
    public static byte[] Kodla(byte[] asil, ref int f, int g, int y, int mip, byte[] yeni, byte[] eski)
    {
        int ilk = f; f = f switch { DXT1C => DXT1, DXT5C => DXT5, _ => Yazilabilir(f) ? f : RGBA32 }; bool ayni = f == ilk; if (mip < 1) mip = 1;
        using var ms = new MemoryStream(); long konum = 0; int mg = g, my = y; byte[] mr = yeni, me = eski;
        for (int m = 0; m < mip; m++)
        {
            long boy = Boy(f, mg, my); byte[] parca = ayni && asil != null && konum + boy <= asil.Length ? asil[(int)konum..(int)(konum + boy)] : null;
            ms.Write(Blok(f) > 0 ? BlokKodla(parca, f, mg, my, mr, me) : DuzKodla(f, mr, mg * my)); konum += boy; if (m + 1 == mip) break;
            var sr = Yarila(mr, mg, my, out int yg, out int yy); if (me != null) me = Yarila(me, mg, my, out _, out _); mr = sr; mg = yg; my = yy;
        }
        return ms.ToArray();
    }

    static byte[] DuzKodla(int f, byte[] r, int n)
    {
        var v = new byte[n * Piksel(f)];
        for (int i = 0; i < n; i++)
        {
            int o = i * 4; byte R = r[o], G = r[o + 1], B = r[o + 2], A = r[o + 3]; static int D(int x, int en) => (x * en + 127) / 255; void Y2(int s) { v[i * 2] = (byte)s; v[i * 2 + 1] = (byte)(s >> 8); }
            switch (f)
            {
                case Alpha8: v[i] = A; break; case R8: v[i] = R; break; case RG16: v[i * 2] = R; v[i * 2 + 1] = G; break;
                case RGBA32: v[o] = R; v[o + 1] = G; v[o + 2] = B; v[o + 3] = A; break; case BGRA32: v[o] = B; v[o + 1] = G; v[o + 2] = R; v[o + 3] = A; break; case ARGB32: v[o] = A; v[o + 1] = R; v[o + 2] = G; v[o + 3] = B; break;
                case RGB24: v[i * 3] = R; v[i * 3 + 1] = G; v[i * 3 + 2] = B; break; case RGB565: Y2(D(R, 31) << 11 | D(G, 63) << 5 | D(B, 31)); break;
                case RGBA4444: Y2(D(R, 15) << 12 | D(G, 15) << 8 | D(B, 15) << 4 | D(A, 15)); break; case ARGB4444: Y2(D(A, 15) << 12 | D(R, 15) << 8 | D(G, 15) << 4 | D(B, 15)); break;
            }
        }
        return v;
    }

    static byte[] BlokKodla(byte[] asil, int f, int g, int y, byte[] yeni, byte[] eski)
    {
        int bg = (g + 3) / 4, by = (y + 3) / 4, bb = Blok(f); var sonuc = asil ?? new byte[bg * by * bb]; var l = new List<int>();
        for (int j = 0; j < by; j++)
            for (int i = 0; i < bg; i++)
            {
                bool fark = asil == null || eski == null; for (int q = 0; q < 4 && !fark; q++) { int s = j * 4 + q; if (s >= y) break; int o = (s * g + i * 4) * 4, n = Math.Min(4, g - i * 4) * 4; fark = !yeni.AsSpan(o, n).SequenceEqual(eski.AsSpan(o, n)); }
                if (fark) l.Add(j * bg + i);
            }
        if (l.Count == 0) return sonuc;
        // değişen bloklar yan yana dizilip tek resim gibi kodlanır
        int sg = Math.Min(l.Count, 256), sy = (l.Count + sg - 1) / sg; var t = new byte[sg * 4 * sy * 4 * 4];
        for (int n = 0; n < sg * sy; n++)
        {
            int b = l[Math.Min(n, l.Count - 1)], bi = b % bg, bj = b / bg, ti = n % sg * 4, tj = n / sg * 4;
            for (int q = 0; q < 4; q++) for (int p = 0; p < 4; p++) Buffer.BlockCopy(yeni, (Math.Min(y - 1, bj * 4 + q) * g + Math.Min(g - 1, bi * 4 + p)) * 4, t, ((tj + q) * sg * 4 + ti + p) * 4, 4);
        }
        var k = new BcEncoder { OutputOptions = { GenerateMipMaps = false, Quality = l.Count > 60000 ? CompressionQuality.Fast : CompressionQuality.Balanced, Format = f switch { DXT1 => Saydam(t) ? CompressionFormat.Bc1WithAlpha : CompressionFormat.Bc1, DXT3 => CompressionFormat.Bc2, DXT5 => CompressionFormat.Bc3, BC4 => CompressionFormat.Bc4, BC5 => CompressionFormat.Bc5, _ => CompressionFormat.Bc7 } }, Options = { IsParallel = true, TaskCount = Math.Max(1, Environment.ProcessorCount / 2) } };
        var c = k.EncodeToRawBytes(t, sg * 4, sy * 4, PixelFormat.Rgba32)[0]; for (int n = 0; n < l.Count; n++) Buffer.BlockCopy(c, n * bb, sonuc, l[n] * bb, bb);
        return sonuc;
    }
    static bool Saydam(byte[] t) { for (int i = 3; i < t.Length; i += 4) if (t[i] < 128) return true; return false; }
}
