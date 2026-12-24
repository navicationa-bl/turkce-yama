using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace TurkceYama.Motorlar.Unreal;

/// <summary>Unreal paketindeki tek dosya.</summary>
sealed class UeDosya { public string Yol; public long Boy; public Func<byte[]> Oku; public override string ToString() => Yol; }

/// <summary>Sıkıştırma yöntemleri (paket ve UE5 kapları için ortak).</summary>
static class UeSikistirma
{
    public static byte[] Ac(string yontem, ReadOnlySpan<byte> v, int boy)
    {
        switch (yontem)
        {
            case null or "" or "None": return v[..boy].ToArray(); case "Zlib": { var o = new byte[boy]; using var z = new ZLibStream(new MemoryStream(v.ToArray()), CompressionMode.Decompress); z.ReadExactly(o); return o; } case "Gzip": { var o = new byte[boy]; using var z = new GZipStream(new MemoryStream(v.ToArray()), CompressionMode.Decompress); z.ReadExactly(o); return o; }
            case "Zstd": { using var z = new ZstdSharp.Decompressor(); return z.Unwrap(v).ToArray(); } case "LZ4": return Lz4(v, boy); case "Oodle": return Oodle(v, boy); default: throw new NotSupportedException("Bilinmeyen sıkıştırma: " + yontem);
        }
    }
    internal static byte[] Lz4(ReadOnlySpan<byte> s, int boy)
    {
        var o = new byte[boy]; int i = 0, k = 0; while (i < s.Length) { int t = s[i++], n = t >> 4; if (n == 15) { byte b; do { b = s[i++]; n += b; } while (b == 255); } s.Slice(i, n).CopyTo(o.AsSpan(k)); i += n; k += n; if (i >= s.Length) break; int geri = s[i] | s[i + 1] << 8; i += 2; int m = t & 15; if (m == 15) { byte b; do { b = s[i++]; m += b; } while (b == 255); } m += 4; for (int j = 0; j < m; j++, k++) o[k] = o[k - geri]; } return o;
    }
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate long OodleAc(ref byte c, long cb, ref byte r, long rb, int f, int crc, int v, IntPtr a, long b, IntPtr d, IntPtr e, IntPtr g, long h, int t); static OodleAc _oodle; static readonly object _kilit = new();
    static byte[] Oodle(ReadOnlySpan<byte> v, int boy)
    {
        lock (_kilit) if (_oodle == null) { var y = Directory.GetFiles(Path.GetDirectoryName(AracKutusu.HazirlaBekle("repak")), "oo2core*win64.dll").FirstOrDefault() ?? throw new NotSupportedException("Oodle çözücüsü (oo2core) bulunamadı"); _oodle = Marshal.GetDelegateForFunctionPointer<OodleAc>(NativeLibrary.GetExport(NativeLibrary.Load(y), "OodleLZ_Decompress")); }
        var o = new byte[boy]; var g = v.ToArray(); long n = _oodle(ref g[0], g.Length, ref o[0], boy, 1, 0, 0, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, 3); return n == boy ? o : throw new InvalidDataException("Oodle verisi çözülemedi");
    }
}

/// <summary>.pak dosyası (sürüm 1-11), salt okunur.</summary>
sealed class UePak : IDisposable
{
    readonly FileStream _s; readonly object _kilit = new(); public readonly int Surum; public readonly bool Sifreli; public readonly List<UeDosya> Dosyalar = new(); readonly List<string> _yontem = new(); /** repak'a verilecek sürüm adı */ public readonly string Ad; readonly bool _v8a;
    sealed class Girdi { public long Konum, Boy, Ham; public int Yontem; public (long b, long s)[] Blok; public bool Sifreli; public uint BlokBoy; }
    static string Yazi(BinaryReader r) { int n = r.ReadInt32(); if (n == 0) return ""; if (n is > 65536 or < -65536) throw new InvalidDataException("bozuk metin"); if (n > 0) return Encoding.UTF8.GetString(r.ReadBytes(n)).TrimEnd('\0'); return Encoding.Unicode.GetString(r.ReadBytes(-n * 2)).TrimEnd('\0'); }

    public UePak(string yol)
    {
        _s = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16); int n = (int)Math.Min(_s.Length, 300); var son = new byte[n]; _s.Position = _s.Length - n; _s.ReadExactly(son); int m = -1; for (int i = n - 44; i >= 0; i--) if (BinaryPrimitives.ReadUInt32LittleEndian(son.AsSpan(i)) == 0x5A6F12E1) { m = i; break; } if (m < 0) throw new InvalidDataException("pak imzası yok");
        Surum = BitConverter.ToInt32(son, m + 4); long ik = BitConverter.ToInt64(son, m + 8), ib = BitConverter.ToInt64(son, m + 16); Sifreli = Surum >= 4 && m > 0 && son[m - 1] == 1; int k = m + 44 + (Surum == 9 ? 1 : 0); int ad = (n - k) / 32; _v8a = Surum == 8 && ad == 4; if (Surum >= 8) for (int i = 0; i < ad; i++) _yontem.Add(Encoding.ASCII.GetString(son, k + i * 32, 32).TrimEnd('\0')); else _yontem.AddRange(new[] { "Zlib", "Gzip", "", "Oodle" }); Ad = Surum == 8 ? _v8a ? "V8A" : "V8B" : "V" + Surum; if (Sifreli) return;
        _s.Position = ik; using var r = new BinaryReader(new MemoryStream(Al(ik, (int)ib))); var bagla = Yazi(r); int say = r.ReadInt32(); string Yol(string a) { var y = (bagla.TrimEnd('/') + "/" + a.TrimStart('/')).Replace('\\', '/'); while (y.StartsWith("../")) y = y[3..]; return y; }
        if (Surum < 10) { for (int i = 0; i < say; i++) { var a = Yazi(r); Ekle(Yol(a), Oku(r)); } return; }
        r.ReadUInt64(); if (r.ReadInt32() != 0) r.BaseStream.Position += 36; if (r.ReadInt32() == 0) throw new InvalidDataException("pak dizini yok"); long dk = r.ReadInt64(), db = r.ReadInt64(); r.BaseStream.Position += 20; var kod = r.ReadBytes(r.ReadInt32()); var acik = new Girdi[r.ReadInt32()]; for (int i = 0; i < acik.Length; i++) acik[i] = Oku(r);
        using var d = new BinaryReader(new MemoryStream(Al(dk, (int)db))); int ds = d.ReadInt32(); for (int i = 0; i < ds; i++) { var klasor = Yazi(d).TrimStart('/'); int f = d.ReadInt32(); for (int j = 0; j < f; j++) { var a = Yazi(d); int of = d.ReadInt32(); if (of == int.MinValue) continue; Ekle(Yol(klasor + a), of >= 0 ? Kodlu(kod, of) : acik[-of - 1]); } }
    }
    byte[] Al(long k, int n) { var b = new byte[n]; lock (_kilit) { _s.Position = k; _s.ReadExactly(b); } return b; }
    void Ekle(string yol, Girdi g) { if (!g.Sifreli) Dosyalar.Add(new UeDosya { Yol = yol, Boy = g.Ham, Oku = () => Icerik(g) }); }
    Girdi Oku(BinaryReader r)
    {
        var g = new Girdi { Konum = r.ReadInt64(), Boy = r.ReadInt64(), Ham = r.ReadInt64(), Yontem = _v8a ? r.ReadByte() : r.ReadInt32() }; if (Surum == 1) r.ReadInt64(); r.BaseStream.Position += 20; if (Surum >= 3) { if (g.Yontem != 0) { g.Blok = new (long, long)[r.ReadInt32()]; for (int i = 0; i < g.Blok.Length; i++) g.Blok[i] = (r.ReadInt64(), r.ReadInt64()); } g.Sifreli = (r.ReadByte() & 1) != 0; g.BlokBoy = r.ReadUInt32(); } return g;
    }
    long BaslikBoy(int yontem, int blok) => 24 + (_v8a ? 1 : 4) + (Surum == 1 ? 8 : 0) + 20 + (Surum >= 3 ? (yontem != 0 ? 4 + 16L * blok : 0) + 5 : 0);
    Girdi Kodlu(byte[] v, int k)
    {
        uint U() { var r = BinaryPrimitives.ReadUInt32LittleEndian(v.AsSpan(k)); k += 4; return r; } uint b = U(); long D(int bit) { if ((b & 1u << bit) != 0) return U(); var r = BinaryPrimitives.ReadInt64LittleEndian(v.AsSpan(k)); k += 8; return r; } int yontem = (int)(b >> 23 & 0x3F), say = (int)(b >> 6 & 0xFFFF); bool sif = (b & 1 << 22) != 0; uint bb = b & 0x3F; bb = bb == 0x3F ? U() : bb << 11;
        var g = new Girdi { Konum = D(31), Ham = D(30), Yontem = yontem, Sifreli = sif, BlokBoy = bb }; g.Boy = yontem == 0 ? g.Ham : D(29); long bas = BaslikBoy(yontem, say); if (yontem != 0) { g.Blok = new (long, long)[say]; if (say == 1 && !sif) g.Blok[0] = (bas, bas + g.Boy); else { long i = bas; for (int j = 0; j < say; j++) { long s = U(); g.Blok[j] = (i, i + s); i += sif ? (s + 15) / 16 * 16 : s; } } } return g;
    }
    byte[] Icerik(Girdi g)
    {
        if (g.Ham == 0) return Array.Empty<byte>(); if (g.Yontem == 0) return Al(g.Konum + BaslikBoy(0, 0), checked((int)g.Ham)); var ad = g.Yontem - 1 < _yontem.Count ? _yontem[g.Yontem - 1] : "?"; var o = new byte[checked((int)g.Ham)]; int k = 0; foreach (var (b, s) in g.Blok) { var v = Al((Surum >= 5 ? g.Konum : 0) + b, (int)(s - b)); int n = (int)Math.Min(g.Blok.Length == 1 ? g.Ham : g.BlokBoy, g.Ham - k); var p = UeSikistirma.Ac(ad, v, n); p.CopyTo(o, k); k += n; } return o;
    }
    public void Dispose() => _s.Dispose();
}

/// <summary>UE5 kapları: .utoc dizini ve .ucas verisi, salt okunur.</summary>
sealed class UeKap : IDisposable
{
    readonly List<FileStream> _v = new(); readonly object _kilit = new(); public readonly List<UeDosya> Dosyalar = new(); public readonly bool Sifreli; readonly uint _blok; readonly ulong _bolum; readonly byte[] _bloklar; readonly List<string> _yontem = new() { "None" }; public readonly int Surum;
    public UeKap(string utoc)
    {
        var t = File.ReadAllBytes(utoc); if (t.Length < 144 || Encoding.ASCII.GetString(t, 0, 16) != "-==--==--==--==-") throw new InvalidDataException("utoc imzası yok"); Surum = t[16]; uint U(int i) => BinaryPrimitives.ReadUInt32LittleEndian(t.AsSpan(i)); int bas = (int)U(20), n = (int)U(24), nb = (int)U(28), ny = (int)U(36), ly = (int)U(40); _blok = U(44); int dizin = (int)U(48), bolum = (int)U(52); byte bayrak = t[80]; int tohum = (int)U(84); _bolum = BinaryPrimitives.ReadUInt64LittleEndian(t.AsSpan(88)); int tohumsuz = Surum >= 5 ? (int)U(96) : 0; Sifreli = (bayrak & 2) != 0; if (Sifreli) return;
        int k = bas, kimlik = k; k += n * 12; int yer = k; k += n * 10; if (Surum >= 4) k += tohum * 4; if (Surum >= 5) k += tohumsuz * 4; _bloklar = t.AsSpan(k, nb * 12).ToArray(); k += nb * 12; for (int i = 0; i < ny; i++) { _yontem.Add(Encoding.ASCII.GetString(t, k, ly).TrimEnd('\0')); k += ly; } if ((bayrak & 4) != 0) { int hb = (int)U(k); k += 4 + hb * 2 + nb * 20; }
        for (int i = 0; i < Math.Max(1, bolum); i++) { var y = Path.ChangeExtension(utoc, null) + (i == 0 ? "" : "_s" + i) + ".ucas"; if (File.Exists(y)) _v.Add(new FileStream(y, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16)); } if (dizin < 16 || (bayrak & 8) == 0) return;
        using var r = new BinaryReader(new MemoryStream(t, k, dizin)); string Yazi() { int u = r.ReadInt32(); return u == 0 ? "" : u > 0 ? Encoding.UTF8.GetString(r.ReadBytes(u)).TrimEnd('\0') : Encoding.Unicode.GetString(r.ReadBytes(-u * 2)).TrimEnd('\0'); } var bag = Yazi(); var kl = new (uint ad, uint alt, uint kar, uint dos)[r.ReadInt32()]; for (int i = 0; i < kl.Length; i++) kl[i] = (r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32()); var ds = new (uint ad, uint son, uint no)[r.ReadInt32()]; for (int i = 0; i < ds.Length; i++) ds[i] = (r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32()); var ad = new string[r.ReadInt32()]; for (int i = 0; i < ad.Length; i++) ad[i] = Yazi(); const uint Yok = 0xFFFFFFFF;
        var yig = new Stack<(uint i, string y)>(); if (kl.Length > 0) yig.Push((0, bag)); while (yig.Count > 0) { var (i, y) = yig.Pop(); var e = kl[i]; var b = e.ad == Yok ? y : y.TrimEnd('/') + "/" + ad[e.ad] + "/"; for (uint d = e.dos; d != Yok; d = ds[d].son) { int no = (int)ds[d].no; var yol = b.TrimEnd('/') + "/" + ad[ds[d].ad]; while (yol.StartsWith("../")) yol = yol[3..]; var o = t.AsSpan(yer + no * 10, 10); long B5(ReadOnlySpan<byte> q) => (long)q[0] << 32 | (long)q[1] << 24 | (long)q[2] << 16 | (long)q[3] << 8 | q[4]; long kon = B5(o), boy = B5(o[5..]); Dosyalar.Add(new UeDosya { Yol = yol, Boy = boy, Oku = () => Icerik(kon, boy) }); } for (uint a = e.alt; a != Yok; a = kl[a].kar) yig.Push((a, b)); }
    }
    byte[] Icerik(long konum, long boy)
    {
        var o = new byte[checked((int)boy)]; int k = 0; long ilk = konum / _blok, son = (konum + boy + _blok - 1) / _blok; int atla = (int)(konum % _blok); for (long b = ilk; b < son && k < o.Length; b++)
        {
            var e = _bloklar.AsSpan((int)b * 12, 12); ulong of = BinaryPrimitives.ReadUInt64LittleEndian(e) & 0xFFFFFFFFFF; int c = e[5] | e[6] << 8 | e[7] << 16, u = e[8] | e[9] << 8 | e[10] << 16, y = e[11]; int bl = _bolum > 0 && _bolum != ulong.MaxValue ? (int)(of / _bolum) : 0; long ic = _bolum > 0 && _bolum != ulong.MaxValue ? (long)(of % _bolum) : (long)of; var h = new byte[(c + 15) / 16 * 16]; lock (_kilit) { _v[bl].Position = ic; _v[bl].ReadAtLeast(h, c, false); } var p = UeSikistirma.Ac(_yontem[y], h.AsSpan(0, c), u); int n = Math.Min(p.Length - atla, o.Length - k); Buffer.BlockCopy(p, atla, o, k, n); k += n; atla = 0;
        }
        return o;
    }
    public void Dispose() { foreach (var v in _v) v.Dispose(); }
}
