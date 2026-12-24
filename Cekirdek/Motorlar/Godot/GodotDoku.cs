using System.Buffers.Binary;
using System.Text.RegularExpressions;
using SkiaSharp;
using TurkceYama.Gorsel;

namespace TurkceYama.Motorlar.Godot;

/// <summary>Paketteki resimler: içe aktarılmış dokular (.stex, .ctex) ve düz PNG/JPG/WebP. İçinde PNG/WebP taşıyanlar aynı kapla, sıkıştırılmış dokular aynı biçimle geri yazılır.</summary>
sealed class GodotDoku(Baglam b, GodotPck p)
{
    public void Gez(List<GodotPck.Girdi> l)
    {
        foreach (var g in l)
        {
            var k = GodotPck.Kisa(g.Yol); b.Iptal.ThrowIfCancellationRequested(); try { if (Regex.IsMatch(k, @"\.(?:stex|ctex)$")) Doku(g, k); else if (Regex.IsMatch(k, @"\.(?:png|jpe?g|webp|bmp)$", RegexOptions.IgnoreCase) && !k.StartsWith(".godot")) Duz(g, k); } catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException) { b.G?.Ayrinti($"{k}: resim okunamadı ({e.Message})"); }
        }
    }
    static string Ad(string k) => Regex.Replace(Path.GetFileName(k), @"\.(?:png|jpe?g|webp|svg|bmp|tga)?-[0-9a-f]{32}.*$|\.\w+$", "");
    void Duz(GodotPck.Girdi g, string k) { var v = p.Oku(g); if (ResimDosyasi.Olcu(v) is not (int en, int boy) || !b.Resimler.Ilgili(Ad(k), en, boy)) return; if (b.Resimler.Al(new Resim { Kimlik = k, Ad = Ad(k), En = en, Boy = boy, Piksel = () => ResimDosyasi.Coz(v) }) is { } y && b.Yaz) { p.Koy(g.Yol, ResimDosyasi.Kodla(y, en, boy, Path.GetExtension(k))); b.Say("görsel"); } }

    void Doku(GodotPck.Girdi g, string k)
    {
        var bas = p.OkuBas(g, 64); if (bas.Length < 40) return; bool g2 = bas[3] == '2'; int U(byte[] v, int i) => BinaryPrimitives.ReadInt32LittleEndian(v.AsSpan(i)); int U16(byte[] v, int i) => BinaryPrimitives.ReadUInt16LittleEndian(v.AsSpan(i)); int en, boy, tur, bicim, veri, mip;
        if (g2) { tur = U(bas, 36); en = U16(bas, 40); boy = U16(bas, 42); mip = U(bas, 44) + 1; bicim = U(bas, 48); veri = 52; } else { en = U16(bas, 4); boy = U16(bas, 8); int df = U(bas, 16); tur = (df & 1 << 20) != 0 ? 1 : (df & 1 << 21) != 0 ? 2 : 0; bicim = df & 0xFFFFF; mip = tur > 0 ? U(bas, 20) : (df & 1 << 23) != 0 ? 0 : 1; veri = tur > 0 ? 24 : 20; }
        if (tur > 2 || en < 1 || boy < 1 || !b.Resimler.Ilgili(Ad(k), en, boy)) return; var v = p.Oku(g);
        if (tur > 0)
        {
            int s0 = U(v, veri); int on = v.AsSpan(veri + 4, 12) is var q && (q[..4].SequenceEqual("RIFF"u8) || q[0] == 0x89) ? 0 : 4; byte[] Kare() => v.AsSpan(veri + 4 + on, s0 - on).ToArray(); if (b.Resimler.Al(new Resim { Kimlik = k, Ad = Ad(k), En = en, Boy = boy, Piksel = () => ResimDosyasi.Coz(Kare()) }) is not { } y || !b.Yaz) return;
            using var m = new MemoryStream(); m.Write(v, 0, veri); var kaynak = y; int w = en, h = boy; for (int i = 0; i < mip; i++) { var c = ResimDosyasi.Kodla(kaynak, w, h, tur == 1 ? ".png" : ".webp"); m.Write(BitConverter.GetBytes(c.Length + on)); if (on > 0) m.Write(v, veri + 4, 4); m.Write(c); int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2); if (i + 1 < mip) kaynak = Kucult(kaynak, w, h, nw, nh); w = nw; h = nh; } p.Koy(g.Yol, m.ToArray()); b.Say("görsel"); return;
        }
        int dk = bicim switch { 4 => Gorsel.Doku.RGB24, 5 => Gorsel.Doku.RGBA32, 17 => Gorsel.Doku.DXT1, 18 => Gorsel.Doku.DXT3, 19 => Gorsel.Doku.DXT5, 22 => Gorsel.Doku.BC7, _ => 0 }; if (dk == 0) return; var ham = v[veri..]; if (mip != 1) { mip = 1; for (int w = en, h = boy; w > 1 || h > 1; mip++) { w = Math.Max(1, w / 2); h = Math.Max(1, h / 2); } }
        byte[] eski = null; if (b.Resimler.Al(new Resim { Kimlik = k, Ad = Ad(k), En = en, Boy = boy, Piksel = () => eski = Gorsel.Doku.Coz(ham, dk, en, boy) }) is not { } yn || !b.Yaz) return; int f = dk; var kod = Gorsel.Doku.Kodla(ham, ref f, en, boy, mip, yn, eski ?? Gorsel.Doku.Coz(ham, dk, en, boy)); if (kod == null || f != dk) return; p.Koy(g.Yol, v[..veri].Concat(kod).ToArray()); b.Say("görsel");
    }
    static byte[] Kucult(byte[] r, int w, int h, int nw, int nh) { using var a = ResimDosyasi.Bitmap(r, w, h); using var c = a.Resize(new SKImageInfo(nw, nh, SKColorType.Rgba8888, SKAlphaType.Unpremul), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)); return c.GetPixelSpan().ToArray(); }
}
