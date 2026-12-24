using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace TurkceYama.Motorlar.Godot;

/// <summary>
/// Godot paketi (.pck ya da exe'ye gömülü), biçim 1-3. Yamalarken paket kopyalanmaz: değişen dosyalar sona eklenir, dizin yerinde yeniden yazılır.
/// Dizin büyürse hemen ardındaki birkaç dosya sona taşınarak yer açılır; böylece GB'lık oyunlarda da yalnız birkaç MB yazılır ve yedeklenir.
/// </summary>
sealed class GodotPck : IDisposable
{
    public sealed class Girdi { public string Yol; public long Konum, Boy; public uint Bayrak; public byte[] Ozet; internal byte[] Yeni; internal int No; public bool Sifreli => (Bayrak & 1) != 0; }
    readonly Stream _s; public int Surum, Ana, Alt, YamaNo; uint _bayrak; long _bas, _taban, _dizin, _dizinSon; public bool DizinSifreli, Gomulu; public readonly List<Girdi> Dosyalar = new(); readonly Dictionary<string, Girdi> _ad = new(StringComparer.Ordinal); readonly List<Girdi> _ekli = new();
    public bool Godot4 => Ana >= 4;

    public static bool Var(string f) { try { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); return Bul(s, out _) >= 0; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } }
    static readonly uint Sihir = BinaryPrimitives.ReadUInt32LittleEndian("GDPC"u8);
    static long Bul(Stream s, out bool gomulu)
    {
        gomulu = false; var b = new byte[12]; uint U(long k) { s.Position = k; return s.ReadAtLeast(b.AsSpan(0, 4), 4, false) == 4 ? BinaryPrimitives.ReadUInt32LittleEndian(b) : 0; } if (s.Length < 32) return -1; if (U(0) == Sihir) return 0; if (b[0] != 'M' || b[1] != 'Z') { if (b[0] != 0x7F) return -1; }
        gomulu = true; if (U(s.Length - 4) == Sihir) { s.Position = s.Length - 12; s.ReadExactly(b.AsSpan(0, 8)); long k = s.Length - 12 - BinaryPrimitives.ReadInt64LittleEndian(b); if (k > 0 && k < s.Length && U(k) == Sihir) return k; }
        // PE "pck" bölümü
        s.Position = 0; var h = new byte[4096]; int n = s.ReadAtLeast(h, 4096, false); if (n < 512 || h[0] != 'M') return -1; int pe = BitConverter.ToInt32(h, 0x3C); if (pe <= 0 || pe + 24 > n) return -1; int say = BitConverter.ToUInt16(h, pe + 6), tab = pe + 24 + BitConverter.ToUInt16(h, pe + 20); for (int i = 0; i < say && tab + i * 40 + 40 <= n; i++) if (Encoding.ASCII.GetString(h, tab + i * 40, 8).TrimEnd('\0') == "pck") { long k = BitConverter.ToUInt32(h, tab + i * 40 + 20); for (int j = 0; j < 16; j++) if (U(k + j) == Sihir) return k + j; } return -1;
    }

    public GodotPck(Stream s)
    {
        _s = s; _bas = Bul(s, out Gomulu); if (_bas < 0) throw new InvalidDataException("Godot paketi bulunamadı"); s.Position = _bas + 4; using var r = new BinaryReader(s, Encoding.UTF8, true); Surum = r.ReadInt32(); Ana = r.ReadInt32(); Alt = r.ReadInt32(); YamaNo = r.ReadInt32(); if (Surum is < 1 or > 3) throw new InvalidDataException("Bilinmeyen Godot paketi sürümü " + Surum);
        if (Surum >= 2) { _bayrak = r.ReadUInt32(); _taban = r.ReadInt64(); if (Surum == 3 || (_bayrak & 2) != 0) _taban += _bas; DizinSifreli = (_bayrak & 1) != 0; } _dizin = Surum == 3 ? _bas + r.ReadInt64() : s.Position + 64; if (DizinSifreli) return;
        s.Position = _dizin; int n = r.ReadInt32(); if (n is < 0 or > 5_000_000) throw new InvalidDataException("Godot paketi bozuk"); using var t = new BinaryReader(new BufferedStream(new Altakis(s, s.Position), 1 << 20));
        for (int i = 0; i < n; i++) { int u = t.ReadInt32(); if (u is < 0 or > 8192) throw new InvalidDataException("Godot paketinin dizini okunamadı"); var ad = Encoding.UTF8.GetString(t.ReadBytes(u)).TrimEnd('\0'); var g = new Girdi { Yol = ad, Konum = t.ReadInt64() + _taban, Boy = t.ReadInt64(), Ozet = t.ReadBytes(16), Bayrak = Surum >= 2 ? t.ReadUInt32() : 0, No = i }; Dosyalar.Add(g); _ad[Kisa(ad)] = g; _dizinSon += 4 + u + 32 + (Surum >= 2 ? 4 : 0); } _dizinSon += _dizin + 4;
    }
    sealed class Altakis(Stream t, long bas) : Stream { long _k = bas; public override int Read(byte[] b, int o, int n) { t.Position = _k; int r = t.Read(b, o, n); _k += r; return r; } public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false; public override long Length => t.Length; public override long Position { get => _k; set => throw new NotSupportedException(); } public override void Flush() { } public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException(); public override void SetLength(long v) { } public override void Write(byte[] b, int o, int n) { } }

    /// <summary>"res://a/b" → "a/b" (yeni sürümler öneki yazmaz).</summary>
    public static string Kisa(string y) => y.StartsWith("res://") ? y[6..] : y;
    public Girdi Al(string yol) => _ad.GetValueOrDefault(Kisa(yol)); public bool Icerir(string yol) => _ad.ContainsKey(Kisa(yol));
    public byte[] Oku(Girdi g) { if (g.Yeni != null) return g.Yeni; if (g.Boy > 512 << 20) throw new InvalidDataException("çok büyük: " + g.Yol); var b = new byte[g.Boy]; _s.Position = g.Konum; _s.ReadExactly(b); return b; }
    public byte[] OkuBas(Girdi g, int n) { var b = new byte[Math.Min(n, g.Boy)]; _s.Position = g.Konum; _s.ReadExactly(b); return b; }

    public void Koy(string yol, byte[] v) { if (Al(yol) is { } g) { g.Yeni = v; return; } g = new Girdi { Yol = Dosyalar.Count > 0 && !Dosyalar[0].Yol.StartsWith("res://") ? Kisa(yol) : yol.StartsWith("res://") ? yol : "res://" + yol, Yeni = v, No = Dosyalar.Count }; Dosyalar.Add(g); _ad[Kisa(yol)] = g; _ekli.Add(g); }
    public int Degisen => Dosyalar.Count(g => g.Yeni != null);

    /// <summary>Paketin yerinde değiştirilmesi için: ezilecek yerler ve dosyanın sonuna eklenecekler.</summary>
    public (List<(long konum, byte[] veri)> parca, List<byte[]> ek) Hazirla()
    {
        const int Hiza = 32; var ek = new List<byte[]>(); long son = _s.Length; void Ekle(byte[] v) { ek.Add(v); son += v.Length; } void Hizala() { int b = (int)((Hiza - (son - _bas) % Hiza) % Hiza); if (b > 0) Ekle(new byte[b]); }
        // gömülü pakette sondaki "boy + GDPC" imzası yeni sona taşınır; eskisi ölü bayt olarak kalır
        foreach (var g in Dosyalar.Where(g => g.Yeni != null)) { Hizala(); g.Konum = son; g.Boy = g.Yeni.Length; g.Ozet = MD5.HashData(g.Yeni); g.Bayrak &= ~1u; Ekle(g.Yeni); }
        byte[] Dizin() { using var m = new MemoryStream(); using var w = new BinaryWriter(m); w.Write(Dosyalar.Count); foreach (var g in Dosyalar) { var ad = Encoding.UTF8.GetBytes(g.Yol); int u = (ad.Length + 3) / 4 * 4; if (Surum == 1 || true) { w.Write(u); w.Write(ad); for (int i = ad.Length; i < u; i++) w.Write((byte)0); } w.Write(g.Konum - _taban); w.Write(g.Boy); w.Write(g.Ozet); if (Surum >= 2) w.Write(g.Bayrak); } return m.ToArray(); }
        var parca = new List<(long, byte[])>(); if (Surum == 3) { Hizala(); long yer = son; var d = Dizin(); Ekle(d); parca.Add((_bas + 4 + 16 + 4 + 8, BitConverter.GetBytes(yer - _bas))); }
        else
        {
            var d = Dizin(); long yeniSon = _dizin + d.Length; if (yeniSon > _dizinSon) { foreach (var g in Dosyalar.Where(g => g.Yeni == null && g.Boy > 0 && g.Konum < yeniSon).OrderBy(g => g.Konum).ToList()) { var v = Oku(g); Hizala(); g.Konum = son; Ekle(v); } d = Dizin(); } parca.Add((_dizin, d));
        }
        if (Gomulu) { long boy = son - _bas; var a = new byte[12]; BinaryPrimitives.WriteInt64LittleEndian(a, boy); "GDPC"u8.CopyTo(a.AsSpan(8)); Ekle(a); } return (parca, ek);
    }
    public void Dispose() => _s.Dispose();
}
