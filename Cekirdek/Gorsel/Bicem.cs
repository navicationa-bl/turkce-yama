using SkiaSharp;

namespace TurkceYama.Gorsel;

/// <summary>
/// Çizerek ölçme: İngilizce yazı, silinmiş zeminin üstüne yeniden çizilir ve resimdekiyle karşılaştırılır. Yazı tipi, boy, kalınlık, yumuşaklık, dış çizgi ve gölge, çizim aslına
/// en çok benzeyene dek ayarlanır; renkler her denemede en küçük karelerle çözülür (küçük yazıda hiçbir piksel tam renginde olmadığı için ölçülemez). Türkçesi aynı ayarlarla çizilir.
/// </summary>
public sealed partial class YaziDegistirici
{
    /// <summary>Yazının çizim ayarları; uzunluklar çalışma alanının pikselidir.</summary>
    sealed class Bicem
    {
        public YaziTipleri.Aday A; public float Egim; public bool Aralikli, Keskin; /* Keskin: kenarları yumuşatılmamış piksel yazı */
        /// <summary>İngilizce satırın yeri: boy, yatay oran, harf arası, ilk harfin solu, taban çizgisi.</summary>
        public float Boyut, Yatay = 1, Aralik, X, Y; public float BoyC = 1, YatC = 1, DX, DY;
        /// <summary>Harflerin yazı tipine göre kalınlaştırılması (eksi: inceltilmesi) ve kenar yumuşaklığı (gauss sigması).</summary>
        public float Kalin, Bulanik;
        /// <summary>Dış çizgiler, içten dışa: harfin kenarından uzaklık.</summary>
        public float[] Cizgi = Array.Empty<float>(); public bool Golge; public float GolgeX, GolgeY, GolgeBul;
        /// <summary>Katman renkleri (saydamlıkla çarpılmış, 0-255): dolgu (1 ya da yukarıdan aşağı 3), çizgiler, gölge.</summary>
        public float[][] Renk; public int Dolgu = 1; public float Hata = 9, Puan = 9, Murekkep;
        public Bicem Kopya() => (Bicem)MemberwiseClone(); public float Dis => Cizgi.Length > 0 ? Cizgi[^1] : 0;
        /// <summary>Çizginin ve gölgenin harf gövdesinden taşması.</summary>
        public float Tasma => Dis + Math.Max(0, Kalin) + Bulanik * 2 + (Golge ? Math.Max(Math.Abs(GolgeX), Math.Abs(GolgeY)) + GolgeBul * 2 : 0);
        public Bicem Olcekle(float k) { var b = Kopya(); b.Boyut *= k; b.Aralik *= k; b.X *= k; b.Y *= k; b.Kalin *= k; b.Bulanik = b.Bulanik < 0.5f && k > 1 ? 0 : b.Bulanik * k; b.Cizgi = b.Cizgi.Select(c => c * k).ToArray(); b.GolgeX *= k; b.GolgeY *= k; b.GolgeBul *= k; return b; }
        public override string ToString() => $"{A?.Ad} hata {Hata:0.00} boy {Boyut:0.0} yatay {Yatay:0.00} aralık {Aralik:0.0} kalın {Kalin:0.00} yumuşak {Bulanik:0.00} çizgi {string.Join("/", Cizgi.Select(c => c.ToString("0.0")))} gölge {(Golge ? $"{GolgeX:0.0},{GolgeY:0.0},{GolgeBul:0.0}" : "-")} renk {(Renk == null ? "" : string.Join(" ", Renk.Select(r => string.Join(",", r.Select(x => ((int)x).ToString())))))}{(Keskin ? " keskin" : "")}";
    }
    /// <summary>Satırın çevresi: resmin kendisi (O) ve yazısı silinmiş hâli (Z), saydamlıkla çarpılmış.</summary>
    sealed class Pencere
    {
        public readonly int X, Y, W, H; public readonly float[] O, Z; public readonly float Fark; public bool Saydamli { get { int s = 0; for (int i = 3; i < Z.Length; i += 4) if (Z[i] < 13) s++; return s > W * H * 0.6f; } }
        public Pencere(Alan_ a, byte[] zemin, SKRect k)
        {
            X = Math.Max(0, (int)MathF.Floor(k.Left)); Y = Math.Max(0, (int)MathF.Floor(k.Top)); W = Math.Min(a.W, (int)MathF.Ceiling(k.Right)) - X; H = Math.Min(a.H, (int)MathF.Ceiling(k.Bottom)) - Y; if (W < 4 || H < 4) { W = H = 0; O = Z = Array.Empty<float>(); return; } O = Carp(a.P, a.W); Z = Carp(zemin, a.W); double t = 0; for (int i = 0; i < W * H; i++) t += Uzak(O, Z, i * 4); Fark = (float)t;
        }
        float[] Carp(byte[] p, int en) { var r = new float[W * H * 4]; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { int i = ((Y + y) * en + X + x) * 4, j = (y * W + x) * 4; float al = p[i + 3] / 255f; r[j] = p[i] * al; r[j + 1] = p[i + 1] * al; r[j + 2] = p[i + 2] * al; r[j + 3] = p[i + 3]; } return r; }
    }
    /// <summary>İki pikselin farkı; tek piksellik dizi her yerle karşılaştırılabilir.</summary>
    static float Uzak(float[] a, float[] b, int i) { int j = a.Length == 4 ? 0 : i; return (Math.Abs(a[j] - b[i]) + Math.Abs(a[j + 1] - b[i + 1]) + Math.Abs(a[j + 2] - b[i + 2])) / 3f + Math.Abs(a[j + 3] - b[i + 3]); }
    /// <summary>Kenar boyunca düşen ara tonlu piksel: piksel yazıda sıfıra yakın, yumuşatılmış yazıda bire yakın. Kalın harfte de yanılmaz, çünkü alana değil kenar uzunluğuna oranlanır.</summary>
    static float Keskinlik(Pencere p)
    {
        int n = p.W * p.H; bool sy = p.Saydamli; var t = new float[n]; var l = new List<float>(); for (int i = 0; i < n; i++) { t[i] = sy ? Math.Abs(p.O[i * 4 + 3] - p.Z[i * 4 + 3]) : Uzak(p.O, p.Z, i * 4); if (t[i] > 12) l.Add(t[i]); } if (l.Count < 6) return 1; l.Sort(); float ust = l[(int)(l.Count * 0.85)]; int ara = 0; double kenar = 0; for (int y = 0; y < p.H - 1; y++) for (int x = 0; x < p.W - 1; x++) { int i = y * p.W + x; float v = Math.Min(1, t[i] / ust); if (v is > 0.08f and < 0.9f) ara++; kenar += Math.Abs(v - Math.Min(1, t[i + 1] / ust)) + Math.Abs(v - Math.Min(1, t[i + p.W] / ust)); } return (float)(ara / Math.Max(1, kenar * 0.785));
    }
    /// <summary>Resimdeki yazının kenar yumuşaklığı (gauss sigması), hiçbir yazı tipine bakmadan: yanlış hizalı çizim, bulanıklaştırılınca aslına daha çok benzer; sınır bunu önler.</summary>
    static float Yumusaklik(Pencere p)
    {
        int n = p.W * p.H; var t = new float[n]; var l = new List<float>(); bool sy = p.Saydamli; /* saydam zeminde kenarı yalnız saydamlık gösterir, içteki çizgi rengi yanıltmaz */ for (int i = 0; i < n; i++) { t[i] = sy ? Math.Abs(p.O[i * 4 + 3] - p.Z[i * 4 + 3]) : Uzak(p.O, p.Z, i * 4); if (t[i] > 6) l.Add(t[i]); } if (l.Count < 6) return 0; l.Sort(); float ust = Math.Max(1, l[(int)(l.Count * 0.85)]); double s = 0, c = 0; for (int i = 0; i < n; i++) t[i] = Math.Min(1, t[i] / ust); for (int y = 0; y < p.H - 1; y++) for (int x = 0; x < p.W - 1; x++) { int i = y * p.W + x; s += 4 * t[i] * (1 - t[i]); c += Math.Abs(t[i] - t[i + 1]) + Math.Abs(t[i] - t[i + p.W]); } if (c < 1) return 0; double g = s / (c * 0.785) / 2.257; return (float)Math.Sqrt(Math.Max(0, g * g - 0.083));
    }

    static void Yazdir(SKCanvas c, SKFont f, string t, float aralik, SKPaint p) { if (aralik <= 0.01f) { c.DrawText(t, 0, 0, SKTextAlign.Left, f, p); return; } float k = 0; foreach (var hr in System.Globalization.StringInfo.GetTextElementEnumerator(t).Say()) { c.DrawText(hr, k, 0, SKTextAlign.Left, f, p); k += f.MeasureText(hr) + aralik; } }
    static SKFont YaziYap(SKTypeface t, Bicem b, float boyut) => new(t, boyut) { SkewX = b.Egim, Subpixel = true, LinearMetrics = true, Hinting = SKFontHinting.None, Edging = SKFontEdging.Antialias };
    /// <summary>Yazının örtüsü (0-1). x: ilk harfin çizim başlangıcı, y: taban çizgisi; ek: kalınlaştırma ya da (eksi) inceltme.</summary>
    static float[] Ortu(SKFont f, string t, Bicem b, float x, float y, float yatay, float aralik, float ek, float bulanik, int W, int H)
    {
        using var bm = new SKBitmap(new SKImageInfo(W, H, SKColorType.Alpha8, SKAlphaType.Premul)); using (var c = new SKCanvas(bm))
        {
            c.Clear(); if (b.Keskin) y = MathF.Round(y); c.Translate(x, y); c.Scale(yatay, 1); using var p = new SKPaint { IsAntialias = true, Color = SKColors.White, StrokeJoin = SKStrokeJoin.Round }; if (ek > 0.04f) { p.Style = SKPaintStyle.StrokeAndFill; p.StrokeWidth = 2 * ek; } Yazdir(c, f, t, aralik / yatay, p);
            if (ek < -0.04f) { p.Style = SKPaintStyle.Stroke; p.StrokeWidth = -2 * ek; p.BlendMode = SKBlendMode.DstOut; Yazdir(c, f, t, aralik / yatay, p); }
        }
        var s = bm.GetPixelSpan(); int sr = bm.RowBytes; var r = new float[W * H]; for (int j = 0; j < H; j++) for (int i = 0; i < W; i++) r[j * W + i] = s[j * sr + i] / 255f; if (b.Keskin) for (int i = 0; i < r.Length; i++) r[i] = Math.Clamp((r[i] - 0.3f) / 0.36f, 0, 1); /* piksel yazı: kenar keskin ama ince çizgiler kopmadan */ return bulanik < 0.2f ? r : Yumusat(r, W, H, bulanik);
    }
    static float[] Yumusat(float[] v, int W, int H, float sigma)
    {
        int n = (int)MathF.Ceiling(sigma * 2.6f); var k = new float[2 * n + 1]; float top = 0; for (int i = -n; i <= n; i++) top += k[i + n] = MathF.Exp(-i * i / (2 * sigma * sigma)); for (int i = 0; i < k.Length; i++) k[i] /= top; var t = new float[v.Length]; var r = new float[v.Length];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { float s = 0; for (int i = Math.Max(-n, -x); i <= Math.Min(n, W - 1 - x); i++) s += v[y * W + x + i] * k[i + n]; t[y * W + x] = s; }
        for (int y = 0; y < H; y++) for (int j = Math.Max(-n, -y); j <= Math.Min(n, H - 1 - y); j++) { float q = k[j + n]; int a = y * W, b = (y + j) * W; for (int x = 0; x < W; x++) r[a + x] += t[b + x] * q; } return r;
    }
    /// <summary>Her katmanın görünen payı; sonuncusu zemininki. Toplamları 1'dir.</summary>
    /// <param name="ust">Renk geçişinin başladığı ve bittiği satır.</param>
    static float[][] Paylar(SKFont f, string t, Bicem b, float x, float y, float yatay, float aralik, float ust, float alt, int W, int H)
    {
        int n = W * H, ck = b.Cizgi.Length; var r = new float[b.Dolgu + ck + (b.Golge ? 1 : 0) + 1][]; var m = Ortu(f, t, b, x, y, yatay, aralik, b.Kalin, b.Bulanik, W, H); if (b.Dolgu == 1) r[0] = m; else { for (int q = 0; q < 3; q++) r[q] = new float[n]; for (int j = 0; j < H; j++) { float k = Math.Clamp((j + 0.5f - ust) / Math.Max(1, alt - ust), 0, 1), k0 = Math.Max(0, 1 - 2 * k), k2 = Math.Max(0, 2 * k - 1), k1 = 1 - k0 - k2; for (int i = j * W; i < (j + 1) * W; i++) { r[0][i] = m[i] * k0; r[1][i] = m[i] * k1; r[2][i] = m[i] * k2; } } }
        var ic = m; for (int c = 0; c < ck; c++) { var d = Ortu(f, t, b, x, y, yatay, aralik, b.Kalin + b.Cizgi[c], b.Bulanik, W, H); var p = new float[n]; for (int i = 0; i < n; i++) { d[i] = Math.Max(d[i], ic[i]); p[i] = d[i] - ic[i]; } r[b.Dolgu + c] = p; ic = d; }
        var z = new float[n]; if (!b.Golge) for (int i = 0; i < n; i++) z[i] = 1 - ic[i]; else { var g = Ortu(f, t, b, x + b.GolgeX, y + b.GolgeY, yatay, aralik, b.Kalin + b.Dis, MathF.Sqrt(b.Bulanik * b.Bulanik + b.GolgeBul * b.GolgeBul), W, H); for (int i = 0; i < n; i++) { float k = 1 - ic[i]; z[i] = k * (1 - g[i]); g[i] *= k; } r[b.Dolgu + ck] = g; } r[^1] = z; return r;
    }

    /// <summary>İngilizce satırı verilen ayarlarla çizer, renkleri çözer, aslından farkını yazar.</summary>
    /// <param name="k">Satırın bütün yazı pikselleri (çizgi ve gölge dahil), pencereye göre.</param>
    /// <param name="saglam">Renkler, çizimi tutmayan pikselleri saymadan çözülür (son ölçüm).</param>
    /// <param name="renk">Verilirse renkler çözülmez, bunlar kullanılır.</param>
    static void Dene(Pencere p, Bicem b, SKRect k, string m, float h, bool saglam = false, float[][] renk = null)
    {
        b.Hata = b.Puan = 9; using var f = YaziYap(b.A.T, b, 100); f.MeasureText(m, out var o); if (o.Width < 1 || o.Height < 1) return; float c = b.Dis + Math.Max(0, b.Kalin), L = k.Left + c + Math.Max(0, -b.GolgeX), R = k.Right - c - Math.Max(0, b.GolgeX), T = k.Top + c + Math.Max(0, -b.GolgeY), B = k.Bottom - c - Math.Max(0, b.GolgeY); if (!b.Golge) { L = k.Left + c; R = k.Right - c; T = k.Top + c; B = k.Bottom - c; } if (R - L < 3 || B - T < 3) return;
        float by = 100 * (B - T) / o.Height, dogal = o.Width * by / 100; if (b.Aralikli) { b.Yatay = 1; b.Aralik = Math.Max(0, (R - L - dogal) / Math.Max(1, m.Length - 1)); } else { b.Yatay = (R - L) / dogal * b.YatC / b.BoyC; b.Aralik = 0; if (b.Yatay is < 0.42f or > 2.4f) return; }
        by *= b.BoyC; b.Boyut = by; b.X = b.Aralikli ? L + b.DX : (L + R) / 2 - o.Width * by / 100 * b.Yatay / 2 + b.DX; b.Y = B - o.Bottom * by / 100 + b.DY; f.Size = by; float ust = b.Y + o.Top * by / 100, alt = b.Y + o.Bottom * by / 100;
        var w = Paylar(f, m, b, b.X - o.Left * by / 100 * b.Yatay, b.Y, b.Yatay, b.Aralik, ust, alt, p.W, p.H); int K = w.Length - 1, n = p.W * p.H; var z = w[K]; float[] ag = null; bool[] sutun = null;
        bool Coz()
        {
            var A = new double[K, K + 4]; for (int i = 0; i < n; i++) { if (z[i] > 0.996f) continue; float g = ag?[i] ?? 1; for (int q = 0; q < K; q++) { float a = w[q][i] * g; if (a <= 0) continue; for (int s = q; s < K; s++) A[q, s] += a * w[s][i]; for (int s = 0; s < 4; s++) A[q, K + s] += a * (p.O[i * 4 + s] - z[i] * p.Z[i * 4 + s]); } }
            double iz = 0; for (int q = 0; q < K; q++) iz += A[q, q]; if (iz < (ag == null ? 1 : 1e-4)) return false; for (int q = 0; q < K; q++) { for (int s = 0; s < q; s++) A[q, s] = A[s, q]; } for (int q = 0; q < K; q++) A[q, q] += iz * 1e-4 + 1e-9;
            for (int q = 0; q < K; q++) { double d = A[q, q]; if (Math.Abs(d) < 1e-12) return false; for (int s = q; s < K + 4; s++) A[q, s] /= d; for (int t = 0; t < K; t++) { if (t == q) continue; double e = A[t, q]; if (e != 0) for (int s = q; s < K + 4; s++) A[t, s] -= e * A[q, s]; } }
            b.Renk = new float[K][]; for (int q = 0; q < K; q++) { float al = (float)Math.Clamp(A[q, K + 3], 0, 255); b.Renk[q] = new[] { (float)Math.Clamp(A[q, K], 0, al), (float)Math.Clamp(A[q, K + 1], 0, al), (float)Math.Clamp(A[q, K + 2], 0, al), al }; } return true;
        }
        var y = new float[4]; void Karis(int i) { for (int s = 0; s < 4; s++) { float v = z[i] * p.Z[i * 4 + s]; for (int q = 0; q < K; q++) v += w[q][i] * b.Renk[q][s]; y[s] = v; } } if (renk != null && renk.Length == K) b.Renk = renk; else if (!Coz()) return;
        if (saglam && renk == null)
        {
            // satırda birden çok renk varsa (vurgulu sözcükler) çoğunluğun rengi alınır: sözcükler ayrı ayrı çözülüp öbeklenir
            if (m.Contains(' ') && !b.Aralikli && h >= 18 && b.Hata < 0.75f) { var tum = b.Renk; var l = new List<(int bas, int son, int harf, float[] renk)>(); int yer = 0; foreach (var s in m.Split(' ')) { if (s.Length == 0) { yer++; continue; } float x0 = b.X - o.Left * by / 100 * b.Yatay + f.MeasureText(m[..yer]) * b.Yatay, x1 = x0 + f.MeasureText(s) * b.Yatay; int bas = Math.Max(0, (int)x0), son = Math.Min(p.W, (int)MathF.Ceiling(x1)); yer += s.Length + 1; ag = new float[n]; for (int yy = 0; yy < p.H; yy++) for (int xx = bas; xx < son; xx++) ag[yy * p.W + xx] = 1; if (Coz()) l.Add((bas, son, s.Length, b.Renk[b.Dolgu > 1 ? 1 : 0])); } b.Renk = tum; ag = null; if (l.Count > 1) { static float Fr(float[] u, float[] v) => Math.Abs(u[0] - v[0]) + Math.Abs(u[1] - v[1]) + Math.Abs(u[2] - v[2]); double zt = 0; var zo = new float[4]; for (int i = 0; i < n; i++) if (w[b.Dolgu > 1 ? 1 : 0][i] > 0.3f) { zt++; for (int s = 0; s < 4; s++) zo[s] += p.Z[i * 4 + s]; } for (int s = 0; s < 4; s++) zo[s] /= (float)Math.Max(1, zt); float esik = Math.Max(130, 0.45f * l.Max(u => Fr(u.renk, zo))); var ana = l.OrderByDescending(u => l.Where(v => Fr(u.renk, v.renk) < esik).Sum(v => v.harf)).First(); var cok = l.Where(v => Fr(ana.renk, v.renk) < esik).ToList(); if (cok.Count < l.Count) { sutun = new bool[p.W]; foreach (var v in cok) for (int xx = v.bas; xx < v.son; xx++) sutun[xx] = true; } } }
            // çizimle tutmayan pikselin sözü azalır: harflerin üst üste bindiği yerler rengi belirler
            ag = new float[n]; for (int t = 0; t < 16; t++) { for (int i = 0; i < n; i++) { if (z[i] > 0.996f) continue; Karis(i); ag[i] = sutun?[i % p.W] == false ? 0 : 1 / (2.5f + Uzak(y, p.O, i * 4)); } var once = b.Renk; if (!Coz()) { b.Renk = once; break; } }
            // en güçlü pikseller hâlâ aslından soluksa renkler zeminden uzaklaştırılır
            var fo = new List<float>(); var fs = new List<float>(); for (int i = 0; i < n; i++) { if (sutun?[i % p.W] == false) continue; float d = Uzak(p.O, p.Z, i * 4); if (d > 6) fo.Add(d); if (z[i] > 0.996f) continue; Karis(i); d = Uzak(y, p.Z, i * 4); if (d > 6) fs.Add(d); } if (fo.Count > 5 && fs.Count > 5) { fo.Sort(); fs.Sort(); float kt = Math.Clamp(fo[(int)(fo.Count * 0.85)] / fs[(int)(fs.Count * 0.85)], 1, 2.4f); if (kt > 1.04f) for (int q = 0; q < K; q++) { double t = 0; var zo = new double[4]; for (int i = 0; i < n; i++) { float a = w[q][i]; if (a <= 0) continue; t += a; for (int s = 0; s < 4; s++) zo[s] += a * p.Z[i * 4 + s]; } if (t <= 0) continue; var rk = b.Renk[q]; float al = Math.Clamp((float)(zo[3] / t) + (rk[3] - (float)(zo[3] / t)) * kt, 0, 255); for (int s = 0; s < 3; s++) { float o1 = (float)(zo[s] / t); rk[s] = Math.Clamp(o1 + (rk[s] - o1) * kt, 0, al); } rk[3] = al; } }
        }
        double hata = 0, mr = 0; for (int i = 0; i < n; i++) { if (z[i] > 0.996f) { hata += Uzak(p.O, p.Z, i * 4); continue; } Karis(i); hata += Uzak(y, p.O, i * 4); mr += Uzak(y, p.Z, i * 4); }
        b.Hata = (float)(hata / Math.Max(1, p.Fark)); b.Murekkep = (float)(mr / Math.Max(1, p.Fark));
        // zemin ile dolgu renginin karışımı olan çizgi ya da gölge çoğu kez hizalama açığını örten haledir
        float hale = 0; if (K > b.Dolgu) { double zt = 0; var zo = new float[4]; var w0 = w[b.Dolgu > 1 ? 1 : 0]; for (int i = 0; i < n; i++) if (w0[i] > 0.3f) { zt++; for (int s = 0; s < 4; s++) zo[s] += p.Z[i * 4 + s]; } if (zt > 0) { for (int s = 0; s < 4; s++) zo[s] /= (float)zt; var c1 = b.Renk[b.Dolgu > 1 ? 1 : 0]; float uu = 0; for (int s = 0; s < 4; s++) uu += (c1[s] - zo[s]) * (c1[s] - zo[s]); if (uu > 100) for (int q = b.Dolgu; q < K; q++) { float uv = 0; for (int s = 0; s < 4; s++) uv += (c1[s] - zo[s]) * (b.Renk[q][s] - zo[s]); float t = uv / uu, kal = 0; for (int s = 0; s < 4; s++) { float d = b.Renk[q][s] - zo[s] - t * (c1[s] - zo[s]); kal += d * d; } if (t is > 0.06f and < 0.94f && kal < uu * 0.035f) hale += 0.07f; } } }
        // sade açıklama yeğlenir: her ek katman ve yazı tipinin doğal oranından her sapma kendini hak etmeli
        b.Puan = b.Hata + hale + 0.012f * b.Cizgi.Length + (b.Golge ? 0.014f : 0) + (b.Dolgu > 1 ? 0.01f : 0) + 0.07f * MathF.Abs(MathF.Log(b.Yatay)) + 0.12f * MathF.Abs(b.Kalin) / h + (b.Aralikli ? m.Length < 6 ? 0.07f : 0.012f : 0) - Math.Min(0.05f, b.A.Kazanc * 0.01f) + (b.Egim != 0 ? 0.01f : 0) + (b.A.Nadir ? 0.025f : 0) - (b.A.Oyunun ? 0.02f : 0);
    }

    /// <summary>Renkleri ve çizgileri belli görünüşü İngilizcesinin üstüne oturtur: yalnız yer, boy ve kalınlık aranır.</summary>
    static Bicem Yerlestir(Pencere p, Bicem b, SKRect k, string m, float h, float[][] renk)
    {
        Dene(p, b, k, m, h, false, renk); for (int tur = 0; tur < 2; tur++) { float once = b.Puan; void Bak(Action<Bicem> d) { var y = b.Kopya(); d(y); Dene(p, y, k, m, h, false, renk); if (y.Puan < b.Puan - 0.001f) b = y; } foreach (var s in new[] { -0.02f, 0.008f }) Bak(y => y.Kalin = s * h); foreach (var s in new[] { -0.08f, -0.04f, -0.015f, 0.015f, 0.04f, 0.08f }) Bak(y => y.BoyC *= 1 + s); if (!b.Aralikli) foreach (var s in new[] { -0.04f, -0.015f, 0.015f, 0.04f }) Bak(y => y.YatC *= 1 + s); foreach (var s in new[] { -1.5f, -0.5f, 0.5f, 1.5f }) { Bak(y => y.DX += s); Bak(y => y.DY += s); } if (once - b.Puan < 0.005f) break; } b.Renk = renk; return b;
    }
    /// <summary>En iyi adaylardan başlayıp ayarları tek tek iyileştirir. Aslına benzetilemiyorsa hatası büyük bir sonuç döner; çağıran karar verir.</summary>
    static Bicem Uydur(Pencere p, SKRect k, string m, float h, List<YaziTipleri.Eslesme> aday, CancellationToken iptal)
    {
        if (p.W == 0 || p.Fark < 60 || aday.Count == 0) return null; k.Offset(-p.X, -p.Y); var po = new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6), CancellationToken = iptal }; float ysn = Yumusaklik(p) * 1.15f + 0.1f; bool keskin = h < 60 && Keskinlik(p) < 0.3f; Izle?.Invoke($"yumuşaklık {ysn:0.00} keskinlik {Keskinlik(p):0.00}"); if (keskin) ysn = 0; float C(float o) => Math.Max(0.6f, h * o); var l = new System.Collections.Concurrent.ConcurrentBag<Bicem>();
        Parallel.ForEach(aday, po, e => { Bicem en = null; foreach (var cz in new[] { 0, 0.05f, 0.1f }) { var b = new Bicem { A = e.A, Egim = e.Egim, Aralikli = e.Aralik > 0, Keskin = keskin, Bulanik = Math.Min(0.45f, ysn), Cizgi = cz == 0 ? Array.Empty<float>() : new[] { C(cz) } }; Dene(p, b, k, m, h); if (en == null || b.Puan < en.Puan) en = b; } if (en.Hata < 9) l.Add(en); });
        var son = new System.Collections.Concurrent.ConcurrentBag<Bicem>(); Parallel.ForEach(l.OrderBy(b => b.Puan).Take(5).ToList(), po, b0 =>
        {
            var b = b0; void Bak(Action<Bicem> d, float kar = 0.002f) { iptal.ThrowIfCancellationRequested(); var y = b.Kopya(); d(y); Dene(p, y, k, m, h); if (y.Puan < b.Puan - kar) b = y; }
            for (int tur = 0; tur < 3; tur++)
            {
                float once = b.Puan; foreach (var s in new[] { 0, 0.35f, 0.6f, 0.9f, 1.3f, 1.8f }) if (s <= ysn) Bak(y => y.Bulanik = s); 
                foreach (var s in new[] { -0.05f, -0.03f, -0.015f, 0, 0.015f, 0.03f, 0.05f, 0.08f }) if (!b.Keskin || s >= 0) Bak(y => y.Kalin = s * h);
                foreach (var s in new[] { 0, 0.03f, 0.055f, 0.08f, 0.11f, 0.15f, 0.2f }) Bak(y => y.Cizgi = s == 0 ? Array.Empty<float>() : new[] { C(s) }, 0.004f); if (b.Cizgi.Length == 1 && b.Hata > 0.2f) foreach (var s in new[] { 0.04f, 0.09f, 0.15f }) Bak(y => y.Cizgi = new[] { b.Cizgi[0], b.Cizgi[0] + C(s) }, 0.012f);
                if (b.Golge) Bak(y => { y.Golge = false; y.GolgeX = y.GolgeY = 0; }); if (b.Hata > 0.12f) foreach (var s in new[] { 0.05f, 0.09f, 0.14f }) foreach (var (sx, sy) in new[] { (1, 1), (0, 1), (-1, 1), (1, 0) }) foreach (var bl in new[] { 0, 0.07f }) Bak(y => { y.Golge = true; y.GolgeX = sx * C(s); y.GolgeY = sy * C(s); y.GolgeBul = bl * h; }, 0.008f);
                foreach (var s in new[] { -0.06f, -0.03f, -0.012f, 0.012f, 0.03f, 0.06f }) Bak(y => y.BoyC *= 1 + s); if (!b.Aralikli) foreach (var s in new[] { -0.03f, -0.01f, 0.01f, 0.03f }) Bak(y => y.YatC *= 1 + s); foreach (var s in new[] { -1f, -0.5f, 0.5f, 1f }) { Bak(y => y.DX += s); Bak(y => y.DY += s); }
                if (b.Dolgu == 1) Bak(y => y.Dolgu = 3, 0.012f); if (once - b.Puan < 0.006f) break;
            }
            son.Add(b);
        }); var iyi = son.OrderBy(b => b.Puan).FirstOrDefault(); if (iyi != null) { /* yer ve biçim ölçümü bitti; renkler sağlam yolla yeniden çözülür, benzerlik ölçümün kendisidir */ float pu = iyi.Puan, ht = iyi.Hata; Dene(p, iyi, k, m, h, true); iyi.Puan = pu; iyi.Hata = ht; } return iyi;
    }

    /// <summary>Türkçe satırı aynı ayarlarla resme çizer; yazının kapladığı kutuyu döner.</summary>
    /// <param name="asil">Aynı satırın İngilizcesi: renk geçişi aynı harf boyuna oturur.</param>
    static SKRect Ciz(byte[] yeni, int en, int boy, Bicem b, SKTypeface tf, Dizgi d, string asil, bool saydam)
    {
        var c = b; if (d.Kucuk < 0.98f) { float k = Math.Max(0.72f, d.Kucuk); c = b.Kopya(); c.Kalin *= k; c.Cizgi = c.Cizgi.Select(x => x * k).ToArray(); c.GolgeX *= k; c.GolgeY *= k; c.GolgeBul *= k; }
        using var f = YaziYap(tf, c, d.Boyut); f.MeasureText(d.T, out var q); using (var ft = YaziYap(b.A.T, c, d.Boyut)) { ft.MeasureText(asil, out var o); float gen = q.Width * d.Yatay + d.Aralik * Math.Max(0, d.T.Length - 1), pay = c.Tasma + 3; var kutu = new SKRect(d.X, d.Y + q.Top, d.X + gen, d.Y + q.Bottom); int x0 = Math.Max(0, (int)MathF.Floor(kutu.Left - pay)), y0 = Math.Max(0, (int)MathF.Floor(kutu.Top - pay)), W = Math.Min(en, (int)MathF.Ceiling(kutu.Right + pay)) - x0, H = Math.Min(boy, (int)MathF.Ceiling(kutu.Bottom + pay)) - y0; if (W < 2 || H < 2) return kutu;
            var w = Paylar(f, d.T, c, d.X - x0 - q.Left * d.Yatay, d.Y - y0, d.Yatay, d.Aralik, d.Y - y0 + o.Top, d.Y - y0 + o.Bottom, W, H); int K = w.Length - 1; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                {
                    int i = y * W + x, j = ((y0 + y) * en + x0 + x) * 4; float z = w[K][i]; if (z > 0.998f) continue; float za = yeni[j + 3] / 255f, r0 = z * yeni[j] * za, r1 = z * yeni[j + 1] * za, r2 = z * yeni[j + 2] * za, r3 = z * yeni[j + 3]; for (int k = 0; k < K; k++) { float a = w[k][i]; if (a <= 0) continue; var rk = c.Renk[k]; r0 += a * rk[0]; r1 += a * rk[1]; r2 += a * rk[2]; r3 += a * rk[3]; }
                    if (r3 < 0.5f) { yeni[j + 3] = 0; continue; } float bol = 255 / r3; yeni[j] = (byte)Math.Clamp(r0 * bol + 0.5f, 0, 255); yeni[j + 1] = (byte)Math.Clamp(r1 * bol + 0.5f, 0, 255); yeni[j + 2] = (byte)Math.Clamp(r2 * bol + 0.5f, 0, 255); yeni[j + 3] = saydam ? (byte)Math.Clamp(r3 + 0.5f, 0, 255) : Math.Max(yeni[j + 3], (byte)Math.Clamp(r3 + 0.5f, 0, 255));
                } return kutu; }
    }
    /// <summary>Çizerek ölçülemeyen (elle yazılmış, benzer yazı tipi olmayan) yazıda ölçülen görünüşten ayarlar.</summary>
    static Bicem Olculen(Gorunus g, YaziTipleri.Eslesme e)
    {
        float[] R(SKColor c, byte a) => new[] { c.Red * a / 255f, c.Green * a / 255f, c.Blue * a / 255f, a }; var b = new Bicem { A = e.A, Egim = e.Egim, Aralikli = e.Aralik > 0, Keskin = g.Piksel, Dolgu = g.Dolgu.Length >= 2 ? 3 : 1 }; var l = new List<float[]>(); if (b.Dolgu == 1) l.Add(R(g.Dolgu[0], g.Alfa)); else { var d = g.Dolgu.Length == 3 ? g.Dolgu : new[] { g.Dolgu[0], new SKColor((byte)((g.Dolgu[0].Red + g.Dolgu[1].Red) / 2), (byte)((g.Dolgu[0].Green + g.Dolgu[1].Green) / 2), (byte)((g.Dolgu[0].Blue + g.Dolgu[1].Blue) / 2)), g.Dolgu[1] }; l.AddRange(d.Select(x => R(x, g.Alfa))); }
        // iki renk arasındaki bir piksellik yumuşak geçiş çizgi değildir: komşularının karışımı olan ince katman atılır
        var kat = Enumerable.Reverse(g.Kat).Select(k => (renk: R(k.renk, g.Alfa), k.en)).ToList(); for (int i = 0; i < kat.Count - 1; i++) { if (kat[i].en > 1.6f) continue; var u = i > 0 ? kat[i - 1].renk : l[^1]; var v = kat[i + 1].renk; var c = kat[i].renk; float uu = 0, uv = 0, kal = 0; for (int s = 0; s < 3; s++) { float d = v[s] - u[s]; uu += d * d; uv += d * (c[s] - u[s]); } if (uu < 400) continue; float t0 = uv / uu; for (int s = 0; s < 3; s++) { float d = c[s] - u[s] - t0 * (v[s] - u[s]); kal += d * d; } if (t0 is > 0.05f and < 0.95f && kal < uu * 0.03f) { kat[i + 1] = (v, kat[i + 1].en + kat[i].en * 0.5f); kat.RemoveAt(i--); } }
        float t = 0; var cz = new List<float>(); foreach (var (renk, en) in kat) { cz.Add(t += en); l.Add(renk); } b.Cizgi = cz.ToArray(); b.Renk = l.ToArray(); return b;
    }
}
