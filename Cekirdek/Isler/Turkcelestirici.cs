using System.Diagnostics;
using TurkceYama.Ceviri;
using TurkceYama.Gorsel;
using TurkceYama.Motorlar;

namespace TurkceYama.Isler;

/// <summary>Bir oyunu baştan sona Türkçeleştirir: metinleri çıkarır, çevirir, resimleri işler, oyuna yazar, denetler.</summary>
public sealed class Turkcelestirici : IDisposable
{
    public readonly Oyun O; public readonly Gunluk G; public readonly Ayarlar A; public readonly Proje P;
    public Turkcelestirici(Oyun o, Gunluk g, Ayarlar a = null) { O = o; G = g; A = a ?? Ayarlar.Simdiki; P = new Proje(o.Ad); ArtikTemizle(); }
    public void Dispose() => P.Dispose();

    /// <summary>Aynı kimlik ikinci kez gelirse sıra numarası eklenir; çıkarma ve yazma aynı sırayla gezdiği için adresler tutar.</summary>
    abstract class Alici : IMetinAlici
    {
        readonly Dictionary<string, int> _gorulen = new();
        public string Al(Metin m) { int n = _gorulen[m.Kimlik] = _gorulen.GetValueOrDefault(m.Kimlik) + 1; if (n > 1) m.Kimlik += "#" + n; return Ver(m); }
        protected abstract string Ver(Metin m);
    }
    sealed class Toplayici : Alici { public readonly List<Metin> L = new(); protected override string Ver(Metin m) { L.Add(m); return null; } }
    sealed class Yazici(Dictionary<(string, int), CeviriKaydi> c, Dictionary<string, string> ozel) : Alici
    {
        public int Yazilan, Eksik; public readonly List<(string h, bool parcali)> Hedefler = new();
        protected override string Ver(Metin m)
        {
            if (Sahte) { var sh = SahteCevir(m.Kaynak); if (sh == m.Kaynak) return null; Yazilan++; if (m.Tur != MetinTuru.Gorsel) Hedefler.Add((sh, m.Birlesik)); return sh; } string h = ozel.TryGetValue(m.Kimlik, out var o) ? o : c.TryGetValue((m.Kaynak, Proje.Sinif(m.Tur)), out var k) && k.Kalite >= Cevirmen.EnAzKalite ? k.Hedef : null;
            if (h == null || !Etiket.Korunmus(m.Kaynak, h, m.Koru)) { Eksik++; return null; } if (h == m.Kaynak) return null; Yazilan++; if (m.Tur != MetinTuru.Gorsel) Hedefler.Add((h, m.Birlesik)); return h;
        }
    }

    /// <summary>Geliştirme: TY_SAHTE=1 iken çeviri yerine Türkçe harfli İngilizce yazılır; yazma, yazı tipi ve denetim yolları kota harcamadan sınanır.</summary>
    static readonly bool Sahte = Environment.GetEnvironmentVariable("TY_SAHTE") == "1";
    static string SahteCevir(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"<[^<>]*>|\{[^{}]*\}|\[[^\[\]]*\]|%[-+0-9.]*[sdifxu]|\\.|⟪\d+⟫|\w+://\S+|[sSgGiIoOuUcC]", m => m.Length > 1 ? m.Value : "sşSŞgğGĞiıIİoöOÖuüUÜcçCÇ"[("sşSŞgğGĞiıIİoöOÖuüUÜcçCÇ").IndexOf(m.Value[0]) + 1].ToString());

    Baglam Yeni(IMetinAlici m, IResimAlici r, bool yaz, bool yamali, CancellationToken iptal) => new() { Oyun = O, Yedek = new Yedek(O.Kok), Metinler = m, Resimler = r, G = G, Iptal = iptal, Yaz = yaz, Yamali = yamali, Hafiza = P.Bilgi<Dictionary<string, string>>("motor-hafiza") ?? new() };

    /// <summary>Oyunun metinlerini çıkarıp projeye yazar.</summary>
    /// <param name="resimler">Resimlerdeki yazılar da okunsun (ilk seferinde uzun sürer, sonuç saklanır).</param>
    public (int metin, List<string> notlar) Cikar(CancellationToken iptal, bool resimler = false)
    {
        if (resimler && !Ocr.Kullanilabilir) { G.Uyar(Ocr.EksikNotu); resimler = false; } G.Ilerle("Metinler çıkarılıyor", double.NaN); var z = Stopwatch.StartNew(); var t = new Toplayici(); using var rt = resimler ? new ResimTarayici(P, G, iptal) : null; var b = Yeni(t, rt, false, false, iptal); O.Motor.Gez(b);
        if (rt != null) { foreach (var m in rt.Metinler) t.Al(m); P.BilgiYaz("resim", "1"); G.Yaz($"{rt.Bakilan:N0} resme bakıldı, {rt.Yazili:N0} tanesinde İngilizce yazı var."); }
        P.MetinleriYaz(t.L); P.BilgiYaz("motor", O.Motor.Ad); P.BilgiYaz("motor-hafiza", b.Hafiza); P.BilgiYaz("cikarma", DateTime.UtcNow.ToString("o"));
        G.Yaz($"{t.L.Count:N0} metin bulundu ({t.L.Select(m => m.Kaynak).Distinct().Count():N0} farklı, {t.L.Sum(m => (long)m.Kaynak.Length) / 1000:N0} bin harf). {string.Join(", ", b.Sayac.Select(x => $"{x.Value} {x.Key}"))} [{z.Elapsed.TotalSeconds:0.0} sn]");
        return (t.L.Count, b.Notlar);
    }

    public async Task<Cevirmen.Ozet> Cevir(CancellationToken iptal, List<Saglayici> saglayicilar = null)
    {
        var s = saglayicilar ?? Kaynaklar.Yukle().Kur(G); if (s.Count == 0) throw new InvalidOperationException("Hiç çeviri kaynağı yok. Ayarlardan yerel modeli aç ya da bir anahtar ekle.");
        try
        {
            var c = new Cevirmen(P, G, s, A); var o = await c.Calistir(iptal);
            if (o.Yeni > 0 || o.Kalan == 0) { int ad = await c.AdlariDenetle(iptal); if (ad > 0) G.Yaz($"Ad denetimi {ad} adı düzeltti."); int d = await c.Gozden(iptal); if (d > 0) G.Yaz($"Gözden geçirme {d} çeviriyi düzeltti."); int k = await c.Kisalt(iptal); if (k > 0) G.Yaz($"{k} uzun çeviri kutusuna sığacak biçimde kısaltıldı."); }
            return o;
        }
        finally { foreach (var x in s) x.Kapat(); }
    }

    public sealed record KurulumSonucu(int Yazilan, int Eksik, int Dosya, double Oran, List<string> Notlar);

    /// <summary>Çevirileri oyuna yazar. Hata olursa oyun olduğu gibi orijinaline döner: yarım yama kalmaz.</summary>
    public KurulumSonucu Kur(CancellationToken iptal, bool resimler = true)
    {
        var d = Guvenlik.Denetle(O.Kok);
        if (d.HileKorumasi != null) throw new InvalidOperationException($"Oyunda {d.HileKorumasi} hile koruması var. Dosyaları değiştirmek hesabın yasaklanmasına yol açabilir; yama kurulmadı.");
        if (d.Kilitli != null) throw new InvalidOperationException(d.Kilitli);
        if (Guvenlik.AcikOyun(O.Kok) is { } p) throw new InvalidOperationException($"Oyun açık ({p.ProcessName}). Kapatıp yeniden dene.");
        using var kilit = new Mutex(false, KilitAdi(O.Kok)); bool sahip; try { sahip = kilit.WaitOne(0); } catch (AbandonedMutexException) { sahip = true; } if (!sahip) throw new InvalidOperationException("Bu oyuna şu anda başka bir pencereden yazılıyor.");
        var y = new Yedek(O.Kok); if (y.K.Dosyalar.Count > 0) y.GeriAl();                        // eski yamanın üstüne yazılmaz: önce orijinal
        G.Ilerle("Oyuna yazılıyor", double.NaN); var a = new Yazici(P.Ceviriler(), P.Ozeller()); var font = new List<byte[]>(); ResimYazici rz = null; if (resimler && Ocr.Kullanilabilir && P.Gorseller().Values.Any(v => v.Durum is not ("yok" or "kapali"))) { rz = new ResimYazici(P, a, OyunFontlari(font, iptal), G, iptal); } var b = Yeni(a, rz, true, false, iptal); if (resimler && !Ocr.Kullanilabilir) b.Notlar.Add(Ocr.EksikNotu);
        try { O.Motor.Gez(b); if (rz != null && rz.Yazilan + rz.Elenen > 0) G.Yaz($"{rz.Yazilan:N0} resimdeki yazı Türkçeleşti{(rz.Elenen > 0 ? $"; {rz.Elenen:N0} resim güvenle değiştirilemediği için orijinal kaldı" : "")}."); }
        catch (Exception) { try { new Yedek(O.Kok).GeriAl(); } catch (Exception g) { G.Hata("Orijinale dönülemedi: " + g.Message); } throw; } finally { rz?.Dispose(); }
        if (b.Yedek.K.Dosyalar.Count == 0) return new(0, a.Eksik, 0, 0, b.Notlar);
        double oran = Dogrula(a.Hedefler, iptal);
        b.Yedek.K.Tamam = true; b.Yedek.K.Surum = Surum; b.Yedek.K.Motor = O.Motor.Ad; b.Yedek.K.Metin = a.Yazilan; b.Yedek.K.Toplam = a.Yazilan + a.Eksik; b.Yedek.K.Tarih = DateTime.Now; b.Yedek.Kaydet(); EskiSurum.Kisayollar(O, G);
        return new(a.Yazilan, a.Eksik, b.Yedek.K.Dosyalar.Count, oran, b.Notlar);
    }
    /// <summary>Yarıda kesilmiş işlerin (büyük Unity paketleri) ve bitmiş güncellemelerin geçici dosyaları: programın kendi oluşturduğu, yarım günden eski klasörler.</summary>
    static void ArtikTemizle() { foreach (var (kok, ad) in new[] { (Yollar.Gecici, "unity_*"), (Yollar.Gecici, "guncelleme_*"), (Path.GetTempPath(), "TurkceYama_guncelleme_*") }) try { foreach (var k in Directory.EnumerateDirectories(kok, ad)) if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(k) > TimeSpan.FromHours(12)) Directory.Delete(k, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    static string KilitAdi(string kok) => "TurkceYama_kur_" + Convert.ToHexString(System.IO.Hashing.XxHash64.Hash(System.Text.Encoding.UTF8.GetBytes(kok.ToLowerInvariant())));
    /// <summary>Yazma sırasında kesilmiş (elektrik, görev yöneticisi) kurulum: oyun orijinaline döndürülür. Yazma hâlâ sürüyorsa dokunulmaz.</summary>
    public static bool YarimiGeriAl(string kok) { if (!Yedek.Kurulu(kok) || Mutex.TryOpenExisting(KilitAdi(kok), out var k) && Birak(k)) return false; var y = new Yedek(kok); if (y.K.Tamam || y.K.Surum == null && y.K.Metin > 0 || Guvenlik.AcikOyun(kok) != null) return false; y.GeriAl(); return true; static bool Birak(Mutex m) { m.Dispose(); return true; } }
    /// <summary>Oyunun kendi yazı tipleri (bir ön gezintiyle toplanır): resimlerdeki yazı çoğu zaman bunlarla yazılmıştır.</summary>
    public List<byte[]> OyunFontlari(List<byte[]> l, CancellationToken iptal) { var gor = new HashSet<string>(); TurkceYama.YaziTipi.Ttf.Goren = v => { if (v.Length is > 1000 and < 12 << 20 && l.Count < 80 && gor.Add(ResimKurali.Ozet(v))) l.Add(v); }; try { var b = Yeni(new MetinAlici(_ => null), null, false, false, iptal); b.YalnizYaziTipi = true; O.Motor.Gez(b); } catch (Exception e) when (e is IOException or InvalidDataException) { } finally { TurkceYama.YaziTipi.Ttf.Goren = null; } return l; }
    public static string Surum => typeof(Turkcelestirici).Assembly.GetName().Version?.ToString(3) ?? "2";

    /// <summary>Yamalı oyunu baştan okur: yazılan her Türkçe metin gerçekten yerinde mi.</summary>
    double Dogrula(List<(string h, bool parcali)> hedef, CancellationToken iptal)
    {
        if (hedef.Count == 0) return 0; G.Ilerle("Denetleniyor", double.NaN); var t = new Toplayici(); Suzgec.Denetim = true; var b = Yeni(t, null, false, true, iptal); b.Ham = new(StringComparer.Ordinal);
        try { O.Motor.Gez(b); } finally { Suzgec.Denetim = false; }
        var say = new Dictionary<string, int>(); static string N(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c))); foreach (var m in t.L) { var k = N(m.Kaynak); say[k] = say.GetValueOrDefault(k) + 1; }
        var ham = b.Ham.Select(N).ToHashSet(); bool Parcalari(string h) => System.Text.RegularExpressions.Regex.Split(h, @"\{[A-Za-z_]\w*\}|⟪\d+⟫").Select(N).Where(x => x.Any(char.IsLetter)).All(ham.Contains);
        int var = 0; var yok = new List<string>(); foreach (var (h, parcali) in hedef) { var k = N(h); if (say.GetValueOrDefault(k) > 0) { say[k]--; var++; } else if (ham.Contains(k) || parcali && Parcalari(h)) var++; else yok.Add(h); }
        // satırlara yeniden bölünen metinde renk etiketleri her satırda kapanıp açılır: etiketsiz hâliyle karşılaştırılır
        if (yok.Count > 0) { static string Y(string s) => N2(System.Text.RegularExpressions.Regex.Replace(s, @"\{[^{}]*\}|<[^<>]*>|\[/?[a-z]+(?:=[^\[\]]*)?\]", "")).ToLower(new System.Globalization.CultureInfo("tr-TR"));       /* yazı tipi "hepsi büyük" ise metin Türkçe kurala göre büyütülüp yazılır */ static string N2(string s) => string.Concat(s.Where(c => !char.IsWhiteSpace(c))); var yal = t.L.Select(m => m.Kaynak).Concat(b.Ham).Select(Y).ToHashSet(); yok.RemoveAll(h => { bool v = Y(h).Any(char.IsLetter) && yal.Contains(Y(h)); if (v) var++; return v; }); }
        if (yok.Count > 0) G.Ayrinti($"Yazıldıktan sonra bulunamayan {yok.Count} metin, ör.: {string.Join(" | ", yok.Take(5).Select(x => x.Replace('\n', ' ')))}");
        return var / (double)hedef.Count;
    }

    public (int geri, int guncel) Kaldir()
    {
        if (Guvenlik.AcikOyun(O.Kok) is { } p) throw new InvalidOperationException($"Oyun açık ({p.ProcessName}). Kapatıp yeniden dene.");
        return new Yedek(O.Kok).GeriAl();
    }
}
