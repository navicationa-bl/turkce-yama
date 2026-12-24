using System.Buffers.Binary;
using System.Text;

namespace TurkceYama.YaziTipi;

/// <summary>
/// Görüntü olarak saklanan harflerden (TextMeshPro atlası, GameMaker yazı tipi) gerçek bir TrueType yazı tipi kurar: harflerin kenarı izlenip çizgiye çevrilir.
/// Oyuna yazılmaz; resimlerdeki yazının oyunun kendi yazı tipiyle eşleştirilip çizilebilmesi içindir.
/// </summary>
public sealed partial class Ttf
{
    const string Ek_ = "’‘“”…–—©®™·•°ÇçĞğİıÖöŞşÜüâîûÂÎÛéèêàáóúñäëïß¿¡";
    /// <param name="bul">Harfin görüntüsü (satırlar alttan yukarı); yoksa null.</param>
    /// <param name="renkte">Harfin biçimi saydamlıkta değil parlaklıkta mı (saydamsız, siyah zeminli atlas).</param>
    /// <returns>Yazı tipi dosyası; harfler yazı tipi sayılamayacak kadar azsa null.</returns>
    public static byte[] Cizimden(string ad, Func<char, TurkceYama.YaziTipi.Glif> bul, bool renkte = false)
    {
        var l = new List<(char c, TurkceYama.YaziTipi.Glif g)>(); foreach (var c in Enumerable.Range(33, 94).Select(i => (char)i).Concat(Ek_)) if (bul(c) is { W: > 0, H: > 0 } g) l.Add((c, g));
        if (l.Count(x => char.IsAsciiLetter(x.c)) < 20) return null; TurkceYama.YaziTipi.Glif Bul(string s) => s.Select(c => l.FirstOrDefault(x => x.c == c).g).FirstOrDefault(g => g != null);
        var buyuk = Bul("HEITNXZ") ?? Bul("xzn"); if (buyuk == null) return null; float boy = Math.Max(4, buyuk.H); if (Bul("HEITNXZ") == null) boy *= 1.4f; int birim = Math.Clamp((int)MathF.Round(1434 / boy), 1, 300);
        // kenarları yumuşatılmamış yazı tipinde harfler piksel kareleriyle kurulur
        long ara = 0, dolu = 0; foreach (var (_, g) in l) for (int y = 0; y < g.H; y++) for (int x = 0; x < g.W; x++) { int a = Deger(g, x, y, renkte); if (a > 8) { dolu++; if (a < 247) ara++; } } bool piksel = ara * 25 < dolu;
        var f = new Ttf { _em = 2048 }; f._g.Add(Array.Empty<byte>()); f._m.Add((1024, 0)); int x0 = 0, y0 = 0, x1 = 0, y1 = 0; long top = 0;
        foreach (var (c, g) in l)
        {
            var gl = new Glif { Ilerleme = Math.Clamp((int)MathF.Round(g.Adv * birim), 0, 30000) }; gl.K.AddRange(piksel ? Kareler(g, birim, renkte) : Izle(g, birim, renkte)); if (gl.K.Count == 0) continue; var k = Kutu(gl.K); x0 = Math.Min(x0, k.x0); y0 = Math.Min(y0, k.y0); x1 = Math.Max(x1, k.x1); y1 = Math.Max(y1, k.y1); top += gl.Ilerleme;
            f._c[c] = f._g.Count; f._g.Add(Kodla(gl)); f._m.Add((gl.Ilerleme, k.x0));
        }
        if (f._g.Count < 20) return null; int bos = bul(' ') is { Adv: > 0 } b ? (int)MathF.Round(b.Adv * birim) : (int)(boy * birim * 0.4f); foreach (var c in " \u00A0") { f._c[c] = f._g.Count; f._g.Add(Array.Empty<byte>()); f._m.Add((bos, 0)); }
        f.Iskelet(ad, x0, y0, x1, y1, (int)(top / (f._g.Count - 2)), (int)(boy * birim)); return f.Yaz();
    }
    static int Deger(TurkceYama.YaziTipi.Glif g, int x, int y, bool renkte) => renkte && g.K == 4 ? (g.Al(x, y, 0) + g.Al(x, y, 1) + g.Al(x, y, 2)) / 3 : g.Alfa(x, y);

    /// <summary>Piksel harf: dolu karelerin dış sınırı (dolgu sağda kalacak yönde).</summary>
    static List<Kontur> Kareler(TurkceYama.YaziTipi.Glif g, int birim, bool renkte)
    {
        bool D(int x, int y) => Deger(g, x, y, renkte) >= 128; var ok = new Dictionary<(int x, int y), List<(int x, int y)>>(); void E(int ax, int ay, int bx, int by) { if (!ok.TryGetValue((ax, ay), out var t)) ok[(ax, ay)] = t = new(2); t.Add((bx, by)); }
        for (int y = 0; y < g.H; y++) for (int x = 0; x < g.W; x++) { if (!D(x, y)) continue; if (!D(x, y + 1)) E(x, y + 1, x + 1, y + 1); if (!D(x + 1, y)) E(x + 1, y + 1, x + 1, y); if (!D(x, y - 1)) E(x + 1, y, x, y); if (!D(x - 1, y)) E(x, y, x, y + 1); }
        int ox = (int)MathF.Round(g.Bx * birim), oy = (int)MathF.Round((g.By - g.H) * birim); return Halkalar(ok, (a, b, c) => { int dx = b.x - a.x, dy = b.y - a.y; /* köşede dolgunun kendi tarafında kal: sağa dön */ return c.OrderByDescending(q => dx * (q.y - b.y) - dy * (q.x - b.x) < 0 ? 2 : dx * (q.y - b.y) == dy * (q.x - b.x) ? 1 : 0).First(); }).Select(h =>
        {
            var k = new Kontur(); for (int i = 0; i < h.Count; i++) { var a = h[(i + h.Count - 1) % h.Count]; var b = h[i]; var c = h[(i + 1) % h.Count]; if ((b.x - a.x) * (c.y - b.y) == (b.y - a.y) * (c.x - b.x)) continue; k.N.Add((b.x * birim + ox, b.y * birim + oy, true)); } return k;
        }).Where(k => k.N.Count >= 4).ToList();
    }
    static List<List<T>> Halkalar<T>(Dictionary<T, List<T>> ok, Func<T, T, List<T>, T> sec) where T : IEquatable<T>
    {
        var r = new List<List<T>>(); while (ok.Count > 0) { var bas = ok.First().Key; var h = new List<T> { bas }; T on = bas, su = ok[bas][0]; Al(bas, su); while (!su.Equals(bas) && h.Count < 40000) { h.Add(su); if (!ok.TryGetValue(su, out var c)) { h.Clear(); break; } var s = c.Count == 1 ? c[0] : sec(on, su, c); Al(su, s); on = su; su = s; } if (h.Count >= 3) r.Add(h); } return r;
        void Al(T a, T b) { var c = ok[a]; c.Remove(b); if (c.Count == 0) ok.Remove(a); }
    }

    /// <summary>Yumuşak kenarlı harf ya da uzaklık alanı: yarı değer çizgisi, pikseller arasında ara değerle bulunur (marching squares) ve sadeleştirilir.</summary>
    static List<Kontur> Izle(TurkceYama.YaziTipi.Glif g, int birim, bool renkte)
    {
        const float E = 127.5f; int p = g.Pay + 1, W = g.W + 2 * p, H = g.H + 2 * p; var v = new float[W * H]; for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) v[y * W + x] = x == 0 || y == 0 || x == W - 1 || y == H - 1 ? 0 : Deger(g, x - p, y - p, renkte);
        // kenar noktaları: yatay kenar (x,y)-(x+1,y) → 2i, dikey kenar (x,y)-(x,y+1) → 2i+1
        int Y(int x, int y) => (y * W + x) * 2; int D(int x, int y) => (y * W + x) * 2 + 1; var ok = new Dictionary<int, List<int>>(); void Ek(int a, int b) { if (!ok.TryGetValue(a, out var t)) ok[a] = t = new(1); t.Add(b); }
        for (int y = 0; y + 1 < H; y++) for (int x = 0; x + 1 < W; x++)
            {
                bool a = v[y * W + x] > E, b = v[y * W + x + 1] > E, c = v[(y + 1) * W + x + 1] > E, d = v[(y + 1) * W + x] > E; int m = (a ? 1 : 0) | (b ? 2 : 0) | (c ? 4 : 0) | (d ? 8 : 0); if (m is 0 or 15) continue; int alt = Y(x, y), sag = D(x + 1, y), ust = Y(x, y + 1), sol = D(x, y); bool orta = (v[y * W + x] + v[y * W + x + 1] + v[(y + 1) * W + x + 1] + v[(y + 1) * W + x]) / 4 > E;
                // dolgu hep sağda (y yukarı): dış çizgi saat yönünde döner
                switch (m)
                {
                    case 1: Ek(sol, alt); break; case 2: Ek(alt, sag); break; case 4: Ek(sag, ust); break; case 8: Ek(ust, sol); break; case 3: Ek(sol, sag); break; case 6: Ek(alt, ust); break; case 12: Ek(sag, sol); break; case 9: Ek(ust, alt); break;
                    case 14: Ek(alt, sol); break; case 13: Ek(sag, alt); break; case 11: Ek(ust, sag); break; case 7: Ek(sol, ust); break;
                    case 5: if (orta) { Ek(sol, ust); Ek(sag, alt); } else { Ek(sol, alt); Ek(sag, ust); } break;
                    case 10: if (orta) { Ek(alt, sol); Ek(ust, sag); } else { Ek(alt, sag); Ek(ust, sol); } break;
                }
            }
        (float x, float y) N(int k) { int i = k / 2, x = i % W, y = i / W; float a = v[i], b = k % 2 == 0 ? v[i + 1] : v[i + W], t = Math.Clamp((E - a) / (b - a), 0.02f, 0.98f); return k % 2 == 0 ? (x + t - p + 0.5f, y - p + 0.5f) : (x - p + 0.5f, y + t - p + 0.5f); }
        float ox = g.Bx, oy = g.By - g.H; var r = new List<Kontur>(); foreach (var h in Halkalar(ok, (_, _, c) => c[0]))
        {
            var n = h.Select(N).ToList(); if (Math.Abs(Alan(n)) < 0.6f) continue; var s = Sade(n, 0.11f); if (s.Count < 3) continue; var k = new Kontur(); foreach (var (x, y) in s) { var q = ((int)MathF.Round((x + ox) * birim), (int)MathF.Round((y + oy) * birim), true); if (k.N.Count == 0 || k.N[^1] != q) k.N.Add(q); } if (k.N.Count > 1 && k.N[0] == k.N[^1]) k.N.RemoveAt(k.N.Count - 1); if (k.N.Count >= 3) r.Add(k);
        }
        return r;
    }
    static float Alan(List<(float x, float y)> n) { float a = 0; for (int i = 0; i < n.Count; i++) { var p = n[i]; var q = n[(i + 1) % n.Count]; a += p.x * q.y - q.x * p.y; } return a / 2; }
    /// <summary>Kapalı çizgiyi, sapması eşiği geçmeyecek kadar az noktaya indirir (Douglas-Peucker).</summary>
    static List<(float x, float y)> Sade(List<(float x, float y)> n, float esik)
    {
        int uz = 0; float en = -1; for (int i = 1; i < n.Count; i++) { float d = (n[i].x - n[0].x) * (n[i].x - n[0].x) + (n[i].y - n[0].y) * (n[i].y - n[0].y); if (d > en) { en = d; uz = i; } } var kal = new bool[n.Count + 1]; var t = n.Append(n[0]).ToList(); kal[0] = kal[uz] = true; var y = new Stack<(int a, int b)>(); y.Push((0, uz)); y.Push((uz, n.Count));
        while (y.Count > 0) { var (a, b) = y.Pop(); if (b - a < 2) continue; var p = t[a]; var q = t[b]; float dx = q.x - p.x, dy = q.y - p.y, u = MathF.Max(1e-6f, MathF.Sqrt(dx * dx + dy * dy)), e = 0; int k = -1; for (int i = a + 1; i < b; i++) { float d = u < 1e-5f ? MathF.Sqrt((t[i].x - p.x) * (t[i].x - p.x) + (t[i].y - p.y) * (t[i].y - p.y)) : MathF.Abs((t[i].x - p.x) * dy - (t[i].y - p.y) * dx) / u; if (d > e) { e = d; k = i; } } if (e <= esik) continue; kal[k] = true; y.Push((a, k)); y.Push((k, b)); }
        return n.Where((_, i) => kal[i]).ToList();
    }

    /// <summary>Sıfırdan kurulan yazı tipinin zorunlu tabloları.</summary>
    void Iskelet(string ad, int x0, int y0, int x1, int y1, int ortEn, int buyuk)
    {
        byte[] T(params (int boy, long deger)[] l) { var m = new List<byte>(); foreach (var (b, d) in l) for (int i = b - 1; i >= 0; i--) m.Add((byte)(d >> i * 8)); return m.ToArray(); }
        int ust = Math.Max(y1, buyuk) + 40, alt = Math.Min(y0, 0) - 40; long z = 3_800_000_000; _t["head"] = T((4, 0x10000), (4, 0x10000), (4, 0), (4, 0x5F0F3CF5), (2, 11), (2, _em), (8, z), (8, z), (2, x0), (2, y0), (2, x1), (2, y1), (2, 0), (2, 8), (2, 2), (2, 1), (2, 0));
        _t["hhea"] = T((4, 0x10000), (2, ust), (2, alt), (2, 0), (2, _m.Max(m => m.adv)), (2, x0), (2, 0), (2, x1), (2, 1), (2, 0), (2, 0), (8, 0), (2, 0), (2, _g.Count)); _t["maxp"] = T((4, 0x10000), (2, _g.Count), (2, 0), (2, 0), (2, 0), (2, 0), (2, 2), (2, 0), (2, 0), (2, 0), (2, 0), (2, 0), (2, 0), (2, 0), (2, 0));
        _t["OS/2"] = T((2, 4), (2, ortEn), (2, 400), (2, 5), (2, 0), (2, 1300), (2, 1400), (2, 0), (2, 280), (2, 1300), (2, 1400), (2, 0), (2, 960), (2, 100), (2, 520), (2, 0), (8, 0), (2, 0), (4, 3), (4, 0), (4, 0), (4, 0), (4, 0x5459414D), (2, 0x40), (2, 32), (2, _c.Keys.Max()), (2, ust), (2, alt), (2, 0), (2, ust), (2, -alt), (4, 0x13), (4, 0), (2, buyuk * 7 / 10), (2, buyuk), (2, 0), (2, 32), (2, 2));
        _t["post"] = T((4, 0x30000), (4, 0), (2, -150), (2, 100), (4, 0), (4, 0), (4, 0), (4, 0), (4, 0)); ad = new string((ad ?? "").Where(c => c < 128 && c >= 32).Take(28).ToArray()).Trim(); if (ad.Length == 0) ad = "Oyun"; var kimlik = new string(ad.Where(char.IsAsciiLetterOrDigit).ToArray()); if (kimlik.Length == 0) kimlik = "Oyun";
        var kay = new (int id, string s)[] { (1, ad), (2, "Regular"), (3, "TY " + ad), (4, ad), (5, "Version 1.0"), (6, kimlik) }; var bas = new List<byte>(T((2, 0), (2, kay.Length), (2, 6 + kay.Length * 12))); var son = new List<byte>(); foreach (var (id, s) in kay) { var b = Encoding.BigEndianUnicode.GetBytes(s); bas.AddRange(T((2, 3), (2, 1), (2, 0x409), (2, id), (2, b.Length), (2, son.Count))); son.AddRange(b); } _t["name"] = bas.Concat(son).ToArray();
    }
}
