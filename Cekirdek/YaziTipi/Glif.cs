namespace TurkceYama.YaziTipi;

/// <summary>
/// Görüntü olarak saklanan harf (SDF atlas, bitmap yazı tipi, sprite yazı tipi). Satırlar ALTTAN yukarı sıralıdır.
/// Gövdenin çevresinde Pay kadar kenar bulunur (SDF yayılımı ya da komşu harfe değmeyen boşluk).
/// </summary>
public sealed class Glif
{
    public int W, H, Pay, K = 1;
    /// <summary>Sol boşluk; taban çizgisinden gövdenin üst kenarına uzaklık (yukarı artı); ilerleme.</summary>
    public float Bx, By, Adv;
    public byte[] P;
    public int G => W + 2 * Pay;
    public int Y => H + 2 * Pay;
    /// <summary>Gövdeye göre konumdaki kanal değeri; dışarısı 0.</summary>
    public byte Al(int x, int y, int k = 0) { x += Pay; y += Pay; return x < 0 || y < 0 || x >= G || y >= Y ? (byte)0 : P[(y * G + x) * K + k]; }
    /// <summary>Saydamlık (tek kanallı fontta değerin kendisi).</summary>
    public byte Alfa(int x, int y) => Al(x, y, K - 1);
}

/// <summary>
/// Oyunun görüntü yazı tipine eksik Türkçe harfleri fontun KENDİ harflerinden üretir: İ = I + i'nin noktası, ı = noktasız i,
/// ş/ç = s/c + fontun çengeli ya da virgülü, ö/ü = o/u + iki nokta, ğ = g + kavis. Dış çizgi, renk geçişi ve piksel ölçüsü korunur.
/// </summary>
public sealed class GlifUretici
{
    public const string Harfler = "çğıöşüÇĞİÖŞÜ", Sapkali = "âîûÂÎÛ";
    readonly Func<char, Glif> _bul; readonly bool _sdf; readonly float _adim;
    /// <summary>Kenarları yumuşatılmamış (piksel) yazı tipi.</summary>
    public readonly bool Piksel;
    readonly int _k; readonly (int r, int g, int b) _dolgu, _cizgi; readonly int _cizgiKalin; readonly bool _renkli;

    /// <param name="bul">Fonttaki harf; yoksa null.</param>
    /// <param name="sdf">Uzaklık alanı mı; adim: bir pikselde değişen değer.</param>
    public GlifUretici(Func<char, Glif> bul, bool sdf = false, float adim = 0)
    {
        _bul = bul; _sdf = sdf; _adim = adim; var ornek = "Hlonaeis".Select(bul).Where(g => g is { W: > 0 }).ToList(); if (ornek.Count == 0) return;
        _k = ornek[0].K; if (!sdf) { long ara = 0, dolu = 0; foreach (var g in ornek) for (int y = 0; y < g.H; y++) for (int x = 0; x < g.W; x++) { int a = g.Alfa(x, y); if (a > 8) { dolu++; if (a < 247) ara++; } } Piksel = ara * 25 < dolu; }
        if (_k != 4 || sdf) return;
        // dış çizgi: saydama komşu pikseller içtekilerden belirgin farklı renkte mi, kaç piksel kalın
        _renkli = true; var katman = new List<(double r, double g, double b, int n)>();
        for (int kat = 0; kat < 5; kat++)
        {
            double r = 0, gg = 0, b = 0; int n = 0;
            foreach (var g in ornek) for (int y = 0; y < g.H; y++) for (int x = 0; x < g.W; x++) { if (g.Alfa(x, y) < 128 || Derinlik(g, x, y, 5) != kat) continue; r += g.Al(x, y, 0); gg += g.Al(x, y, 1); b += g.Al(x, y, 2); n++; }
            if (n < 4) break; katman.Add((r / n, gg / n, b / n, n));
        }
        if (katman.Count == 0) return; var ic = katman[^1]; static double Uz((double r, double g, double b, int n) a, (double r, double g, double b, int n) b) => Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b);
        _dolgu = ((int)ic.r, (int)ic.g, (int)ic.b); _cizgi = ((int)katman[0].r, (int)katman[0].g, (int)katman[0].b);
        if (Uz(katman[0], ic) > 150) { int t = 0; while (t < katman.Count - 1 && Uz(katman[t], katman[0]) < Uz(katman[t], ic)) t++; _cizgiKalin = t; }
    }
    /// <summary>Pikselin saydam kenara uzaklığı (0: kenarda).</summary>
    static int Derinlik(Glif g, int x, int y, int en) { for (int d = 1; d <= en; d++) for (int a = -d; a <= d; a++) { if (Math.Abs(a) == d) { for (int b = -d; b <= d; b++) if (g.Alfa(x + a, y + b) < 128) return d - 1; } else if (g.Alfa(x + a, y - d) < 128 || g.Alfa(x + a, y + d) < 128) return d - 1; } return en; }

    /// <summary>Pikselde harfin kendi rengi var mı (dış çizgi ve saydam sayılmaz).</summary>
    bool Dolu(Glif g, int x, int y)
    {
        int a = g.Alfa(x, y); if (_sdf) return a >= 118; if (a < 100) return false; if (_cizgiKalin == 0) return true;
        int r = g.Al(x, y, 0), gg = g.Al(x, y, 1), b = g.Al(x, y, 2); return Math.Abs(r - _dolgu.r) + Math.Abs(gg - _dolgu.g) + Math.Abs(b - _dolgu.b) < Math.Abs(r - _cizgi.r) + Math.Abs(gg - _cizgi.g) + Math.Abs(b - _cizgi.b);
    }
    bool SatirDolu(Glif g, int y) { for (int x = 0; x < g.W; x++) if (Dolu(g, x, y)) return true; return false; }
    /// <summary>i'nin noktasıyla gövdesi arasındaki boş satır; yoksa -1 (yalnız büyük harfli yazı tipi).</summary>
    int NoktaBoslugu(Glif g)
    {
        // tam boş satırlar; birden çoksa harf bloklardan oluşuyordur (ışıklı tabela): ancak ötekilerden belirgin genişi nokta boşluğudur
        (int y, int n) Sec(Func<int, bool> bos) { var l = new List<(int y, int n)>(); bool ust = false; for (int y = g.H - 1; y >= 0; y--) { if (!bos(y)) { ust = true; continue; } if (!ust) continue; int n = 0, b = y; while (y >= 0 && bos(y)) { n++; y--; } if (y < 0) break; l.Add((b, n)); y++; } if (l.Count == 0) return (-1, 0); var s = l.OrderByDescending(t => t.n).ToList(); return (s.Count == 1 || s[0].n >= s[1].n * 1.8f) && s[0].y > g.H / 3 ? s[0] : (-2, 0); }
        var (tam, _) = Sec(y => !SatirDolu(g, y)); if (tam != -1) return Math.Max(-1, tam); if (Piksel || g.H < 6) return -1;
        // boşluk bir pikselden darsa eşiğin altına inmez ama satırın en dolu değeri orada belirgin çukur yapar
        var m = new int[g.H]; for (int y = 0; y < g.H; y++) for (int x = 0; x < g.W; x++) if (g.K == 1 || _sdf || Dolu(g, x, y)) m[y] = Math.Max(m[y], g.Alfa(x, y));
        int en = -1; for (int y = g.H / 3 + 1; y < g.H - 1; y++) if (en < 0 || m[y] < m[en]) en = y; if (en < 0) return -1; int u = 0, a = 0; for (int y = 0; y < g.H; y++) if (y > en) u = Math.Max(u, m[y]); else if (y < en) a = Math.Max(a, m[y]);
        int esik = Math.Min(u, a) - (_sdf ? 28 : 45); if (m[en] <= esik && m[en] < (_sdf ? 156 : 165)) { var (s, n) = Sec(y => m[y] <= Math.Max(m[en] + 8, (m[en] + esik) / 2)); if (s == -2) return -1; if (s >= 0) { int k = s; for (int y = s; y > s - n; y--) if (m[y] < m[k]) k = y; return k; } }
        // noktası gövdesine yapışık: küçük harflerin boyunu aşan bölüm noktadır (küçük harfleri büyük harf biçiminde olan fontta böyle bir bölüm yoktur)
        var kucuk = "xuns".Select(_bul).FirstOrDefault(k => k is { W: > 0 }); if (kucuk == null || ReferenceEquals(kucuk, g)) return -1; float taban = g.By - g.H, bs = kucuk.By - taban; return g.H > bs * 1.18f && bs > g.H * 0.4f && !BuyukBicimli ? (int)MathF.Round(bs) : -1;
    }
    bool? _buyukBicimli;
    /// <summary>Küçük harfler büyük harflerin aynısı mı.</summary>
    bool BuyukBicimli { get { if (_buyukBicimli is { } v) return v; int ayni = 0, n = 0; foreach (var c in "aegnrt") if (_bul(c) is { W: > 0 } k && _bul(char.ToUpperInvariant(c)) is { W: > 0 } b) { n++; if (Math.Abs(k.H - b.H) <= Math.Max(1, b.H / 20) && Math.Abs(k.W - b.W) <= Math.Max(1, b.W / 12)) ayni++; } _buyukBicimli = n > 0 && ayni * 3 >= n * 2; return _buyukBicimli.Value; } }
    /// <summary>Yazı tipindeki küçük i noktasız (yalnız büyük harfli ya da küçük boy büyük harfli): Türkçede 'i' noktalı, 'ı' olduğu gibi görünmelidir.</summary>
    public bool Noktasizi => _bul('i') is { W: > 0 } i && NoktaBoslugu(i) < 0;

    // ---------------- çizim yüzeyi ----------------
    sealed class Tuval
    {
        public readonly int W, H, X0, Y0, K; public readonly byte[] P;       // X0,Y0: sol alt köşenin harf koordinatı (taban çizgisi 0)
        public Tuval(int x0, int y0, int x1, int y1, int k) { X0 = x0; Y0 = y0; W = x1 - x0; H = y1 - y0; K = k; P = new byte[W * H * k]; }
    }
    /// <summary>Harfi tuvale koyar. Çakışan pikselde dış çizgi, harfin rengini örtmez.</summary>
    void Koy(Tuval t, Glif g, int ox, int oy, Func<int, int, bool> al = null)
    {
        for (int y = -g.Pay; y < g.H + g.Pay; y++)
            for (int x = -g.Pay; x < g.W + g.Pay; x++)
            {
                if (al != null && !al(x, y)) continue; int tx = ox + x - t.X0, ty = oy + y - t.Y0; if (tx < 0 || ty < 0 || tx >= t.W || ty >= t.H) continue; int h = (ty * t.W + tx) * t.K;
                if (t.K == 1 || _sdf) { for (int k = 0; k < t.K; k++) { var v = g.Al(x, y, k); if (v > t.P[h + k]) t.P[h + k] = v; } continue; }
                int a = g.Alfa(x, y), b = t.P[h + 3]; if (a == 0 || a < b || a == b && !Dolu(g, x, y)) continue; for (int k = 0; k < 4; k++) t.P[h + k] = g.Al(x, y, k);
            }
    }
    Glif Bitir(Tuval t, int pay, int x0, int y0, int x1, int y1, float adv) => new() { W = x1 - x0, H = y1 - y0, Pay = pay, K = t.K, Bx = x0, By = y1, Adv = adv, P = t.P };

    /// <summary>Harfi üretir; gereken parça fontta yoksa null.</summary>
    public Glif Uret(char c)
    {
        char tb = c switch { 'ç' => 'c', 'ğ' => 'g', 'ı' or 'i' => 'i', 'ö' => 'o', 'ş' => 's', 'ü' => 'u', 'Ç' => 'C', 'Ğ' => 'G', 'İ' => 'I', 'Ö' => 'O', 'Ş' => 'S', 'Ü' => 'U', 'â' => 'a', 'î' => 'i', 'û' => 'u', 'Â' => 'A', 'Î' => 'I', 'Û' => 'U', _ => '\0' };
        Glif B(char x) => _bul(x) is { W: > 0 } g ? g : null; var h = B(tb) ?? B(char.ToUpperInvariant(tb)) ?? B(char.ToLowerInvariant(tb)); if (h == null) return null;
        int bx = (int)MathF.Round(h.Bx), ust = (int)MathF.Round(h.By), alt = ust - h.H, pay = h.Pay; var nokta = Nokta(B);
        // gövdenin görünen orta çizgisi (çevresinde boşluk bırakılmış harflerde kutunun ortası yanıltır)
        int sol = h.W, sag = 0, tepe0 = 0, dip = h.H; for (int y = 0; y < h.H; y++) for (int x = 0; x < h.W; x++) if (Dolu(h, x, y)) { sol = Math.Min(sol, x); sag = Math.Max(sag, x + 1); tepe0 = Math.Max(tepe0, y + 1); dip = Math.Min(dip, y); }
        if (sag <= sol) return null; float orta = bx + (sol + sag) / 2f; int gTepe = alt + tepe0, gDip = alt + dip, gen = sag - sol, boy = tepe0 - dip, bos = Math.Max(1, _cizgiKalin * 2 + (nokta == null ? 1 : (int)MathF.Round(nokta.H * 0.6f)));
        if (Piksel && nokta != null) bos = Math.Max(1, Math.Min(nokta.W, nokta.H)) + _cizgiKalin * 2;
        // aksanların hizası: eğik harflerde üst ve alt uçların ortası kutunun ortası değildir
        float ustOrta = Uc(h, dip, tepe0, true) + bx, altOrta = Uc(h, dip, tepe0, false) + bx; int satirEn = 0; for (int y = dip; y < tepe0; y++) { int a = -1, b = 0; for (int x = sol; x < sag; x++) if (Dolu(h, x, y)) { if (a < 0) a = x; b = x + 1; } if (a >= 0) satirEn = Math.Max(satirEn, b - a); }
        Tuval Taban(int x0, int y0, int x1, int y1, Func<int, int, bool> al = null) { var t = new Tuval(Math.Min(bx, x0) - pay, Math.Min(alt, y0) - pay, Math.Max(bx + h.W, x1) + pay, Math.Max(ust, y1) + pay, h.K); Koy(t, h, bx, alt, al); return t; }
        Glif Son(Tuval t) => Bitir(t, pay, t.X0 + pay, t.Y0 + pay, t.X0 + t.W - pay, t.Y0 + t.H - pay, h.Adv);

        if (c is 'ı' or 'î')
        {
            var nz = Noktasiz(h, bx, alt); if (c == 'ı') return nz; var s0 = B('^'); if (s0 == null) return null;
            int oy = (int)nz.By + Math.Max(1, h.H / 12), ox = (int)MathF.Round(orta - s0.W / 2f); var t = new Tuval(Math.Min(bx, ox) - pay, alt - pay, Math.Max(bx + h.W, ox + s0.W) + pay, oy + s0.H + pay, h.K); Koy(t, nz, bx, alt); Koy(t, s0, ox, oy); return Son(t);
        }
        if (c is 'ç' or 'ş' or 'Ç' or 'Ş')
        {
            // fontta ç varsa gerçek çengeli, yoksa virgül
            var cc = c is 'ş' or 'Ş' ? B('ç') ?? B('Ç') : null; var ct = cc == null ? null : B(B('ç') != null ? 'c' : 'C');
            if (cc != null && ct != null)
            {
                int cb = (int)MathF.Round(ct.By) - ct.H - ((int)MathF.Round(cc.By) - cc.H);
                if (cb >= 2) { int kx = (int)MathF.Round(orta - cc.W / 2f); var t = Taban(kx, alt - cb, kx + cc.W, ust); Koy(t, cc, kx, alt - cb, (_, y) => y < cb + (_sdf ? 1 : 0)); return Son(t); }
            }
            if (!Piksel)
            {
                // çengel: gövdenin altından inen kısa sap, sağa kıvrılıp sola dönen yay
                var bh = "HEITLN".Select(B).FirstOrDefault(g => g != null) ?? h; float cap = Math.Max(6, bh.H - 2 * _cizgiKalin), gv = Kalinlik(B, boy), s = Math.Max(1.25f, Math.Min(gv * 0.72f, cap * 0.1f)), yr = Math.Max(cap * 0.066f, s * 0.92f), sap = cap * 0.045f + s * 0.25f, mx = altOrta + yr * 0.1f, my = gDip - _cizgiKalin - sap - yr;
                var p = new List<(float x, float y, float k)> { (altOrta, gDip + s * 0.3f, s * 0.5f), (altOrta - s * 0.05f, my + yr, s * 0.5f) }; for (int k = 1; k <= 20; k++) { float an = MathF.PI / 2 - k / 20f * MathF.PI * 1.36f; p.Add((mx + yr * MathF.Cos(an), my + yr * MathF.Sin(an), s * (0.5f - 0.13f * k / 20f))); }
                float Uz(float px, float py) { float en = 1e9f; for (int k = 0; k + 1 < p.Count; k++) { var (ax, ay, ak) = p[k]; var (cx, cy, ck) = p[k + 1]; float dx = cx - ax, dy = cy - ay, u = Math.Clamp(((px - ax) * dx + (py - ay) * dy) / Math.Max(1e-6f, dx * dx + dy * dy), 0, 1), ex = px - ax - u * dx, ey = py - ay - u * dy; en = Math.Min(en, MathF.Sqrt(ex * ex + ey * ey) - (ak + (ck - ak) * u)); } return en; }
                return Sekil(h, bx, alt, (int)MathF.Floor(mx - yr - s), (int)MathF.Floor(my - yr - s), (int)MathF.Ceiling(mx + yr + s), (int)MathF.Ceiling(gDip + s), Uz, Taban, Son);
            }
            var v = B(',') ?? nokta; if (v == null) return null; int ara = _sdf ? Math.Max(1, v.H / 8) : _cizgiKalin > 0 ? 0 : Piksel ? 0 : 1;
            // virgülün yukarıda duran parçası da gövdenin altına iner; ince piksel fontlarda en çok iki birim uzar
            int vx = (int)MathF.Round(orta - v.W / 2f), vy = gDip - ara - v.H; var tv = Taban(vx, vy, vx + v.W, ust); Koy(tv, v, vx, vy); return Son(tv);
        }
        if (c is 'ğ' or 'Ğ')
        {
            if (Piksel)
            {
                int u = nokta != null ? Math.Max(1, Math.Min(nokta.W, nokta.H) - 2 * _cizgiKalin) : 1, g = Math.Max(3 * u, Math.Min(5 * u, (int)(gen * 0.75f) / u * u)); if ((g & 1) != ((sag - sol) & 1) && g > 3 * u) g -= u;
                int px = (int)MathF.Floor(orta - g / 2f + 0.01f), py = gTepe + bos - (_cizgiKalin > 0 ? _cizgiKalin : 0); if (_cizgiKalin == 0) py = gTepe + u;
                return Cizili(h, bx, alt, px, py, g, 2 * u, (x, y) => y >= u ? x < u || x >= g - u ? 1f : 0f : x >= u && x < g - u ? 1f : 0f, Taban, Son);
            }
            float kal = nokta != null ? Math.Max(1.2f, (Math.Min(nokta.W, nokta.H) - 2 * _cizgiKalin) * 0.62f) : Math.Max(1.2f, boy * 0.08f), yr = Math.Max(2.5f, satirEn * 0.27f), cx = c == 'ğ' ? (ustOrta + orta) / 2 - gen * 0.03f : ustOrta, cy = gTepe + _cizgiKalin * 2 + Math.Max(1, boy * 0.07f) + kal / 2 + yr * 0.78f; const float aci = 0.28f;
            float Uzak(float px, float py) { py /= 0.78f; float an = MathF.Atan2(py, px); if (an < -aci && an > -MathF.PI + aci) return MathF.Abs(MathF.Sqrt(px * px + py * py) - yr); float ux = yr * MathF.Cos(aci), uy = -yr * MathF.Sin(aci); return MathF.Sqrt((MathF.Abs(px) - ux) * (MathF.Abs(px) - ux) + (py - uy) * 0.78f * ((py - uy) * 0.78f)); }
            int x0 = (int)MathF.Floor(cx - yr - kal), x1 = (int)MathF.Ceiling(cx + yr + kal), y1 = (int)MathF.Ceiling(cy + kal / 2);
            return Sekil(h, bx, alt, x0, (int)MathF.Floor(cy - yr * 0.78f - kal / 2), x1, y1, (px, py) => Uzak(px - cx, py - cy) - kal / 2, Taban, Son);
        }
        if (c is 'İ' or 'i' or 'ö' or 'ü' or 'Ö' or 'Ü')
        {
            if (nokta == null) return null;
            // kalın yazı tiplerinde iki nokta harfin enine sığacak kadar, tek nokta büyük harfin üstünde biraz küçülür
            if (!Piksel) { float buyukluk = c is 'İ' or 'i' ? 0.92f : Math.Min(0.95f, satirEn * 0.88f / (nokta.W * 2.5f)); nokta = Olcekle(nokta, Math.Max(0.45f, buyukluk)); }
            int oy = gTepe + (_sdf ? Math.Max(1, (int)MathF.Round(nokta.H * 0.45f)) : _cizgiKalin > 0 ? Math.Max(0, bos - 2 * _cizgiKalin) : bos); if (!Piksel) orta = ustOrta;
            if (c is 'İ' or 'i') { int ox = (int)MathF.Round(orta - nokta.W / 2f - 0.01f); var t = Taban(ox, alt, ox + nokta.W, oy + nokta.H); Koy(t, nokta, ox, oy); return Son(t); }
            else
            {
                int ara = Math.Max(1, (int)MathF.Round(nokta.W * (Piksel ? 0.7f : Math.Clamp(satirEn * 0.62f / nokta.W - 2, 0.5f, 1.1f)))); if (_cizgiKalin > 0) ara = Math.Max(0, ara - _cizgiKalin); int top = 2 * nokta.W + ara; if (Piksel && ((top ^ gen) & 1) == 1 && top + 1 <= gen + 1) { ara++; top++; }
                int o1 = (int)MathF.Round(orta - top / 2f - 0.01f), o2 = o1 + nokta.W + ara; var t = Taban(o1, alt, o2 + nokta.W, oy + nokta.H); Koy(t, nokta, o1, oy); Koy(t, nokta, o2, oy); return Son(t);
            }
        }
        var sp = B('^'); if (sp == null) return null; { int oy = gTepe + Math.Max(1, boy / 14), ox = (int)MathF.Round(orta - sp.W / 2f); var t = Taban(ox, alt, ox + sp.W, oy + sp.H); Koy(t, sp, ox, oy); return Son(t); }
    }

    /// <summary>Harfin üst ya da alt ucunun yatay ortası (harf kutusunun soluna göre).</summary>
    float Uc(Glif h, int dip, int tepe, bool ust)
    {
        int bant = Math.Max(1, (tepe - dip) / 6), y0 = ust ? tepe - bant : dip, y1 = ust ? tepe : dip + bant, a = h.W, b = 0; for (int y = y0; y < y1; y++) for (int x = 0; x < h.W; x++) if (Dolu(h, x, y)) { a = Math.Min(a, x); b = Math.Max(b, x + 1); } return b > a ? (a + b) / 2f : h.W / 2f;
    }
    /// <summary>Dik gövdenin kalınlığı (l ya da I'nın orta satırı).</summary>
    float Kalinlik(Func<char, Glif> B, int boy)
    {
        foreach (var c in "lITi") if (B(c) is { } g) { int en = 0; for (int y = g.H * 2 / 5; y <= g.H / 2; y++) { int n = 0; for (int x = 0; x < g.W; x++) if (Dolu(g, x, y)) n++; en = Math.Max(en, n); } if (en > 0) return en; } return Math.Max(1, boy * 0.13f);
    }
    /// <summary>Küçültülmüş harf; uzaklık alanında değerler de ölçeklenir.</summary>
    Glif Olcekle(Glif g, float k)
    {
        if (k > 0.97f) return g; int w = Math.Max(1, (int)MathF.Round(g.W * k)), h = Math.Max(1, (int)MathF.Round(g.H * k)); var r = new Glif { W = w, H = h, Pay = g.Pay, K = g.K, Adv = g.Adv * k, Bx = g.Bx * k, By = g.By * k, P = new byte[(w + 2 * g.Pay) * (h + 2 * g.Pay) * g.K] }; float ox = (float)g.W / w, oy = (float)g.H / h;
        float Al(float x, float y, int c) { int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y); float fx = x - x0, fy = y - y0; return (g.Al(x0, y0, c) * (1 - fx) + g.Al(x0 + 1, y0, c) * fx) * (1 - fy) + (g.Al(x0, y0 + 1, c) * (1 - fx) + g.Al(x0 + 1, y0 + 1, c) * fx) * fy; }
        for (int y = -g.Pay; y < h + g.Pay; y++) for (int x = -g.Pay; x < w + g.Pay; x++) for (int c = 0; c < g.K; c++)
                {
                    float v; if (_sdf) { float sx = (x + 0.5f) * ox - 0.5f, sy = (y + 0.5f) * oy - 0.5f, kx = Math.Clamp(sx, -g.Pay, g.W + g.Pay - 1), ky = Math.Clamp(sy, -g.Pay, g.H + g.Pay - 1), disari = MathF.Sqrt((sx - kx) * (sx - kx) + (sy - ky) * (sy - ky)) * k; v = 127.5f + (Al(kx, ky, c) - 127.5f) * k - disari * _adim; }
                    else { v = 0; for (int a = 0; a < 9; a++) v += Al((x + (a % 3 + 0.5f) / 3) * ox - 0.5f, (y + (a / 3 + 0.5f) / 3) * oy - 0.5f, c); v /= 9; }
                    r.P[((y + g.Pay) * r.G + x + g.Pay) * g.K + c] = (byte)Math.Clamp(v, 0, 255);
                }
        return r;
    }
    /// <summary>İşaretli uzaklıkla (eksi: içerisi) verilen şekli harfe ekler: uzaklık alanına değer, bitmap'e kapsama olarak.</summary>
    Glif Sekil(Glif h, int bx, int alt, int x0, int y0, int x1, int y1, Func<float, float, float> uzak, Func<int, int, int, int, Func<int, int, bool>, Tuval> taban, Func<Tuval, Glif> son)
    {
        if (!_sdf) return Cizili(h, bx, alt, x0, y0, x1 - x0, y1 - y0, (x, y) => Math.Clamp(0.5f - uzak(x + x0 + 0.5f, y + y0 + 0.5f), 0, 1), taban, son);
        var t = taban(x0, y0, x1, y1, null); for (int y = 0; y < t.H; y++) for (int x = 0; x < t.W; x++) { var b = (byte)Math.Clamp(127.5f - uzak(x + t.X0 + 0.5f, y + t.Y0 + 0.5f) * _adim, 0, 255); int i = (y * t.W + x) * t.K; for (int k = 0; k < t.K; k++) if (b > t.P[i + k]) t.P[i + k] = b; }
        return son(t);
    }

    /// <summary>i'nin noktası (varsa) ya da fontun noktası. SDF'de noktanın çevresi de gerektiğinden '.' yeğlenir.</summary>
    Glif Nokta(Func<char, Glif> B)
    {
        var n = B('.'); var i = B('i') ?? B('j'); if (_sdf && n != null || i == null) return n; int kes = NoktaBoslugu(i); if (kes < 0) return n;
        int x0 = i.W, x1 = 0, y1 = 0; for (int y = kes; y < i.H; y++) for (int x = 0; x < i.W; x++) if (Dolu(i, x, y)) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x + 1); y1 = Math.Max(y1, y + 1); } if (x1 <= x0) return n;
        int y0 = kes + 1; while (y0 < i.H && !SatirDolu(i, y0)) y0++; int c = _cizgiKalin; x0 -= c; x1 += c; y0 -= c; y1 += c; var r = new Glif { W = x1 - x0, H = y1 - y0, Pay = i.Pay, K = i.K, Adv = i.Adv, P = new byte[(x1 - x0 + 2 * i.Pay) * (y1 - y0 + 2 * i.Pay) * i.K] };
        for (int y = 0; y < r.H; y++) for (int x = 0; x < r.W; x++) for (int k = 0; k < r.K; k++) r.P[((y + r.Pay) * r.G + x + r.Pay) * r.K + k] = i.Al(x0 + x, y0 + y, k); return r;
    }

    Glif Noktasiz(Glif h, int bx, int alt)
    {
        int kes = NoktaBoslugu(h), pay = h.Pay; if (kes < 0) { var a = new Tuval(bx - pay, alt - pay, bx + h.W + pay, alt + h.H + pay, h.K); Koy(a, h, bx, alt); return Bitir(a, pay, bx, alt, bx + h.W, alt + h.H, h.Adv); }
        int tepe = kes; while (tepe > 0 && !SatirDolu(h, tepe)) tepe--; if (tepe == kes) tepe--; int ust = tepe + 1 + _cizgiKalin; var t = new Tuval(bx - pay, alt - pay, bx + h.W + pay, alt + ust + pay, h.K); Koy(t, h, bx, alt, (_, y) => y < ust && (y <= tepe || _cizgiKalin > 0));
        // uzaklık alanında gövdenin üstü yeniden hesaplanır: noktanın izi kalmasın
        if (_sdf) for (int y = tepe + 1; y < ust + pay; y++) for (int x = -pay; x < h.W + pay; x++) { int i = ((alt + y - t.Y0) * t.W + x + pay) * t.K; for (int k = 0; k < t.K; k++) t.P[i + k] = (byte)Math.Clamp(Math.Min((float)h.Al(x, tepe, k), 160) - (y - tepe) * _adim, 0, 255); }
        else if (!Piksel && _cizgiKalin == 0) for (int x = 0; x < h.W; x++) { int a = h.Alfa(x, tepe + 1), b = h.Alfa(x, tepe + 2); if (a > 0 && a < 247 && b < a && ust < h.H) { } }
        return Bitir(t, pay, bx, alt, bx + h.W, alt + ust, h.Adv);
    }

    /// <summary>Kapsama (0-1) olarak verilen şekli harfin üstüne, fontun rengi ve dış çizgisiyle çizer.</summary>
    Glif Cizili(Glif h, int bx, int alt, int px, int py, int g, int b, Func<int, int, float> kap, Func<int, int, int, int, Func<int, int, bool>, Tuval> taban, Func<Tuval, Glif> son)
    {
        int c = _cizgiKalin; var t = taban(px - c, Math.Min(alt, py - c), px + g + c, py + b + c, null); (int r, int g, int b) renk = _dolgu;
        if (_renkli) { long r = 0, gg = 0, bb = 0; int n = 0; for (int y = h.H - 1; y >= 0 && n == 0; y--) for (int x = 0; x < h.W; x++) if (Dolu(h, x, y) && h.Alfa(x, y) > 240) { r += h.Al(x, y, 0); gg += h.Al(x, y, 1); bb += h.Al(x, y, 2); n++; } if (n > 0) renk = ((int)(r / n), (int)(gg / n), (int)(bb / n)); }
        float Kap(int x, int y) => x < 0 || y < 0 || x >= g || y >= b ? 0 : kap(x, y);
        for (int y = -c; y < b + c; y++)
            for (int x = -c; x < g + c; x++)
            {
                int tx = px + x - t.X0, ty = py + y - t.Y0; if (tx < 0 || ty < 0 || tx >= t.W || ty >= t.H) continue; int i = (ty * t.W + tx) * t.K; float a = Kap(x, y);
                if (t.K == 1) { t.P[i] = Math.Max(t.P[i], (byte)(a * 255)); continue; }
                float cz = a; for (int dy = -c; dy <= c; dy++) for (int dx = -c; dx <= c; dx++) cz = Math.Max(cz, Kap(x + dx, y + dy)); if (cz <= 0 || (byte)(cz * 255) < t.P[i + 3] && a < 0.5f || t.P[i + 3] > 200 && a < 0.5f) continue;
                t.P[i] = (byte)(renk.r * a + _cizgi.r * (1 - a)); t.P[i + 1] = (byte)(renk.g * a + _cizgi.g * (1 - a)); t.P[i + 2] = (byte)(renk.b * a + _cizgi.b * (1 - a)); if (c == 0) { t.P[i] = (byte)renk.r; t.P[i + 1] = (byte)renk.g; t.P[i + 2] = (byte)renk.b; }
                t.P[i + 3] = Math.Max(t.P[i + 3], (byte)(cz * 255));
            }
        return son(t);
    }
}

/// <summary>Atlasta boş yer arar: harfler var olanların arasına ya da büyütülen kenara yerleşir.</summary>
public sealed class Yerlestirici(int g, int y)
{
    readonly List<(int x, int y, int w, int h)> _dolu = new(); int _satir;
    public int G { get; } = g;
    public int Y { get; private set; } = y;
    public void Dolu(int x, int y, int w, int h) { if (w > 0 && h > 0) _dolu.Add((x, y, w, h)); }
    /// <summary>w×h boş yer; yoksa null (Buyut çağrılıp yeniden denenir).</summary>
    public (int x, int y)? Bul(int w, int h, int adim = 2)
    {
        for (int sat = _satir; sat + h <= Y; sat += adim)
        {
            var bant = _dolu.Where(r => sat < r.y + r.h && sat + h > r.y).OrderBy(r => r.x).ToList(); int x = 0; foreach (var r in bant) { if (r.x >= x + w) break; x = Math.Max(x, r.x + r.w); }
            if (x + w <= G) { _satir = sat; _dolu.Add((x, sat, w, h)); return (x, sat); }
        }
        return null;
    }
    public void Buyut(int yeniY) { _satir = Math.Max(0, Y - 256); Y = yeniY; }
    public void Basa() => _satir = 0;
}
