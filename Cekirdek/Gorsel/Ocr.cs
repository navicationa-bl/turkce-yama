using System.Text;
using RapidOcrNet;
using SkiaSharp;

namespace TurkceYama.Gorsel;

/// <summary>Resimde okunan bir satır: köşeleri sol üstten başlayıp saat yönünde.</summary>
public sealed class OcrSatir
{
    public string Metin; public float Guven; public SKPoint[] Kose;
    public float En => (Uz(Kose[0], Kose[1]) + Uz(Kose[3], Kose[2])) / 2; public float Boy => (Uz(Kose[0], Kose[3]) + Uz(Kose[1], Kose[2])) / 2;
    /// <summary>Yazının eğimi (derece); düz yazıda 0.</summary>
    public float Aci => MathF.Atan2(Kose[1].Y + Kose[2].Y - Kose[0].Y - Kose[3].Y, Kose[1].X + Kose[2].X - Kose[0].X - Kose[3].X) * 180 / MathF.PI;
    public SKPoint Orta => new((Kose[0].X + Kose[1].X + Kose[2].X + Kose[3].X) / 4, (Kose[0].Y + Kose[1].Y + Kose[2].Y + Kose[3].Y) / 4);
    public SKRect Kutu => new(Kose.Min(p => p.X), Kose.Min(p => p.Y), Kose.Max(p => p.X), Kose.Max(p => p.Y));
    static float Uz(SKPoint a, SKPoint b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}

/// <summary>Resimlerdeki yazıyı okur (PP-OCRv5, ONNX). Saydam zemin karşıt renkle doldurulur, küçük resim büyütülür, büyük atlas parça parça taranır.</summary>
public sealed class Ocr : IDisposable
{
    readonly RapidOcr _o = new(); static readonly RapidOcrOptions Ayar = RapidOcrOptions.PythonCompat with { Padding = 0, LimitSideLen = 32, WidthHeightRatio = -1f, MaxSideLen = 1600, TextScore = 0.45f, DoAngle = false, RecMaxDegreeOfParallelism = 2 };
    static bool? _yuklenir;
    /// <summary>Okuyucunun yerel kitaplığı bu bilgisayarda yüklenebiliyor mu? Microsoft Visual C++ çalışma zamanı kurulu olmayan Windows'ta yüklenemez. Tam yolla denenir: Windows'un kendi eski onnxruntime'ı yanıltmasın.</summary>
    public static bool Kullanilabilir { get => _yuklenir ??= new[] { "", Path.Combine("runtimes", "win-x64", "native") }.Select(k => Path.Combine(AppContext.BaseDirectory, k, "onnxruntime.dll")).FirstOrDefault(File.Exists) is { } y && System.Runtime.InteropServices.NativeLibrary.TryLoad(y, out _); internal set => _yuklenir = value; }
    public const string EksikAdres = "https://aka.ms/vc14/vc_redist.x64.exe", EksikNotu = "Resimlerdeki yazılar atlandı: bu bilgisayarda Microsoft Visual C++ çalışma zamanı yok. " + EksikAdres + " adresinden kurup yeniden \"Türkçe Yap\" dersen resimler de çevrilir.";
    public Ocr() { var k = Path.Combine(AppContext.BaseDirectory, "models", "v5"); _o.InitModels(Path.Combine(k, RapidOcr.DefaultDetModelPath), Path.Combine(k, RapidOcr.DefaultClsModelPath), Path.Combine(k, RapidOcr.DefaultRecModelPath), Path.Combine(k, RapidOcr.DefaultKeysFilePath), Math.Clamp(Environment.ProcessorCount / 3, 1, 4)); try { System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal; } catch (System.ComponentModel.Win32Exception) { } }
    public void Dispose() => _o.Dispose();

    /// <summary>Saydam zeminin üstünde görünmesi için karşıt renk: açık yazıya siyah, koyu yazıya beyaz.</summary>
    static byte Zemin(byte[] p) { long l = 0, a = 0; for (int i = 0; i < p.Length; i += 16) { int q = p[i + 3]; l += (p[i] * 299 + p[i + 1] * 587 + p[i + 2] * 114) / 1000 * q; a += q; } return a == 0 ? (byte)0 : l / a > 128 ? (byte)0 : (byte)255; }
    static SKBitmap Duz(byte[] p, int en, int boy, byte z) { var b = new SKBitmap(new SKImageInfo(en, boy, SKColorType.Rgba8888, SKAlphaType.Opaque)); var s = b.GetPixelSpan(); var h = System.Runtime.InteropServices.MemoryMarshal.CreateSpan(ref System.Runtime.InteropServices.MemoryMarshal.GetReference(s), s.Length); for (int i = 0; i < p.Length; i += 4) { int a = p[i + 3]; h[i] = (byte)((p[i] * a + z * (255 - a)) / 255); h[i + 1] = (byte)((p[i + 1] * a + z * (255 - a)) / 255); h[i + 2] = (byte)((p[i + 2] * a + z * (255 - a)) / 255); h[i + 3] = 255; } return b; }

    /// <summary>
    /// Önce küçültülmüş resimde yazı izi aranır (ucuz); iz yoksa resim geçilir. Bulunan bölgeler asıl çözünürlükten, harf boyu okumaya en uygun olacak ölçekte okunur.
    /// </summary>
    /// <param name="ince">Küçük yazı da aransın (arayüz atlası gibi, büyük resimde ufak yazı beklenen yerler).</param>
    public List<OcrSatir> Oku(byte[] rgba, int en, int boy, CancellationToken iptal = default, bool ince = false)
    {
        using var b = Duz(rgba, en, boy, Zemin(rgba)); int uz = Math.Max(en, boy); var iz = new List<SKRect>(); float k1 = uz < 200 ? Math.Min(3, 420f / uz) : Math.Min(1, 640f / uz); iz.AddRange(Izler(b, k1, iptal)); if (uz * k1 > 330) iz.AddRange(Izler(b, 224f / uz, iptal));
        if (ince && uz > 900) { const int P = 1024, O = 120; for (int y = 0; y < boy; y += P - O) { for (int x = 0; x < en; x += P - O) { iptal.ThrowIfCancellationRequested(); int w = Math.Min(P, en - x), h = Math.Min(P, boy - y); if (w >= 24 && h >= 12) { using var k = Parca(b, new SKRectI(x, y, x + w, y + h)); foreach (var r in Izler(k, 0.8f, iptal)) { r.Offset(x, y); iz.Add(r); } } if (x + w >= en) break; } if (y + P >= boy) break; } }
        if (iz.Count == 0) return new(); var l = new List<OcrSatir>(); foreach (var (kutu, h) in Bolge(iz, en, boy)) { iptal.ThrowIfCancellationRequested(); float k = Math.Clamp(44f / h, 0.2f, 4); k = Math.Min(k, 1300f / Math.Max(kutu.Width, kutu.Height)); using var p = Parca(b, kutu); l.AddRange(Tek(p, kutu.Left, kutu.Top, k, iptal)); } for (int i = 0; i < l.Count; i++) if (l[i].Boy > l[i].En * 1.6f && (l[i].Metin.Length > 2 || l[i].Boy > l[i].En * 3.5f) && Dikey(b, l[i].Kutu, iptal) is { } d) l[i] = d;
        // ters yöndeki dikey yazı ilk okumada hiç çıkmayabilir: karşılığı olmayan uzun izler de çevrilip okunur
        foreach (var r in iz.Where(r => r.Width >= 8 && r.Height > r.Width * 2.2f).OrderByDescending(r => r.Width * r.Height).Take(16)) { iptal.ThrowIfCancellationRequested(); if (l.Any(s => Ortusme(s.Kutu, r) > 0.3f)) continue; if (Dikey(b, r, iptal) is { } d) l.Add(d); }
        l.RemoveAll(s => MathF.Abs(s.Aci) > 45 && (s.Guven < 0.85f || s.Metin.Count(char.IsLetter) < 4)) /* zincir, çit gibi dokular dikey yazı sanılabilir */; return Birlestir(Sec(l));
    }
    /// <summary>Dikey duran yazı: bölge iki yöne de çevrilip okunur, iyi okunan yön alınır. Köşeler okuma yönüne göre sıralanır, yazı 90 derece eğik sayılır.</summary>
    OcrSatir Dikey(SKBitmap b, SKRect kutu, CancellationToken iptal)
    {
        float w0 = kutu.Width; kutu.Inflate(w0 * 0.3f, w0 * 0.5f); var k = new SKRectI(Math.Max(0, (int)kutu.Left), Math.Max(0, (int)kutu.Top), Math.Min(b.Width, (int)kutu.Right + 1), Math.Min(b.Height, (int)kutu.Bottom + 1)); int w = k.Width, h = k.Height; if (w < 6 || h < 12) return null; using var p = Parca(b, k); OcrSatir en = null; float enP = 0;
        for (int yon = 0; yon < 2; yon++)
        {
            // 0: yukarıdan aşağı okunan yazı, saatin tersine çevrilince düzelir; 1: aşağıdan yukarı okunan
            using var c = new SKBitmap(new SKImageInfo(h, w, SKColorType.Rgba8888, SKAlphaType.Opaque)); using (var t = new SKCanvas(c)) { if (yon == 0) { t.Translate(0, w); t.RotateDegrees(-90); } else { t.Translate(h, 0); t.RotateDegrees(90); } t.DrawBitmap(p, 0, 0); }
            foreach (var s in Birlestir(Tek(c, 0, 0, Math.Clamp(44f / w0, 0.2f, 4), iptal))) { float pu = (s.Guven - 0.35f) * MathF.Sqrt(Math.Min(24, s.Metin.Length)); if (s.En < s.Boy * 1.4f || MathF.Abs(s.Aci) > 12 || pu <= enP) continue; int y = yon; enP = pu; en = new OcrSatir { Metin = s.Metin, Guven = s.Guven, Kose = s.Kose.Select(q => y == 0 ? new SKPoint(k.Left + w - q.Y, k.Top + q.X) : new SKPoint(k.Left + q.Y, k.Top + h - q.X)).ToArray() }; }
        }
        return en;
    }

    // ================= okuma yanlışları =================
    static readonly (string a, string b)[] Karisan = { ("9", "g"), ("0", "o"), ("1", "l"), ("1", "i"), ("5", "s"), ("8", "b"), ("6", "b"), ("6", "g"), ("4", "a"), ("3", "e"), ("7", "t"), ("$", "s"), ("|", "l"), ("|", "i"), ("!", "i"), ("rn", "m"), ("s", "g"), ("q", "g"), ("l", "i"), ("i", "l"), ("u", "v"), ("v", "y"), ("c", "e"), ("e", "c"), ("ii", "u"), ("cl", "d"), ("m", "rn") };
    static readonly string[] Baglac = { "the", "this", "will", "and", "you", "with", "to", "of", "is", "we", "us" };
    static readonly HashSet<string> SikKisa = new("a i in on to of as at is it an or up me we he be by my no so do go us am if the and for you are not but all can her was one our out day get has him his how man new now old see two way who did its let put say she too use off any own set end red top run big bad low may few yet ago far try ask men eat hit win war gun key box car bed sun sea sky ice".Split(' '), StringComparer.Ordinal);
    /// <summary>Okuyucunun karıştırdığı harfler ve araya giren boşluklar, ancak sonuç bilinen bir İngilizce sözcük oluyorsa düzeltilir ("Re9ister" → "Register", "Instruct ion" → "Instruction").</summary>
    public static string Duzelt(string s)
    {
        static bool Bil(string x) => Ceviri.Suzgec.IngilizceKelime(x); static string Oz(string x) => x.Trim('.', ',', ';', ':', '"', '\'', '(', ')', '?', '…'); var l = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        for (int i = 0; i < l.Count; i++)
        {
            var o = Oz(l[i]); if (o.Length < 3 || Bil(o) || o.Count(char.IsLetter) < 2 || o.Count(char.IsLetter) * 2 < o.Length) continue; bool buyuk = o.Where(char.IsLetter).Count(char.IsUpper) * 2 > o.Count(char.IsLetter); var k = o.ToLowerInvariant();
            // birden çok rakam harf sanılmış olabilir ("90re" → "gore")
            if (k.Count(char.IsDigit) is > 1 and < 5 && k.Length > 3) { var ad = new List<string> { "" }; foreach (var c in k) { var sec = c switch { '9' => "gq", '0' => "o", '1' => "li", '5' => "s", '8' => "b", '6' => "gb", '4' => "a", '3' => "e", '7' => "t", '2' => "z", _ => c.ToString() }; ad = ad.SelectMany(x => sec.Select(y => x + y)).Take(64).ToList(); } if (ad.FirstOrDefault(Bil) is { } bl) { l[i] = l[i].Replace(o, buyuk ? bl.ToUpperInvariant() : char.IsUpper(o[0]) ? char.ToUpperInvariant(bl[0]) + bl[1..] : bl); continue; } }
            // yutulan boşluk: "TOGREED", "sustainableFairly"
            if (l.Count > 1 && k.Length > 5 && k.All(char.IsLetter)) { int kes = -1; for (int j = 3; j < o.Length - 2; j++) if (char.IsLower(o[j - 1]) && char.IsUpper(o[j]) && Bil(k[..j]) && Bil(k[j..])) kes = j; if (kes < 0) foreach (var q in Baglac) { if (k.StartsWith(q) && k.Length - q.Length > 3 && Bil(k[q.Length..])) { kes = q.Length; break; } if (k.EndsWith(q) && k.Length - q.Length > 3 && Bil(k[..^q.Length])) { kes = k.Length - q.Length; break; } } if (kes > 0) { int y0 = l[i].IndexOf(o, StringComparison.Ordinal) + kes; l.Insert(i + 1, l[i][y0..]); l[i] = l[i][..y0]; continue; } }
            foreach (var (a, b) in Karisan)
            {
                bool harf = char.IsLetter(a[0]); if (harf && (k.Length < (a is "i" or "l" ? 4 : 5) || o.Any(char.IsDigit))) continue; string bul = null; if (!harf) { var t = k.Replace(a, b); if (t != k && Bil(t)) bul = t; } for (int j = k.IndexOf(a, StringComparison.Ordinal); bul == null && j >= 0; j = k.IndexOf(a, j + 1, StringComparison.Ordinal)) { var t = k[..j] + b + k[(j + a.Length)..]; if (Bil(t)) bul = t; } if (bul == null) continue;
                var y = buyuk ? bul.ToUpperInvariant() : char.IsUpper(o[0]) ? char.ToUpperInvariant(bul[0]) + bul[1..] : bul; l[i] = l[i].Replace(o, y); break;
            }
        }
        if (l.Count > 2) l.RemoveAll(x => x.Length == 1 && x[0] is '.' or ':' or ',' or '\'' or '·' or ';' or '`' && l.IndexOf(x) > 0); // araya karışan leke
        for (int n = 3; n >= 2; n--) for (int i = 0; i + n <= l.Count; i++) { var g = l.GetRange(i, n); if (g.Any(x => !x.All(char.IsLetter))) continue; var t = string.Concat(g); if (t.Length < 6 || !Bil(t) || !g.Any(x => x.Length == 1 && x is not ("a" or "A" or "I") || !Bil(x) || x.Length <= 3 && !SikKisa.Contains(x.ToLowerInvariant())) || g.Skip(1).Any(x => char.IsUpper(x[0]) && !char.IsUpper(g[0][^1]))) continue; l.RemoveRange(i, n); l.Insert(i, t); }
        return System.Text.RegularExpressions.Regex.Replace(string.Join(' ', l), @"\bI/0\b", "I/O");
    }

    /// <summary>İki satırın arasında, ikisini de boydan boya ayıran bir çizgi ya da renk sınırı var mı: tablo gözleri, alt alta düğmeler ayrı yazılardır.</summary>
    public static bool Ayri(byte[] p, int en, int boy, OcrSatir u, OcrSatir a)
    {
        if (MathF.Abs(u.Aci) > 4 || MathF.Abs(a.Aci) > 4) return false; float h = Math.Min(u.Boy, a.Boy); int x0 = Math.Max(0, (int)Math.Min(u.Kutu.Left, a.Kutu.Left)), x1 = Math.Min(en, (int)Math.Max(u.Kutu.Right, a.Kutu.Right)), y0 = Math.Max(0, (int)u.Orta.Y), y1 = Math.Min(boy, (int)a.Orta.Y); if (x1 - x0 < 8) return false; var renk = new List<(float r, float g, float b, float a)>();
        for (int y = y0; y < y1; y++)
        {
            (float r, float g, float b, float a) R(int x) { int i = (y * en + x) * 4; float k = p[i + 3] / 255f; return (p[i] * k, p[i + 1] * k, p[i + 2] * k, p[i + 3]); } float s0 = 0, s1 = 0, s2 = 0, s3 = 0; for (int x = x0; x < x1; x++) { var q = R(x); s0 += q.r; s1 += q.g; s2 += q.b; s3 += q.a; } int n = x1 - x0; var o = (r: s0 / n, g: s1 / n, b: s2 / n, a: s3 / n); int uyan = 0; for (int x = x0; x < x1; x++) { var q = R(x); if (Math.Abs(q.r - o.r) + Math.Abs(q.g - o.g) + Math.Abs(q.b - o.b) + Math.Abs(q.a - o.a) < 60) uyan++; } if (uyan > n * 0.94f) renk.Add(o);
        }
        for (int i = 0; i < renk.Count; i++) for (int j = i + 1; j < renk.Count; j++) if (Math.Abs(renk[i].r - renk[j].r) + Math.Abs(renk[i].g - renk[j].g) + Math.Abs(renk[i].b - renk[j].b) + Math.Abs(renk[i].a - renk[j].a) > 130) return true; return false;
    }
    static SKBitmap Parca(SKBitmap b, SKRectI k) { using var a = new SKBitmap(); b.ExtractSubset(a, k); return a.Copy(); }
    IEnumerable<SKRect> Izler(SKBitmap b, float k, CancellationToken iptal)
    {
        using var g = k == 1 ? b.Copy() : b.Resize(new SKImageInfo(Math.Max(8, (int)(b.Width * k)), Math.Max(8, (int)(b.Height * k)), SKColorType.Rgba8888, SKAlphaType.Opaque), k < 1 ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : new SKSamplingOptions(SKCubicResampler.Mitchell)); const int Pay = 16; using var t = new SKBitmap(new SKImageInfo(g.Width + 2 * Pay, g.Height + 2 * Pay, SKColorType.Rgba8888, SKAlphaType.Opaque)); using (var c = new SKCanvas(t)) { c.Clear(g.GetPixel(0, 0)); c.DrawBitmap(g, Pay, Pay); }
        IReadOnlyList<TextBox> l; try { l = _o.DetectBoxesAsync(t, Ayar, iptal).GetAwaiter().GetResult(); } catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException) { yield break; } foreach (var x in l) { float x0 = x.BoxPoints.Min(q => q.X), x1 = x.BoxPoints.Max(q => q.X), y0 = x.BoxPoints.Min(q => q.Y), y1 = x.BoxPoints.Max(q => q.Y); if (x1 - x0 < 5 || y1 - y0 < 4) continue; yield return new SKRect((x0 - Pay) / k, (y0 - Pay) / k, (x1 - Pay) / k, (y1 - Pay) / k); }
    }
    /// <summary>Birbirine yakın izler tek bölgedir; bölgenin harf boyu ortancadan.</summary>
    static List<(SKRectI kutu, float h)> Bolge(List<SKRect> l, int en, int boy)
    {
        var g = l.Select(r => { float h = Math.Min(r.Width, r.Height); var b = r; b.Inflate(h * 1.3f, h * 0.9f); return (b, hs: new List<float> { h }); }).ToList(); for (bool d = true; d;) { d = false; for (int i = 0; i < g.Count && !d; i++) for (int j = i + 1; j < g.Count && !d; j++) if (g[i].b.IntersectsWith(g[j].b) && Math.Max(g[i].hs.Max(), g[j].hs.Max()) < 4 * Math.Min(g[i].hs.Min(), g[j].hs.Min())) { var u = SKRect.Union(g[i].b, g[j].b); g[i] = (u, g[i].hs.Concat(g[j].hs).ToList()); g.RemoveAt(j); d = true; } }
        return g.Select(x => (new SKRectI(Math.Max(0, (int)x.b.Left), Math.Max(0, (int)x.b.Top), Math.Min(en, (int)x.b.Right + 1), Math.Min(boy, (int)x.b.Bottom + 1)), x.hs.Order().ElementAt(x.hs.Count / 2))).Where(x => x.Item1.Width > 6 && x.Item1.Height > 4).ToList();
    }
    static List<OcrSatir> Sec(List<OcrSatir> l) { var r = new List<OcrSatir>(); foreach (var s in l.Where(s => s.Guven >= (s.Metin.Length < 3 ? 0.8f : 0.55f)).OrderByDescending(s => (s.Guven - 0.35f) * MathF.Sqrt(Math.Min(24, s.Metin.Length)))) { if (r.Any(q => Ortusme(q.Kutu, s.Kutu) > 0.35f)) continue; r.Add(s); } return r; }
    /// <summary>Aynı satırdaki komşu sözcükler tek satırdır.</summary>
    static List<OcrSatir> Birlestir(List<OcrSatir> l)
    {
        var r = l.OrderBy(s => s.Kutu.Left).ToList(); for (bool d = true; d;)
        {
            d = false; for (int i = 0; i < r.Count && !d; i++) for (int j = 0; j < r.Count && !d; j++)
                {
                    if (i == j) continue; var a = r[i]; var b = r[j]; float h = Math.Min(a.Boy, b.Boy), H = Math.Max(a.Boy, b.Boy); if (H > h * 1.55f) continue; bool kisa = a.Metin.Length < 4 || b.Metin.Length < 4; float aci = (a.En >= b.En ? a : b).Aci; if (MathF.Abs(a.Aci - b.Aci) > (kisa ? 14 : 7)) continue; float rad = aci * MathF.PI / 180, c = MathF.Cos(rad), sn = MathF.Sin(rad); float dx = b.Orta.X - a.Orta.X, dy = b.Orta.Y - a.Orta.Y, yatay = dx * c + dy * sn, dikey = -dx * sn + dy * c; if (yatay <= 0 || MathF.Abs(dikey) > h * 0.42f) continue; float ara = yatay - (a.En + b.En) / 2; if (ara > H * 0.95f || ara < -h * 0.6f) continue;
                    // eğim uzun parçadan alınır; köşeler iki parçayı da kapsar
                    float en = a.En + b.En + ara, boy = H, ox = a.Orta.X + c * (en - a.En) / 2, oy = a.Orta.Y + sn * (en - a.En) / 2; SKPoint K(float x, float y) => new(ox + x * c - y * sn, oy + x * sn + y * c); r[Math.Min(i, j)] = new OcrSatir { Metin = a.Metin + " " + b.Metin, Guven = (a.Guven * a.Metin.Length + b.Guven * b.Metin.Length) / (a.Metin.Length + b.Metin.Length), Kose = new[] { K(-en / 2, -boy / 2), K(en / 2, -boy / 2), K(en / 2, boy / 2), K(-en / 2, boy / 2) } }; r.RemoveAt(Math.Max(i, j)); d = true;
                }
        }
        return r.OrderBy(s => s.Kutu.Top).ThenBy(s => s.Kutu.Left).ToList();
    }
    static float Ortusme(SKRect a, SKRect b) { float w = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left), h = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top); return w <= 0 || h <= 0 ? 0 : w * h / Math.Min(a.Width * a.Height, b.Width * b.Height); }

    List<OcrSatir> Tek(SKBitmap b, int ox, int oy, float k, CancellationToken iptal)
    {
        SKBitmap g = b; if (k != 1) { g = b.Resize(new SKImageInfo(Math.Max(1, (int)(b.Width * k)), Math.Max(1, (int)(b.Height * k)), SKColorType.Rgba8888, SKAlphaType.Opaque), k < 1 ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : new SKSamplingOptions(SKCubicResampler.Mitchell)); }
        // kenara yapışık yazı da bulunsun: çevreye zemin renginde pay
        const int Pay = 24; using var t = new SKBitmap(new SKImageInfo(g.Width + 2 * Pay, g.Height + 2 * Pay, SKColorType.Rgba8888, SKAlphaType.Opaque)); using (var c = new SKCanvas(t)) { c.Clear(g.GetPixel(0, 0)); c.DrawBitmap(g, Pay, Pay); } if (!ReferenceEquals(g, b)) g.Dispose();
        try
        {
            var r = _o.Detect(t, Ayar, iptal); return r.TextBlocks.Where(x => Kirp(x.Text).Length > 0 && x.CharScores is { Length: > 0 }).Select(x =>
            {
                var s = new OcrSatir { Metin = Kirp(x.Text), Guven = x.CharScores.Average(), Kose = x.BoxPoints.Select(q => new SKPoint((q.X - Pay) / k + ox, (q.Y - Pay) / k + oy)).ToArray() };
                // baştan ve sondan atılan işaretlerin yeri kutudan da çıkar
                { var ham = x.Text.Trim(); int bas = ham.IndexOf(s.Metin, StringComparison.Ordinal); if (bas >= 0 && ham.Length > s.Metin.Length) { float top = ham.Sum(c => char.IsLetterOrDigit(c) ? 1f : 0.7f), b0 = ham[..bas].Sum(c => char.IsLetterOrDigit(c) ? 1f : 0.7f) / top, b1 = ham[(bas + s.Metin.Length)..].Sum(c => char.IsLetterOrDigit(c) ? 1f : 0.7f) / top; SKPoint A(SKPoint u, SKPoint v, float t) => new(u.X + (v.X - u.X) * t, u.Y + (v.Y - u.Y) * t); var (k0, k1, k2, k3) = (s.Kose[0], s.Kose[1], s.Kose[2], s.Kose[3]); s.Kose[0] = A(k0, k1, b0); s.Kose[3] = A(k3, k2, b0); s.Kose[1] = A(k0, k1, 1 - b1); s.Kose[2] = A(k3, k2, 1 - b1); } }
                // sözcüğe yapışık duran işaret ("%UNDER") yandaki süsün izidir; kutu da onun kadar daralır
                var m = System.Text.RegularExpressions.Regex.Match(s.Metin, @"^[%&#@]+(?=\p{L}{2})"); if (m.Success) { float pay = m.Length / (float)s.Metin.Length; SKPoint A(SKPoint u, SKPoint v) => new(u.X + (v.X - u.X) * pay, u.Y + (v.Y - u.Y) * pay); s.Kose[0] = A(s.Kose[0], s.Kose[1]); s.Kose[3] = A(s.Kose[3], s.Kose[2]); s.Metin = s.Metin[m.Length..]; } return s;
            }).ToList();
        } catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException) { return new(); }
    }

    /// <summary>Çerçeve ve süs çizgilerinin harf sanılan izleri baştan ve sondan atılır.</summary>
    static string Kirp(string s) { s = s.Trim().Trim('(', ')', '[', ']', '{', '}', '|', '/', '\\', '_', '~', '*', '=', '<', '>', '^', '`', '·', '•', ' '); return s.TrimEnd('-', ',').Trim(); }
    /// <summary>İki yazının benzerliği (0-1): büyük/küçük harf, aksan ve boşluk farkı sayılmaz.</summary>
    public static float Benzer(string a, string b) { a = Yalin(a); b = Yalin(b); if (a.Length == 0 || b.Length == 0) return a.Length == b.Length ? 1 : 0; var d = new int[b.Length + 1]; for (int j = 0; j <= b.Length; j++) d[j] = j; for (int i = 1; i <= a.Length; i++) { int cap = d[0]; d[0] = i; for (int j = 1; j <= b.Length; j++) { int t = d[j]; d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), cap + (a[i - 1] == b[j - 1] ? 0 : 1)); cap = t; } } return 1 - d[b.Length] / (float)Math.Max(a.Length, b.Length); }
    public static string Yalin(string s) { var sb = new StringBuilder(); foreach (var c in s.ToLowerInvariant().Normalize(NormalizationForm.FormD)) { if (char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue; var h = c switch { 'ı' or 'l' or '1' or '|' or '!' => 'i', '0' => 'o', '5' => 's', _ => c }; if (char.IsLetterOrDigit(h)) sb.Append(h); } return sb.ToString(); }
}
