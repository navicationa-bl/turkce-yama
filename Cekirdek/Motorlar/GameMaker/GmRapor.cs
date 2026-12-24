using System.Diagnostics;
using System.Text;
using TurkceYama.Ceviri;
using TurkceYama.Motorlar.Kod;
using UndertaleModLib;

namespace TurkceYama.Motorlar.GameMaker;

/// <summary>Geliştirme raporu: bir data.win dosyasındaki metinlerin nasıl sınıflandığı.</summary>
static class GmRapor
{
    /// <summary>Sprite karelerini ya da FONT harflerini büyütülmüş olarak yan yana çizer.</summary>
    public static void Kareler(string dosya, string ad, string harfler, string cikti, int kat)
    {
        var d = GmMotor.VeriOku(dosya); using var doku = new GmDoku(d, new Baglam { Yedek = new Yedek(Path.GetDirectoryName(dosya)) }, dosya); var l = new List<(int w, int h, int ox, int oy, int kh, byte[] p)>();
        if (d.Sprites.FirstOrDefault(s => s?.Name?.Content == ad) is { } s) { foreach (var x in harfler.Split(',')) { var a = x.Split('-').Select(int.Parse).ToArray(); for (int i = a[0]; i <= a[^1] && i < s.Textures.Count; i++) if (s.Textures[i].Texture is { } t && doku.Oku(t) is { } p) l.Add((t.SourceWidth, t.SourceHeight, t.TargetX, t.TargetY, (int)s.Height, p)); } }
        else { var f = d.Fonts.First(x => x.Name.Content == ad); var sp = doku.Oku(f.Texture); int SW = f.Texture.SourceWidth; int en = f.Glyphs.Max(g => g.SourceHeight); foreach (var c in harfler) { var g = f.Glyphs.FirstOrDefault(x => x.Character == c); if (g == null) continue; var p = new byte[g.SourceWidth * g.SourceHeight * 4]; for (int y = 0; y < g.SourceHeight; y++) Buffer.BlockCopy(sp, ((g.SourceY + y) * SW + g.SourceX) * 4, p, y * g.SourceWidth * 4, g.SourceWidth * 4); l.Add((g.SourceWidth, g.SourceHeight, 0, 0, en, p)); } }
        if (l.Count == 0) { Console.WriteLine("kare yok"); return; } int W = l.Sum(x => x.w + x.ox + 2) * kat, H = (l.Max(x => Math.Max(x.kh, x.oy + x.h)) + 2) * kat; var r = new byte[W * H * 4]; for (int i = 0; i < r.Length; i += 4) { r[i] = 40; r[i + 1] = 40; r[i + 2] = 60; r[i + 3] = 255; } int gx = 1;
        foreach (var (w, h, ox, oy, kh, p) in l) { for (int y = 0; y < Math.Max(kh, oy + h) * kat; y++) for (int x = 0; x < (w + ox) * kat; x++) { int sx = x / kat - ox, sy = y / kat - oy; int k = ((y + kat) * W + gx * kat + x) * 4; if (sx < 0 || sy < 0 || sx >= w || sy >= h) { if (y / kat >= kh) continue; r[k] = 55; r[k + 1] = 55; r[k + 2] = 80; continue; } int a = (sy * w + sx) * 4, al = p[a + 3]; for (int q = 0; q < 3; q++) r[k + q] = (byte)((p[a + q] * al + 55 * (255 - al)) / 255); } gx += w + ox + 2; }
        File.WriteAllBytes(cikti, Gorsel.ResimDosyasi.Kodla(r, W, H, ".png")); Console.WriteLine($"{l.Count} kare, {W}x{H}");
    }
    /// <summary>Adı kalıba uyan kodların GML hâli.</summary>
    public static void Kod(string dosya, string kalip, string cikti)
    {
        UndertaleData d; using (var f = new FileStream(dosya, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20)) d = UndertaleIO.Read(f); var g = new UndertaleModLib.Decompiler.GlobalDecompileContext(d); var sb = new StringBuilder();
        foreach (var c in d.Code.Where(c => c.ParentEntry == null && System.Text.RegularExpressions.Regex.IsMatch(c.Name.Content, kalip))) { sb.AppendLine("// ===== " + c.Name.Content); try { sb.AppendLine(new Underanalyzer.Decompiler.DecompileContext(g, c, d.ToolInfo.DecompilerSettings).DecompileToString()); } catch (Exception e) { sb.AppendLine("// " + e.Message); } }
        File.WriteAllText(cikti, sb.ToString());
    }
    public static void Yaz(string dosya, string cikti, string ara)
    {
        var z = Stopwatch.StartNew(); var p = Process.GetCurrentProcess(); UndertaleData d; using (var f = new FileStream(dosya, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20)) d = UndertaleIO.Read(f, (s, _) => Console.WriteLine("uyarı: " + s)); p.Refresh();
        Console.WriteLine($"okundu {z.Elapsed.TotalSeconds:0.0} sn, {p.WorkingSet64 >> 20} MB | sürüm {d.GeneralInfo.Major}.{d.GeneralInfo.Minor}.{d.GeneralInfo.Release} bytecode {d.GeneralInfo.BytecodeVersion} | {d.Code?.Count} kod, {d.Strings.Count} metin, {d.Fonts.Count} font, {d.Sprites.Count} sprite, {d.EmbeddedTextures.Count} doku");
        z.Restart(); var a = new GmlAnaliz(d); a.Calis(default); p.Refresh(); Console.WriteLine($"çözümlendi {z.Elapsed.TotalSeconds:0.0} sn, en çok {p.PeakWorkingSet64 >> 20} MB | {a.DugumSayisi} düğüm | {a.KodSayisi} kod, {a.Cozulemeyen} çözülemedi | {a.Sabitler.Count} metin sabiti, {a.Birlesikler.Count} zincir, {a.Cizimler.Count} çizim");
        foreach (var h in a.Hatalar.Take(5)) Console.WriteLine("  " + h);
        foreach (var g in a.Sabitler.GroupBy(s => s.Karanlik ? "karanlık" : s.Kullanim.ToString())) Console.WriteLine($"  {g.Key}: {g.Count()} (insan metni {g.Count(s => Suzgec.Metin(s.Metin))}, cümle {g.Count(s => Suzgec.Cumle(s.Metin, 3))})");
        var sb = new StringBuilder(); foreach (var s in a.Sabitler.Where(s => Suzgec.Metin(s.Metin))) sb.Append(s.Karanlik ? "?" : s.Kullanim == Kullanim.Yok ? "-" : (s.Kullanim.HasFlag(Kullanim.Gorunur) ? "G" : "") + (s.Kullanim.HasFlag(Kullanim.Anahtar) ? "A" : "") + (s.Kullanim.HasFlag(Kullanim.Belki) ? "b" : "")).Append('\t').Append(s.Kod.Name.Content).Append('\t').Append(s.Alan).Append('\t').Append(s.Konusan).Append('\t').Append(string.Join(" ", s.Kisitlar.Take(6).Select(k => k.Tur + ":" + k.Deger))).Append('\t').AppendLine(s.Metin.Replace("\n", "\\n").Replace("\t", " "));
        File.WriteAllText(cikti, sb.ToString());
        if (ara != null) foreach (var s in a.Sabitler.Where(s => s.Metin.Contains(ara, StringComparison.Ordinal)).Take(8)) Console.WriteLine($"[{s.Kullanim}] {s.Kod.Name.Content}: {s.Metin}\n    görünür: {a.SabitYolu(s, Kullanim.Gorunur)}\n    anahtar: {a.SabitYolu(s, Kullanim.Anahtar)}");
        foreach (var c in a.YaziTipiKuran) Console.WriteLine($"  yazı tipi: {c.Islev}({c.Sayi}) {c.Kod.Name.Content}");
    }
}
