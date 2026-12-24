using System.Text;

namespace TurkceYama.Motorlar.RpgMaker;

/// <summary>Ruby nesnesi (Marshal 4.8). Aynı nesneye yapılan bağlar korunur: yeniden yazıldığında değişmeyen dosya bayt bayt aynı çıkar.</summary>
sealed class RNesne
{
    public char T; public string Ad; public byte[] B; public long Sayi; public List<RNesne> L; public List<(RNesne a, RNesne d)> S; public RNesne Ic; public List<(string ad, RNesne d)> Oz;
    public string Yazi => T == '"' ? Encoding.UTF8.GetString(B) : T == ':' ? Ad : null;
    /// <summary>Örnek değişkeni ("@name").</summary>
    public RNesne Al(string ad) { if (Oz != null) foreach (var (a, d) in Oz) if (a == ad) return d; return null; }
    public void Koy(string ad, RNesne d) { for (int i = 0; i < Oz.Count; i++) if (Oz[i].ad == ad) { Oz[i] = (ad, d); return; } Oz.Add((ad, d)); }
    static readonly RNesne Dogru_ = new() { T = 'T' }; public bool Utf8 => Oz?.Any(o => o.ad == "E" && o.d.T == 'T') == true;
    /// <summary>Metni değiştirir. ruby19: metinler kodlamasını taşır (VX Ace); taşımayanı UTF-8 yapar.</summary>
    public void Yaz(string s, bool ruby19) { B = Encoding.UTF8.GetBytes(s); if (!ruby19) return; Oz ??= new(); int i = Oz.FindIndex(o => o.ad is "E" or "encoding"); if (i >= 0) Oz[i] = ("E", Dogru_); else Oz.Insert(0, ("E", Dogru_)); }
    public static RNesne Metin(string s, bool ruby19) { var r = new RNesne { T = '"' }; r.Yaz(s, ruby19); return r; } public static RNesne Tam(long i) => new() { T = 'i', Sayi = i };
}

static class RubyMarshal
{
    public static RNesne Oku(byte[] v)
    {
        if (v.Length < 3 || v[0] != 4 || v[1] != 8) throw new InvalidDataException("Ruby verisi değil"); int k = 2; var sem = new List<string>(); var nes = new List<RNesne>();
        long Tam() { int c = (sbyte)v[k++]; if (c == 0) return 0; if (c > 4) return c - 5; if (c < -4) return c + 5; int n = Math.Abs(c); long r = c > 0 ? 0 : -1; for (int i = 0; i < n; i++) { r &= ~(0xFFL << 8 * i); r |= (long)v[k++] << 8 * i; } return r; } byte[] Bayt() { int n = checked((int)Tam()); if (n < 0 || n > v.Length - k) throw new InvalidDataException("Ruby metni"); var b = v.AsSpan(k, n).ToArray(); k += n; return b; }
        string Sembol() { char t = (char)v[k++]; if (t == ';') return sem[(int)Tam()]; bool iv = t == 'I'; if (iv) t = (char)v[k++]; if (t != ':') throw new InvalidDataException("Ruby sembolü"); var s = Encoding.UTF8.GetString(Bayt()); sem.Add(s); if (iv) for (long n = Tam(); n > 0; n--) { Sembol(); Nesne(); } return s; }
        RNesne Kayit(RNesne n) { nes.Add(n); return n; }
        RNesne Nesne()
        {
            char t = (char)v[k++]; var n = new RNesne { T = t }; switch (t)
            {
                case '0': case 'T': case 'F': return n; case 'i': n.Sayi = Tam(); return n; case ':': k--; n.Ad = Sembol(); return n; case ';': k--; n.T = ':'; n.Ad = Sembol(); return n; case '@': return nes[(int)Tam()]; case 'I': { var ic = Nesne(); ic.Oz ??= new(); for (long c = Tam(); c > 0; c--) { var a = Sembol(); ic.Oz.Add((a, Nesne())); } return ic; }
                case 'f': case '"': case 'c': case 'm': Kayit(n); n.B = Bayt(); return n; case '/': Kayit(n); n.B = Bayt(); n.Sayi = v[k++]; return n; case 'l': { Kayit(n); n.Sayi = v[k++]; int u = (int)Tam() * 2; n.B = v.AsSpan(k, u).ToArray(); k += u; return n; }
                case '[': { Kayit(n); n.L = new(); for (long c = Tam(); c > 0; c--) n.L.Add(Nesne()); return n; } case '{': case '}': { Kayit(n); n.S = new(); for (long c = Tam(); c > 0; c--) { var a = Nesne(); n.S.Add((a, Nesne())); } if (t == '}') n.Ic = Nesne(); return n; }
                case 'o': case 'S': { Kayit(n); n.Ad = Sembol(); n.Oz = new(); for (long c = Tam(); c > 0; c--) { var a = Sembol(); n.Oz.Add((a, Nesne())); } return n; } case 'u': n.Ad = Sembol(); n.B = Bayt(); return Kayit(n); case 'U': Kayit(n); n.Ad = Sembol(); n.Ic = Nesne(); return n; case 'C': case 'e': n.Ad = Sembol(); n.Ic = Nesne(); return n; default: throw new InvalidDataException($"Ruby türü '{t}'");
            }
        }
        var r = Nesne(); if (k != v.Length) throw new InvalidDataException("Ruby verisinin sonunda fazlalık"); return r;
    }

    public static byte[] Yaz(RNesne kok)
    {
        using var m = new MemoryStream(); m.WriteByte(4); m.WriteByte(8); var sem = new Dictionary<string, int>(StringComparer.Ordinal); var nes = new Dictionary<RNesne, int>(ReferenceEqualityComparer.Instance);
        void Tam(long x) { if (x == 0) { m.WriteByte(0); return; } if (x is > 0 and < 123) { m.WriteByte((byte)(x + 5)); return; } if (x is < 0 and > -124) { m.WriteByte((byte)(x - 5)); return; } var b = new List<byte>(); long y = x; for (int i = 0; i < 4; i++) { b.Add((byte)y); y >>= 8; if (y == 0 || y == -1) break; } m.WriteByte((byte)(x > 0 ? b.Count : -b.Count)); foreach (var q in b) m.WriteByte(q); } void Bayt(byte[] b) { Tam(b.Length); m.Write(b); }
        void Sembol(string s) { if (sem.TryGetValue(s, out var i)) { m.WriteByte((byte)';'); Tam(i); return; } sem[s] = sem.Count; var b = Encoding.UTF8.GetBytes(s); bool u = b.Any(x => x > 127); if (u) m.WriteByte((byte)'I'); m.WriteByte((byte)':'); Bayt(b); if (u) { Tam(1); Sembol("E"); m.WriteByte((byte)'T'); } }
        void Nesne(RNesne n)
        {
            switch (n.T) { case '0': case 'T': case 'F': m.WriteByte((byte)n.T); return; case 'i': m.WriteByte((byte)'i'); Tam(n.Sayi); return; case ':': Sembol(n.Ad); return; } if (nes.TryGetValue(n, out var no)) { m.WriteByte((byte)'@'); Tam(no); return; } bool iv = n.Oz != null && n.T is not ('o' or 'S'); if (iv) m.WriteByte((byte)'I'); if (n.T is not ('u' or 'C' or 'e')) nes[n] = nes.Count; m.WriteByte((byte)n.T);
            switch (n.T)
            {
                case 'f': case '"': case 'c': case 'm': Bayt(n.B); break; case '/': Bayt(n.B); m.WriteByte((byte)n.Sayi); break; case 'l': m.WriteByte((byte)n.Sayi); Tam(n.B.Length / 2); m.Write(n.B); break; case '[': Tam(n.L.Count); foreach (var x in n.L) Nesne(x); break; case '{': case '}': Tam(n.S.Count); foreach (var (a, d) in n.S) { Nesne(a); Nesne(d); } if (n.T == '}') Nesne(n.Ic); break;
                case 'o': case 'S': Sembol(n.Ad); Tam(n.Oz.Count); foreach (var (a, d) in n.Oz) { Sembol(a); Nesne(d); } break; case 'u': Sembol(n.Ad); Bayt(n.B); nes[n] = nes.Count; break; case 'U': case 'C': case 'e': Sembol(n.Ad); Nesne(n.Ic); break;
            }
            if (iv) { Tam(n.Oz.Count); foreach (var (a, d) in n.Oz) { Sembol(a); Nesne(d); } }
        }
        Nesne(kok); return m.ToArray();
    }
}

/// <summary>
/// RPG Maker XP/VX/VX Ace şifreli arşivi (.rgssad, .rgss2a, .rgss3a). Oyun, arşivde bulunan dosyayı klasördekine yeğler; bu yüzden arşivin kendisi yamalanır:
/// yeni içerik sona eklenir, dizindeki adres değiştirilir (sürüm 3) ya da eski girdinin adı bozulup yenisi eklenir (sürüm 1).
/// </summary>
sealed class RgssArsiv : IDisposable
{
    public sealed class Girdi { public string Ad; public long Konum; public int Boy; internal uint Anahtar; internal long Yer; internal byte[] AdHam; internal uint AdAnahtar; }
    readonly Stream _s; public readonly int Surum; public readonly List<Girdi> Dosyalar = new(); readonly uint _k3; readonly uint _sonAnahtar; readonly long _boy;
    static uint Sonraki(uint k) => unchecked(k * 7 + 3);
    public RgssArsiv(Stream s)
    {
        _s = s; _boy = s.Length; var b = new byte[8]; s.Position = 0; s.ReadExactly(b); if (Encoding.ASCII.GetString(b, 0, 6) != "RGSSAD") throw new InvalidDataException("RGSS arşivi değil"); Surum = b[7]; using var r = new BinaryReader(s, Encoding.UTF8, true);
        if (Surum == 3) { _k3 = unchecked(r.ReadUInt32() * 9 + 3); while (true) { long yer = s.Position; uint of = r.ReadUInt32() ^ _k3; if (of == 0) break; int boy = (int)(r.ReadUInt32() ^ _k3); uint a = r.ReadUInt32() ^ _k3; int n = (int)(r.ReadUInt32() ^ _k3); if (n is < 0 or > 4096) throw new InvalidDataException("RGSS dizini"); var ad = r.ReadBytes(n); for (int i = 0; i < n; i++) ad[i] ^= (byte)(_k3 >> 8 * (i % 4)); Dosyalar.Add(new Girdi { Ad = Encoding.UTF8.GetString(ad).Replace('\\', '/'), Konum = of, Boy = boy, Anahtar = a, Yer = yer }); } return; }
        if (Surum is not (1 or 2)) throw new InvalidDataException("RGSS arşiv sürümü " + Surum); uint k = 0xDEADCAFE; while (s.Position + 4 < _boy) { int n = (int)(r.ReadUInt32() ^ k); k = Sonraki(k); if (n is < 0 or > 4096) throw new InvalidDataException("RGSS dizini"); long yer = s.Position; uint ak = k; var ad = r.ReadBytes(n); for (int i = 0; i < n; i++) { ad[i] ^= (byte)k; k = Sonraki(k); } int boy = (int)(r.ReadUInt32() ^ k); k = Sonraki(k); Dosyalar.Add(new Girdi { Ad = Encoding.UTF8.GetString(ad).Replace('\\', '/'), Konum = s.Position, Boy = boy, Anahtar = k, Yer = yer, AdHam = ad, AdAnahtar = ak }); s.Position += boy; } _sonAnahtar = k;
    }
    static void Karistir(byte[] v, uint k) { for (int i = 0; i < v.Length; i++) { v[i] ^= (byte)(k >> 8 * (i % 4)); if (i % 4 == 3) k = Sonraki(k); } }
    public byte[] Oku(Girdi g) { var v = new byte[g.Boy]; _s.Position = g.Konum; _s.ReadExactly(v); Karistir(v, g.Anahtar); return v; }
    public (List<(long, byte[])> parca, List<byte[]> ek) Hazirla(IEnumerable<(Girdi g, byte[] v)> l)
    {
        var parca = new List<(long, byte[])>(); var ek = new List<byte[]>(); long son = _boy; uint k = _sonAnahtar;
        foreach (var (g, v) in l)
        {
            var c = (byte[])v.Clone(); if (Surum == 3) { Karistir(c, g.Anahtar); var d = new byte[8]; BitConverter.TryWriteBytes(d, (uint)son ^ _k3); BitConverter.TryWriteBytes(d.AsSpan(4), (uint)v.Length ^ _k3); parca.Add((g.Yer, d)); ek.Add(c); son += c.Length; continue; }
            // eski girdinin ilk harfi değişir: motor onu artık bu adla bulamaz
            parca.Add((g.Yer, new[] { (byte)('~' ^ (byte)g.AdAnahtar) })); using var m = new MemoryStream(); using var w = new BinaryWriter(m); w.Write((uint)g.AdHam.Length ^ k); k = Sonraki(k); foreach (var h in g.AdHam) { w.Write((byte)(h ^ (byte)k)); k = Sonraki(k); } w.Write((uint)v.Length ^ k); k = Sonraki(k); Karistir(c, k); w.Write(c); var y = m.ToArray(); ek.Add(y); son += y.Length;
        }
        if (son > uint.MaxValue) throw new InvalidDataException("arşiv 4 GB sınırını aşıyor"); return (parca, ek);
    }
    public void Dispose() => _s.Dispose();
}
