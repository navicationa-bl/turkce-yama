using System.IO.Compression;
using System.Text;
using TurkceYama.Motorlar;

namespace TurkceYama;

/// <summary>Oyun dosyalarının durduğu yer: klasör, zip, exe'ye gömülü zip… Motorlar hepsini aynı biçimde okur ve yazar.</summary>
public abstract class Paket : IDisposable
{
    protected readonly Dictionary<string, (byte[] v, string tur)> Yeni = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Dosya adları, '/' ile.</summary>
    public abstract IReadOnlyList<string> Adlar { get; }
    public abstract byte[] Oku(string ad);
    public bool Var(string ad) => Adlar.Contains(ad, StringComparer.OrdinalIgnoreCase);
    public void Koy(string ad, byte[] v, string tur) => Yeni[ad] = (v, tur);
    /// <summary>Dosyanın bu yamada değişmiş hâli; değişmediyse oyundaki.</summary>
    public byte[] Guncel(string ad) => Yeni.TryGetValue(ad, out var y) ? y.v : Oku(ad);
    public bool Degisti => Yeni.Count > 0;
    /// <summary>Biriken değişiklikleri oyuna yazar.</summary>
    public abstract void Kaydet(Baglam b);
    public virtual void Dispose() { }
}

/// <summary>Açık klasör: her dosya ayrı yedeklenir.</summary>
public sealed class KlasorPaket : Paket
{
    readonly Baglam _b; readonly string _kok; readonly List<string> _ad;
    public KlasorPaket(Baglam b, string kok, Func<string, bool> suzgec = null)
    {
        _b = b; _kok = kok;
        _ad = Directory.EnumerateFiles(kok, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint })
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + Yedek.KlasorAdi + Path.DirectorySeparatorChar) && (b.Yamali || !b.BizimEk(f)))
            .Select(f => Path.GetRelativePath(kok, f).Replace('\\', '/')).Where(f => suzgec == null || suzgec(f)).Order(StringComparer.Ordinal).ToList();
    }
    public override IReadOnlyList<string> Adlar => _ad;
    public override byte[] Oku(string ad) => _b.Oku(Path.Combine(_kok, ad));
    public override void Kaydet(Baglam b) { foreach (var (ad, (v, tur)) in Yeni) b.Koy(Path.Combine(_kok, ad), v, tur); Yeni.Clear(); }
}

/// <summary>
/// Zip (exe'nin sonuna eklenmiş olabilir: LÖVE, NW.js). Değişmeyen girdiler sıkıştırılmış hâliyle bayt bayt kopyalanır;
/// önündeki exe'ye dokunulmaz.
/// </summary>
public sealed class ZipPaket : Paket
{
    sealed class G { public string Ad; public int Yontem, Bayrak, Zaman, Tarih, Dis, Ic; public uint Crc; public long Sik, Boy, Yer, Son; public byte[] Ek, AdBayt; public int Surum, Gerekli; }
    readonly string _hedef, _asil; readonly FileStream _f; readonly List<G> _l = new(); readonly Dictionary<string, G> _s = new(StringComparer.OrdinalIgnoreCase);
    readonly long _on; readonly byte[] _not; List<string> _adlar;

    public long Onek => _on;
    public static bool ZipMi(string yol) { try { using var f = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite); return SonuBul(f) >= 0; } catch (IOException) { return false; } }

    static long SonuBul(FileStream f)
    {
        int n = (int)Math.Min(f.Length, 65557); if (n < 22) return -1; var t = new byte[n]; f.Position = f.Length - n; f.ReadExactly(t);
        for (int i = n - 22; i >= 0; i--) if (t[i] == 0x50 && t[i + 1] == 0x4B && t[i + 2] == 5 && t[i + 3] == 6 && i + 22 + BitConverter.ToUInt16(t, i + 20) <= n) return f.Length - n + i;
        return -1;
    }

    public ZipPaket(string hedef, string asil)
    {
        _hedef = hedef; _asil = asil; _f = new FileStream(asil, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        long e = SonuBul(_f); if (e < 0) throw new InvalidDataException("zip değil: " + asil);
        var t = new byte[_f.Length - e]; _f.Position = e; _f.ReadExactly(t);
        int say = BitConverter.ToUInt16(t, 10); uint boy = BitConverter.ToUInt32(t, 12), yer = BitConverter.ToUInt32(t, 16);
        if (say == 0xFFFF || yer == 0xFFFFFFFF) throw new NotSupportedException("zip64 desteklenmiyor: " + Path.GetFileName(asil));
        _not = t[20..]; _on = e - boy - yer; if (_on < 0) throw new InvalidDataException("bozuk zip: " + asil);
        var d = new byte[boy]; _f.Position = e - boy; _f.ReadExactly(d);
        for (int i = 0, o = 0; i < say; i++)
        {
            if (BitConverter.ToUInt32(d, o) != 0x02014B50) throw new InvalidDataException("bozuk zip dizini");
            int H(int k) => BitConverter.ToUInt16(d, o + k); uint U(int k) => BitConverter.ToUInt32(d, o + k); int na = H(28), ne = H(30), nk = H(32);
            var ab = d[(o + 46)..(o + 46 + na)];
            var g = new G { Surum = H(4), Gerekli = H(6), Bayrak = H(8), Yontem = H(10), Zaman = H(12), Tarih = H(14), Crc = U(16), Sik = U(20), Boy = U(24), Ic = H(36), Dis = (int)U(38), Yer = _on + U(42), AdBayt = ab, Ek = d[(o + 46 + na)..(o + 46 + na + ne)] };
            g.Ad = ((g.Bayrak & 0x800) != 0 ? Encoding.UTF8 : Encoding.Latin1).GetString(ab).Replace('\\', '/'); _l.Add(g); _s[g.Ad] = g; o += 46 + na + ne + nk;
        }
        var sirali = _l.OrderBy(g => g.Yer).ToList(); for (int i = 0; i < sirali.Count; i++) sirali[i].Son = i + 1 < sirali.Count ? sirali[i + 1].Yer : e - boy;
    }
    public override IReadOnlyList<string> Adlar => _adlar ??= _l.Where(g => !g.Ad.EndsWith('/')).Select(g => g.Ad).ToList();
    public override byte[] Oku(string ad)
    {
        var g = _s[ad]; if ((g.Bayrak & 1) != 0) throw new NotSupportedException("şifreli zip");
        lock (_f)
        {
            var b = new byte[30]; _f.Position = g.Yer; _f.ReadExactly(b); _f.Position = g.Yer + 30 + BitConverter.ToUInt16(b, 26) + BitConverter.ToUInt16(b, 28);
            var v = new byte[g.Sik]; _f.ReadExactly(v); if (g.Yontem == 0) return v; if (g.Yontem != 8) throw new NotSupportedException("zip yöntemi " + g.Yontem);
            var c = new byte[g.Boy]; using var s = new DeflateStream(new MemoryStream(v), CompressionMode.Decompress); s.ReadExactly(c); return c;
        }
    }

    public override void Kaydet(Baglam b)
    {
        if (!Degisti) return;
        var ara = Path.Combine(Yollar.Gecici, "zip_" + Guid.NewGuid().ToString("N"));
        using (var y = new FileStream(ara, FileMode.Create))
        {
            void Kopya(long bas, long son) { _f.Position = bas; var t = new byte[1 << 20]; for (long k = son - bas; k > 0;) { int r = _f.Read(t, 0, (int)Math.Min(t.Length, k)); if (r <= 0) throw new EndOfStreamException(); y.Write(t, 0, r); k -= r; } }
            Kopya(0, _on); var cd = new MemoryStream(); int say = 0;
            void H(Stream s, int v) { s.WriteByte((byte)v); s.WriteByte((byte)(v >> 8)); }
            void U(Stream s, uint v) { H(s, (int)(v & 0xFFFF)); H(s, (int)(v >> 16)); }
            void Dizin(G g, long yer, int yontem, int bayrak, uint crc, long sik, long boy)
            {
                U(cd, 0x02014B50); H(cd, g.Surum); H(cd, Math.Max(g.Gerekli, 20)); H(cd, bayrak); H(cd, yontem); H(cd, g.Zaman); H(cd, g.Tarih); U(cd, crc); U(cd, (uint)sik); U(cd, (uint)boy);
                H(cd, g.AdBayt.Length); H(cd, g.Ek.Length); H(cd, 0); H(cd, 0); H(cd, g.Ic); U(cd, (uint)g.Dis); U(cd, (uint)(yer - _on)); cd.Write(g.AdBayt); cd.Write(g.Ek); say++;
            }
            void Yazdir(G g, byte[] v)
            {
                long yer = y.Position; int yontem = 8; byte[] s; using (var m = new MemoryStream()) { using (var z = new DeflateStream(m, CompressionLevel.Optimal, true)) z.Write(v); s = m.ToArray(); }
                if (s.Length >= v.Length || g.Yontem == 0) { yontem = 0; s = v; }
                int bayrak = g.Bayrak & 0x800; uint crc = System.IO.Hashing.Crc32.HashToUInt32(v);
                U(y, 0x04034B50); H(y, 20); H(y, bayrak); H(y, yontem); H(y, g.Zaman); H(y, g.Tarih); U(y, crc); U(y, (uint)s.Length); U(y, (uint)v.Length); H(y, g.AdBayt.Length); H(y, 0); y.Write(g.AdBayt); y.Write(s);
                g.Ek = Array.Empty<byte>(); Dizin(g, yer, yontem, bayrak, crc, s.Length, v.Length);
            }
            var kalan = new HashSet<string>(Yeni.Keys, StringComparer.OrdinalIgnoreCase);
            foreach (var g in _l)
            {
                if (Yeni.TryGetValue(g.Ad, out var yv)) { kalan.Remove(g.Ad); Yazdir(new G { Ad = g.Ad, AdBayt = g.AdBayt, Bayrak = g.Bayrak, Zaman = g.Zaman, Tarih = g.Tarih, Dis = g.Dis, Ic = g.Ic, Surum = g.Surum, Gerekli = g.Gerekli, Yontem = g.Yontem }, yv.v); continue; }
                long yer = y.Position; Kopya(g.Yer, g.Son); Dizin(g, yer, g.Yontem, g.Bayrak, g.Crc, g.Sik, g.Boy);
            }
            foreach (var ad in kalan) Yazdir(new G { Ad = ad, AdBayt = Encoding.UTF8.GetBytes(ad), Bayrak = 0x800, Surum = 20, Gerekli = 20, Yontem = 8, Tarih = 0x5821 }, Yeni[ad].v);
            long bas = y.Position; cd.WriteTo(y); if (y.Position - _on > uint.MaxValue || say > 0xFFFE) throw new NotSupportedException("arşiv zip sınırını aşıyor");
            U(y, 0x06054B50); H(y, 0); H(y, 0); H(y, say); H(y, say); U(y, (uint)cd.Length); U(y, (uint)(bas - _on)); y.Write(_not);
        }
        // yazılan arşiv açılıp denetlenir; bozuksa oyuna konmaz
        using (var d = new ZipPaket(_hedef, ara)) foreach (var (ad, (v, _)) in Yeni) if (!d.Oku(ad).AsSpan().SequenceEqual(v)) throw new InvalidDataException("yazılan arşiv doğrulanamadı: " + ad);
        var tur = string.Join("+", Yeni.Values.Select(x => x.tur).Distinct()); _f.Dispose(); b.Koy(_hedef, ara, tur); Yeni.Clear();
    }
    public override void Dispose() => _f.Dispose();
}
