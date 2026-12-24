using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.YaziTipi;
using UndertaleModLib;
using UndertaleModLib.Models;
using Komut = UndertaleModLib.Models.UndertaleInstruction;

namespace TurkceYama.Motorlar.GameMaker;

/// <summary>Harfin çizildiği kutu: üstten alta düz RGBA. GameMaker harfleri kutunun üst kenarından hizalar, taban çizgisi kutunun içinde bir satırdır.</summary>
sealed class HarfKutusu { public int W, H, Kay, Adv; public byte[] P; }

/// <summary>
/// Oyunun yazı tiplerine eksik Türkçe harfleri, fontun kendi harflerinden üreterek ekler. Üç tür vardır:
///   FONT bölümündeki yazı tipleri; sprite kareleriyle kurulan fontlar (font_add_sprite_ext); oyunun kendi harf tablosu (ds_map_add(tablo, "a", 1) …).
/// </summary>
sealed class GmFont
{
    const string Harfler = GlifUretici.Harfler + GlifUretici.Sapkali;
    readonly UndertaleData _d; readonly Baglam _b; readonly GmDoku _doku; public GmFont(UndertaleData d, Baglam b, GmDoku doku) { _d = d; _b = b; _doku = doku; }

    // ================= harf üretimi =================
    /// <summary>Kutulardaki harfler: ortak taban çizgisi bulunur, her harfin gövdesi Glif olarak verilir.</summary>
    sealed class Govdeler
    {
        public readonly int Taban = -1; readonly Dictionary<char, Glif> cep = new(); readonly Func<char, HarfKutusu> al; readonly int sdf, k;
        public Govdeler(Func<char, HarfKutusu> al, int sdf) { this.al = al; this.sdf = sdf; k = sdf > 0 ? 1 : 4; foreach (var c in "HEILTNxznr") if (al(c) is { } h) { int a = -1; for (int y = 0; y < h.H; y++) for (int x = 0; x < h.W; x++) if (h.P[(y * h.W + x) * 4 + 3] >= (sdf > 0 ? 128 : 100)) a = y; if (a >= 0) { Taban = a + 1; return; } } }
        public Glif Bul(char c)
        {
            if (cep.TryGetValue(c, out var g)) return g; var h = al(c); if (h == null) return cep[c] = null; int x0 = h.W, x1 = -1, y0 = h.H, y1 = -1, esik = sdf > 0 ? 128 : 1; for (int y = 0; y < h.H; y++) for (int x = 0; x < h.W; x++) if (h.P[(y * h.W + x) * 4 + 3] >= esik) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x + 1); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y + 1); }
            if (x1 < 0) return cep[c] = null; int pay = sdf; g = new Glif { W = x1 - x0, H = y1 - y0, Pay = pay, K = k, Bx = x0 + h.Kay, By = Taban - y0, Adv = h.Adv }; g.P = new byte[g.G * g.Y * k];
            for (int y = -pay; y < g.H + pay; y++) for (int x = -pay; x < g.W + pay; x++) { int kx = x0 + x, ky = y1 - 1 - y; if (kx < 0 || ky < 0 || kx >= h.W || ky >= h.H) continue; int a = (ky * h.W + kx) * 4, b = ((y + pay) * g.G + x + pay) * k; if (k == 1) g.P[b] = h.P[a + 3]; else for (int q = 0; q < 4; q++) g.P[b + q] = h.P[a + q]; } return cep[c] = g;
        }
    }
    /// <summary>Kutulardaki harflerden gerçek bir yazı tipi kurar (oyuna yazılmaz; resimlerdeki yazıyı eşleştirmek için).</summary>
    internal static byte[] Cizgiye(string ad, Func<char, HarfKutusu> al, int sdf) { var g = new Govdeler(al, sdf); return g.Taban < 0 ? null : Ttf.Cizimden(ad, c => c == ' ' ? al(c) is { } b ? new Glif { Adv = b.Adv } : null : g.Bul(c)); }

    /// <summary>Kutulardaki harflerden yeni kutular üretir. altUzar: kutu aşağı büyüyebilir (FONT); büyüyemiyorsa taşan satırlar gövdeden kısaltılır.</summary>
    internal static Dictionary<char, HarfKutusu> Uret(Func<char, HarfKutusu> al, int sdf, IEnumerable<char> istenen, bool altUzar, bool enUzar, out bool noktasizi)
    {
        noktasizi = false; var r = new Dictionary<char, HarfKutusu>(); int k = sdf > 0 ? 1 : 4; 
        var gv = new Govdeler(al, sdf); int taban = gv.Taban; if (taban < 0) return r; Glif Bul(char c) => gv.Bul(c);
        var ur = new GlifUretici(Bul, sdf > 0, sdf > 0 ? 255f / (2 * sdf) : 0); noktasizi = ur.Noktasizi; var l = istenen.ToList(); if (noktasizi) l.Add('i');
        foreach (var c in l)
        {
            var g = ur.Uret(c); if (g == null) continue; var th = al(TabanHarf(c)) ?? al(char.ToUpperInvariant(TabanHarf(c))) ?? al(char.ToLowerInvariant(TabanHarf(c))); if (th == null) continue; int sol = (int)MathF.Round(g.Bx) - g.Pay, ust = taban - (int)MathF.Round(g.By) - g.Pay, kay = enUzar ? Math.Min(th.Kay, sol) : th.Kay, W = Math.Max(th.W, sol + g.G - kay), H = Math.Max(th.H, ust + g.Y); if (!enUzar) W = th.W;
            int fazlaUst = Math.Max(0, -ust); var p = new byte[W * (H + fazlaUst) * 4]; for (int y = 0; y < g.Y; y++) for (int x = 0; x < g.G; x++) { int kx = sol - kay + x, ky = ust + fazlaUst + g.Y - 1 - y; if (kx < 0 || kx >= W || ky < 0) continue; int a = (y * g.G + x) * k, b = (ky * W + kx) * 4; if (k == 1) { p[b] = p[b + 1] = p[b + 2] = 255; p[b + 3] = g.P[a]; } else for (int q = 0; q < 4; q++) p[b + q] = g.P[a + q]; }
            int yuk = H + fazlaUst, enAlt = altUzar ? yuk : th.H + fazlaUst; bool ustteAksan = "ğıöüĞİÖÜiâîûÂÎÛ".Contains(c); int bosUst = 0; while (bosUst < yuk && BosSatir(p, W, bosUst)) bosUst++; int kes = Math.Max(0, fazlaUst - bosUst) + (altUzar ? 0 : Math.Max(0, SonDolu(p, W, yuk) - enAlt)); if (kes > 0) { p = SatirCikar(p, W, ref yuk, kes, ustteAksan, taban + fazlaUst); fazlaUst = Math.Max(0, fazlaUst - kes); }
            int hedef = altUzar ? Math.Max(th.H, SonDolu(p, W, yuk) - fazlaUst) : th.H; var s = new byte[W * hedef * 4]; Buffer.BlockCopy(p, fazlaUst * W * 4, s, 0, Math.Min(s.Length, p.Length - fazlaUst * W * 4)); r[c] = new HarfKutusu { W = W, H = hedef, Kay = kay, Adv = th.Adv, P = s };
        }
        return r;
    }
    internal static char TabanHarf(char c) => c switch { 'ç' => 'c', 'ğ' => 'g', 'ı' or 'î' => 'i', 'ö' => 'o', 'ş' => 's', 'ü' or 'û' => 'u', 'Ç' => 'C', 'Ğ' => 'G', 'İ' or 'Î' => 'I', 'Ö' => 'O', 'Ş' => 'S', 'Ü' or 'Û' => 'U', 'â' => 'a', 'Â' => 'A', _ => c };
    static bool BosSatir(byte[] p, int w, int y) { for (int x = 0; x < w; x++) if (p[(y * w + x) * 4 + 3] > 8) return false; return true; }
    static int SonDolu(byte[] p, int w, int h) { for (int y = h - 1; y >= 0; y--) if (!BosSatir(p, w, y)) return y + 1; return 0; }
    /// <summary>Kutuya sığmayan aksanlı harfin gövdesinden, komşusuna en çok benzeyen satırlar çıkarılır (dik gövdeli büyük harflerde görünmez). Gövdenin altı ve aksan bozulmaz.</summary>
    static byte[] SatirCikar(byte[] p, int w, ref int h, int n, bool ustteAksan, int taban)
    {
        for (; n > 0; n--)
        {
            int bas = 0; while (bas < h && BosSatir(p, w, bas)) bas++; int son = Math.Min(h, taban); int a = bas + Math.Max(2, (son - bas) * (ustteAksan ? 45 : 20) / 100), b = son - Math.Max(1, (son - bas) / 6), en = -1; long enAz = long.MaxValue;
            for (int y = a; y + 1 < b; y++) { long f = 0; for (int x = 0; x < w * 4; x++) f += Math.Abs(p[y * w * 4 + x] - p[(y + 1) * w * 4 + x]); if (f < enAz) { enAz = f; en = y; } } if (en < 0) en = Math.Clamp((bas + son) / 2, 0, h - 1); var y2 = new byte[w * (h - 1) * 4]; Buffer.BlockCopy(p, 0, y2, 0, en * w * 4); Buffer.BlockCopy(p, (en + 1) * w * 4, y2, en * w * 4, (h - 1 - en) * w * 4); p = y2; h--; taban--;
        }
        return p;
    }

    // ================= FONT bölümü =================
    static Func<char, HarfKutusu> Harfleri(Dictionary<char, UndertaleFont.Glyph> gl, byte[] sayfa, int SW, int SH)
    {
        var cep = new Dictionary<char, HarfKutusu>(); return Al;
        HarfKutusu Al(char c)
        {
            if (cep.TryGetValue(c, out var h)) return h; if (!gl.TryGetValue(c, out var g) || g.SourceWidth == 0 || g.SourceHeight == 0) return cep[c] = null; h = new HarfKutusu { W = g.SourceWidth, H = g.SourceHeight, Kay = g.Offset, Adv = g.Shift, P = new byte[g.SourceWidth * g.SourceHeight * 4] };
            for (int y = 0; y < h.H; y++) { int sy = g.SourceY + y; if (sy >= SH || g.SourceX >= SW) break; Buffer.BlockCopy(sayfa, (sy * SW + g.SourceX) * 4, h.P, y * h.W * 4, Math.Min(h.W, SW - g.SourceX) * 4); } return cep[c] = h;
        }
    }
    /// <summary>Oyunun yazı tiplerini Ttf.Goren'e verir.</summary>
    public void Goster()
    {
        if (Ttf.Goren == null) return; foreach (var f in _d.Fonts.Where(f => f?.Texture != null && f.Glyphs.Count > 40)) { _b.Iptal.ThrowIfCancellationRequested(); try { var sayfa = _doku.Oku(f.Texture); if (sayfa == null) continue; var gl = new Dictionary<char, UndertaleFont.Glyph>(); foreach (var g in f.Glyphs) gl[(char)g.Character] = g; if (Cizgiye(f.Name.Content, Harfleri(gl, sayfa, f.Texture.SourceWidth, f.Texture.SourceHeight), (int)f.SDFSpread) is { } t) Ttf.Goren(t); } catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or InvalidDataException) { _b.G?.Ayrinti($"{f.Name?.Content}: çizgiye çevrilemedi ({e.Message})"); } }
    }
    public void Fontlar()
    {
        foreach (var f in _d.Fonts.Where(f => f?.Texture != null && f.Glyphs.Count > 8))
        {
            _b.Iptal.ThrowIfCancellationRequested(); var gl = new Dictionary<char, UndertaleFont.Glyph>(); foreach (var g in f.Glyphs) gl[(char)g.Character] = g; if (!gl.ContainsKey('s') && !gl.ContainsKey('S') || !gl.ContainsKey('e') && !gl.ContainsKey('E')) continue; if (Harfler.All(gl.ContainsKey)) continue;
            var sayfa = _doku.Oku(f.Texture); if (sayfa == null) { _b.G?.Ayrinti($"{f.Name.Content}: doku sayfası okunamadı"); continue; } int SW = f.Texture.SourceWidth, SH = f.Texture.SourceHeight; var Al = Harfleri(gl, sayfa, SW, SH);
            var yeni = Uret(Al, (int)f.SDFSpread, Harfler.Where(c => !gl.ContainsKey(c)).ToList(), true, true, out _); if (yeni.Count == 0) { _b.G?.Ayrinti($"{f.Name.Content}: Türkçe harf üretilemedi"); continue; }
            // eski sayfa olduğu gibi kalır, yeni harfler altına dizilir
            const int B = 2; int W = Math.Max(SW, yeni.Values.Max(k => k.W) + 2 * B), gx = B, gy = SH + B, satir = 0; var yer = new List<(char c, HarfKutusu k, int x, int y)>(); foreach (var (c, k) in yeni) { if (gx + k.W + B > W) { gx = B; gy += satir + B; satir = 0; } yer.Add((c, k, gx, gy)); gx += k.W + B; satir = Math.Max(satir, k.H); } int H = gy + satir + B; var t = new byte[W * H * 4];
            for (int y = 0; y < SH; y++) Buffer.BlockCopy(sayfa, y * SW * 4, t, y * W * 4, SW * 4); foreach (var (_, k, x, y) in yer) for (int j = 0; j < k.H; j++) Buffer.BlockCopy(k.P, j * k.W * 4, t, ((y + j) * W + x) * 4, k.W * 4); f.Texture = _doku.Yeni(W, H, t, W, H);
            foreach (var (c, k, x, y) in yer) { if (!gl.TryGetValue(c, out var g)) f.Glyphs.Add(g = new UndertaleFont.Glyph { Character = c }); g.SourceX = (ushort)x; g.SourceY = (ushort)y; g.SourceWidth = (ushort)k.W; g.SourceHeight = (ushort)k.H; g.Shift = (short)k.Adv; g.Offset = (short)k.Kay; }
            var s = f.Glyphs.OrderBy(g => g.Character).ToList(); f.Glyphs.Clear(); foreach (var g in s) f.Glyphs.Add(g); f.RangeEnd = Math.Max(f.RangeEnd, s.Max(g => (uint)g.Character)); _b.Say("yazı tipi"); _b.G?.Ayrinti($"{f.Name.Content}: {string.Concat(yeni.Keys)} eklendi");
        }
    }

    // ================= sprite fontları =================
    /// <summary>Sprite'a eklenen harfler ve ilk karesinin sırası. Aynı sprite birden çok yerde kullanılabilir.</summary>
    readonly Dictionary<UndertaleSprite, (int bas, string harf)> _ek = new(ReferenceEqualityComparer.Instance);
    /// <summary>Sprite'ın kareleri harf; harita: karenin hangi harf olduğu. Eksik Türkçe harfleri sona kare olarak ekler.</summary>
    public (int bas, string harf) SpriteEkle(UndertaleSprite s, Func<char, int> harita)
    {
        if (_ek.TryGetValue(s, out var v)) return v; int kw = (int)s.Width, kh = (int)s.Height, n0 = s.Textures.Count; var cep = new Dictionary<char, HarfKutusu>(); if (s.IsSpecialType && s.SSpriteType != UndertaleSprite.SpriteType.Normal || kw == 0 || kh == 0) return _ek[s] = (n0, "");
        HarfKutusu Al(char c)
        {
            if (cep.TryGetValue(c, out var h)) return h; int i = harita(c); if (i < 0 || i >= n0 || s.Textures[i]?.Texture is not { } t || _doku.Oku(t) is not { } p) return cep[c] = null; h = new HarfKutusu { W = kw, H = kh, Adv = kw, P = new byte[kw * kh * 4] };
            for (int y = 0; y < t.SourceHeight && y + t.TargetY < kh; y++) for (int x = 0; x < t.SourceWidth && x + t.TargetX < kw; x++) Buffer.BlockCopy(p, (y * t.SourceWidth + x) * 4, h.P, ((y + t.TargetY) * kw + x + t.TargetX) * 4, 4); return cep[c] = h;
        }
        var yeni = Uret(Al, 0, Harfler.Where(c => harita(c) < 0).ToList(), false, false, out bool noktasizi); if (noktasizi && yeni.Remove('i', out var ni) && harita('i') is int ii and >= 0) s.Textures[ii] = new UndertaleSprite.TextureEntry { Texture = Parca(ni) };
        var l = Harfler.Where(yeni.ContainsKey).ToList(); if (l.Count == 0) return _ek[s] = (n0, ""); foreach (var c in l) s.Textures.Add(new UndertaleSprite.TextureEntry { Texture = Parca(yeni[c]) }); if (s.CollisionMasks.Count == n0 && n0 > 1) foreach (var _ in l) { var m = s.CollisionMasks[0]; s.CollisionMasks.Add(new UndertaleSprite.MaskEntry((byte[])m.Data.Clone(), m.Width, m.Height)); }
        // GMS 2.3+: kare sırası bir "sequence" ile tutuluyorsa ona da eklenir
        if (s.V2Sequence is { } q) { foreach (var tr in q.Tracks) if (tr.Keyframes is UndertaleSequence.SpriteFramesKeyframes sk) for (int i = 0; i < l.Count; i++) { var kf = new UndertaleSequence.Keyframe<UndertaleSequence.SpriteFramesKeyframes.Data> { Key = n0 + i, Length = 1 }; kf.Channels = new() { new() { Channel = 0, Value = new() { Value = n0 + i } } }; sk.List.Add(kf); } q.Length = Math.Max(q.Length, n0 + l.Count); }
        _b.Say("yazı tipi"); _b.G?.Ayrinti($"{s.Name.Content}: {string.Concat(l)} kare olarak eklendi"); return _ek[s] = (n0, string.Concat(l)); UndertaleTexturePageItem Parca(HarfKutusu k) => _doku.Yeni(k.W, k.H, k.P, kw, kh);
    }

    static readonly MethodInfo _klon = typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance); static Komut Klon(Komut k) => (Komut)_klon.Invoke(k, null);
    static string Tek(Komut k) => k.Kind == Komut.Opcode.Push && k.Type1 == Komut.DataType.String && k.ValueString?.Resource?.Content is { Length: 1 } s ? s : null;

    /// <summary>Oyunun harf tablosu: ds_map_add(global.letter_map, "a", 1) satırları.</summary>
    public sealed class Tablo { public UndertaleCode Kod; public string Ad; public readonly Dictionary<char, int> Harf = new(); public int Son; /** kod okunamayan bir düzende değilse: satırın ilk ve son komutu */ public int Bas, Bit; }
    public List<Tablo> Tablolar()
    {
        var r = new List<Tablo>(); foreach (var c in _d.Code)
        {
            if (c == null || c.ParentEntry != null || c.Instructions.Count < 200) continue; var l = c.Instructions; var g = new Dictionary<string, Tablo>();
            for (int i = 6; i < l.Count; i++)
            {
                if (l[i].Kind != Komut.Opcode.Call || l[i].ValueFunction?.Name?.Content is not ("ds_map_add" or "ds_map_set" or "ds_map_replace") || l[i].ArgumentsCount != 3) continue; if (l[i - 1].ValueVariable?.Name?.Content is not { } ad || Tek(l[i - 3]) is not { } h || l[i - 5].Kind is not (Komut.Opcode.PushI or Komut.Opcode.Push) || l[i - 5].Type1 != Komut.DataType.Int16) continue;
                if (!g.TryGetValue(ad, out var t)) g[ad] = t = new Tablo { Kod = c, Ad = ad }; t.Harf[h[0]] = l[i - 5].ValueShort; t.Bas = i - 5; t.Bit = i + 1 < l.Count && l[i + 1].Kind == Komut.Opcode.Popz ? i + 1 : i; t.Son = Math.Max(t.Son, l[i - 5].ValueShort);
            }
            r.AddRange(g.Values.Where(t => t.Harf.Count >= 36 && (t.Harf.ContainsKey('a') || t.Harf.ContainsKey('A')) && (t.Harf.ContainsKey('e') || t.Harf.ContainsKey('E'))));
        }
        return r;
    }
    /// <summary>Harf tablosuna Türkçe harfleri ekler: karelere yeni resimler, tabloya yeni satırlar. Eklenen harfleri döner.</summary>
    public string TabloyaEkle(Tablo t, GmYazar y)
    {
        var aday = _d.Sprites.Where(s => s != null && s.Textures.Count > t.Son && s.Textures.Count <= t.Son + 3).ToList(); var adli = aday.Where(s => Regex.IsMatch(s.Name.Content, @"font|fnt|letter|glyph|char|alphabet|text", RegexOptions.IgnoreCase)).ToList(); if (adli.Count > 0) aday = adli; else if (aday.Count > 1) aday.Clear(); if (aday.Count == 0) return "";
        string eklenen = null; int bas = -1; foreach (var s in aday) { var (b, h) = SpriteEkle(s, c => t.Harf.GetValueOrDefault(c, -1)); if (h.Length == 0) continue; if (eklenen == null) { eklenen = h; bas = b; } else if (b != bas || h != eklenen) { _b.G?.Ayrinti($"{s.Name.Content}: kareleri {t.Ad} tablosuyla uyuşmuyor"); } }
        if (eklenen == null) return ""; var l = t.Kod.Instructions; var ek = new List<Komut>(); for (int i = 0; i < eklenen.Length; i++) for (int k = t.Bas; k <= t.Bit; k++) { var yk = Klon(l[k]); if (k == t.Bas) yk.ValueShort = (short)(bas + i); if (k == t.Bas + 2) y.Degistir(yk, eklenen[i].ToString()); ek.Add(yk); }
        y.SonrasinaEkle(t.Kod, l[t.Bit], ek.ToArray()); return eklenen;
    }
    /// <summary>font_add_sprite_ext haritası: "abc…" metninin sonuna yeni karelerin harfleri eklenir. Haritadan fazla kare varsa araları özel alandan doldurulur.</summary>
    public string HaritaUzat(UndertaleSprite s, string harita)
    {
        var (bas, harf) = SpriteEkle(s, c => harita.IndexOf(c)); if (harf.Length == 0) return harita; var sb = new StringBuilder(harita); for (int i = harita.Length; i < bas; i++) sb.Append((char)(0xE100 + i - harita.Length)); return sb.Append(harf).ToString();
    }
}
