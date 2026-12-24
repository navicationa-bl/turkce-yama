using System.IO.Hashing;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SkiaSharp;
using TurkceYama.Ceviri;
using TurkceYama.Gorsel;
using TurkceYama.Motorlar;

namespace TurkceYama.Isler;

/// <summary>Resimde okunan yazı blokları; projede saklanır, resim değişmedikçe yeniden okunmaz.</summary>
public sealed class ResimKaydi
{
    public sealed class S { public string M { get; set; } public float G { get; set; } public float[] K { get; set; } } public sealed class B { public List<S> L { get; set; } = new(); }
    /// <summary>Okuyucunun sürümü: okuma kuralları değişince eski kayıt yenilenir.</summary>
    public int Okuyucu { get; set; } public const int OkuyucuSurum = 4; /** çevrilmeyen öteki yazıların kutuları (özel ad, sayı): komşusu silinirken korunur */ public List<float[]> Diger { get; set; } public string Ad { get; set; } public int En { get; set; } public int Boy { get; set; } public List<B> Blok { get; set; } = new();
    public static IEnumerable<SKRect> Kutular(List<float[]> l) => (l ?? new()).Where(q => q.Length == 4).Select(q => new SKRect(q[0], q[1], q[2], q[3]));
    public static YaziBlogu Ac(B b) => new() { Satirlar = b.L.Select(s => new OcrSatir { Metin = Duzelt(s.M), Guven = s.G, Kose = Enumerable.Range(0, 4).Select(i => new SKPoint(s.K[i * 2], s.K[i * 2 + 1])).ToArray() }).ToList() };
    /// <summary>Yalnız büyük harfli yazı tipinde okuyucu harf boyunu karıştırır ("ChIck to stARt"): sözcük içinde karışık harf varsa hepsi büyüktür.</summary>
    static string Duzelt(string s) { var k = s.Split(' ').Where(x => x.Count(char.IsLetter) > 2).ToList(); int kar = k.Count(x => Regex.IsMatch(x, @"\p{Ll}\p{Lu}")); return kar > 0 && kar * 3 >= k.Count ? s.ToUpperInvariant() : s; }
    public static B Yap(YaziBlogu b) => new() { L = b.Satirlar.Select(s => new S { M = s.Metin, G = MathF.Round(s.Guven, 2), K = s.Kose.SelectMany(k => new[] { MathF.Round(k.X, 1), MathF.Round(k.Y, 1) }).ToArray() }).ToList() };
}

/// <summary>Resimlerdeki yazıyla ilgili ortak kurallar.</summary>
static class ResimKurali
{
    static readonly Regex Atla = new(@"(?:^|[_\-. /])(?:n|nrm|norm|normal|normals|bump|height|rough|roughness|metal|metallic|metalness|ao|occlusion|orm|rma|mrao|spec|specular|gloss|smoothness|displacement|disp|noise|lut|ramp|lightmap|lightmaps|shadowmask|reflectionprobe|cubemap|splat|splatmap|flow|flowmap|dissolve|vfx|particle|particles|smoke|cloud|clouds|sky|skybox|terrain|grass|foliage|leaf|water|caustics|dither|blood|dirt|scratch|decal_blood|atlas_sdf|sdf|font|glyph|glyphs)(?:$|[_\-. /\d])|logo|watermark|normal ?map|SDF Atlas|Font Texture|Lightmap-|ReflectionProbe|SplatAlpha|LegacyRuntime|UnityWatermark|unity_builtin", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    public static bool Uygun(string ad, int en, int boy) => en >= 28 && boy >= 12 && Math.Max(en, boy) <= 8192 && (long)en * boy >= 900 && !Atla.IsMatch(ad ?? "");
    public static string Ozet(byte[] p) => Convert.ToHexString(XxHash64.Hash(p));
    /// <summary>Çevrilmeye değer yazı: en az üç harfli, sözlükte bilinen İngilizce sözcük içeren.</summary>
    public static bool Cevrilir(YaziBlogu b) { var m = b.Metin.Replace('\n', ' '); if (b.Satirlar.Average(s => s.Guven) < 0.62f || b.Boy < 7 || m.Count(char.IsLetter) < 2) return false; var k = Regex.Matches(m, @"\p{L}[\p{L}']*").Select(x => x.Value).ToList(); int bilinen = k.Count(x => x.Length >= 3 ? Suzgec.IngilizceKelime(x.ToLowerInvariant()) : x.ToUpperInvariant() is "GO" or "ON" or "NO" or "UP" or "OK"); return bilinen > 0 && bilinen * 2 >= k.Count(x => x.Length > 1) && !Dil.Yabanci(m); }
    static readonly Regex OrtaBuyuk = new(@"(?<=\p{Ll}[,']?) \p{Lu}\p{Ll}+(?=[ ,.]|$)", RegexOptions.Compiled);
    /// <summary>Yan yana sütunlar tek satır sanılmış: satır ortasında cümle bitmeden büyük harfle başlayan sözcükler birkaç satırda yineleniyor.</summary>
    public static bool Sutunlu(YaziBlogu b) { if (b.Satirlar.Count < 4) return false; int n = b.Satirlar.Count(s => s.Metin.Length > 24 && OrtaBuyuk.IsMatch(s.Metin)); return n >= 2 && n * 4 >= b.Satirlar.Count; }
    /// <summary>Çevrilen yazılarla aynı resimde duran, sözlükte olmayan ama açıkça okunan sözcük ("Accumulator"): terim olabilir; ad ise çeviride aynı kalır.</summary>
    public static bool Terim(YaziBlogu b) { var m = b.Metin.Replace('\n', ' '); return b.Satirlar.Min(s => s.Guven) >= 0.93f && b.Boy >= 7 && m.All(c => char.IsAsciiLetter(c) || c is ' ' or '-' or '/' or '&') && m.Split(' ', '-', '/').Any(x => x.Length >= 5) && !Dil.Yabanci(m); }
    /// <summary>Çıkarma ve yazmada aynı metin nesnesi kurulur.</summary>
    public static Metin Metin(string ad, string gorunenAd, int no, YaziBlogu b, List<YaziBlogu> hepsi) { var kisa = Path.GetFileName((gorunenAd is { Length: > 0 } ? gorunenAd : ad).Split('|')[^1]); float en = b.Satirlar.Max(s => s.En); var oteki = hepsi.Where(x => x != b).Select(x => x.Metin.Replace('\n', ' ')).Take(8).ToList(); return new Metin { Kimlik = $"görsel|{ad}|{no}", Kaynak = b.Metin, Tur = MetinTuru.Gorsel, Yer = "görsel:" + kisa, Anahtar = kisa, Not = "drawn on a picture, read by OCR" + (oteki.Count > 0 ? "; also on this picture: " + string.Join(" / ", oteki) : ""), SatirGenisligi = (int)Math.Max(4, b.Satirlar.Max(s => s.Metin.Length) * 1.35f + 2), SatirSayisi = b.Satirlar.Count + (b.Satirlar.Count > 1 ? 1 : 0) }; }
}

/// <summary>Çıkarırken: resimleri okur, bulduğu yazıları projeye ve metin listesine ekler.</summary>
public sealed class ResimTarayici : IResimAlici, IDisposable
{
    readonly Proje _p; readonly Gunluk _g; readonly CancellationToken _i; readonly Dictionary<string, Proje.GorselKaydi> _var; Ocr _ocr; readonly Dictionary<string, ResimKaydi> _ozet = new(); public readonly List<Metin> Metinler = new(); public int Bakilan, Yazili, Yeni; readonly HashSet<string> _ad = new(StringComparer.Ordinal);
    public ResimTarayici(Proje p, Gunluk g, CancellationToken i) { _p = p; _g = g; _i = i; _var = p.Gorseller(); foreach (var v in _var.Values) if (v.Ozet != null && v.Kaynak != null && JsonSerializer.Deserialize<ResimKaydi>(v.Kaynak) is { } rk && (rk.Okuyucu == ResimKaydi.OkuyucuSurum || rk.Blok.Count == 0)) _ozet.TryAdd(v.Ozet, rk); }
    public void Dispose() => _ocr?.Dispose(); public bool Ilgili(string ad, int en, int boy) => ResimKurali.Uygun(ad, en, boy);
    public byte[] Al(Resim r)
    {
        _i.ThrowIfCancellationRequested(); if (!_ad.Add(r.Kimlik)) return null; byte[] p; try { p = r.Piksel(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or IndexOutOfRangeException or OverflowException) { return null; } if (p == null || p.Length != r.En * r.Boy * 4) return null; Bakilan++; var oz = ResimKurali.Ozet(p); if (!_ozet.TryGetValue(oz, out var k))
        {
            if (Bos(p)) k = new ResimKaydi { Okuyucu = ResimKaydi.OkuyucuSurum, Ad = r.Ad, En = r.En, Boy = r.Boy }; else { k = Kayit(_ocr ??= new Ocr(), p, r.Ad, r.En, r.Boy, r.Parcalar is { Count: > 1 }, _i); Yeni++; if (Yeni % 20 == 0) _g?.Ilerle($"Resimler okunuyor ({Yeni} yeni)", double.NaN); } _ozet[oz] = k;
        }
        if (!_var.TryGetValue(r.Kimlik, out var es) || es.Ozet != oz || k.Blok.Count > 0 && !es.Kaynak.Contains("\"Okuyucu\":" + ResimKaydi.OkuyucuSurum)) _p.GorselYaz(new(r.Kimlik, oz, k.Blok.Count > 0 ? es?.Durum == "kapali" ? "kapali" : "yazi" : "yok", JsonSerializer.Serialize(k), null, null)); if (k.Blok.Count == 0) return null; Yazili++; var b = k.Blok.Select(ResimKaydi.Ac).ToList(); for (int n = 0; n < b.Count; n++) Metinler.Add(ResimKurali.Metin(r.Kimlik, r.Ad, n, b[n], b)); return null;
    }
    /// <summary>Resmi okur; çevrilecek yazıları ve dokunulmayacak ötekileri ayırır.</summary>
    public static ResimKaydi Kayit(Ocr ocr, byte[] p, string ad, int en, int boy, bool atlas, CancellationToken iptal)
    {
        var k = new ResimKaydi { Okuyucu = ResimKaydi.OkuyucuSurum, Ad = ad, En = en, Boy = boy }; var l = ocr.Oku(p, en, boy, iptal, atlas || Regex.IsMatch(ad ?? "", @"\b(?:ui|hud|menu|button|gui|atlas|title|text|sign|poster|label|tutorial)|(?:UI|Menu|Button|Atlas|Text|Sign|Poster)", RegexOptions.None)); foreach (var s in l) s.Metin = Ocr.Duzelt(s.Metin); var gr = YaziBlogu.Grupla(l, (x, y) => Ocr.Ayri(p, en, boy, x, y)); int sayi = gr.Count(ResimKurali.Cevrilir); bool Cevrilir(YaziBlogu b) => ResimKurali.Cevrilir(b) || sayi >= 3 && ResimKurali.Terim(b); k.Blok = gr.Any(ResimKurali.Sutunlu) ? new() /* tablo: yan yana sütunlar tek satır okunmuş, çevirisi anlamsız olur */ : gr.Where(Cevrilir).Select(ResimKaydi.Yap).ToList(); if (k.Blok.Count > 0) k.Diger = gr.Where(b => !Cevrilir(b)).SelectMany(b => b.Satirlar).Select(s => new[] { MathF.Round(s.Kutu.Left), MathF.Round(s.Kutu.Top), MathF.Round(s.Kutu.Right), MathF.Round(s.Kutu.Bottom) }).ToList(); return k;
    }
    /// <summary>Tek renkli ya da bütünüyle saydam resim: okumaya değmez.</summary>
    static bool Bos(byte[] p) { int ilk = -1; int n = 0; for (int i = 0; i < p.Length; i += 4 * Math.Max(1, p.Length / 4 / 20000)) { if (p[i + 3] < 12) continue; int r = p[i] >> 4 << 8 | p[i + 1] >> 4 << 4 | p[i + 2] >> 4; if (ilk < 0) ilk = r; else if (Math.Abs((r >> 8) - (ilk >> 8)) + Math.Abs((r >> 4 & 15) - (ilk >> 4 & 15)) + Math.Abs((r & 15) - (ilk & 15)) > 2) if (++n > 24) return false; } return ilk < 0 || n <= 24 && !Saydamli(p); }
    static bool Saydamli(byte[] p) { int a = 0, b = 0; for (int i = 3; i < p.Length; i += 4 * Math.Max(1, p.Length / 4 / 20000)) if (p[i] < 40) a++; else if (p[i] > 200) b++; return a > 30 && b > 30; }
}

/// <summary>Yazarken: çevirisi olan resimleri işler. Sonuçlar projede saklanır, aynı çeviri ikinci kurulumda yeniden çizilmez.</summary>
public sealed class ResimYazici : IResimAlici, IDisposable
{
    readonly Proje _p; readonly Gunluk _g; readonly CancellationToken _i; readonly IMetinAlici _m; readonly Dictionary<string, Proje.GorselKaydi> _var; readonly List<byte[]> _font; readonly string _klasor; Ocr _ocr; YaziTipleri _yt; YaziDegistirici _d; readonly Dictionary<string, byte[]> _hazir = new(); public int Yazilan, Elenen; public readonly List<string> Nedenler = new();
    public ResimYazici(Proje p, IMetinAlici m, List<byte[]> font, Gunluk g, CancellationToken i) { _p = p; _g = g; _i = i; _m = m; _font = font; _var = p.Gorseller(); _klasor = Path.Combine(p.Klasor, "gorsel"); }
    public void Dispose() { _d?.Dispose(); _yt?.Dispose(); _ocr?.Dispose(); } public bool Ilgili(string ad, int en, int boy) => ResimKurali.Uygun(ad, en, boy) && _var.Count > 0;
    public byte[] Al(Resim r)
    {
        _i.ThrowIfCancellationRequested(); if (!_var.TryGetValue(r.Kimlik, out var v) || v.Durum is "yok" || v.Kaynak == null) return null; var k = JsonSerializer.Deserialize<ResimKaydi>(v.Kaynak); if (k.Blok.Count == 0 || k.En != r.En || k.Boy != r.Boy) return null; var b = k.Blok.Select(ResimKaydi.Ac).ToList(); var tr = new string[b.Count]; for (int n = 0; n < b.Count; n++) tr[n] = _m.Al(ResimKurali.Metin(r.Kimlik, r.Ad, n, b[n], b)); if (v.Durum == "kapali" || tr.All(t => t == null)) return null; if (Enumerable.Range(0, tr.Length).All(n => tr[n] == null || Ocr.Yalin(tr[n]) == Ocr.Yalin(b[n].Metin))) { Kaydet(r, v, null, "ayni"); return null; }
        var an = Convert.ToHexString(XxHash64.Hash(Encoding.UTF8.GetBytes(v.Ozet + "\u0001" + string.Join("\u0001", tr) + "\u0001" + Surum)));
        if (_hazir.TryGetValue(an, out var h)) return h == null ? null : (byte[])h.Clone(); var dosya = Path.Combine(_klasor, an + ".png"); if (File.Exists(dosya)) { var g = ResimDosyasi.Coz(File.ReadAllBytes(dosya)); if (g.Length == r.En * r.Boy * 4) { Yazilan++; Kaydet(r, v, dosya, "tamam"); return _hazir[an] = g; } } if (File.Exists(dosya + ".yok")) { Elenen++; return _hazir[an] = null; }
        var p = r.Piksel(); if (p == null || ResimKurali.Ozet(p) != v.Ozet) return null; if (_d == null) { YaziTipleri.Indir(_g, _i).GetAwaiter().GetResult(); _ocr = new Ocr(); _yt = new YaziTipleri(_font); _d = new YaziDegistirici(_yt, _ocr, _g); } _g?.Ilerle($"Resimler çiziliyor ({Yazilan + Elenen + 1})", double.NaN); int oldu = 0; var sure = System.Diagnostics.Stopwatch.StartNew(); var neden = new List<string>(); var y = (byte[])p.Clone();
        SKRectI? Sinir(YaziBlogu x) { if (r.Parcalar is not { Count: > 1 }) return null; var o = x.Kutu; var pr = r.Parcalar.Where(q => q.X <= o.MidX && q.Y <= o.MidY && q.X + q.En >= o.MidX && q.Y + q.Boy >= o.MidY).OrderBy(q => (long)q.En * q.Boy).FirstOrDefault(); return pr.En > 0 ? new SKRectI(Math.Max(0, pr.X), Math.Max(0, pr.Y), Math.Min(r.En, pr.X + pr.En), Math.Min(r.Boy, pr.Y + pr.Boy)) : null; } oldu = Ciz(_d, y, r.En, r.Boy, b, tr, ResimKaydi.Kutular(k.Diger).ToList(), Sinir, r.Parcalar is not { Count: > 1 }, (n, s) => { if (!s.Oldu) neden.Add($"{(n < 0 ? "" : b[n].Metin.Replace('\n', '/') + ": ")}{s.Neden}"); }, _i);
        foreach (var x in neden) { Nedenler.Add($"{r.Ad}: {x}"); _g?.Ayrinti($"{r.Ad}: {x}"); } if (sure.ElapsedMilliseconds > 6000) _g?.Ayrinti($"{r.Ad} ({r.En}x{r.Boy}): {sure.Elapsed.TotalSeconds:0.0} sn sürdü"); Directory.CreateDirectory(_klasor); var asil = Path.Combine(_klasor, v.Ozet + "_asil.png"); if (!File.Exists(asil)) File.WriteAllBytes(asil, ResimDosyasi.Kodla(p, r.En, r.Boy, ".png")); if (oldu == 0) { File.WriteAllLines(dosya + ".yok", neden); Elenen++; Kaydet(r, v, null, "elendi"); return _hazir[an] = null; } File.WriteAllBytes(dosya, ResimDosyasi.Kodla(y, r.En, r.Boy, ".png")); Yazilan++; Kaydet(r, v, dosya, "tamam"); return _hazir[an] = y;
    }
    /// <summary>Resimdeki yazıları çevirileriyle değiştirir; değişen yazı sayısını döner.</summary>
    /// <param name="butun">Tek bir resim (atlas değil): yazılarının çoğu değiştirilemiyorsa yarı İngilizce yarı Türkçe kalmasın diye hiçbirine dokunulmaz.</param>
    internal static int Ciz(YaziDegistirici d, byte[] y, int en, int boy, List<YaziBlogu> b, string[] tr, List<SKRect> diger, Func<YaziBlogu, SKRectI?> sinir, bool butun, Action<int, YaziDegistirici.Sonuc> bilgi, CancellationToken iptal)
    {
        // yan yana ya da alt alta duran bloklar aynı cümlenin parçalarıdır: hepsi değişir ya da hiçbiri ("This game contains scenes" + "ve vahşet içerir" olmasın)
        var asil = (byte[])y.Clone(); int oldu = 0, olan = 0, olmayan = 0; foreach (var grup in Kumeler(b))
        {
            var is_ = grup.Where(n => tr[n] != null && Ocr.Yalin(tr[n]) != Ocr.Yalin(b[n].Metin)).ToList(); /* marka, ad: resim olduğu gibi kalır */ if (is_.Count == 0) continue; var once = is_.Count > 1 ? (byte[])y.Clone() : null; int o0 = oldu; bool kotu = false;
            foreach (var n in is_) { YaziDegistirici.Sonuc s; try { s = d.Degistir(y, en, boy, b[n], tr[n], sinir?.Invoke(b[n]), iptal, b.Where((_, j) => j != n).SelectMany(x => x.Satirlar).Select(x => x.Kutu).Concat(diger)); } catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or InvalidOperationException or OverflowException or Microsoft.ML.OnnxRuntime.OnnxRuntimeException) { s = new(false, e.Message, null, 0, 0); } bilgi?.Invoke(n, s); if (s.Oldu) oldu++; else kotu = true; }
            // aynı satırdaki iki yazının arasında okunamamış bir sözcük varsa cümle yarım kalır
            if (!kotu && is_.Count > 1) foreach (var i in is_) foreach (var j in is_) { var u = b[i].Kutu; var v = b[j].Kutu; float bh = Math.Min(b[i].Boy, b[j].Boy); if (i == j || v.Left - u.Right < bh * 0.9f || !AyniSatir(b[i], b[j], out _) || is_.Any(q => q != i && q != j && b[q].Kutu.MidX > u.Right && b[q].Kutu.MidX < v.Left) || !Dolu(asil, en, boy, new SKRect(u.Right + bh * 0.2f, Math.Max(u.Top, v.Top), v.Left - bh * 0.2f, Math.Min(u.Bottom, v.Bottom)), u)) continue; kotu = true; bilgi?.Invoke(i, new(false, "aradaki sözcük okunamadı, satır aslı gibi bırakıldı", null, 0, 0)); }
            int harf = is_.Sum(n => b[n].Metin.Count(char.IsLetter)); if (kotu) { olmayan += harf; if (once != null && oldu > o0) { Buffer.BlockCopy(once, 0, y, 0, y.Length); oldu = o0; } } else olan += harf;
        }
        if (butun && oldu > 0 && olan < olmayan * 3) { Buffer.BlockCopy(asil, 0, y, 0, y.Length); bilgi?.Invoke(-1, new(false, "yazıların çoğu değiştirilemedi, resim bütünüyle aslı gibi bırakıldı", null, 0, 0)); return 0; } return oldu;
    }
    /// <summary>İki yazı aynı satırda mı duruyor (satır eğik olabilir); ara: aralarındaki boşluk.</summary>
    static bool AyniSatir(YaziBlogu a, YaziBlogu b, out float ara)
    {
        ara = 0; float h = Math.Max(a.Boy, b.Boy), k = Math.Min(a.Boy, b.Boy); if (h > k * 1.35f || a.Satirlar.Count > 1 || b.Satirlar.Count > 1) return false; var s = a.Satirlar[0]; var t = b.Satirlar[0]; float aci = (s.En > t.En ? s : t).Aci * MathF.PI / 180, dx = t.Orta.X - s.Orta.X, dy = t.Orta.Y - s.Orta.Y; if (MathF.Abs(aci) > 0.7f) return false; ara = MathF.Abs(dx * MathF.Cos(aci) + dy * MathF.Sin(aci)) - (s.En + t.En) / 2; return ara > -h * 0.5f && MathF.Abs(-dx * MathF.Sin(aci) + dy * MathF.Cos(aci)) < k * 0.6f;
    }
    /// <summary>Aradaki boşluk gerçekten boş mu, yoksa yanındaki yazı kadar karşıtlık taşıyan bir şey mi var?</summary>
    static bool Dolu(byte[] p, int en, int boy, SKRect k, SKRect yazi)
    {
        List<int> Par(SKRect r) { var l = new List<int>(); for (int y = Math.Max(0, (int)r.Top); y < Math.Min(boy, r.Bottom); y++) for (int x = Math.Max(0, (int)r.Left); x < Math.Min(en, r.Right); x++) { int i = (y * en + x) * 4; l.Add((p[i] * 3 + p[i + 1] * 6 + p[i + 2]) / 10 * p[i + 3] / 255); } return l; } var a = Par(k); var z = Par(yazi); if (a.Count < 20 || z.Count < 20) return false; int Orta(List<int> l) => l.Order().ElementAt(l.Count / 2); int za = Orta(z), fark = z.Select(v => Math.Abs(v - za)).Order().ElementAt((int)(z.Count * 0.92)); if (fark < 12) return false; int aa = Orta(a); return a.Count(v => Math.Abs(v - aa) > fark * 0.4f) > a.Count * 0.06f;
    }
    /// <summary>Birbirine bitişik yazı blokları: aralarında bir satır boyundan az boşluk olan, boyu yakın bloklar.</summary>
    internal static List<List<int>> Kumeler(List<YaziBlogu> b)
    {
        var u = Enumerable.Range(0, b.Count).ToArray(); int K(int i) => u[i] == i ? i : u[i] = K(u[i]); for (int i = 0; i < b.Count; i++) for (int j = i + 1; j < b.Count; j++) { var x = b[i].Kutu; var z = b[j].Kutu; float h = Math.Max(b[i].Boy, b[j].Boy), k = Math.Min(b[i].Boy, b[j].Boy); if (h > k * 1.6f) continue; float dx = Math.Max(0, Math.Max(x.Left, z.Left) - Math.Min(x.Right, z.Right)), dy = Math.Max(0, Math.Max(x.Top, z.Top) - Math.Min(x.Bottom, z.Bottom)); /* yan yana, aynı satırda duranlar arada okunamayan sözcük olsa da aynı cümledir */ if (dx < h * 0.9f && dy < h * 0.7f || AyniSatir(b[i], b[j], out var ara) && ara < h * 5) u[K(i)] = K(j); } return Enumerable.Range(0, b.Count).GroupBy(K).Select(g => g.ToList()).ToList();
    }
    const string Surum = "20"; void Kaydet(Resim r, Proje.GorselKaydi v, string dosya, string durum) { if (v.Durum == durum && v.Dosya == dosya) return; _var[r.Kimlik] = v with { Durum = durum, Dosya = dosya }; _p.GorselYaz(_var[r.Kimlik]); }
}
