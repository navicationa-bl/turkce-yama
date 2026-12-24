using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;
using TurkceYama.Motorlar.Kod;

namespace TurkceYama.Motorlar.Unity;

/// <summary>
/// IL2CPP oyunlarda kodun içindeki metinler global-metadata.dat içindeki dizgi tablosundadır. Yalnız her kullanıldığı yerde ekrana giden sabitler çevrilir;
/// makine kodu değişmez. Yeni metinler dosyanın sonuna eklenir, tablodaki satırlar oraya yönlendirilir.
/// </summary>
sealed class Il2CppMetin(Baglam b, UnityDosya u, Il2CppAnaliz a, Il2CppMetin.Verici ver)
{
    public delegate string Verici(Metin m, string alan, bool kesin, bool ad = false);
    static readonly Regex Etiketler = new(@"<[^<>]*>", RegexOptions.Compiled);
    static bool Harfli(string s) => Etiketler.Replace(s, "").Any(char.IsLetter);
    static bool Uygun(Il2CppAnaliz.Sabit s, out List<string> koru) { koru = null; return s.Kullanim == Kullanim.Gorunur && !s.Baska && !MetinAkisi.Engelli(s.Metin, s.Kisitlar, out koru); }

    /// <param name="kanca">Kodun hem gösterip hem karşılaştırdığı sabitler: veri olarak değişmez, yalnız ekrana giderken çevrilir.</param>
    public void Calis(List<(string, string, string)> hazir, Func<string, bool> insan, Action<string, string> kanca)
    {
        var meta = Path.Combine(u.Veri, "il2cpp_data", "Metadata", "global-metadata.dat"); if (a == null || !File.Exists(meta)) return; if (b.Yamali && b.Ham != null) foreach (var s in a.Sabitler.Values) b.Ham.Add(s.Metin);
        var yeni = new Dictionary<int, string>(); var islendi = new HashSet<Il2CppAnaliz.Sabit>();
        // "Press " + tuş + " to jump": parçaların sırası kodda sabittir; çeviri aynı sıraya uymak zorundadır
        foreach (var g in a.Birlesikler.GroupBy(x => string.Join("\u0001", x.Parcalar.Select(p => p.sabit == null ? "\u0002" : p.sabit.No.ToString()))))
        {
            var bl = g.First(); var harfli = bl.Parcalar.Where(p => p.sabit != null && Harfli(p.sabit.Metin)).Select(p => p.sabit).Distinct().ToList(); if (harfli.Count == 0) continue; int n = g.Count();
            if (harfli.Any(s => !Uygun(s, out _) || s.Sayi > n * bl.Parcalar.Count(p => p.sabit == s))) continue;           // parça başka cümlelerde de geçiyor
            var (metin, _) = Sablon(bl); if (!insan(Etiketler.Replace(string.Concat(bl.Parcalar.Where(p => p.sabit != null).Select(p => p.sabit.Metin + " ")), "")) || bl.Parcalar.Where(p => p.sabit != null).Any(p => p.sabit.Metin.Contains('{'))) continue;
            foreach (var s in harfli) islendi.Add(s); var yer = bl.Yer; var t = ver(new Metin { Kimlik = "il2cpp|" + string.Join("+", harfli.Select(s => s.No)), Kaynak = metin, Anahtar = yer, Yer = "kod:" + yer.Split('.')[0], Tur = TurkceYama.Ceviri.Alan.Tur(yer, metin), Birlesik = true, Not = Yonerge.SiraNotu }, "Kod", true, false);
            if (t == null || !b.Yaz || Bosluklar(metin, t) is not { } bos) continue; int k = 0; bool sonDegisken = true; var deg = new Dictionary<int, string>(); bool olur = true;
            foreach (var (s, _) in bl.Parcalar) { if (s == null) { if (sonDegisken) k++; else k++; sonDegisken = true; continue; } if (deg.TryGetValue(s.No, out var e) && e != bos[k]) olur = false; deg[s.No] = bos[k]; sonDegisken = false; }
            if (olur) foreach (var (no, m) in deg) if (Harfli(a.Sabitler[no].Metin)) yeni[no] = m;
        }
        foreach (var s in a.Sabitler.Values)
        {
            if (islendi.Contains(s) || !insan(s.Metin)) continue; var yer = s.Yerler[0]; if (yer.EndsWith(".OnGUI") && s.Yerler.All(y => y.EndsWith(".OnGUI"))) continue;      // geliştirici ekranları
            if (!Uygun(s, out var koru)) { if (s.Kullanim.HasFlag(Kullanim.Gorunur)) kanca(s.Metin, yer); continue; }
            if (ver(new Metin { Kimlik = "il2cpp|" + s.No, Kaynak = s.Metin, Anahtar = yer, Yer = "kod:" + yer.Split('.')[0], Tur = TurkceYama.Ceviri.Alan.Tur(yer, s.Metin), Koru = koru, Not = s.Parcasi != null ? "code joins this piece with other values; keep leading/trailing spaces" : null }, "Kod", true, false) is string t && b.Yaz) yeni[s.No] = t;
        }
        if (yeni.Count == 0) return; var veri = Yaz(b.Oku(meta), yeni); if (veri == null) { b.G.Ayrinti("global-metadata.dat biçimi tanınmadı; kod içi metinler İngilizce kaldı."); return; } hazir.Add((meta, u.GeciciDosya(veri), "kod")); b.Say("kod yazısı", yeni.Count);
    }

    /// <summary>Parçalı cümlenin çevirmene gösterilen hâli: "Press {key} to jump".</summary>
    static (string metin, int degisken) Sablon(Il2CppAnaliz.Birlesik bl)
    {
        var sb = new StringBuilder(); var ad = new HashSet<string>(); foreach (var (s, x) in bl.Parcalar) { if (s != null) { sb.Append(s.Metin); continue; } var t = x ?? "value"; t = char.ToLowerInvariant(t[0]) + t[1..]; var y = t; for (int i = 2; !ad.Add(y); i++) y = t + i; sb.Append('{').Append(y).Append('}'); }
        return (sb.ToString(), ad.Count);
    }
    static readonly Regex Degisken = new(@"\{[^{}]*\}", RegexOptions.Compiled);
    /// <summary>Çevirinin değişkenler arasındaki metinleri; sıra değişmişse ya da kodda metin olmayan yere sözcük konmuşsa null.</summary>
    internal static string[] Bosluklar(string kaynak, string hedef)
    {
        var a = Degisken.Matches(kaynak).Select(m => m.Value).ToList(); var h = Degisken.Matches(hedef).Select(m => m.Value).ToList(); if (!a.SequenceEqual(h)) return null; var x = Degisken.Split(kaynak); var y = Degisken.Split(hedef); if (x.Length != y.Length) return null;
        for (int i = 0; i < x.Length; i++) if (!Harfli(x[i])) { if (Harfli(y[i])) return null; y[i] = x[i]; } return y;
    }

    /// <summary>Dizgi tablosunu günceller. 35'ten eski biçimde satır (uzunluk, yer), yenilerde yalnız yer tutulur ve metinler art arda durmalıdır.</summary>
    static byte[] Yaz(byte[] m, Dictionary<int, string> yeni)
    {
        int Oku(int y) => BinaryPrimitives.ReadInt32LittleEndian(m.AsSpan(y)); if (m.Length < 64 || (uint)Oku(0) != 0xFAB11BAF) return null; int surum = Oku(4); if (surum is < 16 or > 45) return null;
        int adim = surum >= 38 ? 12 : 8, tablo = Oku(8), tabloBoy = Oku(12), veri = Oku(8 + adim), veriBoy = Oku(12 + adim); bool uzunluklu = surum < 35; int satir = uzunluklu ? 8 : 4, adet = tabloBoy / satir;
        if (tablo <= 0 || veri <= 0 || tablo + tabloBoy > m.Length || veri + veriBoy > m.Length || yeni.Keys.Any(k => k < 0 || k >= adet)) return null; var ek = new MemoryStream(); int son = (m.Length + 15) & ~15; var r = new List<byte[]>();
        if (uzunluklu)
        {
            foreach (var (no, s) in yeni) { var d = Encoding.UTF8.GetBytes(s); BinaryPrimitives.WriteInt32LittleEndian(m.AsSpan(tablo + no * 8), d.Length); BinaryPrimitives.WriteInt32LittleEndian(m.AsSpan(tablo + no * 8 + 4), son - veri + (int)ek.Length); ek.Write(d); ek.WriteByte(0); }
        }
        else
        {
            var yer = new int[adet]; for (int i = 0; i < adet; i++) yer[i] = Oku(tablo + i * 4);
            for (int i = 0; i < adet; i++) { BinaryPrimitives.WriteInt32LittleEndian(m.AsSpan(tablo + i * 4), (int)ek.Length); if (yeni.TryGetValue(i, out var s)) ek.Write(Encoding.UTF8.GetBytes(s)); else { int bit = i + 1 < adet ? yer[i + 1] : veriBoy; ek.Write(m, veri + yer[i], bit - yer[i]); } }
            BinaryPrimitives.WriteInt32LittleEndian(m.AsSpan(8 + adim), son); BinaryPrimitives.WriteInt32LittleEndian(m.AsSpan(12 + adim), (int)ek.Length);
        }
        var c = new byte[son + ek.Length]; m.CopyTo(c, 0); ek.GetBuffer().AsSpan(0, (int)ek.Length).CopyTo(c.AsSpan(son)); return c;
    }
}
