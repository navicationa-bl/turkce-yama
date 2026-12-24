using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Gorsel;
using TurkceYama.Motorlar.GameMaker;
using TurkceYama.YaziTipi;

namespace TurkceYama.Motorlar.Net;

/// <summary>
/// XNA / FNA / MonoGame içerik dosyası (.xnb). Sıkıştırması açılır (LZX, LZ4), metin sözlükleri, listeleri ve SpriteFont okunur; değişen dosya sıkıştırmasız yazılır
/// (oyun bayrağa bakarak ikisini de açar). Tanınmayan türe dokunulmaz.
/// </summary>
sealed class Xnb
{
    byte _platform, _surum, _bayrak; byte[] _v; int _kok; public readonly List<string> Okuyucu = new(); public string Tur => _kokTur == 0 ? null : Kisa(Okuyucu[_kokTur - 1]); int _kokTur;
    public sealed class Yazi { public string Yol, Metin; internal int Bas, Son; }

    public static bool Mi(byte[] v) => v.Length > 12 && v[0] == 'X' && v[1] == 'N' && v[2] == 'B';
    public static Xnb Ac(byte[] v)
    {
        if (!Mi(v)) return null; var x = new Xnb { _platform = v[3], _surum = v[4], _bayrak = v[5] }; if (x._surum is < 4 or > 5) return null; bool lzx = (x._bayrak & 0x80) != 0, lz4 = (x._bayrak & 0x40) != 0; if (!lzx && !lz4) x._v = v[10..]; else { int boy = BinaryPrimitives.ReadInt32LittleEndian(v.AsSpan(10)); if (boy is < 1 or > 512 << 20) return null; x._v = lzx ? Lzx(v, 14, boy) : Lz4(v, 14, boy); }
        int p = 0; int n = x.Yedi(ref p); if (n is < 0 or > 200) return null; for (int i = 0; i < n; i++) { x.Okuyucu.Add(x.Dizgi(ref p)); p += 4; } x.Yedi(ref p); x._kokTur = x.Yedi(ref p); x._kok = p; if (x._kokTur < 0 || x._kokTur > n) return null; return x;
    }
    static byte[] Lzx(byte[] v, int p, int boy)
    {
        var cik = new MemoryStream(boy); var d = new LzxDecoder(16); var g = new MemoryStream(v); while (p < v.Length && cik.Length < boy) { int hi = v[p], lo = v[p + 1], blok = hi << 8 | lo, cerceve = 0x8000; if (hi == 0xFF) { cerceve = lo << 8 | v[p + 2]; blok = v[p + 3] << 8 | v[p + 4]; p += 5; } else p += 2; if (blok == 0 || cerceve == 0) break; g.Position = p; d.Decompress(g, blok, cik, cerceve); p += blok; } if (cik.Length < boy) throw new InvalidDataException("LZX eksik açıldı"); return cik.ToArray()[..boy];
    }
    static byte[] Lz4(byte[] v, int p, int boy) => Unreal.UeSikistirma.Lz4(v.AsSpan(p), boy);
    byte[] Sar(byte[] icerik) { var r = new byte[icerik.Length + 10]; r[0] = (byte)'X'; r[1] = (byte)'N'; r[2] = (byte)'B'; r[3] = _platform; r[4] = _surum; r[5] = (byte)(_bayrak & 0x3F); BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(6), r.Length); icerik.CopyTo(r, 10); return r; }

    int Yedi(ref int p) { int s = 0, k = 0, x; do { if (p >= _v.Length || k > 28) throw new InvalidDataException("xnb"); x = _v[p++]; s |= (x & 127) << k; k += 7; } while ((x & 128) != 0); return s; }
    string Dizgi(ref int p) { int n = Yedi(ref p); if (n < 0 || p + n > _v.Length) throw new InvalidDataException("xnb"); var s = Encoding.UTF8.GetString(_v, p, n); p += n; return s; }
    int Int(ref int p) { int x = BinaryPrimitives.ReadInt32LittleEndian(_v.AsSpan(p)); p += 4; return x; } float Ond(ref int p) { float x = BinaryPrimitives.ReadSingleLittleEndian(_v.AsSpan(p)); p += 4; return x; }

    // ================= metinler =================
    static string Kisa(string ad) { int b = ad.IndexOf('['); var s = b < 0 ? ad : ad[..b]; int v = s.IndexOf(','); if (v >= 0) s = s[..v]; return s[(s.LastIndexOf('.') + 1)..]; }
    /// <summary>"DictionaryReader`2[[System.String, mscorlib…],[System.Int32, …]]" → System.String, System.Int32</summary>
    static List<string> Argumanlar(string ad)
    {
        var l = new List<string>(); int b = ad.IndexOf("[["); if (b < 0) return l; int d = 0, bas = 0; for (int i = b + 1; i < ad.Length; i++) { if (ad[i] == '[') { if (d++ == 0) bas = i + 1; } else if (ad[i] == ']') { if (--d == 0) l.Add(ad[bas..i]); if (d < 0) break; } } return l.Select(TipAdi).ToList();
    }
    static string TipAdi(string s) { int d = 0; for (int i = 0; i < s.Length; i++) { if (s[i] == '[') d++; else if (s[i] == ']') d--; else if (s[i] == ',' && d == 0) return s[..i].Trim(); } return s.Trim(); }
    static int DegerBoyu(string t) => t switch { "System.Boolean" or "System.Byte" or "System.SByte" => 1, "System.Int16" or "System.UInt16" => 2, "System.Int32" or "System.UInt32" or "System.Single" or "Microsoft.Xna.Framework.Color" => 4, "System.Int64" or "System.UInt64" or "System.Double" or "System.TimeSpan" or "System.DateTime" or "Microsoft.Xna.Framework.Point" or "Microsoft.Xna.Framework.Vector2" => 8, "Microsoft.Xna.Framework.Vector3" => 12, "System.Decimal" or "Microsoft.Xna.Framework.Rectangle" or "Microsoft.Xna.Framework.Vector4" or "Microsoft.Xna.Framework.Quaternion" => 16, "Microsoft.Xna.Framework.Matrix" => 64, _ => 0 };
    static int OkuyucuBoyu(string k) => k switch { "BooleanReader" or "ByteReader" or "SByteReader" => 1, "Int16Reader" or "UInt16Reader" => 2, "Int32Reader" or "UInt32Reader" or "SingleReader" or "ColorReader" => 4, "Int64Reader" or "UInt64Reader" or "DoubleReader" or "TimeSpanReader" or "DateTimeReader" or "PointReader" or "Vector2Reader" => 8, "Vector3Reader" => 12, "DecimalReader" or "RectangleReader" or "Vector4Reader" or "QuaternionReader" => 16, "MatrixReader" => 64, _ => 0 };

    /// <summary>Dosyadaki metinler; yapısı bütünüyle okunamıyorsa null.</summary>
    public List<Yazi> Metinler()
    {
        if (_kokTur == 0) return null; var l = new List<Yazi>(); int p = _kok; try { Oku(_kokTur, ref p, "", l, 0); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or IndexOutOfRangeException) { return null; } return l;
    }
    string Nesne(ref int p, string yol, List<Yazi> l, int d) { int t = Yedi(ref p); if (t == 0) return null; if (t > Okuyucu.Count || d > 12) throw new InvalidDataException("xnb türü"); return Oku(t, ref p, yol, l, d + 1); }
    string Oku(int t, ref int p, string yol, List<Yazi> l, int d)
    {
        var ad = Okuyucu[t - 1]; var k = Kisa(ad); if (OkuyucuBoyu(k) is int b and > 0) { p += b; return k == "Int32Reader" ? BinaryPrimitives.ReadInt32LittleEndian(_v.AsSpan(p - 4)).ToString() : null; } if (k == "StringReader") { int bas = p; var s = Dizgi(ref p); l?.Add(new Yazi { Yol = yol, Metin = s, Bas = bas, Son = p }); return s; } var arg = Argumanlar(ad);
        string Oge(string tip, ref int q, string y, List<Yazi> hl) { if (DegerBoyu(tip) is int n and > 0) { q += n; return tip == "System.Int32" ? BinaryPrimitives.ReadInt32LittleEndian(_v.AsSpan(q - 4)).ToString() : null; } if (tip == "System.Char") { int n2 = _v[q] < 0x80 ? 1 : _v[q] < 0xE0 ? 2 : 3; q += n2; return null; } return Nesne(ref q, y, hl, d); }
        if (k == "ListReader`1" || k == "ArrayReader`1") { int n = Int(ref p); if (n < 0 || n > _v.Length) throw new InvalidDataException("xnb liste"); for (int i = 0; i < n; i++) Oge(arg[0], ref p, yol + "/" + i, l); return null; }
        if (k == "DictionaryReader`2") { int n = Int(ref p); if (n < 0 || n > _v.Length) throw new InvalidDataException("xnb sözlük"); for (int i = 0; i < n; i++) { var a = Oge(arg[0], ref p, yol, null) ?? i.ToString(); Oge(arg[1], ref p, yol + "/" + a, l); } return null; }
        throw new NotSupportedException(k);
    }
    /// <summary>Verilen metinler değiştirilmiş dosya.</summary>
    public byte[] Yaz(IEnumerable<(Yazi y, string yeni)> degisen)
    {
        var o = new MemoryStream(_v.Length + 4096); int k = 0; foreach (var (y, s) in degisen.OrderBy(x => x.y.Bas)) { o.Write(_v, k, y.Bas - k); var b = Encoding.UTF8.GetBytes(s); int n = b.Length; while (n >= 128) { o.WriteByte((byte)(n & 127 | 128)); n >>= 7; } o.WriteByte((byte)n); o.Write(b); k = y.Son; } o.Write(_v, k, _v.Length - k); return Sar(o.ToArray());
    }

    // ================= resim ve yazı tipi =================
    sealed class Doku2 { public int Bicim, En, Boy, Mip; public byte[] Veri; }
    int Bicim(int f) => _surum == 5 ? f switch { 0 => Doku.RGBA32, 4 => Doku.DXT1, 5 => Doku.DXT3, 6 => Doku.DXT5, _ => 0 } : f switch { 1 => Doku.BGRA32, 28 => Doku.DXT1, 30 => Doku.DXT3, 32 => Doku.DXT5, _ => 0 };
    Doku2 DokuOku(ref int p) { var t = new Doku2 { Bicim = Int(ref p), En = Int(ref p), Boy = Int(ref p), Mip = Int(ref p) }; if (t.En is < 1 or > 16384 || t.Boy is < 1 or > 16384) throw new InvalidDataException("xnb doku"); for (int i = 0; i < t.Mip; i++) { int n = Int(ref p); if (n < 0 || p + n > _v.Length) throw new InvalidDataException("xnb doku"); if (i == 0) t.Veri = _v.AsSpan(p, n).ToArray(); p += n; } return t; }
    /// <summary>Texture2D dosyasının ölçüsü ve düz RGBA pikselleri; değilse null.</summary>
    public (int en, int boy, Func<byte[]> piksel)? Resim() { if (Tur != "Texture2DReader") return null; int p = _kok; var t = DokuOku(ref p); int f = Bicim(t.Bicim); if (f == 0) return null; return (t.En, t.Boy, () => On(Doku.Coz(t.Veri, f, t.En, t.Boy), false)); }
    public byte[] ResimYaz(byte[] rgba, int en, int boy) { var o = new MemoryStream(); o.Write(_v, 0, _kok); var w = new BinaryWriter(o); w.Write(_surum == 5 ? 0 : 1); w.Write(en); w.Write(boy); w.Write(1); var r = On((byte[])rgba.Clone(), true); if (_surum != 5) for (int i = 0; i < r.Length; i += 4) (r[i], r[i + 2]) = (r[i + 2], r[i]); w.Write(r.Length); w.Write(r); return Sar(o.ToArray()); }
    /// <summary>XNA dokuları önceden saydamlıkla çarpılmıştır; resim işleyicisi düz renk bekler.</summary>
    static byte[] On(byte[] p, bool carp) { for (int i = 0; i < p.Length; i += 4) { int a = p[i + 3]; if (a is 0 or 255) continue; for (int q = 0; q < 3; q++) p[i + q] = carp ? (byte)((p[i + q] * a + 127) / 255) : (byte)Math.Min(255, (p[i + q] * 255 + a / 2) / a); } return p; }

    /// <summary>SpriteFont'a eksik Türkçe harfler, yazı tipinin kendi harflerinden üretilerek eklenir. Değişmediyse ya da SpriteFont değilse null.</summary>
    public byte[] Turkcelestir(out string rapor)
    {
        rapor = null; if (Tur != "SpriteFontReader") return null; int p = _kok, tDoku = Yedi(ref p); if (tDoku == 0) return null; var t = DokuOku(ref p); int f = Bicim(t.Bicim); if (f == 0) { rapor = "doku biçimi " + t.Bicim; return null; } var px = Doku.Coz(t.Veri, f, t.En, t.Boy);
        List<(int x, int y, int w, int h)> Kutular(ref int q, out int tur) { tur = Yedi(ref q); int n = Int(ref q); var l = new List<(int, int, int, int)>(n); for (int i = 0; i < n; i++) l.Add((Int(ref q), Int(ref q), Int(ref q), Int(ref q))); return l; }
        var gl = Kutular(ref p, out int tG); var kr = Kutular(ref p, out int tK); int tC = Yedi(ref p), nC = Int(ref p); var hr = new List<char>(nC); for (int i = 0; i < nC; i++) { int bas = p, n = _v[p] < 0x80 ? 1 : _v[p] < 0xE0 ? 2 : 3; hr.Add(Encoding.UTF8.GetString(_v, bas, n)[0]); p += n; } int satir = Int(ref p); float ara = Ond(ref p); int tV = Yedi(ref p), nV = Int(ref p); var ker = new List<(float a, float b, float c)>(nV); for (int i = 0; i < nV; i++) ker.Add((Ond(ref p), Ond(ref p), Ond(ref p))); int son = p; if (gl.Count != hr.Count || kr.Count != hr.Count || ker.Count != hr.Count) return null;
        var no = new Dictionary<char, int>(); for (int i = 0; i < hr.Count; i++) no[hr[i]] = i; if (!no.ContainsKey('A') && !no.ContainsKey('a')) { rapor = "Latin harf yok"; return null; }
        var kut = new Dictionary<char, HarfKutusu>(); HarfKutusu Al(char c)
        {
            if (kut.TryGetValue(c, out var h)) return h; if (!no.TryGetValue(c, out int i)) return kut[c] = null; var (gx, gy, gw, gh) = gl[i]; var (kx, ky, _, kh) = kr[i]; int H = Math.Max(Math.Max(kh, satir), ky + gh), W = Math.Max(1, gw); var q = new byte[W * H * 4]; for (int y = 0; y < gh; y++) if (ky + y >= 0 && ky + y < H && gy + y < t.Boy) Buffer.BlockCopy(px, ((gy + y) * t.En + gx) * 4, q, (ky + y) * W * 4, Math.Min(gw, t.En - gx) * 4); return kut[c] = new HarfKutusu { W = W, H = H, Kay = kx + (int)MathF.Round(ker[i].a), Adv = (int)MathF.Round(ker[i].a + ker[i].b + ker[i].c), P = q };
        }
        if (Ttf.Goren is { } gor && GmFont.Cizgiye("SpriteFont", Al, 0) is { } cz) gor(cz);
        var iste = (GlifUretici.Harfler + GlifUretici.Sapkali).Where(c => !no.ContainsKey(c)).ToList(); var yeni = GmFont.Uret(Al, 0, iste, false, true, out _); if (yeni.Count == 0) return null;
        // yeni harfler dokudaki boş yerlere, yetmezse alta eklenen satırlara konur
        int en = t.En, boy = t.Boy; var yr = new Yerlestirici(en, boy); foreach (var (x, y, w, h) in gl) yr.Dolu(x, y, w + 1, h + 1); var kon = new List<(char c, int x, int y, int w, int h, int ust, HarfKutusu k)>(); foreach (var (c, k) in yeni.OrderByDescending(x => x.Value.H))
        {
            int y0 = 0, y1 = k.H; bool Bos(int y) { for (int x = 0; x < k.W; x++) if (k.P[(y * k.W + x) * 4 + 3] > 0) return false; return true; } while (y0 < y1 && Bos(y0)) y0++; while (y1 > y0 && Bos(y1 - 1)) y1--; if (y1 <= y0) continue; int w = k.W, h = y1 - y0; var yer = yr.Bul(w + 2, h + 2); for (int d = 0; yer == null && d < 6; d++) { boy += 64; yr.Buyut(boy); yer = yr.Bul(w + 2, h + 2); } if (yer is not { } z || boy > 4096) { rapor = "dokuda yer yok"; return null; } yr.Dolu(z.x, z.y, w + 2, h + 2); kon.Add((c, z.x + 1, z.y + 1, w, h, y0, k));
        }
        var yp = new byte[en * boy * 4]; Buffer.BlockCopy(px, 0, yp, 0, px.Length); foreach (var (c, x, y, w, h, ust, k) in kon) for (int s = 0; s < h; s++) Buffer.BlockCopy(k.P, (ust + s) * w * 4, yp, ((y + s) * en + x) * 4, w * 4);
        foreach (var (c, x, y, w, h, ust, k) in kon)
        {
            if (!no.TryGetValue(c, out int i)) { i = hr.FindIndex(z => z > c); if (i < 0) i = hr.Count; hr.Insert(i, c); gl.Insert(i, default); kr.Insert(i, default); ker.Insert(i, default); no.Clear(); for (int j = 0; j < hr.Count; j++) no[hr[j]] = j; }
            char tb = GmFont.TabanHarf(c); int ti = no.TryGetValue(tb, out var t0) ? t0 : no.GetValueOrDefault(char.ToUpperInvariant(tb)); var kt = ker[ti]; gl[i] = (x, y, w, h); kr[i] = (k.Kay - (int)MathF.Round(kt.a), ust, w, Math.Max(kr[ti].h, satir)); ker[i] = kt;
        }
        var o = new MemoryStream(); var b = new BinaryWriter(o); void Y7(int n) { while (n >= 128) { b.Write((byte)(n & 127 | 128)); n >>= 7; } b.Write((byte)n); } b.Write(_v, 0, _kok); Y7(tDoku); b.Write(_surum == 5 ? 0 : 1); b.Write(en); b.Write(boy); b.Write(1); if (_surum != 5) for (int i = 0; i < yp.Length; i += 4) (yp[i], yp[i + 2]) = (yp[i + 2], yp[i]); b.Write(yp.Length); b.Write(yp);
        void Kut(int tur, List<(int x, int y, int w, int h)> l) { Y7(tur); b.Write(l.Count); foreach (var (x, y, w, h) in l) { b.Write(x); b.Write(y); b.Write(w); b.Write(h); } } Kut(tG, gl); Kut(tK, kr); Y7(tC); b.Write(hr.Count); foreach (var c in hr) b.Write(Encoding.UTF8.GetBytes(c.ToString())); b.Write(satir); b.Write(ara); Y7(tV); b.Write(ker.Count); foreach (var (a1, a2, a3) in ker) { b.Write(a1); b.Write(a2); b.Write(a3); } b.Write(_v, son, _v.Length - son); rapor = "eklendi " + string.Concat(kon.Select(x => x.c).Order()); return Sar(o.ToArray());
    }
    /// <summary>Yazı tipinin karakterleri (denetim ve test için).</summary>
    public string Karakterler() { if (Tur != "SpriteFontReader") return null; int p = _kok; if (Yedi(ref p) == 0) return null; DokuOku(ref p); for (int t = 0; t < 2; t++) { Yedi(ref p); int n = Int(ref p); p += n * 16; } Yedi(ref p); int c = Int(ref p); var sb = new StringBuilder(); for (int i = 0; i < c; i++) { int n = _v[p] < 0x80 ? 1 : _v[p] < 0xE0 ? 2 : 3; sb.Append(Encoding.UTF8.GetString(_v, p, n)); p += n; } return sb.ToString(); }
    /// <summary>Yazı tipi dokusu ve harf kutuları (test için).</summary>
    internal (int en, int boy, byte[] rgba, Dictionary<char, (int x, int y, int w, int h)> harf) FontDokusu() { int p = _kok; Yedi(ref p); var t = DokuOku(ref p); var px = Doku.Coz(t.Veri, Bicim(t.Bicim), t.En, t.Boy); Yedi(ref p); int n = Int(ref p); var g = new List<(int, int, int, int)>(); for (int i = 0; i < n; i++) g.Add((Int(ref p), Int(ref p), Int(ref p), Int(ref p))); var k = Karakterler(); return (t.En, t.Boy, px, k.Select((c, i) => (c, g[i])).ToDictionary(x => x.c, x => x.Item2)); }
}
