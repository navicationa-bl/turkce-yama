using System.Text;

namespace TurkceYama.Motorlar.Unreal;

/// <summary>Unreal dil dosyası (.locres, sürüm 0-3). Yazarken anahtar ve kaynak özetleri aynen korunur; yalnız metinler değişir.</summary>
sealed class Locres
{
    static readonly byte[] Sihir = { 0x0E, 0x14, 0x74, 0x75, 0x67, 0x4A, 0x03, 0xFC, 0x4A, 0x15, 0x90, 0x9D, 0xC3, 0x37, 0x7F, 0x1B };
    public sealed class Girdi { public string Ad = "", Anahtar = "", Metin = ""; public uint AnahtarOzet, KaynakOzet; }
    public byte Surum; bool _sayacli; public readonly List<(string ad, uint ozet, List<Girdi> l)> Adlar = new(); public IEnumerable<Girdi> Hepsi => Adlar.SelectMany(a => a.l);

    public static Locres Oku(byte[] v)
    {
        var l = new Locres(); using var r = new BinaryReader(new MemoryStream(v)); List<string> tablo = null; if (v.Length > 25 && v.AsSpan(0, 16).SequenceEqual(Sihir))
        {
            r.BaseStream.Position = 16; l.Surum = r.ReadByte(); long of = r.ReadInt64(), don = r.BaseStream.Position; List<string> Tablo(bool sayac) { r.BaseStream.Position = of; int n = r.ReadInt32(); var t = new List<string>(n); for (int i = 0; i < n; i++) { t.Add(Yazi(r)); if (sayac) r.ReadInt32(); } return r.BaseStream.Position == v.Length ? t : null; }
            // metin tablosunda kullanım sayacı sürüm 2 ile geldi; bazı araçlar yazmaz: dosyanın sonu tutan okuma doğrudur
            foreach (var sayac in l.Surum >= 2 ? new[] { true, false } : new[] { false, true }) { try { tablo = Tablo(sayac); } catch (Exception e) when (e is EndOfStreamException or InvalidDataException or ArgumentException) { tablo = null; } if (tablo != null) { l._sayacli = sayac; break; } } if (tablo == null) throw new InvalidDataException("locres metin tablosu okunamadı"); r.BaseStream.Position = don; if (l.Surum >= 2) r.ReadUInt32();
        }
        uint ns = r.ReadUInt32(); for (uint i = 0; i < ns; i++) { uint oz = l.Surum >= 2 ? r.ReadUInt32() : 0; var ad = Yazi(r); uint n = r.ReadUInt32(); var g = new List<Girdi>((int)Math.Min(n, 100000)); for (uint k = 0; k < n; k++) { var x = new Girdi { Ad = ad }; if (l.Surum >= 2) x.AnahtarOzet = r.ReadUInt32(); x.Anahtar = Yazi(r); x.KaynakOzet = r.ReadUInt32(); if (l.Surum >= 1) { int no = r.ReadInt32(); x.Metin = no >= 0 && no < tablo.Count ? tablo[no] : ""; } else x.Metin = Yazi(r); g.Add(x); } l.Adlar.Add((ad, oz, g)); } return l;
    }
    /// <summary>Özetsiz (sürüm 1) yeni dosya: motorun bütün sürümleri okur, anahtar özetlerini kendisi hesaplar.</summary>
    public static Locres Yeni(IEnumerable<Girdi> g) { var l = new Locres { Surum = 1 }; foreach (var a in g.GroupBy(x => x.Ad)) l.Adlar.Add((a.Key, 0, a.ToList())); return l; }
    public byte[] Yaz()
    {
        using var m = new MemoryStream(); using var w = new BinaryWriter(m); var tablo = new List<string>(); var sira = new Dictionary<string, int>(StringComparer.Ordinal); var sayac = new List<int>(); int No(string s) { if (!sira.TryGetValue(s, out var i)) { sira[s] = i = tablo.Count; tablo.Add(s); sayac.Add(0); } sayac[i]++; return i; } long yer = 0; if (Surum >= 1) { w.Write(Sihir); w.Write(Surum); yer = m.Position; w.Write(0L); if (Surum >= 2) w.Write((uint)Adlar.Sum(a => a.l.Count)); }
        w.Write((uint)Adlar.Count); foreach (var (ad, oz, l) in Adlar) { if (Surum >= 2) w.Write(oz); Yazi(w, ad); w.Write((uint)l.Count); foreach (var g in l) { if (Surum >= 2) w.Write(g.AnahtarOzet); Yazi(w, g.Anahtar); w.Write(g.KaynakOzet); if (Surum >= 1) w.Write(No(g.Metin)); else Yazi(w, g.Metin); } } if (Surum >= 1) { long of = m.Position; w.Write(tablo.Count); for (int i = 0; i < tablo.Count; i++) { Yazi(w, tablo[i]); if (_sayacli) w.Write(sayac[i]); } m.Position = yer; w.Write(of); } return m.ToArray();
    }
    internal static string Yazi(BinaryReader r) { int n = r.ReadInt32(); if (n == 0) return ""; if (n > 0) { if (n > 4 << 20) throw new InvalidDataException("bozuk metin"); var b = r.ReadBytes(n); if (b.Length < n) throw new EndOfStreamException(); return Encoding.Latin1.GetString(b, 0, n - 1); } if (n < -(4 << 20)) throw new InvalidDataException("bozuk metin"); var u = r.ReadBytes(-n * 2); if (u.Length < -n * 2) throw new EndOfStreamException(); return Encoding.Unicode.GetString(u, 0, (-n - 1) * 2); }
    internal static void Yazi(BinaryWriter w, string s) { if (s.Length == 0) { w.Write(1); w.Write((byte)0); return; } if (s.All(c => c < 128)) { w.Write(s.Length + 1); w.Write(Encoding.ASCII.GetBytes(s)); w.Write((byte)0); } else { w.Write(-(s.Length + 1)); w.Write(Encoding.Unicode.GetBytes(s)); w.Write((short)0); } }

    static readonly uint[] Crc = Enumerable.Range(0, 256).Select(i => { uint c = (uint)i; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1; return c; }).ToArray();
    /// <summary>Kaynak metnin özeti (FCrc::StrCrc32: her harf dört bayt sayılır). Oyundaki metinle tutmazsa motor çeviriyi kullanmaz.</summary>
    public static uint Ozet(string s) { uint c = ~0u; foreach (var ch in s) { uint x = ch; for (int k = 0; k < 4; k++) { c = c >> 8 ^ Crc[(c ^ x) & 0xFF]; x >>= 8; } } return ~c; }
    /// <summary>Yerelleştirme klasörünün künyesi: ana dil İngilizce.</summary>
    public static byte[] Kunye(string dil, string dosya) { using var m = new MemoryStream(); using var w = new BinaryWriter(m); w.Write(new byte[] { 0x4F, 0xEE, 0x4C, 0xA1, 0x68, 0x48, 0x55, 0x83, 0x6C, 0x4C, 0x46, 0xBD, 0x70, 0xDA, 0x50, 0x7C }); w.Write((byte)0); Yazi(w, dil); Yazi(w, dosya); return m.ToArray(); }
}

/// <summary>Oyun varlıklarının (.uasset/.uexp/.umap) içindeki çevrilebilir metinleri bulur: FText alanları, blueprint kodundaki metinler, metin tabloları.</summary>
static class UeMetin
{
    public sealed record Bulunan(string Ad, string Anahtar, string Kaynak);
    static bool HexMi(ReadOnlySpan<byte> v) { foreach (var b in v) if (!(b is >= 48 and <= 57 or >= 65 and <= 70)) return false; return true; }

    /// <summary>İkili veride FString okur; geçerli bir metin değilse false.</summary>
    static bool Dizgi(byte[] v, ref int k, out string s, int enCok = 20000)
    {
        s = null; if (k + 4 > v.Length) return false; int n = BitConverter.ToInt32(v, k); if (n == 0) { k += 4; s = ""; return true; } if (n > 0) { if (n > enCok || k + 4 + n > v.Length || v[k + 3 + n] != 0) return false; for (int i = k + 4; i < k + 3 + n; i++) if (v[i] < 9 || v[i] is > 13 and < 32 || v[i] > 126) return false; s = Encoding.ASCII.GetString(v, k + 4, n - 1); k += 4 + n; return true; }
        n = -n; if (n > enCok || n < 0 || k + 4 + (long)n * 2 > v.Length || v[k + 2 + n * 2] != 0 || v[k + 3 + n * 2] != 0) return false; s = Encoding.Unicode.GetString(v, k + 4, (n - 1) * 2); foreach (var c in s) if (c < 9 || c is > '\r' and < ' ' || c is >= '\uE000' and < '\uF900') return false; k += 4 + n * 2; return true;
    }
    /// <summary>Betik kodundaki metin sabiti: 0x1F ASCII ya da 0x34 UTF-16, sıfırla biter.</summary>
    static bool KodDizgi(byte[] v, ref int k, out string s) { s = null; if (k >= v.Length) return false; if (v[k] == 0x1F) { int e = Array.IndexOf(v, (byte)0, k + 1, Math.Min(20000, v.Length - k - 1)); if (e < 0) return false; for (int i = k + 1; i < e; i++) if (v[i] < 9 || v[i] > 126) return false; s = Encoding.ASCII.GetString(v, k + 1, e - k - 1); k = e + 1; return true; } if (v[k] == 0x34) { int e = k + 1; while (e + 1 < v.Length && (v[e] | v[e + 1]) != 0) e += 2; if (e + 1 >= v.Length || e - k > 40000) return false; s = Encoding.Unicode.GetString(v, k + 1, e - k - 1); k = e + 2; return true; } return false; }

    public static IEnumerable<Bulunan> Tara(byte[] v, bool tablo)
    {
        // motorun ürettiği anahtar: 33 baytlık FString, 32 onaltılık büyük harf
        for (int i = 0; i + 40 < v.Length; i++)
        {
            if (v[i] == 0x21 && v[i + 1] == 0 && v[i + 2] == 0 && v[i + 3] == 0 && v[i + 36] == 0 && HexMi(v.AsSpan(i + 4, 32))) { string ad = AdOku(v, i); if (ad != null) { int k = i + 37; var an = Encoding.ASCII.GetString(v, i + 4, 32); if (Dizgi(v, ref k, out var s) && s.Length > 0) { yield return new(ad, an, s); i = k - 1; continue; } } }
            if (v[i] == 0x29 && v[i + 1] == 1 && v[i + 2] is 0x1F or 0x34) { int k = i + 2; if (KodDizgi(v, ref k, out var s) && s.Length > 0 && KodDizgi(v, ref k, out var an) && an.Length > 0 && KodDizgi(v, ref k, out var ad)) { yield return new(ad, an, s); i = k - 1; } }
        }
        if (tablo) foreach (var b in Tablo(v)) yield return b;
    }
    /// <summary>Anahtardan hemen önce ad alanı, ondan önce geçmiş türü 0 (Base) ve bayraklar bulunmalı.</summary>
    static string AdOku(byte[] v, int k)
    {
        bool Bas(int b) => b >= 5 && v[b - 1] == 0 && BitConverter.ToUInt32(v, b - 5) < 64; if (k >= 4 && BitConverter.ToInt32(v, k - 4) == 0 && Bas(k - 4)) return ""; if (k >= 5 && v[k - 1] == 0 && BitConverter.ToInt32(v, k - 5) == 1 && Bas(k - 5)) return "";
        for (int n = 2; n < 80 && k - 4 - n >= 5; n++) if (BitConverter.ToInt32(v, k - 4 - n) == n && v[k - 1] == 0 && Bas(k - 4 - n)) { int b = k - 4 - n; if (Dizgi(v, ref b, out var s) && b == k) return s; } return null;
    }
    /// <summary>StringTable varlığı: ad alanı, sayı, (anahtar, metin) çiftleri.</summary>
    static IEnumerable<Bulunan> Tablo(byte[] v)
    {
        for (int i = 0; i + 16 < v.Length; i++)
        {
            int k = i; int n0 = BitConverter.ToInt32(v, k); if (n0 is < 2 or > 200 || !Dizgi(v, ref k, out var ad, 200) || k + 4 > v.Length) continue; int say = BitConverter.ToInt32(v, k); if (say is < 1 or > 200000) continue; k += 4; var l = new List<Bulunan>(); for (int j = 0; j < say; j++) { if (!Dizgi(v, ref k, out var a, 400) || a.Length == 0 || !Dizgi(v, ref k, out var s)) { l = null; break; } l.Add(new(ad, a, s)); } if (l == null || l.Count(x => x.Kaynak.Any(char.IsLetter)) * 2 < l.Count) continue; foreach (var b in l) yield return b; yield break;
        }
    }
}
