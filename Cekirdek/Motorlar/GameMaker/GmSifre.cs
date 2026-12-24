using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace TurkceYama.Motorlar.GameMaker;

/// <summary>
/// GameMaker oyunlarında sık kullanılan "Fast Crypt Ultra" paketiyle (file_fast_crypt_ultra ve _zlib) şifrelenmiş metin dosyaları. Anahtar, oyunun kendi
/// programında ya da data.win dosyasında düz metin olarak durur: oradaki metinler tek tek denenir. Dosya açılır, çevrilir ve oyunun okuyacağı biçimde yeniden şifrelenir.
///   144 baytlık anahtar = md5(utf16) + sha1(utf16) + md5(utf8) + sha1(utf8), sonra bu özetin özetleri; her 5000 baytta yeniden karılır.
///   şifreli = ((bayt + kayma + anahtar) mod 256) xor sayaç xor anahtar
/// </summary>
sealed class GmSifre
{
    readonly string _anahtar; readonly bool _zlib, _kucuk; internal GmSifre(string a, bool z, bool k) { _anahtar = a; _zlib = z; _kucuk = k; } public string Anahtar => _anahtar;

    static string Ozet(string s)
    {
        byte[] u = Encoding.Unicode.GetBytes(s), v = Encoding.UTF8.GetBytes(s); return Convert.ToHexStringLower(MD5.HashData(u)) + Convert.ToHexStringLower(SHA1.HashData(u)) + Convert.ToHexStringLower(MD5.HashData(v)) + Convert.ToHexStringLower(SHA1.HashData(v));
    }
    /// <summary>Paketin onaltılık çevirici işlevi bazı sürümlerde küçük harfleri 10-15 yerine 3-8 sayar.</summary>
    static byte[] Bayt(string hex, bool kucuk) { int D(char c) => c <= '9' ? c - '0' : c - (kucuk ? 'a' - 3 : 'a' - 10); var r = new byte[hex.Length / 2]; for (int i = 0; i < r.Length; i++) r[i] = (byte)(D(hex[2 * i]) * 16 + D(hex[2 * i + 1])); return r; }

    static byte[] Isle(ReadOnlySpan<byte> v, string anahtar, bool kucuk, bool sifrele)
    {
        string h1 = Ozet(anahtar), h2 = Ozet(h1); var k = Bayt(h1 + h2, kucuk); int n = k.Length, xs = 1, bs = 128, p = 0; var r = new byte[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            r[i] = sifrele ? (byte)(((v[i] + bs + k[p]) & 255) ^ xs ^ k[p]) : (byte)((v[i] ^ xs ^ k[p]) + bs - k[p]); if (++xs > 5000) { xs = 1; h1 = Ozet(h2); h2 = Ozet(h1); k = Bayt(h1 + h2, kucuk); }
            bs += (sifrele ? 1 : -1) * (k[n - 1 - p] & 1); if (bs > 255) bs = 1; else if (bs < 1) bs = 255; if (++p >= n) p = 0;
        }
        return r;
    }

    public byte[] Coz(byte[] v) { var d = Isle(v, _anahtar, _kucuk, false); if (!_zlib) return d; using var z = new ZLibStream(new MemoryStream(d), CompressionMode.Decompress); using var o = new MemoryStream(); z.CopyTo(o); return o.ToArray(); }
    public byte[] Kapat(byte[] duz) { if (!_zlib) return Isle(duz, _anahtar, _kucuk, true); using var o = new MemoryStream(); using (var z = new ZLibStream(o, CompressionLevel.Optimal, true)) z.Write(duz); return Isle(o.ToArray(), _anahtar, _kucuk, true); }

    static readonly Dictionary<string, (long an, List<string> l)> _aday = new(StringComparer.OrdinalIgnoreCase); static readonly Dictionary<string, GmSifre> _bulunan = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Dosya bu paketle şifrelenmişse çözücüsü; değilse null.</summary>
    public static GmSifre Tani(string dosya, byte[] v, Oyun o)
    {
        if (v.Length < 64 || !Ikili(v)) return null; var kisa = v.AsSpan(0, 256 < v.Length ? 256 : v.Length).ToArray(); lock (_bulunan) if (_bulunan.TryGetValue(o.Kok, out var once) && Dene(once._anahtar, kisa, v) is { } ayni) return ayni;
        GmSifre bul = null; Parallel.ForEach(Adaylar(o), (a, d) => { if (bul == null && Dene(a, kisa, v) is { } s) { Interlocked.CompareExchange(ref bul, s, null); d.Stop(); } }); if (bul != null) lock (_bulunan) _bulunan[o.Kok] = bul; return bul;
    }
    static GmSifre Dene(string a, byte[] kisa, byte[] tam)
    {
        foreach (var kucuk in new[] { true, false })
        {
            // ilk bayt yalnız ilk özete bağlıdır: adayların çoğu burada elenir
            var ilk = Bayt(Convert.ToHexStringLower(MD5.HashData(Encoding.Unicode.GetBytes(a)))[..2], kucuk)[0]; var b0 = (byte)((kisa[0] ^ 1 ^ ilk) + 128 - ilk); bool z = b0 == 0x78; if (!z && b0 is not (0xEF or 0xFF or 0xFE or (>= 9 and <= 13) or (>= 32 and < 127) or >= 0xC2)) continue; var d = Isle(kisa, a, kucuk, false);
            if (z && (d[0] * 256 + d[1]) % 31 == 0) { var s = new GmSifre(a, true, kucuk); try { if (s.Coz(tam).Length > 0) return s; } catch (InvalidDataException) { } } if (!Ikili(d) && Encoding.UTF8.GetString(d, 0, d.Length - 4).Count(c => c == '\uFFFD') == 0) return new GmSifre(a, false, kucuk);
        }
        return null;
    }
    /// <summary>İçerik düz metin değil: denetim baytları ya da geçersiz UTF-8 çok.</summary>
    static bool Ikili(byte[] v) { int n = Math.Min(v.Length, 4096), k = 0; for (int i = 0; i < n; i++) if (v[i] < 9 || v[i] is > 13 and < 32) k++; return k * 50 > n; }
    static List<string> Adaylar(Oyun o)
    {
        lock (_aday)
        {
            var l = new HashSet<string>(StringComparer.Ordinal); long an = 0; foreach (var e in o.Exeler.Take(2)) an += File.GetLastWriteTimeUtc(e).Ticks; if (_aday.TryGetValue(o.Kok, out var h) && h.an == an) return h.l; foreach (var v in GmMotor.Veriler(o)) foreach (var s in GmDosya.Metinler(v)) if (s.Length is >= 3 and <= 100 && !s.StartsWith("gml_")) l.Add(s);
            foreach (var e in o.Exeler.Take(2)) { var b = File.ReadAllBytes(e); int bas = 0; for (int i = 0; i < b.Length; i++) { if (b[i] is >= 32 and < 127) continue; int n = i - bas; if (b[i] == 0 && n is >= 4 and <= 64) { var s = Encoding.ASCII.GetString(b, bas, n); if (!s.StartsWith("gml_")) l.Add(s); } bas = i + 1; } } var r = l.ToList(); _aday[o.Kok] = (an, r); return r;
        }
    }
}
