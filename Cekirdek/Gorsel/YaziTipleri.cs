using System.Collections.Concurrent;
using SkiaSharp;
using TurkceYama.YaziTipi;

namespace TurkceYama.Gorsel;

/// <summary>
/// Resimdeki yazının hangi yazı tipiyle yazıldığını bulur: İngilizce yazı aday yazı tipleriyle çizilip resimdeki şekille karşılaştırılır. Adaylar oyunun kendi
/// yazı tipleri, oyunlarda sık kullanılan açık lisanslı yazı tipleri ve Windows'takiler. Türkçe harfi olmayan yazı tipine harfler eklenir.
/// </summary>
public sealed class YaziTipleri : IDisposable
{
    public sealed class Aday { public string Ad; public SKTypeface T; public Func<byte[]> Bayt; public bool Oyunun; /* süslü, az kullanılan yazı tipi: ancak çok benziyorsa seçilir */ public bool Nadir; public SKTypeface Turkce; public int Kazanc; }
    readonly List<Aday> _l = new(); readonly object _k = new(); const int B = 48;
    static readonly string[] Disla = { "webdings", "wingding", "wingdng", "marlett", "segmdl", "segoeicons", "segfluent", "holomdl", "symbol", "bssym", "mtextra", "refspcl", "opens___", "seguiemj", "seguisym", "msuigh", "outlook", "seguihis", "staticcache", "parchm", "noto" };

    static readonly string[] Yaygin = { "arial", "ariblk", "segoeui", "seguisb", "seguibl", "seguili", "calibri", "impact", "verdana", "tahoma", "trebuc", "times", "georgia", "cour", "consola", "comic", "bahnschrift", "cambria", "constan", "corbel", "candara", "gil", "rock", "coopbl", "brlns", "fra", "tcc", "tcb", "tcm", "hatten", "bauhs", "britanic", "gothic", "century", "eras", "lucon", "lsans", "pala", "micross", "inkfree", "segoepr", "segoesc", "oldengl" };
    public YaziTipleri(IEnumerable<byte[]> oyunun)
    {
        int no = 0; foreach (var v in oyunun ?? Array.Empty<byte[]>()) { var d = SKData.CreateCopy(v); var t = SKTypeface.FromData(d); if (t != null && Uygun(t)) _l.Add(new Aday { Ad = "oyun:" + (t.FamilyName ?? no.ToString()), T = t, Bayt = () => v, Oyunun = true }); no++; } var kl = new List<string>(); var ek = Path.Combine(Yollar.Araclar, "yazitipi"); if (Directory.Exists(ek)) kl.Add(ek); kl.Add(Environment.GetFolderPath(Environment.SpecialFolder.Fonts)); kl.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts"));
        foreach (var k in kl.Where(Directory.Exists)) foreach (var f in Directory.EnumerateFiles(k).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".ttf" or ".otf")) { var ad = Path.GetFileNameWithoutExtension(f).ToLowerInvariant(); if (Disla.Any(ad.StartsWith)) continue; try { var t = SKTypeface.FromFile(f); if (t == null || !Uygun(t)) { t?.Dispose(); continue; } var y = f; _l.Add(new Aday { Ad = Path.GetFileNameWithoutExtension(f), Nadir = k != ek && !Yaygin.Any(ad.StartsWith), T = t, Bayt = () => File.ReadAllBytes(y) }); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }
    static bool Uygun(SKTypeface t) { using var f = new SKFont(t, 32); return f.ContainsGlyphs("AEaeR"); }
    public int Sayi => _l.Count;
    public void Dispose() { foreach (var a in _l) { if (!ReferenceEquals(a.Turkce, a.T)) a.Turkce?.Dispose(); a.T.Dispose(); } }

    /// <summary>Yazı tipinin Türkçe harfleri tamam hâli; eklenemiyorsa null.</summary>
    public SKTypeface Turkce(Aday a, string metin)
    {
        lock (a) { if (a.Turkce == null) { using var f = new SKFont(a.T, 32); if (f.ContainsGlyphs(Ttf.Harfler)) a.Turkce = a.T; else try { if (Ttf.Turkcelestir(a.Bayt(), out _) is { } y) a.Turkce = SKTypeface.FromData(SKData.CreateCopy(y)); } catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException or IOException) { } } if (a.Turkce == null) return null; using var g = new SKFont(a.Turkce, 32); return metin.Where(c => !char.IsWhiteSpace(c)).All(c => g.ContainsGlyph(c)) ? a.Turkce : null; }
    }

    /// <summary>Sonuç: yazı tipi, benzerlik (0-1), resimdeki yazının yazı tipine göre yatay oranı.</summary>
    /// <param name="Aralik">Harfler arasına konan ek boşluk, yazı boyuna oranı.</param>
    public sealed record Eslesme(Aday A, float Puan, float Yatay, float Egim = 0, float Aralik = 0);
    /// <param name="ortu">Yazının örtüsü (0-255), sıkı kesilmiş.</param>
    /// <returns>Türkçe harfleri tam olan adaylar, en benzeyen başta; oyunun kendi yazı tipleri biraz geride kalsa da listededir.</returns>
    public List<Eslesme> Sirala(byte[] ortu, int w, int h, string metin, string turkce, CancellationToken iptal, bool sade = false)
    {
        if (Hedef(ortu, w, h, metin) is not { } hd) return new(); var r = new ConcurrentBag<Eslesme>(); void Dene(Aday a, float egim, bool aralikli = false) { if (Karsilastir(hd, w, h, metin, a, egim, aralikli) is { } e) r.Add(e); }
        var po = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6), CancellationToken = iptal }; // çok küçük yazıda harfin biçimi seçilemez: yalnız düz yazı tipleri ve oyununkiler denenir
        var ad = sade ? _l.Where(a => a.Oyunun || Sade.Any(s => a.Ad.Equals(s, StringComparison.OrdinalIgnoreCase))).ToList() : _l; bool uzun = metin.Count(char.IsLetterOrDigit) >= 6; Parallel.ForEach(ad, po, a => { Dene(a, 0); if (uzun) Dene(a, 0, true); });
        // iyi eşleşme yoksa yatık yazı olabilir: en iyi adaylar eğilerek de denenir
        if (r.IsEmpty || r.Max(e => e.Puan) < 0.62f) Parallel.ForEach(r.OrderByDescending(e => e.Puan).Take(40).Select(e => e.A).Distinct().ToList().SelectMany(a => new[] { -0.18f, -0.32f, -0.5f, 0.18f }.Select(k => (a, k))).ToList(), po, x => Dene(x.a, x.k));
        var sira = r.OrderByDescending(e => e.Puan).ToList(); if (sira.Count == 0) return sira; float en = sira[0].Puan; return sira.Take(16).Concat(sira.Where(e => e.A.Oyunun && e.Puan > en - 0.2f).Take(10)).Distinct().Where(e => Turkce(e.A, turkce) != null).ToList();
    }
    /// <summary>Aynı oyunda işe yarayan yazı tipi sonraki yakın karşılaştırmalarda öne geçer.</summary>
    public void Kazandi(Aday a) { lock (_k) a.Kazanc++; }
    internal static bool SadeMi(Aday a) => Sade.Contains(a.Ad, StringComparer.OrdinalIgnoreCase);
    static readonly string[] Sade = { "arial", "arialbd", "segoeui", "seguisb", "segoeuib", "calibri", "calibrib", "verdana", "verdanab", "tahoma", "tahomabd", "times", "timesbd", "georgia", "georgiab", "cambria", "cambriab", "constan", "constanb", "consola", "consolab", "cour", "courbd", "bahnschrift", "impact", "BebasNeue-Regular", "Silkscreen-Regular", "PressStart2P-Regular", "VT323-Regular" };
    static readonly string[] TemsilAd = { "arialbd", "arial", "impact", "georgiab", "times", "comicbd", "consolab", "Bangers-Regular", "LilitaOne-Regular", "BebasNeue-Regular", "RussoOne-Regular", "PressStart2P-Regular", "Creepster-Regular", "LuckiestGuy-Regular" }; List<Aday> _temsil;
    /// <summary>Örtü, okunan yazıya ne kadar benziyor (0-1)? Birbirine benzemeyen birkaç yazı tipiyle hızlı bakılır; yazı ile zemini karıştırmamak için kullanılır.</summary>
    public float Hizli(byte[] ortu, int w, int h, string metin) { if (Hedef(ortu, w, h, metin) is not { } hd) return 0; lock (_k) _temsil ??= _l.Where(a => TemsilAd.Contains(a.Ad)).Concat(_l.Where(a => a.Oyunun).Take(16)).ToList(); float en = 0; Parallel.ForEach(_temsil, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6) }, a => { for (int t = 0; t < 2; t++) if (Karsilastir(hd, w, h, metin, a, 0, t == 1) is { } e) lock (hd) en = Math.Max(en, e.Puan); }); return en; }

    static byte[] Hedef(byte[] ortu, int w, int h, string metin) { if (w < 4 || h < 4 || metin.Trim().Length == 0) return null; int W = Math.Clamp((int)Math.Round(w * (double)B / h), 8, 4000); var hd = Olcekle(ortu, w, h, W, B); foreach (var x in hd) if (x > 0) return hd; return null; }
    /// <param name="nw">Yazının resimdeki ölçüsü: küçük yazıda aday da o çözünürlükte çizilip aynı yolla büyütülür; yoksa bulanık ince yazı kalın yazı tipine benzer.</param>
    static Eslesme Karsilastir(byte[] hedef, int nw, int nh, string metin, Aday a, float egim, bool aralikli)
    {
        int W = hedef.Length / B; using var f = new SKFont(a.T, 64) { SkewX = egim, Edging = SKFontEdging.Antialias, Hinting = SKFontHinting.None, Subpixel = true }; if (!f.ContainsGlyphs(metin.Replace(" ", ""))) return null; f.MeasureText(metin, out var s); if (s.Width < 1 || s.Height < 1) return null; float k = B / s.Height, oran = W / (s.Width * k); var tek = aralikli ? System.Globalization.StringInfo.GetTextElementEnumerator(metin).Say().ToArray() : null; if (aralikli ? oran is < 1.1f or > 2.6f || tek.Length < 4 : oran is < 0.45f or > 2.2f) return null; float ek = aralikli ? (W / k - s.Width) / (tek.Length - 1) : 0;
        bool ufak = nh < B * 0.8f; int cw = ufak ? nw : W, ch = ufak ? nh : B; float kx = ufak ? nw / (float)W : 1, ky = ufak ? nh / (float)B : 1; using var b = new SKBitmap(new SKImageInfo(cw, ch, SKColorType.Alpha8, SKAlphaType.Premul)); using (var c = new SKCanvas(b)) { c.Clear(); c.Scale(kx, ky); c.Scale(aralikli ? k : W / s.Width, k); c.Translate(-s.Left, -s.Top); using var p = new SKPaint { IsAntialias = true, Color = SKColors.White }; if (aralikli) { float x = 0; foreach (var t in tek) { c.DrawText(t, x, 0, SKTextAlign.Left, f, p); x += f.MeasureText(t) + ek; } } else c.DrawText(metin, 0, 0, SKTextAlign.Left, f, p); }
        ReadOnlySpan<byte> v = b.GetPixelSpan(); int sr = b.RowBytes; if (ufak) { var ham = new byte[cw * ch]; for (int y = 0; y < ch; y++) v.Slice(y * sr, cw).CopyTo(ham.AsSpan(y * cw)); v = Olcekle(ham, cw, ch, W, B); sr = W; } long mn = 0, mx = 0; for (int y = 0; y < B; y++) for (int x = 0; x < W; x++) { int p = v[y * sr + x], q = hedef[y * W + x]; if (p < q) { mn += p; mx += q; } else { mn += q; mx += p; } }
        // aynı yazı tipinde pikseller üst üste biner; elle çizilmiş yazıda esnek karşılaştırma ağır basar
        float ust = mx == 0 ? 0 : mn / (float)mx, puan = ust > 0.72f ? ust : ust * 0.35f + 0.65f * Esnek(hedef, v, sr, W); puan -= aralikli ? 0.04f + 0.06f * ek / 64 : 0.38f * MathF.Abs(MathF.Log(oran)); if (egim != 0) puan -= 0.03f; if (a.Oyunun) puan += 0.05f; else if (a.Nadir && ust < 0.72f) puan -= 0.08f; puan += Math.Min(0.03f, a.Kazanc * 0.006f); return new(a, puan, aralikli ? 1 : oran, egim, ek / 64);
    }
    /// <summary>Sütunları kaydırarak hizalayan benzerlik (0-1): elle çizilmiş, harf aralığı eşit olmayan yazıda da harflerin biçimi ve kalınlığı karşılaştırılır.</summary>
    static float Esnek(byte[] h, ReadOnlySpan<byte> v, int sr, int W)
    {
        int adim = Math.Max(1, W / 360), N = W / adim, S = B / 2, bant = Math.Max(4, N / 9); var x = new float[N * S]; var y = new float[N * S]; for (int i = 0; i < N; i++) for (int s = 0; s < S; s++) { float t = 0, u = 0; for (int k = 0; k < adim; k++) for (int q = 0; q < 2; q++) { t += h[(s * 2 + q) * W + i * adim + k]; u += v[(s * 2 + q) * sr + i * adim + k]; } x[i * S + s] = t / (adim * 510f); y[i * S + s] = u / (adim * 510f); }
        var m = new float[N + 1]; var o = new float[N + 1]; var bn = new int[N + 1]; var on = new int[N + 1]; Array.Fill(o, float.MaxValue); o[0] = 0; for (int i = 1; i <= N; i++)
        {
            Array.Fill(m, float.MaxValue); for (int j = Math.Max(1, i - bant); j <= Math.Min(N, i + bant); j++)
            {
                float mn = 0, mx = 0; for (int s = 0; s < S; s++) { float p = x[(i - 1) * S + s], q = y[(j - 1) * S + s]; if (p < q) { mn += p; mx += q; } else { mn += q; mx += p; } } float f = mx < 0.02f * S ? 0 : (mx - mn) / Math.Max(mx, 0.12f * S); float c = o[j - 1]; int n = on[j - 1]; if (o[j] < float.MaxValue && o[j] + 0.06f < c) { c = o[j] + 0.06f; n = on[j]; } if (m[j - 1] < float.MaxValue && m[j - 1] + 0.06f < c) { c = m[j - 1] + 0.06f; n = bn[j - 1]; } if (c == float.MaxValue) continue; m[j] = c + f; bn[j] = n + 1;
            }
            (o, m) = (m, o); (on, bn) = (bn, on);
        }
        return o[N] == float.MaxValue ? 0 : Math.Clamp(1 - o[N] / Math.Max(1, on[N]), 0, 1);
    }
    internal static byte[] Olcekle(byte[] v, int w, int h, int W, int H)
    {
        using var a = new SKBitmap(new SKImageInfo(w, h, SKColorType.Gray8, SKAlphaType.Opaque)); var s = a.RowBytes; var d = a.GetPixels(); for (int y = 0; y < h; y++) System.Runtime.InteropServices.Marshal.Copy(v, y * w, d + y * s, w); using var b = a.Resize(new SKImageInfo(W, H, SKColorType.Gray8, SKAlphaType.Opaque), W < w ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : new SKSamplingOptions(SKCubicResampler.Mitchell)); var r = new byte[W * H]; var p = b.GetPixelSpan(); for (int y = 0; y < H; y++) p.Slice(y * b.RowBytes, W).CopyTo(r.AsSpan(y * W)); return r;
    }

    // ================= oyunlarda sık kullanılan açık lisanslı yazı tipleri =================
    static readonly string[] Acik = { "ofl/bangers/Bangers-Regular", "ofl/pressstart2p/PressStart2P-Regular", "ofl/vt323/VT323-Regular", "ofl/anton/Anton-Regular", "ofl/bebasneue/BebasNeue-Regular", "ofl/blackopsone/BlackOpsOne-Regular", "ofl/creepster/Creepster-Regular", "ofl/russoone/RussoOne-Regular", "ofl/titanone/TitanOne-Regular", "apache/luckiestguy/LuckiestGuy-Regular", "ofl/fredoka/Fredoka%5Bwdth,wght%5D", "ofl/lilitaone/LilitaOne-Regular", "ofl/pixelifysans/PixelifySans%5Bwght%5D", "ofl/silkscreen/Silkscreen-Regular", "ofl/silkscreen/Silkscreen-Bold", "ofl/metalmania/MetalMania-Regular", "ofl/nosifer/Nosifer-Regular", "ofl/bungee/Bungee-Regular", "ofl/righteous/Righteous-Regular", "ofl/pirataone/PirataOne-Regular", "ofl/medievalsharp/MedievalSharp", "ofl/unifrakturcook/UnifrakturCook-Bold", "ofl/audiowide/Audiowide-Regular", "ofl/oswald/Oswald%5Bwght%5D", "ofl/montserrat/Montserrat%5Bwght%5D", "ofl/orbitron/Orbitron%5Bwght%5D", "ofl/teko/Teko%5Bwght%5D", "ofl/rajdhani/Rajdhani-Bold", "ofl/exo2/Exo2%5Bwght%5D", "ofl/baloo2/Baloo2%5Bwght%5D", "apache/chewy/Chewy-Regular", "ofl/patrickhand/PatrickHand-Regular", "ofl/caveat/Caveat%5Bwght%5D", "ofl/indieflower/IndieFlower-Regular", "ofl/gloriahallelujah/GloriaHallelujah", "ofl/amaticsc/AmaticSC-Bold", "ofl/staatliches/Staatliches-Regular", "apache/specialelite/SpecialElite-Regular", "ofl/sharetechmono/ShareTechMono-Regular", "ofl/cinzel/Cinzel%5Bwght%5D", "apache/permanentmarker/PermanentMarker-Regular", "apache/rocksalt/RockSalt-Regular", "ofl/roboto/Roboto%5Bwdth,wght%5D", "ofl/opensans/OpenSans%5Bwdth,wght%5D", "ofl/lato/Lato-Bold", "ofl/poppins/Poppins-Bold", "ofl/alfaslabone/AlfaSlabOne-Regular", "ofl/passionone/PassionOne-Bold", "ofl/squadaone/SquadaOne-Regular" };
    /// <summary>Google Fonts deposundan bir kez indirilir (yaklaşık 10 MB, OFL/Apache lisanslı); internet yoksa Windows'takilerle sürülür.</summary>
    public static async Task Indir(Gunluk g, CancellationToken iptal)
    {
        var k = Path.Combine(Yollar.Araclar, "yazitipi"); Directory.CreateDirectory(k); var yok = Acik.Where(a => !File.Exists(Path.Combine(k, Ad(a)))).ToList(); if (yok.Count == 0 || File.Exists(Path.Combine(k, "tamam.txt"))) return; g?.Yaz("Oyun yazı tipleri indiriliyor (Google Fonts, açık lisans)…"); using var s = new SemaphoreSlim(6);
        await Task.WhenAll(yok.Select(async a => { await s.WaitAsync(iptal); try { await AracKutusu.Indir("https://raw.githubusercontent.com/google/fonts/main/" + a + ".ttf", Path.Combine(k, Ad(a)), 0, a.Split('/')[1], null, iptal); } catch (Exception e) when (e is HttpRequestException or IOException) { g?.Ayrinti($"{a}: {e.Message}"); } finally { s.Release(); } })); File.WriteAllText(Path.Combine(k, "tamam.txt"), "Kaynak: github.com/google/fonts (SIL OFL / Apache 2.0)"); static string Ad(string a) => a[(a.LastIndexOf('/') + 1)..].Replace("%5B", "[").Replace("%5D", "]") + ".ttf";
    }
}
