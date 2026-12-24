using System.Buffers.Binary;
using System.Text;

namespace TurkceYama.Motorlar.Godot;

/// <summary>
/// Godot ikili kaynağı (RSRC): .scn, .res, .translation, .fontdata ... Bütün değerler gezilir, metinlerin ve bayt dizilerinin yerleri kaydedilir;
/// değiştirilen değerlerden sonra gelen iç kaynakların adresleri yeniden hesaplanır. Sıkıştırılmış (RSCC) kaynak açılır, düz olarak geri yazılır.
/// </summary>
sealed class GodotKaynak
{
    public enum Tur { Metin, Bayt, Tamsayilar }
    /// <summary>Dosyadaki bir değer: uzunluk alanının yeri ve içerik.</summary>
    public sealed class Deger { public Tur T; public int Bas, Son; public string Yazi; public string Kaynak, Ozellik, Yol; internal byte[] Yeni; }
    public sealed class Ozellik { public string Ad; public object D; }
    public sealed class Kaynak { public string Tur, Yol; public int Bas; public readonly List<Ozellik> Oz = new(); public object Al(string a) => Oz.FirstOrDefault(x => x.Ad == a)?.D; }
    /// <summary>Kaynak başvurusu: iç (sıra) ya da dış (tür, yol).</summary>
    public sealed record Basvuru(bool Ic, int No, string Tur, string Yol);

    byte[] _v; int _k; readonly bool _cift; public readonly int Bicim; public readonly string Tip; public readonly List<string> Adlar = new(); public readonly List<(string tur, string yol)> Dis = new(); public readonly List<Kaynak> Ic = new(); public readonly List<Deger> Degerler = new(); readonly List<(int yer, long konum)> _adres = new(); readonly int _import; public readonly int Ana;
    public static bool Mi(byte[] v) => v.Length > 24 && v[0] == 82 && v[1] == 83 && (v[2] == 82 || v[2] == 67) && v[3] == 67;

    public GodotKaynak(byte[] v)
    {
        // sıkıştırılmış kaynağın içinde "RSRC" imzası yoktur; adresler de imzasız başlangıca göredir
        if (!Mi(v)) throw new InvalidDataException("Godot kaynağı değil"); int kay = 0; if (v[2] == 67) { v = "RSRC"u8.ToArray().Concat(Ac(v)).ToArray(); kay = 4; } _v = v; _k = 4; if (U32() != 0) throw new InvalidDataException("büyük uçlu kaynak"); U32(); Ana = (int)U32(); U32(); Bicim = (int)U32(); Tip = Yazi(); _import = _k; if (U64() is > 0 and var im && kay > 0) BinaryPrimitives.WriteInt64LittleEndian(_v.AsSpan(_import), (long)im + kay); uint b = U32(); U64(); _cift = Ana >= 4 && (b & 4) != 0; if (Ana >= 4 && (b & 8) != 0) Yazi(); _k += 44; bool uid = Ana >= 4 && (b & 2) != 0;
        uint n = U32(); for (uint i = 0; i < n; i++) Adlar.Add(Yazi()); n = U32(); for (uint i = 0; i < n; i++) { var t = Yazi(); var y = Yazi(); if (uid) U64(); Dis.Add((t, y)); } n = U32(); for (uint i = 0; i < n; i++) { var y = Yazi(); _adres.Add((_k, BinaryPrimitives.ReadInt64LittleEndian(_v.AsSpan(_k)) + kay)); U64(); Ic.Add(new Kaynak { Yol = y }); }
        for (int i = 0; i < Ic.Count; i++) { var k = Ic[i]; _k = k.Bas = checked((int)_adres[i].konum); k.Tur = Yazi(); uint oz = U32(); for (uint j = 0; j < oz; j++) { var ad = Ad(); int once = Degerler.Count; var d = Oku(ad); for (int q = once; q < Degerler.Count; q++) { Degerler[q].Kaynak ??= k.Tur; Degerler[q].Ozellik ??= ad; } k.Oz.Add(new Ozellik { Ad = ad, D = d }); } }
    }
    static byte[] Ac(byte[] v)
    {
        int kip = BitConverter.ToInt32(v, 4), blok = BitConverter.ToInt32(v, 8), boy = BitConverter.ToInt32(v, 12), n = boy / blok + 1, k = 16 + n * 4; var o = new byte[boy]; int y = 0; for (int i = 0; i < n; i++) { int s = BitConverter.ToInt32(v, 16 + i * 4), h = Math.Min(blok, boy - y); if (h <= 0) break; var p = v.AsSpan(k, s); k += s;
            switch (kip) { case 2: using (var z = new ZstdSharp.Decompressor()) z.Unwrap(p, o.AsSpan(y, h)); break; case 1: using (var z = new System.IO.Compression.ZLibStream(new MemoryStream(p.ToArray()), System.IO.Compression.CompressionMode.Decompress)) z.ReadExactly(o, y, h); break; case 3: using (var z = new System.IO.Compression.GZipStream(new MemoryStream(p.ToArray()), System.IO.Compression.CompressionMode.Decompress)) z.ReadExactly(o, y, h); break; case 0: FastLz(p, o.AsSpan(y, h)); break; default: throw new InvalidDataException("bilinmeyen sıkıştırma " + kip); } y += h; }
        return o;
    }
    static void FastLz(ReadOnlySpan<byte> a, Span<byte> o)
    {
        int duzey = (a[0] >> 5) + 1, i = 0, k = 0; uint c = (uint)(a[i++] & 31); while (true)
        {
            if (c >= 32) { int uz = (int)(c >> 5) - 1, of = (int)(c & 31) << 8; if (uz == 6) { byte q; do { q = a[i++]; uz += q; } while (duzey == 2 && q == 255); } int kod = a[i++]; int geri = k - of - kod - 1; if (duzey == 2 && kod == 255 && of == 31 << 8) { of = a[i++] << 8; of += a[i++]; geri = k - of - 8191 - 1; } uz += 3; while (uz-- > 0) o[k++] = o[geri++]; }
            else { c++; while (c-- > 0) o[k++] = a[i++]; } if (i >= a.Length) break; c = a[i++];
        }
    }

    uint U32() { var r = BinaryPrimitives.ReadUInt32LittleEndian(_v.AsSpan(_k)); _k += 4; return r; } ulong U64() { var r = BinaryPrimitives.ReadUInt64LittleEndian(_v.AsSpan(_k)); _k += 8; return r; }
    string Yazi() { int n = checked((int)U32()); if (n > _v.Length - _k) throw new InvalidDataException("bozuk metin"); var s = Encoding.UTF8.GetString(_v, _k, n); _k += n; int z = s.IndexOf((char)0); return z >= 0 ? s[..z] : s; }
    string Ad() { uint i = U32(); if ((i & 0x80000000) != 0) { int n = (int)(i & 0x7FFFFFFF); var s = Encoding.UTF8.GetString(_v, _k, n).TrimEnd((char)0); _k += n; return s; } return i < Adlar.Count ? Adlar[(int)i] : throw new InvalidDataException("ad tablosu"); }
    float F() { if (_cift) { var d = BitConverter.ToDouble(_v, _k); _k += 8; return (float)d; } var f = BitConverter.ToSingle(_v, _k); _k += 4; return f; } object Gec(int n) { _k += n * (_cift ? 8 : 4); return null; }

    /// <summary>Değeri okur: metin → Deger, sayı → long/double, sözlük → List&lt;(object,object)&gt;, dizi → List&lt;object&gt;, tamsayı dizisi → int[], bayt dizisi → Deger.</summary>
    object Oku(string yol)
    {
        uint t = U32(); switch (t)
        {
            case 1: return null; case 2: return (long)U32(); case 3: return (long)(int)U32(); case 40: return (long)U64(); case 4: return (double)F(); case 41: { var d = BitConverter.ToDouble(_v, _k); _k += 8; return d; }
            case 5: case 44: { int b = _k; var s = Yazi(); var d = new Deger { T = Tur.Metin, Bas = b, Son = _k, Yazi = s, Yol = yol }; if (t == 5) Degerler.Add(d); return d; }
            case 10: return Gec(2); case 11: case 13: case 14: case 50: return Gec(4); case 12: return Gec(3); case 15: case 18: return Gec(6); case 16: return Gec(9); case 17: return Gec(12); case 52: return Gec(16); case 20: _k += 16; return null; case 45: _k += 8; return null; case 46: case 51: _k += 16; return null; case 47: _k += 12; return null;
            case 22: { int n = BitConverter.ToUInt16(_v, _k), a = BitConverter.ToUInt16(_v, _k + 2) & 0x7FFF; _k += 4; if (Bicim < 3) a++; for (int i = 0; i < n + a; i++) Ad(); return null; } case 23: U32(); return null;
            case 24: { uint o = U32(); if (o == 0) return null; if (o == 2) return new Basvuru(true, (int)U32(), null, null); if (o == 1) { var a = Yazi(); return new Basvuru(false, -1, a, Yazi()); } if (o == 3) { int i = (int)U32(); return i < Dis.Count ? new Basvuru(false, i, Dis[i].tur, Dis[i].yol) : null; } throw new InvalidDataException("nesne türü " + o); }
            case 42: case 43: case 25: return null;
            case 26: { int n = (int)(U32() & 0x7FFFFFFF); var l = new List<(object, object)>(Math.Min(n, 4096)); for (int i = 0; i < n; i++) { var a = Oku(yol + ".anahtar"); var ad = a is Deger ad0 ? ad0.Yazi : a?.ToString(); l.Add((a, Oku(yol + "." + ad))); } return l; }
            case 30: { int n = (int)(U32() & 0x7FFFFFFF); var l = new List<object>(Math.Min(n, 65536)); for (int i = 0; i < n; i++) l.Add(Oku(yol + "[" + i + "]")); return l; }
            case 31: { int b = _k, n = (int)U32(); _k += n; if (n % 4 != 0) _k += 4 - n % 4; var d = new Deger { T = Tur.Bayt, Bas = b, Son = _k, Yol = yol }; Degerler.Add(d); return d; }
            case 32: { int b = _k, n = (int)U32(); var a = new int[n]; Buffer.BlockCopy(_v, _k, a, 0, n * 4); _k += n * 4; Degerler.Add(new Deger { T = Tur.Tamsayilar, Bas = b, Son = _k, Yol = yol }); return a; }
            case 48: case 49: { int n = (int)U32(); _k += n * 8; return null; } case 33: { int n = (int)U32(); _k += n * 4; return null; } case 34: { int n = (int)U32(); var l = new List<object>(n); for (int i = 0; i < n; i++) { int b = _k; var s = Yazi(); var d = new Deger { T = Tur.Metin, Bas = b, Son = _k, Yazi = s, Yol = yol + "[" + i + "]" }; Degerler.Add(d); l.Add(d); } return l; }
            case 35: { int n = (int)U32(); return Gec(n * 3); } case 36: { int n = (int)U32(); _k += n * 16; return null; } case 37: { int n = (int)U32(); return Gec(n * 2); } case 53: { int n = (int)U32(); return Gec(n * 4); } default: throw new InvalidDataException("bilinmeyen değer türü " + t);
        }
    }

    public byte[] Baytlar(Deger d) { int n = BitConverter.ToInt32(_v, d.Bas); return _v.AsSpan(d.Bas + 4, n).ToArray(); } public bool Degisti => Degerler.Any(d => d.Yeni != null);
    public void Yaz(Deger d, string s) { var b = Encoding.UTF8.GetBytes(s); var y = new byte[4 + b.Length + 1]; BinaryPrimitives.WriteInt32LittleEndian(y, b.Length + 1); b.CopyTo(y, 4); d.Yeni = y; d.Yazi = s; }
    public void Yaz(Deger d, byte[] b) { var y = new byte[4 + (b.Length + 3) / 4 * 4]; BinaryPrimitives.WriteInt32LittleEndian(y, b.Length); b.CopyTo(y, 4); d.Yeni = y; }
    public void Yaz(Deger d, int[] a) { var y = new byte[4 + a.Length * 4]; BinaryPrimitives.WriteInt32LittleEndian(y, a.Length); Buffer.BlockCopy(a, 0, y, 4, a.Length * 4); d.Yeni = y; }
    public Deger Bul(string kaynak, string yol) => Degerler.FirstOrDefault(d => d.Kaynak == kaynak && d.Yol == yol);

    public byte[] Sonuc()
    {
        var l = Degerler.Where(d => d.Yeni != null).OrderBy(d => d.Bas).ToList(); using var m = new MemoryStream(); int k = 0; foreach (var d in l) { m.Write(_v, k, d.Bas - k); m.Write(d.Yeni); k = d.Son; } m.Write(_v, k, _v.Length - k); var r = m.ToArray(); long Kay(long yer) { long f = 0; foreach (var d in l) { if (d.Bas >= yer) break; f += d.Yeni.Length - (d.Son - d.Bas); } return yer + f; }
        foreach (var (yer, konum) in _adres) BinaryPrimitives.WriteInt64LittleEndian(r.AsSpan((int)Kay(yer)), Kay(konum)); long im = BinaryPrimitives.ReadInt64LittleEndian(_v.AsSpan(_import)); if (im > 0 && im < _v.Length) BinaryPrimitives.WriteInt64LittleEndian(r.AsSpan(_import), Kay(im)); return r;
    }

    // ================= sahne =================
    public sealed class Dugum { public string Ad, Tur, Yol, Ornek; public int Ust = -1; public readonly List<(string ad, object d)> Oz = new(); }
    /// <summary>PackedScene kaynağındaki düğümler: adı, türü ve özellikleri.</summary>
    public List<Dugum> Sahne(Kaynak k)
    {
        var r = new List<Dugum>(); if (k.Tur != "PackedScene" || k.Al("_bundled") is not List<(object, object)> b) return r; object A(string a) => b.FirstOrDefault(x => x.Item1 is Deger d && d.Yazi == a).Item2; if (A("names") is not List<object> ad || A("variants") is not List<object> dg || A("nodes") is not int[] n) return r; string N(int i) => i >= 0 && i < ad.Count ? (ad[i] as Deger)?.Yazi : null;
        int p = 0; while (p + 6 <= n.Length)
        {
            int ust = n[p++], sahip = n[p++], tur = n[p++], adi = n[p++], ornek = n[p++], oz = n[p++]; var d = new Dugum { Ust = ust == 0x7FFFFFFF || (ust & 0x40000000) != 0 ? -1 : ust & 0xFFFFFF, Tur = tur == 0x7FFFFFFF ? null : N(tur), Ad = N(adi & 0x3FFFF) }; if (ornek >= 0) d.Ornek = ((ornek & 0x3FFFFFFF) is int oi && oi < dg.Count ? dg[oi] switch { Basvuru bv => bv.Yol, Deger dd => dd.Yazi, _ => null } : null) ?? "?";
            for (int i = 0; i < oz && p + 2 <= n.Length; i++) { int a = n[p++] & 0xFFFFFF, v = n[p++]; d.Oz.Add((N(a), v >= 0 && v < dg.Count ? dg[v] : null)); } if (p >= n.Length) break; int g = n[p++]; p += g; d.Yol = (d.Ust >= 0 && d.Ust < r.Count ? r[d.Ust].Yol + "/" : "") + d.Ad; r.Add(d);
        }
        return r;
    }

    // ================= çeviri tablosu =================
    static readonly string[] SmazSozluk = { " ", "the", "e", "t", "a", "of", "o", "and", "i", "n", "s", "e ", "r", " th", " t", "in", "he", "th", "h", "he ", "to", "\r\n", "l", "s ", "d", " a", "an", "er", "c", " o", "d ", "on", " of", "re", "of ", "t ", ", ", "is", "u", "at", "   ", "n ", "or", "which", "f", "m", "as", "it", "that", "\n", "was", "en", "  ", " w", "es", " an", " i", "\r", "f ", "g", "p", "nd", " s", "nd ", "ed ", "w", "ed", "http://", "for", "te", "ing", "y ", "The", " c", "ti", "r ", "his", "st", " in", "ar", "nt", ",", " to", "y", "ng", " h", "with", "le", "al", "to ", "b", "ou", "be", "were", " b", "se", "o ", "ent", "ha", "ng ", "their", "\"", "hi", "from", " f", "in ", "de", "ion", "me", "v", ".", "ve", "all", "re ", "ri", "ro", "is ", "co", "f t", "are", "ea", ". ", "her", " m", "er ", " p", "es ", "by", "they", "di", "ra", "ic", "not", "s, ", "d t", "at ", "ce", "la", "h ", "ne", "as ", "tio", "on ", "n t", "io", "we", " a ", "om", ", a", "s o", "ur", "li", "ll", "ch", "had", "this", "e t", "g ", "e\r\n", " wh", "ere", " co", "e o", "a ", "us", " d", "ss", "\n\r\n", "\r\n\r", "=\"", " be", " e", "s a", "ma", "one", "t t", "or ", "but", "el", "so", "l ", "e s", "s,", "no", "ter", " wa", "iv", "ho", "e a", " r", "hat", "s t", "ns", "ch ", "wh", "tr", "ut", "/", "have", "ly ", "ta", " ha", " on", "tha", "-", " l", "ati", "en ", "pe", " re", "there", "ass", "si", " fo", "wa", "ec", "our", "who", "its", "z", "fo", "rs", ">", "ot", "un", "<", "im", "th ", "nc", "ate", "><", "ver", "ad", " we", "ly", "ee", " n", "id", " cl", "ac", "il", "</", "rt", " wi", "div", "e, ", " it", "whi", " ma", "ge", "x", "e c", "men", ".com" }; static readonly byte[][] _smaz = SmazSozluk.Select(Encoding.UTF8.GetBytes).ToArray();
    static byte[] SmazAc(ReadOnlySpan<byte> c, int en)
    {
        using var m = new MemoryStream(); int i = 0; while (i < c.Length && m.Length < en) { if (c[i] == 254) { m.WriteByte(c[i + 1]); i += 2; } else if (c[i] == 255) { int n = c[i + 1] + 1; m.Write(c.Slice(i + 2, n)); i += 2 + n; } else m.Write(_smaz[c[i++]]); } return m.ToArray();
    }
    /// <summary>Sıkıştırılmış çeviri tablosundaki (OptimizedTranslation / PHashTranslation) iletiler. Anahtarlar yalnız özet olarak durur; metinler yeniden yazılabilir.</summary>
    public sealed class CeviriTablosu { public string Dil; public readonly List<(int yer, string metin)> Ileti = new(); internal int[] Kova; internal Deger KovaD, MetinD; internal GodotKaynak K; internal readonly Dictionary<int, string> Yeni = new(); internal int[] Ozet;
        static uint H(uint d, byte[] s) { if (d == 0) d = 0x1000193; foreach (var c in s) d = (d * 0x1000193) ^ c; return d; }
        /// <summary>Anahtarın iletisi tablonun kaçıncı girdisi (yoksa -1).</summary>
        public int Ara(string anahtar) { var b = Encoding.UTF8.GetBytes(anahtar); if (Ozet == null || Ozet.Length == 0) return -1; uint p = (uint)Ozet[H(0, b) % (uint)Ozet.Length]; if (p == 0xFFFFFFFF || p + 2 > Kova.Length) return -1; int n = Kova[p]; uint h = H((uint)Kova[p + 1], b); for (int i = 0; i < n; i++) if ((uint)Kova[p + 2 + i * 4] == h) return (int)p + 2 + i * 4; return -1; }
        public void Degistir(int yer, string s) => Yeni[yer] = s;
        public void Uygula() { if (Yeni.Count == 0) return; var b = K.Baytlar(MetinD); using var m = new MemoryStream(); m.Write(b); foreach (var (yer, s) in Yeni) { var y = Encoding.UTF8.GetBytes(s + (char)0); Kova[yer + 1] = (int)m.Length; Kova[yer + 2] = Kova[yer + 3] = y.Length; m.Write(y); } K.Yaz(MetinD, m.ToArray()); K.Yaz(KovaD, Kova); } }
    public CeviriTablosu Ceviriler()
    {
        foreach (var k in Ic) if (k.Tur is "OptimizedTranslation" or "PHashTranslation" && k.Al("bucket_table") is int[] kova && k.Al("strings") is Deger md)
            {
                var r = new CeviriTablosu { Dil = (k.Al("locale") as Deger)?.Yazi ?? "en", Kova = kova, MetinD = md, K = this, Ozet = k.Al("hash_table") as int[], KovaD = Degerler.First(d => d.T == Tur.Tamsayilar && d.Yol == "bucket_table") }; var b = Baytlar(md);
                for (int p = 0; p + 2 <= kova.Length;) { int n = kova[p]; if (n <= 0 || p + 2 + n * 4 > kova.Length) break; for (int i = 0; i < n; i++) { int y = p + 2 + i * 4, of = kova[y + 1], c = kova[y + 2], u = kova[y + 3]; if (of < 0 || of + c > b.Length) continue; var ham = c == u ? b.AsSpan(of, c).ToArray() : SmazAc(b.AsSpan(of, c), u); r.Ileti.Add((y, Encoding.UTF8.GetString(ham).TrimEnd((char)0))); } p += 2 + n * 4; } return r;
            }
        return null;
    }
}
