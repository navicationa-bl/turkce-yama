using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace TurkceYama.Motorlar.RenPy;

/// <summary>Python nesnesi: sınıf adı, kurucu parametreleri ve durumu. Hiçbir Python kodu çalıştırılmaz, yalnız veri okunur.</summary>
sealed class PyNesne
{
    public string Sinif; public List<object> Arg = new(); public object Durum; public readonly List<object> Oge = new();
    /// <summary>Alanın değeri: durum sözlüğünden ya da __slots__ kullanan sınıflarda (None, {…}) çiftinden.</summary>
    public object Al(string ad) { static object B(object d, string ad) => d is Dictionary<object, object> s && s.TryGetValue(ad, out var v) ? v : null; if (Durum is List<object> l) { foreach (var x in l) if (B(x, ad) is { } v) return v; return null; } return B(Durum, ad); }
    public string Kisa => Sinif[(Sinif.LastIndexOf('.') + 1)..];
}

/// <summary>Python pickle okuyucusu (protokol 0-5).</summary>
static class PyTurseme
{
    static readonly object Isaret = new();
    sealed class Kiyas : IEqualityComparer<object> { public new bool Equals(object a, object b) => a is List<object> x && b is List<object> y ? x.Count == y.Count && x.Zip(y).All(p => Equals(p.First, p.Second)) : object.Equals(a, b); public int GetHashCode(object o) => o is List<object> l ? l.Aggregate(17, (h, x) => h * 31 + GetHashCode(x)) : o?.GetHashCode() ?? 0; }
    public static Dictionary<object, object> Sozluk() => new(new Kiyas());

    public static object Oku(byte[] v)
    {
        int k = 0; var y = new List<object>(); var not = new Dictionary<int, object>(); int U4() { var r = BinaryPrimitives.ReadInt32LittleEndian(v.AsSpan(k)); k += 4; return r; } string Satir() { int e = Array.IndexOf(v, (byte)'\n', k); if (e < 0) throw new InvalidDataException("pickle satırı"); var s = Encoding.UTF8.GetString(v, k, e - k); k = e + 1; return s; } string Yazi(long n) { if (n < 0 || n > v.Length - k) throw new InvalidDataException("pickle metni"); var s = Encoding.UTF8.GetString(v, k, (int)n); k += (int)n; return s; } object Bayt(long n) { if (n < 0 || n > v.Length - k) throw new InvalidDataException("pickle baytı"); var s = v.AsSpan(k, (int)n).ToArray(); k += (int)n; return s; }
        object Cek() { if (y.Count == 0) throw new InvalidDataException("pickle yığını"); var o = y[^1]; y.RemoveAt(y.Count - 1); return o; } List<object> Isarete() { int i = y.LastIndexOf(Isaret); if (i < 0) throw new InvalidDataException("pickle işareti"); var l = y.GetRange(i + 1, y.Count - i - 1); y.RemoveRange(i, y.Count - i); return l; } object Kur(object s, object a) => new PyNesne { Sinif = s as string ?? (s as PyNesne)?.Sinif ?? "?", Arg = a as List<object> ?? new() };
        void Ekle(object h, IEnumerable<object> l) { if (h is List<object> x) x.AddRange(l); else if (h is PyNesne n) n.Oge.AddRange(l); } void Koy(object h, List<object> l) { var s = h as Dictionary<object, object>; for (int i = 0; i + 1 < l.Count; i += 2) if (s != null) s[l[i] ?? Isaret] = l[i + 1]; else if (h is PyNesne n) { n.Oge.Add(l[i]); n.Oge.Add(l[i + 1]); } }
        while (k < v.Length)
        {
            byte op = v[k++]; switch (op)
            {
                case 0x80: k++; break; case 0x95: k += 8; break; case (byte)'.': return Cek(); case (byte)'N': y.Add(null); break; case 0x88: y.Add(true); break; case 0x89: y.Add(false); break; case (byte)'I': { var s = Satir(); y.Add(s == "01" ? true : s == "00" ? false : long.TryParse(s, out var l) ? l : 0L); break; } case (byte)'J': y.Add((long)U4()); break; case (byte)'K': y.Add((long)v[k++]); break; case (byte)'M': y.Add((long)(v[k] | v[k + 1] << 8)); k += 2; break; case (byte)'L': y.Add(BigInteger.TryParse(Satir().TrimEnd('L'), out var bl) ? (long)(bl & long.MaxValue) : 0L); break;
                case 0x8A: { int n = v[k++]; y.Add((long)(new BigInteger(v.AsSpan(k, n)) & long.MaxValue)); k += n; break; } case 0x8B: { int n = U4(); y.Add(0L); k += n; break; } case (byte)'F': y.Add(double.TryParse(Satir(), NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : 0.0); break; case (byte)'G': y.Add(BinaryPrimitives.ReadDoubleBigEndian(v.AsSpan(k))); k += 8; break;
                case (byte)'S': { var s = Satir(); y.Add(s.Length >= 2 ? s[1..^1].Replace("\\n", "\n").Replace("\\'", "'").Replace("\\\\", "\\") : s); break; } case (byte)'T': y.Add(Yazi(U4())); break; case (byte)'U': y.Add(Yazi(v[k++])); break; case (byte)'V': y.Add(System.Text.RegularExpressions.Regex.Replace(Satir(), @"\\u([0-9a-fA-F]{4})", m => ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString())); break; case (byte)'X': y.Add(Yazi(U4())); break; case 0x8C: y.Add(Yazi(v[k++])); break; case 0x8D: { long n = BinaryPrimitives.ReadInt64LittleEndian(v.AsSpan(k)); k += 8; y.Add(Yazi(n)); break; }
                case (byte)'B': y.Add(Bayt(U4())); break; case (byte)'C': y.Add(Bayt(v[k++])); break; case 0x8E: case 0x96: { long n = BinaryPrimitives.ReadInt64LittleEndian(v.AsSpan(k)); k += 8; y.Add(Bayt(n)); break; }
                case (byte)']': y.Add(new List<object>()); break; case (byte)'a': { var o = Cek(); Ekle(y[^1], new[] { o }); break; } case (byte)'e': { var l = Isarete(); Ekle(y[^1], l); break; } case (byte)'l': case (byte)'t': case 0x91: y.Add(Isarete()); break; case (byte)')': y.Add(new List<object>()); break; case 0x85: { var a = Cek(); y.Add(new List<object> { a }); break; } case 0x86: { var b = Cek(); var a = Cek(); y.Add(new List<object> { a, b }); break; } case 0x87: { var c = Cek(); var b = Cek(); var a = Cek(); y.Add(new List<object> { a, b, c }); break; }
                case (byte)'}': y.Add(Sozluk()); break; case (byte)'d': { var l = Isarete(); var s = Sozluk(); Koy(s, l); y.Add(s); break; } case (byte)'s': { var b = Cek(); var a = Cek(); Koy(y[^1], new() { a, b }); break; } case (byte)'u': { var l = Isarete(); Koy(y[^1], l); break; } case 0x8F: y.Add(new List<object>()); break; case 0x90: { var l = Isarete(); Ekle(y[^1], l); break; } case (byte)'0': Cek(); break; case (byte)'1': Isarete(); break; case (byte)'2': y.Add(y[^1]); break; case (byte)'(': y.Add(Isaret); break;
                case (byte)'g': y.Add(not[int.Parse(Satir())]); break; case (byte)'h': y.Add(not[v[k++]]); break; case (byte)'j': y.Add(not[U4()]); break; case (byte)'p': not[int.Parse(Satir())] = y[^1]; break; case (byte)'q': not[v[k++]] = y[^1]; break; case (byte)'r': not[U4()] = y[^1]; break; case 0x94: not[not.Count] = y[^1]; break;
                case (byte)'c': { var m = Satir(); y.Add(m + "." + Satir()); break; } case 0x93: { var a = Cek(); var m = Cek(); y.Add(m + "." + a); break; } case (byte)'R': { var a = Cek(); y.Add(Kur(Cek(), a)); break; } case 0x81: { var a = Cek(); y.Add(Kur(Cek(), a)); break; } case 0x92: { Cek(); var a = Cek(); y.Add(Kur(Cek(), a)); break; } case (byte)'b': { var d = Cek(); if (y[^1] is PyNesne n) n.Durum = d; break; } case (byte)'i': { var m = Satir(); var a = Satir(); y.Add(Kur(m + "." + a, Isarete())); break; } case (byte)'o': { var l = Isarete(); y.Add(Kur(l[0], l.Skip(1).ToList())); break; } case (byte)'P': Satir(); y.Add(null); break; case (byte)'Q': Cek(); y.Add(null); break;
                default: throw new InvalidDataException($"pickle komutu 0x{op:X2}");
            }
        }
        throw new InvalidDataException("pickle yarım");
    }
    public static byte[] ZlibAc(ReadOnlySpan<byte> v) { using var z = new ZLibStream(new MemoryStream(v.ToArray()), CompressionMode.Decompress); using var m = new MemoryStream(); z.CopyTo(m); return m.ToArray(); }
}

/// <summary>Ren'Py arşivi (.rpa 2.0 / 3.x), salt okunur.</summary>
sealed class RpaArsiv : IDisposable
{
    readonly FileStream _s; public readonly Dictionary<string, (long k, int n, byte[] bas)> Dosya = new(StringComparer.Ordinal);
    public RpaArsiv(string yol)
    {
        _s = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var b = new byte[Math.Min(64, _s.Length)]; _s.ReadExactly(b); var satir = Encoding.ASCII.GetString(b).Split('\n')[0]; var p = satir.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (p.Length < 2 || !p[0].StartsWith("RPA-")) throw new InvalidDataException("rpa imzası yok"); long yer = Convert.ToInt64(p[1], 16), anahtar = 0; foreach (var a in p.Skip(2)) anahtar ^= Convert.ToInt64(a.Trim(), 16);
        _s.Position = yer; var iz = new byte[_s.Length - yer]; _s.ReadExactly(iz); if (PyTurseme.Oku(PyTurseme.ZlibAc(iz)) is not Dictionary<object, object> d) throw new InvalidDataException("rpa dizini"); foreach (var (ad, l) in d) if (l is List<object> { Count: > 0 } x && x[0] is List<object> q && q.Count >= 2) Dosya[(ad as string ?? Encoding.UTF8.GetString((byte[])ad)).Replace('\\', '/')] = (Convert.ToInt64(q[0]) ^ anahtar, (int)(Convert.ToInt64(q[1]) ^ anahtar), q.Count > 2 ? q[2] switch { byte[] y => y, string t => Encoding.Latin1.GetBytes(t), _ => null } : null);
    }
    public byte[] Oku(string ad) { var (k, n, bas) = Dosya[ad]; int bn = bas?.Length ?? 0; var r = new byte[n]; bas?.CopyTo(r, 0); lock (_s) { _s.Position = k; _s.ReadExactly(r, bn, n - bn); } return r; } public void Dispose() => _s.Dispose();
}
