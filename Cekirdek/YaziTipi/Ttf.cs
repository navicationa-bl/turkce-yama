using System.Buffers.Binary;
using System.Text;
using SkiaSharp;

namespace TurkceYama.YaziTipi;

/// <summary>
/// Yazı tiplerine eksik Türkçe harfleri ekler. Harfler yazı tipinin kendi parçalarından kurulur, üslup korunur:
/// ğ = g + breve, ş = s + çengel, İ = I + nokta, ı = noktasız i, ö/ü = o/u + iki nokta, ç = c + çengel.
/// İşareti olmayan yazı tiplerinde işaret noktadan ve virgülden türetilir ya da (piksel yazı tiplerinde ızgaraya oturarak) çizilir.
/// OTF (CFF) yazı tiplerinin çizgileri TrueType'a çevrilir. Orijinal dosyaya dokunulmaz.
/// </summary>
public sealed partial class Ttf
{
    sealed class Kontur { public readonly List<(int x, int y, bool on)> N = new(); }
    sealed class Glif { public readonly List<Kontur> K = new(); public int Ilerleme; }

    readonly Dictionary<string, byte[]> _t = new(); readonly List<byte[]> _g = new(); readonly List<(int adv, int lsb)> _m = new(); readonly Dictionary<int, int> _c = new();
    int _em;

    static int U16(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt16BigEndian(b[o..]);
    static int S16(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadInt16BigEndian(b[o..]);
    static uint U32(ReadOnlySpan<byte> b, int o) => BinaryPrimitives.ReadUInt32BigEndian(b[o..]);

    public const string Harfler = "ğĞşŞıİçÇöÖüÜ";

    /// <summary>Yazı tipine Türkçe harfleri ekler; gerek yoksa ya da Latin yazı tipi değilse null.</summary>
    public static byte[] Turkcelestir(byte[] v, out string rapor) { Goren?.Invoke(v); return Turkcelestir(v, out rapor, null); }
    /// <summary>Motorların karşılaştığı her yazı tipi buraya da verilir: resimlerdeki yazı önce oyunun kendi yazı tipleriyle eşleştirilir.</summary>
    [ThreadStatic] public static Action<byte[]> Goren;
    internal static byte[] Turkcelestir(byte[] v, out string rapor, string yokSay)
    {
        rapor = null; if (v.Length < 12) return null;
        uint im = U32(v, 0); if (im is not (0x00010000 or 0x4F54544F or 0x74727565)) return null;        // TTC, WOFF: ayrıca ele alınır
        var f = new Ttf(); f.TablolariOku(v); if (!f._t.ContainsKey("cmap")) return null; f.CmapOku(); if (yokSay != null) foreach (var h in yokSay) f._c.Remove(h);
        if (!f._c.ContainsKey('a') && !f._c.ContainsKey('A')) return null;                               // simge yazı tipi
        if (Harfler.All(h => f._c.ContainsKey(h)) && !f._t.ContainsKey("glyf")) return null;
        if (f._t.ContainsKey("glyf")) f.GlifOku(); else if (f._t.ContainsKey("CFF ") || f._t.ContainsKey("CFF2")) { if (!f.CffCevir(v)) return null; } else return null;
        var ek = f.Tamamla(); if (ek.Count == 0) return null;
        rapor = "eklendi " + string.Join("", ek); return f.Yaz();
    }
    public static HashSet<int> Karakterler(byte[] v) { var f = new Ttf(); f.TablolariOku(v); f.CmapOku(); return f._c.Keys.ToHashSet(); }

    /// <summary>WOFF (sürüm 1) kabını açar; başka biçimdeyse olduğu gibi döner. Tarayıcı motorları içeriğe baktığı için sonuç aynı adla yazılabilir.</summary>
    public static byte[] WoffAc(byte[] v)
    {
        if (v.Length < 44 || U32(v, 0) != 0x774F4646) return v; int n = U16(v, 12); using var m = new MemoryStream(); void W16(int x) { m.WriteByte((byte)(x >> 8)); m.WriteByte((byte)x); } void W32(uint x) { W16((int)(x >> 16)); W16((int)(x & 0xFFFF)); } int us = 1, lg = 0; while (us * 2 <= n) { us *= 2; lg++; }
        W32(U32(v, 4)); W16(n); W16(us * 16); W16(lg); W16((n - us) * 16); var l = new List<(uint ad, byte[] d, uint sag)>(); for (int i = 0; i < n; i++) { int o = 44 + i * 20, yer = (int)U32(v, o + 4), c = (int)U32(v, o + 8), u = (int)U32(v, o + 12); if (yer < 0 || c < 0 || yer + c > v.Length) throw new InvalidDataException("WOFF bozuk"); byte[] d; if (c < u) { d = new byte[u]; using var z = new System.IO.Compression.ZLibStream(new MemoryStream(v, yer, c), System.IO.Compression.CompressionMode.Decompress); z.ReadExactly(d); } else d = v.AsSpan(yer, u).ToArray(); l.Add((U32(v, o), d, U32(v, o + 16))); }
        uint k = (uint)(12 + n * 16); foreach (var (ad, d, sag) in l) { W32(ad); W32(sag); W32(k); W32((uint)d.Length); k += (uint)((d.Length + 3) / 4 * 4); } foreach (var (_, d, _) in l) { m.Write(d); while (m.Length % 4 != 0) m.WriteByte(0); } return m.ToArray();
    }

    /// <summary>Test için: verilen harfleri yazı tipinden çıkarır.</summary>
    internal static byte[] Cikar(byte[] v, string harfler) { var f = new Ttf(); f.TablolariOku(v); f.CmapOku(); f.GlifOku(); foreach (var h in harfler) f._c.Remove(h); return f.Yaz(); }

    // ---------------- okuma ----------------
    void TablolariOku(byte[] b) { int n = U16(b, 4); for (int i = 0; i < n; i++) { int o = 12 + i * 16; long y = U32(b, o + 8), l = U32(b, o + 12); if (y + l > b.Length) l = Math.Max(0, b.Length - y); _t[Encoding.ASCII.GetString(b, o, 4)] = b.AsSpan((int)y, (int)l).ToArray(); } }
    void GlifOku()
    {
        var head = _t["head"]; _em = U16(head, 18); bool uzun = S16(head, 50) != 0; int n = U16(_t["maxp"], 4), hm = U16(_t["hhea"], 34); var loca = _t["loca"]; var glyf = _t["glyf"]; var hmtx = _t["hmtx"];
        long L(int i) => uzun ? U32(loca, i * 4) : U16(loca, i * 2) * 2L; int son = 0;
        for (int g = 0; g < n; g++)
        {
            long a = L(g), z = Math.Min(L(g + 1), glyf.Length); _g.Add(z > a && a < glyf.Length ? glyf.AsSpan((int)a, (int)(z - a)).ToArray() : Array.Empty<byte>());
            if (g < hm) { son = U16(hmtx, g * 4); _m.Add((son, S16(hmtx, g * 4 + 2))); } else { int o = hm * 4 + (g - hm) * 2; _m.Add((son, o + 2 <= hmtx.Length ? S16(hmtx, o) : 0)); }
        }
    }
    void CmapOku()
    {
        var c = _t["cmap"]; int n = U16(c, 2), en = -1, puan = -1;
        for (int i = 0; i < n; i++)
        {
            int p = U16(c, 4 + i * 8), e = U16(c, 6 + i * 8), o = (int)U32(c, 8 + i * 8), f = U16(c, o);
            int x = p == 3 && e == 10 && f == 12 ? 5 : p == 0 && f == 12 ? 4 : p == 3 && e == 1 && f == 4 ? 3 : p == 0 && f == 4 ? 2 : p == 3 && e == 0 && f == 4 ? 1 : p == 1 && f is 0 or 6 ? 0 : -1; if (x > puan) { puan = x; en = o; }
        }
        if (en < 0) throw new InvalidDataException("tanınmayan karakter tablosu"); int fm = U16(c, en);
        if (fm == 4)
        {
            int s2 = U16(c, en + 6), E = en + 14, S = E + s2 + 2, D = S + s2, R = D + s2;
            for (int s = 0; s < s2; s += 2)
            {
                int b = U16(c, S + s), z = U16(c, E + s), d = S16(c, D + s), r = U16(c, R + s);
                for (int ch = b; ch <= z && ch != 0xFFFF; ch++) { int g; if (r == 0) g = (ch + d) & 0xFFFF; else { int a = R + s + r + (ch - b) * 2; if (a + 2 > c.Length) break; g = U16(c, a); if (g != 0) g = (g + d) & 0xFFFF; } if (g != 0) _c[puan == 1 && ch >= 0xF000 ? ch - 0xF000 : ch] = g; }
            }
        }
        else if (fm == 12) { int ng = (int)U32(c, en + 12); for (int i = 0; i < ng; i++) { int o = en + 16 + i * 12; uint b = U32(c, o), z = U32(c, o + 4), g = U32(c, o + 8); for (uint ch = b; ch <= z && ch < 0x110000; ch++) _c[(int)ch] = (int)(g + ch - b); } }
        else if (fm == 0) for (int i = 0; i < 128; i++) { if (c[en + 6 + i] != 0) _c[i] = c[en + 6 + i]; }
        else if (fm == 6) { int b = U16(c, en + 6), k = U16(c, en + 8); for (int i = 0; i < k; i++) { int g = U16(c, en + 10 + i * 2); if (g != 0 && b + i < 128) _c[b + i] = g; } }
    }

    /// <summary>CFF çizgilerini (üçüncü derece) TrueType'ın ikinci derece eğrilerine çevirir.</summary>
    bool CffCevir(byte[] v)
    {
        _em = U16(_t["head"], 18); int n = U16(_t["maxp"], 4), hm = U16(_t["hhea"], 34); var hmtx = _t["hmtx"];
        using var d = SKData.CreateCopy(v); using var y = SKTypeface.FromData(d); if (y == null) return false; using var f = new SKFont(y, _em) { Hinting = SKFontHinting.None, Subpixel = true, LinearMetrics = true }; int son = 0;
        for (int g = 0; g < n; g++)
        {
            if (g < hm) son = U16(hmtx, g * 4); var gl = new Glif { Ilerleme = son }; using var p = f.GetGlyphPath((ushort)g);
            if (p != null && !p.IsEmpty)
            {
                using var it = p.CreateRawIterator(); var n4 = new SKPoint[4]; SKPathVerb fi; Kontur k = null; (int, int) Y(SKPoint q) => ((int)MathF.Round(q.X), (int)MathF.Round(-q.Y));
                void Ekle(SKPoint q, bool on) { var (a, b) = Y(q); if (on && k.N.Count > 0 && k.N[^1] == (a, b, true)) return; k.N.Add((a, b, on)); }
                while ((fi = it.Next(n4)) != SKPathVerb.Done)
                    switch (fi)
                    {
                        case SKPathVerb.Move: k = new(); gl.K.Add(k); Ekle(n4[0], true); break;
                        case SKPathVerb.Line: Ekle(n4[1], true); break;
                        case SKPathVerb.Quad: Ekle(n4[1], false); Ekle(n4[2], true); break;
                        case SKPathVerb.Cubic: Kubik(n4[0], n4[1], n4[2], n4[3], 0, (q, r) => { Ekle(q, false); Ekle(r, true); }); break;
                    }
                foreach (var x in gl.K) { if (x.N.Count > 1 && x.N[0] == x.N[^1]) x.N.RemoveAt(x.N.Count - 1); x.N.Reverse(); }     // CFF ile TrueType'ın dolgu yönü terstir
                gl.K.RemoveAll(x => x.N.Count < 3);
            }
            _g.Add(Kodla(gl)); _m.Add((son, gl.K.Count > 0 ? Kutu(gl.K).x0 : 0));
        }
        foreach (var t in new[] { "CFF ", "CFF2", "VORG", "fvar", "avar", "HVAR", "MVAR", "STAT", "gvar" }) _t.Remove(t);
        var mp = new byte[32]; mp[1] = 1; mp[14] = 0; mp[15] = 1; _t["maxp"] = mp; return true;
    }
    void Kubik(SKPoint a, SKPoint b, SKPoint c, SKPoint d, int k, Action<SKPoint, SKPoint> cik)
    {
        // en iyi tek ikinci derece yaklaşım: kontrol = (3b+3c-a-d)/4; sapma büyükse ikiye böl
        var h = new SKPoint(d.X - 3 * c.X + 3 * b.X - a.X, d.Y - 3 * c.Y + 3 * b.Y - a.Y); double sap = Math.Sqrt(h.X * h.X + h.Y * h.Y) * 0.0481;
        if (sap <= Math.Max(0.6, _em / 1800.0) || k > 5) { cik(new SKPoint((3 * b.X + 3 * c.X - a.X - d.X) / 4, (3 * b.Y + 3 * c.Y - a.Y - d.Y) / 4), d); return; }
        static SKPoint O(SKPoint p, SKPoint q) => new((p.X + q.X) / 2, (p.Y + q.Y) / 2); var ab = O(a, b); var bc = O(b, c); var cd = O(c, d); var abc = O(ab, bc); var bcd = O(bc, cd); var m = O(abc, bcd);
        Kubik(a, ab, abc, m, k + 1, cik); Kubik(m, bcd, cd, d, k + 1, cik);
    }

    Glif Coz(int gid, int derin = 0)
    {
        var g = new Glif { Ilerleme = _m[gid].adv }; var b = _g[gid]; if (b.Length < 10) return g; int nk = S16(b, 0);
        if (nk >= 0)
        {
            if (nk == 0) return g; var s = new int[nk]; for (int i = 0; i < nk; i++) s[i] = U16(b, 10 + i * 2); int np = s[nk - 1] + 1, o = 10 + nk * 2; o += 2 + U16(b, o);
            var fl = new byte[np]; for (int i = 0; i < np;) { byte f = b[o++]; fl[i++] = f; if ((f & 8) != 0) for (int r = b[o++]; r > 0 && i < np; r--) fl[i++] = f; }
            var xs = new int[np]; int x = 0; for (int i = 0; i < np; i++) { if ((fl[i] & 2) != 0) x += (fl[i] & 16) != 0 ? b[o++] : -b[o++]; else if ((fl[i] & 16) == 0) { x += S16(b, o); o += 2; } xs[i] = x; }
            int y = 0, p = 0; var ys = new int[np]; for (int i = 0; i < np; i++) { if ((fl[i] & 4) != 0) y += (fl[i] & 32) != 0 ? b[o++] : -b[o++]; else if ((fl[i] & 32) == 0) { y += S16(b, o); o += 2; } ys[i] = y; }
            for (int k = 0; k < nk; k++) { var kt = new Kontur(); for (; p <= s[k]; p++) kt.N.Add((xs[p], ys[p], (fl[p] & 1) != 0)); g.K.Add(kt); }
        }
        else if (derin < 8)
        {
            int o = 10, bay;
            do
            {
                bay = U16(b, o); int alt = U16(b, o + 2); o += 4; int dx, dy; if ((bay & 1) != 0) { dx = S16(b, o); dy = S16(b, o + 2); o += 4; } else { dx = (sbyte)b[o]; dy = (sbyte)b[o + 1]; o += 2; }
                double sx = 1, sy = 1, s01 = 0, s10 = 0; double F(int q) => S16(b, q) / 16384.0;
                if ((bay & 8) != 0) { sx = sy = F(o); o += 2; } else if ((bay & 0x40) != 0) { sx = F(o); sy = F(o + 2); o += 4; } else if ((bay & 0x80) != 0) { sx = F(o); s01 = F(o + 2); s10 = F(o + 4); sy = F(o + 6); o += 8; }
                if (alt >= _g.Count) break; var ag = Coz(alt, derin + 1);
                if ((bay & 2) == 0) { var on = g.K.SelectMany(k => k.N).ToList(); var ic = ag.K.SelectMany(k => k.N).ToList(); int p1 = dx & 0xFFFF, p2 = dy & 0xFFFF; (dx, dy) = p1 < on.Count && p2 < ic.Count ? (on[p1].x - ic[p2].x, on[p1].y - ic[p2].y) : (0, 0); }   // nokta eşleme
                foreach (var k in ag.K) { var kt = new Kontur(); foreach (var q in k.N) kt.N.Add(((int)Math.Round(q.x * sx + q.y * s10) + dx, (int)Math.Round(q.x * s01 + q.y * sy) + dy, q.on)); g.K.Add(kt); }
                if ((bay & 0x200) != 0) g.Ilerleme = ag.Ilerleme;
            } while ((bay & 0x20) != 0);
        }
        return g;
    }
    static byte[] Kodla(Glif g)
    {
        var tum = g.K.SelectMany(k => k.N).ToList(); if (tum.Count == 0) return Array.Empty<byte>(); var m = new List<byte>(); void W(int v) { m.Add((byte)(v >> 8)); m.Add((byte)v); }
        W(g.K.Count); W(tum.Min(n => n.x)); W(tum.Min(n => n.y)); W(tum.Max(n => n.x)); W(tum.Max(n => n.y)); int s = -1; foreach (var k in g.K) { s += k.N.Count; W(s); } W(0);
        var X = new List<byte>(); var Y = new List<byte>(); int px = 0, py = 0;
        foreach (var n in tum)
        {
            int f = n.on ? 1 : 0, dx = n.x - px, dy = n.y - py; px = n.x; py = n.y;
            if (dx == 0) f |= 16; else if (Math.Abs(dx) < 256) { f |= 2 | (dx > 0 ? 16 : 0); X.Add((byte)Math.Abs(dx)); } else { X.Add((byte)(dx >> 8)); X.Add((byte)dx); }
            if (dy == 0) f |= 32; else if (Math.Abs(dy) < 256) { f |= 4 | (dy > 0 ? 32 : 0); Y.Add((byte)Math.Abs(dy)); } else { Y.Add((byte)(dy >> 8)); Y.Add((byte)dy); }
            m.Add((byte)f);
        }
        m.AddRange(X); m.AddRange(Y); if (m.Count % 2 == 1) m.Add(0); return m.ToArray();
    }

    // ---------------- harf kurma ----------------
    static (int x0, int y0, int x1, int y1) Kutu(IEnumerable<Kontur> k) { var t = k.SelectMany(c => c.N).ToList(); return t.Count == 0 ? (0, 0, 0, 0) : (t.Min(n => n.x), t.Min(n => n.y), t.Max(n => n.x), t.Max(n => n.y)); }
    static (int x0, int y0, int x1, int y1) Kutu(Kontur k) => Kutu(new[] { k });
    /// <summary>Harf gerçekten çizili mi (boş ya da "bilinmeyen harf" kutusu değil).</summary>
    bool Var(char c) => _c.TryGetValue(c, out var g) && g != 0 && g < _g.Count && _g[g].Length > 0 && !(c > 127 && _g[0].Length > 0 && _g[g].AsSpan().SequenceEqual(_g[0]));
    Glif Al(char c) => Var(c) ? Coz(_c[c]) : null;
    static List<Kontur> Kaydir(IEnumerable<Kontur> k, int dx, int dy, double olcek = 1) { var r = new List<Kontur>(); foreach (var x in k) { var t = new Kontur(); foreach (var n in x.N) t.N.Add(((int)Math.Round(n.x * olcek) + dx, (int)Math.Round(n.y * olcek) + dy, n.on)); r.Add(t); } return r; }

    /// <summary>Piksel yazı tipi ise bir pikselin birim karşılığı, değilse 0.</summary>
    int PikselBoyu()
    {
        int b = 0, say = 0; static int Ob(int x, int y) { while (y != 0) (x, y) = (y, x % y); return Math.Abs(x); }
        foreach (var c in "aenosHER") { var g = Al(c); if (g == null) continue; foreach (var k in g.K) for (int i = 0; i < k.N.Count; i++) { var p = k.N[i]; var q = k.N[(i + 1) % k.N.Count]; if (!p.on || p.x != q.x && p.y != q.y) return 0; b = Ob(b, p.x - q.x); b = Ob(b, p.y - q.y); say++; } }
        return say > 20 && b >= _em / 64 ? b : 0;
    }

    List<string> Tamamla()
    {
        var ek = new List<string>(); int xH = Al('x') is { K.Count: > 0 } gx ? Kutu(gx.K).y1 : 0, H = Al('H') is { K.Count: > 0 } gh ? Kutu(gh.K).y1 : 0; if (H <= 0) H = xH; if (xH <= 0) xH = H; if (H <= 0) return ek; int px = PikselBoyu();
        List<Kontur> Ust(char c) { var g = Al(c); if (g == null) return null; var p = g.K.Where(k => Kutu(k).y0 >= xH * 0.98 && Kutu(k).y1 > xH).ToList(); return p.Count > 0 && p.Count < g.K.Count ? p : null; }
        List<Kontur> Alt(char c) { var g = Al(c); if (g == null) return null; var p = g.K.Where(k => Kutu(k).y1 <= H * 0.12 && Kutu(k).y0 < 0).ToList(); return p.Count > 0 && p.Count < g.K.Count ? p : null; }
        List<Kontur> Hazir(char c) => Al(c) is { K.Count: > 0 } g ? g.K : null;
        List<Kontur> Kare(int g, int y) { var k = new Kontur(); k.N.Add((0, 0, true)); k.N.Add((0, y, true)); k.N.Add((g, y, true)); k.N.Add((g, 0, true)); return new() { k }; }
        // nokta: i'nin noktası, yoksa cümle sonu noktası
        var nokta = Hazir('˙') ?? Ust('i') ?? Ust('j'); int aralik = Math.Max(px, H / 10);
        if (nokta == null && Hazir('.') is { } n0) nokta = Kaydir(n0, 0, xH + aralik - Kutu(n0).y0);
        nokta ??= Kaydir(Kare(Math.Max(px, H / 7), Math.Max(px, H / 7)), 0, xH + aralik);
        var kn = Kutu(nokta); int ng = kn.x1 - kn.x0;
        var iki = Hazir('¨') ?? Ust('ö') ?? Ust('ü') ?? Ust('ä') ?? Ust('ë') ?? Ust('ï');
        if (iki == null) { int ara = px > 0 ? Math.Max(px, ng) : (int)(ng * 0.75); iki = Kaydir(nokta, -kn.x0, 0).Concat(Kaydir(nokta, -kn.x0 + ng + ara, 0)).ToList(); }
        var breve = Hazir('˘') ?? Ust('ğ') ?? Ust('ă') ?? Ust('й') ?? Ust('ў') ?? Ust('ŭ') ?? Ust('ĕ') ?? Ust('ŏ') ?? (px > 0 ? PikselBreve(px, xH) : BreveCiz(xH, iki));
        var cengel = Hazir('¸') ?? Alt('ş') ?? Alt('ç') ?? Alt('Ç') ?? Alt('ţ');
        if (cengel == null && Hazir(',') is { } v0) { var kv = Kutu(v0); int boy = kv.y1 - kv.y0; double ol = px > 0 ? 1 : Math.Min(1, H * 0.26 / Math.Max(1, boy)); var v1 = Kaydir(v0, 0, 0, ol); cengel = Kaydir(v1, 0, -Kutu(v1).y1 + (px > 0 ? 0 : (int)(H * 0.02))); }
        cengel ??= Kaydir(Kare(Math.Max(px, H / 9), Math.Max(px, H / 6)), 0, -Math.Max(px, H / 6));

        void Kur(char h, char taban, List<Kontur> isaret, bool ustte)
        {
            if (Var(h)) return; var b = Al(taban); if (b == null || b.K.Count == 0) return; var kb = Kutu(b.K); var ki = Kutu(isaret); var g = new Glif { Ilerleme = b.Ilerleme }; g.K.AddRange(b.K);
            int dx = (int)Math.Round((kb.x0 + kb.x1) / 2.0 - (ki.x0 + ki.x1) / 2.0); if (px > 0) dx = (int)Math.Round(dx / (double)px) * px;
            // işaret harfin gerçek tepesinin üstünde durur: küçük harfte x yüksekliği, büyükte kendi yüksekliği
            int dy = ustte ? Math.Max(0, (char.IsUpper(h) || kb.y1 > xH * 1.15 ? kb.y1 : xH) - xH) : 0; if (ustte && h == 'ğ' && kb.y1 <= xH * 1.15) dy = Math.Max(0, kb.y1 - xH); if (px > 0) dy = (int)Math.Round(dy / (double)px) * px;
            if (ustte && ki.y0 + dy < kb.y1 && kb.y1 <= H * 1.1) dy = kb.y1 - ki.y0 + aralik / 2;
            g.K.AddRange(Kaydir(isaret, dx, dy)); Yeni(h, g);
        }
        void Yeni(char h, Glif g) { _c[h] = _g.Count; _g.Add(Kodla(g)); _m.Add((g.Ilerleme, g.K.Count > 0 ? Kutu(g.K).x0 : 0)); ek.Add(h.ToString()); }

        bool kucukVar = Var('a') && Var('i');
        if (kucukVar) { Kur('ğ', 'g', breve, true); Kur('ş', 's', cengel, false); Kur('ç', 'c', cengel, false); Kur('ö', 'o', iki, true); Kur('ü', 'u', iki, true); Kur('â', 'a', Sapka(px, xH, iki), true); }
        Kur('Ğ', 'G', breve, true); Kur('Ş', 'S', cengel, false); Kur('Ç', 'C', cengel, false); Kur('Ö', 'O', iki, true); Kur('Ü', 'U', iki, true); Kur('İ', 'I', nokta, true);
        if (!Var('ı') && Al('i') is { } gi)
        {
            var gov = gi.K.Where(k => Kutu(k).y0 < xH * 0.9).ToList();
            if (gov.Count > 0 && gov.Count < gi.K.Count) { var g = new Glif { Ilerleme = gi.Ilerleme }; g.K.AddRange(gov); Yeni('ı', g); } else if (Var('I')) { _c['ı'] = _c['I']; ek.Add("ı"); }
        }
        // Yalnız büyük harfli yazı tipi: küçük harfler büyük çizilir; Türkçede i→İ, ı→I olmalı. Hiç küçük harfi yoksa eşlemeler tamamlanır.
        if (!kucukVar) foreach (var (k, b) in "ğĞşŞçÇöÖüÜiİıI".Chunk(2).Select(x => (x[0], x[1]))) { if (!Var(k) && _c.TryGetValue(b, out var gb)) { _c[k] = gb; ek.Add(k.ToString()); } }
        else if ("aern".All(k => Var(k) && Var(char.ToUpperInvariant(k)) && (_c[k] == _c[char.ToUpperInvariant(k)] || _g[_c[k]].AsSpan().SequenceEqual(_g[_c[char.ToUpperInvariant(k)]]))) && Var('İ') && Var('I') && _c['i'] != _c['İ'] && !UstNoktali('i', xH)) { _c['i'] = _c['İ']; _c['ı'] = _c['I']; ek.Add("i→İ"); }
        return ek;
    }
    bool UstNoktali(char c, int xH) => Al(c) is { } g && g.K.Count > 1 && g.K.Any(k => Kutu(k).y0 >= xH * 0.9);

    static List<Kontur> PikselBreve(int p, int xH)
    {
        // x..x        kaseyi üç dikdörtgenle kur: iki uç bir piksel yukarıda, taban ortada
        // .xx.
        Kontur D(int x, int y, int g, int b) { var k = new Kontur(); k.N.Add((x, y, true)); k.N.Add((x, y + b, true)); k.N.Add((x + g, y + b, true)); k.N.Add((x + g, y, true)); return k; }
        int t = xH + p; return new() { D(0, t + p, p, p), D(p, t, 2 * p, p), D(3 * p, t + p, p, p) };
    }
    List<Kontur> BreveCiz(int xH, List<Kontur> iki)
    {
        var o = Al('o') ?? Al('O'); var l = Al('l') ?? Al('I'); if (o == null || o.K.Count == 0) return iki; var ko = Kutu(o.K); int t = l is { K.Count: > 0 } ? Kutu(l.K).x1 - Kutu(l.K).x0 : xH / 7; t = Math.Clamp((int)(t * 0.8), Math.Max(2, xH / 14), xH / 5);
        int w = Math.Max(t * 3, (int)((ko.x1 - ko.x0) * 0.62)), y0 = Math.Max(xH + xH / 10, Kutu(iki).y0), h = Math.Max((int)(t * 1.6), (int)(xH * 0.26)), y1 = y0 + h, x1 = w, c = w / 2; var k = new Kontur();
        k.N.Add((0, y1, true)); k.N.Add((t, y1, true)); k.N.Add((t + (c - t) / 6, y0 + t, false)); k.N.Add((c, y0 + t, true)); k.N.Add((x1 - t - (c - t) / 6, y0 + t, false)); k.N.Add((x1 - t, y1, true)); k.N.Add((x1, y1, true)); k.N.Add((x1 - t / 4, y0, false)); k.N.Add((c, y0, true)); k.N.Add((t / 4, y0, false)); return new() { k };
    }
    List<Kontur> Sapka(int px, int xH, List<Kontur> iki)
    {
        if (Al('ˆ') is { K.Count: > 0 } s) return s.K; var k = new Kontur(); int y = Kutu(iki).y0; if (px > 0) { Kontur D(int x, int yy, int g) { var q = new Kontur(); q.N.Add((x, yy, true)); q.N.Add((x, yy + px, true)); q.N.Add((x + g, yy + px, true)); q.N.Add((x + g, yy, true)); return q; } return new() { D(px, y + px, px), D(0, y, px), D(2 * px, y, px) }; }
        int w = xH / 2, h = xH / 4, t = xH / 9; k.N.Add((0, y, true)); k.N.Add((w / 2 - t / 2, y + h, true)); k.N.Add((w / 2 + t / 2, y + h, true)); k.N.Add((w, y, true)); k.N.Add((w - t, y, true)); k.N.Add((w / 2, y + h - t, true)); k.N.Add((t, y, true)); return new() { k };
    }

    // ---------------- yazma ----------------
    byte[] Yaz()
    {
        int n = _g.Count; var glyf = new MemoryStream(); var loca = new byte[(n + 1) * 4]; var hmtx = new byte[n * 4]; int enN = 0, enK = 0;
        for (int g = 0; g < n; g++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(g * 4), (uint)glyf.Length); glyf.Write(_g[g]); while (glyf.Length % 4 != 0) glyf.WriteByte(0);
            BinaryPrimitives.WriteUInt16BigEndian(hmtx.AsSpan(g * 4), (ushort)_m[g].adv); BinaryPrimitives.WriteInt16BigEndian(hmtx.AsSpan(g * 4 + 2), (short)_m[g].lsb);
            if (_g[g].Length >= 12 && S16(_g[g], 0) is int k and > 0) { enK = Math.Max(enK, k); enN = Math.Max(enN, U16(_g[g], 10 + (k - 1) * 2) + 1); }
        }
        BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(n * 4), (uint)glyf.Length);
        var head = (byte[])_t["head"].Clone(); head[50] = 0; head[51] = 1; head.AsSpan(8, 4).Clear(); var maxp = (byte[])_t["maxp"].Clone(); BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(4), (ushort)n);
        if (maxp.Length >= 32) { BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(6), (ushort)Math.Max(U16(maxp, 6), enN)); BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(8), (ushort)Math.Max(U16(maxp, 8), enK)); }
        var hhea = (byte[])_t["hhea"].Clone(); BinaryPrimitives.WriteUInt16BigEndian(hhea.AsSpan(34), (ushort)n);
        var y = new SortedDictionary<string, byte[]>(_t, StringComparer.Ordinal) { ["glyf"] = glyf.ToArray(), ["loca"] = loca, ["hmtx"] = hmtx, ["head"] = head, ["maxp"] = maxp, ["hhea"] = hhea, ["cmap"] = CmapYaz() };
        foreach (var e in new[] { "hdmx", "LTSH", "VDMX", "DSIG" }) y.Remove(e);
        if (y.TryGetValue("post", out var post) && post.Length >= 32) { var p = post[..32]; p[0] = 0; p[1] = 3; p[2] = p[3] = 0; y["post"] = p; }
        var m = new MemoryStream(); void W(int v) { m.WriteByte((byte)(v >> 8)); m.WriteByte((byte)v); } void D(uint v) { W((int)(v >> 16)); W((int)(v & 0xFFFF)); } int nt = y.Count, es = 1, us = 0; while (es * 2 <= nt) { es *= 2; us++; }
        D(0x00010000); W(nt); W(es * 16); W(us); W(nt * 16 - es * 16); long diz = m.Length; m.Write(new byte[nt * 16]); var kay = new List<(string e, uint t, uint o, uint b)>();
        foreach (var (e, v) in y) { uint o = (uint)m.Length; m.Write(v); while (m.Length % 4 != 0) m.WriteByte(0); kay.Add((e, Toplam(v), o, (uint)v.Length)); }
        m.Position = diz; foreach (var k in kay) { m.Write(Encoding.ASCII.GetBytes(k.e)); D(k.t); D(k.o); D(k.b); }
        var r = m.ToArray(); BinaryPrimitives.WriteUInt32BigEndian(r.AsSpan((int)kay.First(k => k.e == "head").o + 8), 0xB1B0AFBA - Toplam(r)); return r;
    }
    static uint Toplam(byte[] v) { uint s = 0; int i = 0; for (; i + 4 <= v.Length; i += 4) s += U32(v, i); if (i < v.Length) { uint w = 0; for (int j = 0; j < 4; j++) w = w << 8 | (i + j < v.Length ? v[i + j] : 0u); s += w; } return s; }

    byte[] CmapYaz()
    {
        // biçim 4: ardışık harf ve ardışık glif bir parça (fark ile); biçim 12: hepsi
        var par = new List<(int s, int e, int g)>(); foreach (var (c, g) in _c.OrderBy(k => k.Key)) { if (par.Count > 0 && par[^1].e == c - 1 && par[^1].g + (c - par[^1].s) == g) par[^1] = (par[^1].s, c, par[^1].g); else par.Add((c, c, g)); }
        var b4 = par.Where(p => p.s < 0xFFFF).Select(p => (p.s, e: Math.Min(p.e, 0xFFFE), p.g)).ToList(); while (16 + (b4.Count + 1) * 8 > 65535) b4.RemoveAt(b4.Count - 1); b4.Add((0xFFFF, 0xFFFF, 0)); int ns = b4.Count, es = 1, us = 0; while (es * 2 <= ns) { es *= 2; us++; }
        var a = new MemoryStream(); void W(Stream m, int v) { m.WriteByte((byte)(v >> 8)); m.WriteByte((byte)v); } void D(Stream m, uint v) { W(m, (int)(v >> 16)); W(m, (int)(v & 0xFFFF)); }
        W(a, 4); W(a, 16 + ns * 8); W(a, 0); W(a, ns * 2); W(a, es * 2); W(a, us); W(a, ns * 2 - es * 2); foreach (var p in b4) W(a, p.e); W(a, 0); foreach (var p in b4) W(a, p.s); foreach (var p in b4) W(a, p.s == 0xFFFF ? 1 : p.g - p.s); foreach (var _ in b4) W(a, 0);
        var z = new MemoryStream(); W(z, 12); W(z, 0); D(z, (uint)(16 + par.Count * 12)); D(z, 0); D(z, (uint)par.Count); foreach (var p in par) { D(z, (uint)p.s); D(z, (uint)p.e); D(z, (uint)p.g); }
        var c0 = new MemoryStream(); W(c0, 0); W(c0, 3); uint o = 28; W(c0, 0); W(c0, 3); D(c0, o); W(c0, 3); W(c0, 1); D(c0, o); W(c0, 3); W(c0, 10); D(c0, o + (uint)a.Length); a.WriteTo(c0); z.WriteTo(c0); return c0.ToArray();
    }
}
