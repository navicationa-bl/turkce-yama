using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TurkceYama.Ceviri;

/// <summary>
/// Bir oyunun bütün metinlerini çevirir. İlkeler:
///  - Metinler oyundaki sırasıyla, komşularıyla birlikte gider; künye ve terim sözlüğü her yığına eklenir.
///  - İyi kaynaklar listenin başından (menü, sonra konuşmalar), yerel model sonundan alır: kota yettiğince kalite, her durumda bütünlük.
///  - Her çeviri denetlenir (etiket, değişken, İngilizce kalıntı, uzunluk). Geçemeyen, nedeni söylenerek yeniden istenir;
///    yine olmazsa bir sonraki kaynağa gider. Denetimden geçmeyen metin oyuna girmez.
/// </summary>
public sealed class Cevirmen
{
    /// <summary>Aynı kaynağa sahip metinler tek öğedir (sınıf farklıysa ayrı).</summary>
    sealed class Oge
    {
        public string Kaynak; public int Sinif; public Metin M; public Etiket E; public int Sira, Deneme; public string Sorun; public CeviriKaydi Sonuc, Aday;
        public readonly HashSet<string> Deneyen = new();
        /// <summary>Yalnız baştaki/sondaki boşluğu ya da dış etiketi farklı olan aynı metinler: bir kez sorulur, hepsine uygulanır.</summary>
        public List<Oge> Esler;
    }
    public sealed record Ozet(int Toplam, int Hazir, int Yeni, int Kalan, Dictionary<string, int> Kaynaga, string Neden);

    readonly Proje _p; readonly Gunluk _g; readonly List<Saglayici> _s; readonly Ayarlar _a; Kunye _k;
    readonly LinkedList<Oge> _kuyruk = new(); readonly object _kilit = new(); int _toplam, _biten; readonly ConcurrentDictionary<string, int> _sayac = new();
    List<Oge> _hepsi;

    public Cevirmen(Proje p, Gunluk g, List<Saglayici> s, Ayarlar a) { _p = p; _g = g; _s = s; _a = a; }
    public Kunye Kunye => _k;

    /// <summary>Kalitesi bunun altındaki çeviri "yok" sayılır ve yenilenir.</summary>
    public const int EnAzKalite = 60;

    public async Task<Ozet> Calistir(CancellationToken iptal)
    {
        var metinler = _p.Metinler(); var var = _p.Ceviriler();
        _hepsi = Tekle(metinler); _toplam = _hepsi.Count;
        foreach (var o in _hepsi) if (var.TryGetValue((o.Kaynak, o.Sinif), out var c) && !SayiCakisir(o, c.Hedef) && !Kusurlu(o, c)) o.Sonuc = c;
        var sar = new List<(string, int, CeviriKaydi)>(); foreach (var o in _hepsi) if (o.M.Sarili && o.Sonuc is { Kaynakci: not "elle" } sc && o.E.YenidenSar(sc.Hedef) is { } ys && ys != sc.Hedef) { o.Sonuc = new() { Hedef = ys, Kaynakci = sc.Kaynakci, Kalite = sc.Kalite, Sorun = o.E.Sigar(ys) ? null : "uzun" }; sar.Add((o.Kaynak, o.Sinif, o.Sonuc)); } _p.CeviriYaz(sar);
        SozluktenDoldur(var); EsleriDoldur(var);
        var is_ = Sirala(_hepsi.Where(o => o.Sonuc == null || o.Sonuc.Kalite < EnAzKalite)).ToList();
        _biten = _toplam - is_.Count; int once = _biten;
        if (is_.Count == 0) { await KunyeHazirla(metinler, iptal, false); AdlariSozlugeKat(); return new(_toplam, _toplam, 0, 0, new(), null); }
        _g.Yaz($"{_toplam:N0} farklı metin; {_biten:N0} hazır, {is_.Count:N0} çevrilecek.");
        await KunyeHazirla(metinler, iptal, true);
        _g.Ilerle("Çeviri", _biten / (double)_toplam);
        async Task Yurut(IEnumerable<Oge> l)
        {
            foreach (var o in l) _kuyruk.AddLast(o); if (_kuyruk.Count == 0) return; _biten_.Clear();
            await Task.WhenAll(_s.SelectMany(s => Enumerable.Range(0, s.Kosut).Select(_ => Task.Run(() => Isci(s, iptal), iptal)))); iptal.ThrowIfCancellationRequested();
        }
        // önce adlar (eşya, karakter, beceri): denetlenip sözlüğe katılır, böylece geçtikleri her cümlede aynı karşılığı alırlar
        var adlar = is_.Where(o => AdMi(o)).ToList(); if (adlar.Count is > 3) { await Yurut(adlar); int d = await AdlariDenetle(iptal); if (d > 0) _g.Yaz($"Ad denetimi {d} adı düzeltti."); } AdlariSozlugeKat();
        await Yurut(is_.Where(o => o.Sonuc == null || o.Sonuc.Kalite < EnAzKalite));
        int kalan = _hepsi.Count(o => o.Sonuc == null || o.Sonuc.Kalite < EnAzKalite);
        var neden = kalan == 0 ? null : string.Join("; ", _s.Where(s => s.Engelli).Select(s => $"{s.Ad}: {s.EngelNedeni} (yeniden: {s.EngelSonu.ToLocalTime():dd.MM HH:mm})"));
        return new(_toplam, _toplam - kalan, _biten - once, kalan, new(_sayac), neden);
    }

    static List<Oge> Tekle(List<Metin> l)
    {
        var d = new Dictionary<(string, int), Oge>(); int i = 0;
        foreach (var m in l)
        {
            var k = (m.Kaynak, Proje.Sinif(m.Tur));
            if (!d.TryGetValue(k, out var o)) d[k] = o = new Oge { Kaynak = m.Kaynak, Sinif = k.Item2, M = m, Sira = i++ };
            else
            {
                if (o.M.SatirGenisligi > 0 && m.SatirGenisligi > 0 && m.SatirGenisligi < o.M.SatirGenisligi) { o.M.SatirGenisligi = m.SatirGenisligi; o.M.SatirSayisi = m.SatirSayisi; }   // en dar kutu belirler
                if (m.Koru != null) o.M.Koru = o.M.Koru == null ? m.Koru : o.M.Koru.Union(m.Koru).ToList();
            }
        }
        var es = new Dictionary<(string, int), Oge>(); var r = new List<Oge>();
        foreach (var o in d.Values)
        {
            o.E = Etiket.Coz(o.Kaynak, o.M.SatirGenisligi, o.M.SatirSayisi, o.M.Sarili, o.M.Koru?.Contains("\n") == true); if (o.E.Bos || !es.TryGetValue((o.E.Temiz, o.Sinif), out var a)) { if (!o.E.Bos) es[(o.E.Temiz, o.Sinif)] = o; r.Add(o); continue; }
            (a.Esler ??= new()).Add(o); a.M.Konusan ??= o.M.Konusan; a.M.Anahtar ??= o.M.Anahtar; a.M.Not ??= o.M.Not;
        }
        return r;
    }

    /// <summary>Önce oyuncunun ilk gördükleri: menü ve arayüz, sonra oyundaki sırasıyla geri kalan. Komşular ayrılmaz.</summary>
    static IEnumerable<Oge> Sirala(IEnumerable<Oge> l)
    {
        var yer = l.GroupBy(o => o.M.Yer ?? "").Select(g => (g, oncelik: g.Average(o => o.Sinif == 1 ? 1.0 : o.Kaynak.Length < 40 ? 0 : 0.6), ilk: g.Min(o => o.Sira)));
        return yer.OrderBy(x => x.oncelik < 0.35 ? 0 : 1).ThenBy(x => x.ilk).SelectMany(x => x.g.OrderBy(o => o.Sira));
    }

    // ---------------- hazır karşılıklar ----------------
    static readonly Lazy<Dictionary<string, string>> Ortak = new(() =>
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); var y = Path.Combine(Yollar.Sabit, "arayuz.txt");
        if (File.Exists(y)) foreach (var (en, tr) in Proje.SozlukOku(y)) d[en] = tr;
        return d;
    });

    void SozluktenDoldur(Dictionary<(string, int), CeviriKaydi> var)
    {
        var yeni = new List<(string, int, CeviriKaydi)>();
        foreach (var o in _hepsi)
        {
            if (o.E.Bos) { o.Sonuc = new() { Hedef = o.Kaynak, Kaynakci = "aynen", Kalite = 90 }; continue; }
            if (o.Sonuc is { Kalite: >= EnAzKalite } || o.Sinif != 0 || o.M.Tur == MetinTuru.Ad) continue;      // "Medium" adlı bir kart "Orta" değildir
            var t = o.E.Temiz.TrimEnd(':', '.', ' '); var ek = o.E.Temiz[t.Length..];
            if (!Ortak.Value.TryGetValue(t, out var tr)) continue;
            if (tr == "Türkçe" && Regex.IsMatch(o.M.Anahtar + " " + o.M.Yer, "(?i)voice|audio|dub|speech")) tr = "İngilizce";          // dil menüsünde İngilizcenin yerinde artık Türkçe var; seslendirme ise İngilizce kalır
            var s = o.E.Geri(tr + ek, out _); if (s == null) continue;
            o.Sonuc = new() { Hedef = s, Kaynakci = "sozluk", Kalite = 92 }; yeni.Add((o.Kaynak, o.Sinif, o.Sonuc));
        }
        _p.CeviriYaz(yeni);
    }

    /// <summary>Oyunun önüne sayı koyduğu metnin çevirisi kendi sayısıyla başlayamaz ("1" + " 7 karttan biri").</summary>
    static readonly Regex SoruCumlesi = new(@"(?<c>[^.!?\n…]+)\?", RegexOptions.Compiled), SoruSozu = new(@"(?<!\p{L})(?:m[ıiuü](?:y[ıiuüdsm]\p{L}*|s[ıiuü]n\p{L}*|d[ıiuü]r\p{L}*)?|ne|ne(?:dir|sin|siniz|si\p{L}*|ler\p{L}*|yi?\p{L}*|yse)|neden|niçin|niye|nasıl\p{L}*|nere\p{L}*|hangi\p{L}*|kim\p{L}*|kaç\p{L}*|hani|acaba|ha|hı|he|yani|peki|demek|sahi|ya)(?!\p{L})", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    /// <summary>İngilizcesi en az üç sözcüklük bir soru, Türkçesi soru eki ya da soru sözü taşımıyor ("Uyu?").</summary>
    internal static bool SoruEksik(string en, string tr) { var e = SoruCumlesi.Matches(en).Select(m => m.Groups["c"].Value.Trim()).Where(x => x.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 3).ToList(); if (e.Count == 0) return false; var t = SoruCumlesi.Matches(tr).Select(m => m.Groups["c"].Value).ToList(); return t.Count > 0 && t.All(x => !SoruSozu.IsMatch(x)); }
    static bool SayiCakisir(Oge o, string tr) => o.M.Not == Yonerge.OnekNotu && tr.TrimStart() is { Length: > 0 } t && char.IsDigit(t[0]);

    /// <summary>Eşlerden biri çevrilmişse diğerlerine de aynı çeviri uygulanır.</summary>
    void EsleriDoldur(Dictionary<(string, int), CeviriKaydi> var)
    {
        var yaz = new List<(string, int, CeviriKaydi)>();
        foreach (var o in _hepsi.Where(o => o.Esler != null))
        {
            var hep = o.Esler.Prepend(o).ToList(); foreach (var x in o.Esler) if (var.TryGetValue((x.Kaynak, x.Sinif), out var c) && !Kusurlu(x, c)) x.Sonuc = c; var iyi = hep.Where(x => x.Sonuc is { Kalite: >= EnAzKalite }).MaxBy(x => x.Sonuc.Kalite); if (iyi == null) continue; var ham = iyi.E.Coz2(iyi.Sonuc.Hedef); if (ham == null) continue;
            foreach (var x in hep) if (x.Sonuc == null || x.Sonuc.Kalite < EnAzKalite) { var t = x.E.Geri(ham, out _); if (t == null) continue; x.Sonuc = new() { Hedef = t, Kaynakci = iyi.Sonuc.Kaynakci, Kalite = iyi.Sonuc.Kalite, Sorun = x.E.Sigar(t) ? null : "uzun" }; yaz.Add((x.Kaynak, x.Sinif, x.Sonuc)); }
        }
        _p.CeviriYaz(yaz);
    }

    // ---------------- künye ----------------
    async Task KunyeHazirla(List<Metin> l, CancellationToken iptal, bool gerekirse)
    {
        _k = _p.Bilgi<Kunye>("kunye"); if (_k is { Yapan.Length: > 0 } || !gerekirse || l.Count < 25) return;
        _g.Ilerle("Oyun tanınıyor", double.NaN);
        // yoğun kaynak uzun süre cevap vermeyebilir: 15 saniyede gelmezse sıradakine de sorulur, ilk gelen kullanılır
        using (var bitti = CancellationTokenSource.CreateLinkedTokenSource(iptal))
        {
            var sira = new Queue<Saglayici>(_s.Where(s => s.Sohbet && !s.Engelli && !s.Yerel).OrderByDescending(s => s.Kalite).Concat(_s.Where(s => s.Sohbet && !s.Engelli && s.Yerel))); var isler = new List<Task<(Saglayici s, Kunye k)>>();
            async Task<(Saglayici, Kunye)> Dene(Saglayici s) { try { return (s, await Kunye.Cikar(_p.Ad, l, s, bitti.Token)); } catch (KotaHatasi e) { s.Engelle(e.Sure, e.Message); } catch (Exception e) when (e is HttpRequestException or JsonException or OperationCanceledException or YiginBuyuk or InvalidOperationException) { if (!bitti.IsCancellationRequested) _g.Ayrinti($"{s.Ad}: künye çıkarılamadı ({e.Message})"); } return (s, null); }
            while (isler.Count > 0 || sira.Count > 0)
            {
                iptal.ThrowIfCancellationRequested(); if (sira.Count > 0 && isler.Count < 3) isler.Add(Dene(sira.Dequeue())); var t = await Task.WhenAny(isler.Cast<Task>().Append(Task.Delay(sira.Count > 0 && isler.Count < 3 ? 15000 : -1, bitti.Token))); if (t is not Task<(Saglayici s, Kunye k)> b) continue; isler.Remove(b); var (kim, k) = await b; if (k == null || k.Ozet.Length == 0) continue;
                _k = k; _p.BilgiYaz("kunye", k); bitti.Cancel(); _g.Iyi($"Oyun künyesi hazır ({kim.Ad}): {k.Kisiler.Count} karakter, {k.Terimler.Count} terim. Hitap: {k.Hitap}."); return;
            }
        }
        _k ??= new Kunye { Kisiler = l.Where(m => m.Konusan != null).Select(m => m.Konusan).Distinct().Take(40).Select(x => new Kunye.Kisi { Ad = x }).ToList() };
    }

    // ---------------- işçiler ----------------
    async Task Isci(Saglayici s, CancellationToken iptal)
    {
        var son = DateTime.MinValue; int hata = 0;
        while (!iptal.IsCancellationRequested)
        {
            if (Bitti()) return;
            if (s.Engelli)
            {
                // kısa bekleme (dakika sınırı) beklenir; uzun olan (günlük kota) işçiyi bitirir, kalanı diğerleri tamamlar
                if (s.EngelSonu - DateTime.UtcNow > (BaskasiVar(s) ? TimeSpan.FromMinutes(4) : TimeSpan.FromMinutes(20))) { if (_biten_.TryAdd(s.Kod, true)) _g.Ayrinti($"{s.Ad} şimdilik kullanılamıyor: {s.EngelNedeni}"); return; }
                await Task.Delay(1000, iptal); continue;
            }
            // daha iyi bir kaynak işi yakında bitirebilecekse zayıf olan beklemede kalır
            if (!Gerekli(s)) { await Task.Delay(1000, iptal); continue; }
            var y = Al(s); if (y.Count == 0) { if (Bitti() || !Bekleyebilir(s)) return; await Task.Delay(400, iptal); continue; }
            var bekle = son + s.Ara - DateTime.UtcNow; if (bekle > TimeSpan.Zero) await Task.Delay(bekle, iptal);
            son = DateTime.UtcNow;
            try { await Gonder(s, y, iptal); hata = 0; }
            catch (KotaHatasi e) { s.Engelle(e.Sure, e.Message); Geri(y, s, false); if (e.Kalici) { _biten_[s.Kod] = true; _g.Uyar($"{s.Ad}: {e.Message}"); return; } _g.Ayrinti($"{s.Ad}: {e.Message} ({e.Sure.TotalSeconds:0} sn ara)"); }
            catch (YiginBuyuk) when (y.Count > 1) { int yari = y.Count / 2; await Bol(s, y.Take(yari).ToList(), iptal); await Bol(s, y.Skip(yari).ToList(), iptal); }
            catch (OperationCanceledException) when (iptal.IsCancellationRequested) { Geri(y, s, false); throw; }
            catch (Exception e) when (e is HttpRequestException or JsonException or IOException or OperationCanceledException or YiginBuyuk or KeyNotFoundException or InvalidOperationException)
            {
                Geri(y, s, y.Count == 1); _g.Ayrinti($"{s.Ad}: {e.Message}");
                if (++hata >= 5) { s.Engelle(TimeSpan.FromMinutes(10), "arka arkaya hata: " + e.Message); _biten_[s.Kod] = true; _g.Uyar($"{s.Ad} yanıt vermiyor, bırakıldı: {e.Message}"); return; }
                await Task.Delay(TimeSpan.FromSeconds(2 * hata), iptal);
            }
        }
    }
    async Task Bol(Saglayici s, List<Oge> y, CancellationToken iptal)
    {
        if (y.Count == 0) return;
        try { await Gonder(s, y, iptal); } catch (Exception e) when (e is not OperationCanceledException) { if (e is KotaHatasi k) s.Engelle(k.Sure, k.Message); Geri(y, s, !(e is KotaHatasi)); }
    }

    bool BaskasiVar(Saglayici k) => _s.Any(s => s != k && !_biten_.ContainsKey(s.Kod) && !(s.Engelli && s.EngelSonu - DateTime.UtcNow > TimeSpan.FromMinutes(4)));
    bool Bitti() { lock (_kilit) return _kuyruk.Count == 0 && _elde == 0; }
    int _elde;
    bool Bekleyebilir(Saglayici s) { lock (_kilit) return _elde > 0 || _kuyruk.Any(o => !o.Deneyen.Contains(s.Kod)); }
    /// <summary>
    /// Kaynak iş almalı mı: daha iyi kaynakların hiçbiri şu an çalışmıyorsa, kalan işi yakında bitiremeyeceklerse
    /// ya da yapamadıkları metinler varsa evet. Küçük işler böylece yalnız en iyi modelden geçer.
    /// </summary>
    bool Gerekli(Saglayici k)
    {
        var iyi = _s.Where(s => s.Kalite > k.Kalite + 4 && !s.Engelli && !_biten_.ContainsKey(s.Kod)).ToList(); if (iyi.Count == 0) return true;
        lock (_kilit) { if (_kuyruk.Any(o => iyi.All(s => o.Deneyen.Contains(s.Kod)))) return true; long kalan = _kuyruk.Sum(o => (long)o.E.Temiz.Length + 12); return kalan > iyi.Sum(s => (long)s.YiginHarf) * (k.Yerel ? 14 : 7); }
    }
    readonly ConcurrentDictionary<string, bool> _biten_ = new();

    /// <summary>Kuyruktan bir yığın: komşu metinler, yığın sınırları kadar.</summary>
    List<Oge> Al(Saglayici s)
    {
        var y = new List<Oge>(); int harf = 0;
        lock (_kilit)
        {
            var d = s.Yerel ? _kuyruk.Last : _kuyruk.First;
            while (d != null && y.Count < s.YiginMetin)
            {
                var sonraki = s.Yerel ? d.Previous : d.Next; var o = d.Value;
                if (!o.Deneyen.Contains(s.Kod))
                {
                    if (y.Count > 0 && harf + o.E.Temiz.Length > s.YiginHarf) break;
                    // yeniden istenenler küçük yığında, öncekilerden ayrı gider
                    if (y.Count > 0 && o.Deneme > 0 != y[0].Deneme > 0) { if (y[0].Deneme > 0) { d = sonraki; continue; } break; }
                    y.Add(o); harf += o.E.Temiz.Length + 12; _kuyruk.Remove(d);
                    if (o.Deneme > 0 && y.Count >= 25) break;
                }
                d = sonraki;
            }
            _elde += y.Count;
        }
        if (s.Yerel) y.Reverse();
        return y;
    }

    void Geri(List<Oge> y, Saglayici s, bool deneyenSay)
    {
        lock (_kilit) { _elde -= y.Count; foreach (var o in Enumerable.Reverse(y)) { if (deneyenSay) o.Deneyen.Add(s.Kod); if (_s.All(x => o.Deneyen.Contains(x.Kod))) continue; _kuyruk.AddFirst(o); } }
    }

    // ---------------- yığın ----------------
    string TurAdi(Metin m) => m.Tur switch { MetinTuru.Arayuz => "ui", MetinTuru.Diyalog => "dialogue", MetinTuru.Secenek => "choice", MetinTuru.Aciklama => "description", MetinTuru.Ad => "name", MetinTuru.Egitim => "tutorial", MetinTuru.Sistem => "system", MetinTuru.Anlati => "narration", MetinTuru.Gorsel => "picture", _ => null };

    async Task Gonder(Saglayici s, List<Oge> y, CancellationToken iptal)
    {
        string[] c;
        if (s.Sohbet)
        {
            var cevap = await s.Sor(Yonerge.Sistem(_p.Ad, _k, _a, s.YiginHarf < 5000), Istem(y), iptal);
            c = CevapOku(cevap, y.Count) ?? throw new HttpRequestException("anlaşılmayan cevap");
            if (c.All(x => x == null)) throw new HttpRequestException("boş cevap");
        }
        else c = await s.Cevir(y.Select(o => o.E.Temiz).ToList(), DuzBaglam(s, y), iptal) ?? throw new HttpRequestException("boş cevap");
        Isle(s, y, c);
    }

    string Istem(List<Oge> y)
    {
        var ogeler = new List<object>(); string yer = null;
        for (int i = 0; i < y.Count; i++)
        {
            var m = y[i].M; string at = m.Yer != yer && !string.IsNullOrEmpty(m.Yer) ? m.Yer : null; yer = m.Yer;
            string not = m.Not; if (m.Birlesik) not = (not == null ? "" : not + "; ") + "⟪n⟫ are values the game inserts";
            if (m.Koru is { Count: > 0 } kr) not = (not == null ? "" : not + "; ") + "the game's code looks for these inside the text, keep them exactly and the same number of times: " + string.Join("  ", kr.Select(x => x == "\n" ? "line breaks" : x));
            if (y[i].Sorun != null) not = (not == null ? "" : not + "; ") + "previous attempt rejected: " + y[i].Sorun;
            ogeler.Add(new { i = i + 1, en = y[i].E.Temiz, type = TurAdi(m), who = m.Konusan, key = m.Anahtar is { Length: < 60 } ? m.Anahtar : null, at = at is { Length: > 70 } ? at[^70..] : at, note = not, max = y[i].E.EnFazlaHarf is int e and > 0 && e < y[i].E.Temiz.Length * 1.6 ? (int?)e : null });
        }
        var ilk = y[0]; var once = _hepsi.Skip(Math.Max(0, ilk.Sira - 4)).Take(Math.Min(4, ilk.Sira)).Where(o => o.Sonuc != null && o.M.Yer == ilk.M.Yer).Select(o => new { en = o.E.Temiz, tr = Regex.Replace(o.Sonuc.Hedef, @"<[^<>]{1,200}>", "") }).ToList();
        var terim = _k?.Gecenler(y.Select(o => o.E.Temiz)).ToDictionary(t => t.En, t => t.Tr);
        return JsonSerializer.Serialize(new { glossary = terim is { Count: > 0 } ? terim : null, before = once.Count > 0 ? once : null, items = ogeler }, Kunye.Duz);
    }

    /// <summary>Klasik servisler ve yerel model için kısa düz yazı bağlam.</summary>
    string DuzBaglam(Saglayici s, List<Oge> y)
    {
        var b = new StringBuilder($"This is text from the video game \"{_p.Ad}\". ");
        if (_k != null) { b.Append(_k.Ozet).Append(' ').Append(_k.Ton).Append(' '); }
        b.Append(y[0].Sinif == 1 ? "These are lines of dialogue; use natural spoken Turkish" + (y[0].M.Konusan != null ? $" (speaker: {y[0].M.Konusan}). " : ". ") : "These are interface texts: menus, buttons, items, descriptions. Buttons are short commands (Play: Oyna, Quit: Çıkış). ");
        if (s.Yerel && _k?.Gecenler(y.Select(o => o.E.Temiz)) is { Count: > 0 } t) b.Append("\nReference the following translations:\n").AppendJoin("\n", t.Take(12).Select(x => $"{x.En} translates to {x.Tr}"));
        return b.ToString();
    }

    static readonly Regex Kurtar = new(@"\{\s*""i""\s*:\s*""?(\d+)""?\s*,\s*""tr""\s*:\s*""((?:[^""\\]|\\.)*)""", RegexOptions.Compiled);
    /// <summary>Model cevabını okur; bozuk ya da yarım JSON'dan da kurtarabildiğini alır.</summary>
    internal static string[] CevapOku(string s, int n)
    {
        if (string.IsNullOrWhiteSpace(s)) return null; var r = new string[n]; int bulunan = 0;
        void Koy(int i, string t) { if (i >= 1 && i <= n && t != null && r[i - 1] == null) { r[i - 1] = t; bulunan++; } }
        int a = s.IndexOf('{'), b = s.LastIndexOf('}');
        if (a >= 0 && b > a)
            try
            {
                using var d = JsonDocument.Parse(s[a..(b + 1)]); var k = d.RootElement; if (k.TryGetProperty("t", out var t)) k = t;
                if (k.ValueKind == JsonValueKind.Array) { int sira = 0; foreach (var x in k.EnumerateArray()) { sira++; if (x.ValueKind == JsonValueKind.String) { Koy(sira, x.GetString()); continue; } if (x.ValueKind != JsonValueKind.Object || !x.TryGetProperty("i", out var no) || !x.TryGetProperty("tr", out var tr) || tr.ValueKind != JsonValueKind.String) continue; Koy(no.ValueKind == JsonValueKind.Number ? no.GetInt32() : int.TryParse(no.GetString(), out var q) ? q : 0, tr.GetString()); } }
                else if (k.ValueKind == JsonValueKind.Object) foreach (var x in k.EnumerateObject()) if (int.TryParse(x.Name, out var i) && x.Value.ValueKind == JsonValueKind.String) Koy(i, x.Value.GetString());
                if (bulunan > 0 || k.ValueKind == JsonValueKind.Array) return r;
            }
            catch (JsonException) { }
        foreach (Match m in Kurtar.Matches(s)) try { Koy(int.Parse(m.Groups[1].Value), JsonSerializer.Deserialize<string>("\"" + m.Groups[2].Value + "\"")); } catch (JsonException) { }
        return bulunan > 0 ? r : null;
    }

    // ---------------- denetim ----------------
    static readonly Regex YabanciYazi = new(@"[\u0400-\u04FF\u0590-\u06FF\u0E00-\u0E7F\u3040-\u30FF\u3400-\u9FFF\uAC00-\uD7AF]", RegexOptions.Compiled);
    static readonly Regex Mastar = new(@"^\p{Lu}?\p{L}+(?: \p{L}+)?m[ae]k$", RegexOptions.Compiled);

    /// <summary>Çeviriyi oyunun biçimine çevirir ve denetler; kabul edilmezse null ve İngilizce nedeni (modele söylenir).</summary>
    /// <summary>Önceki sürümden kalmış, bugünkü denetimden geçmeyecek çeviri (modelin notu gibi) yeniden yapılır.</summary>
    static bool Kusurlu(Oge o, CeviriKaydi c) { if (c.Kaynakci is "elle" or "aynen" or "sozluk" || o.E.Bos) return false; var t = Etiket.Coz(c.Hedef).Temiz; return t.Length > 0 && AyracIci.IsMatch(t) && !AyracIci.IsMatch(o.E.Temiz) && o.E.Temiz.TrimStart()[0] is not ('*' or '-' or '~') || FazlaNokta.IsMatch(t) && !FazlaNokta.IsMatch(o.E.Temiz); }
    static readonly Regex AyracIci = new(@"^\s*[(\[].*[)\]]\s*$", RegexOptions.Compiled | RegexOptions.Singleline), FazlaNokta = new(@"([?!])\s*\.(?!\.)", RegexOptions.Compiled);
    static string Denetle(Oge o, string c, IReadOnlySet<string> adlar, out string sorun)
    {
        if (c != null && FazlaNokta.IsMatch(c) && !FazlaNokta.IsMatch(o.E.Temiz)) c = FazlaNokta.Replace(c, "$1");
        var s = o.E.Geri(c, out sorun); if (s == null) return null;
        if (AyracIci.IsMatch(c) && !AyracIci.IsMatch(o.E.Temiz) && o.E.Temiz.TrimStart()[0] is not ('*' or '-' or '~')) { sorun = "that was a remark, not a translation; this item needs its own Turkish words"; return null; }
        if (!Etiket.Korunmus(o.Kaynak, s, o.M.Koru)) { sorun = "these must stay exactly as they are, same number of times: " + string.Join("  ", o.M.Koru.Select(x => x == "\n" ? "line breaks" : x)); return null; }
        if (o.M.Not == Yonerge.SiraNotu && Motorlar.Unity.Il2CppMetin.Bosluklar(o.Kaynak, s) == null) { sorun = "keep the {..} values in the English order and do not add words where the English has none between or before them"; return null; }
        if (YabanciYazi.IsMatch(s) && !YabanciYazi.IsMatch(o.Kaynak)) { sorun = "contains non-Latin characters"; return null; }
        if (SayiCakisir(o, c)) { sorun = "the game prints a number in front of this text; do not start with another number"; return null; }
        int en = o.E.Temiz.Length, tr = c.Trim().Length;
        if (en > 12 && tr > en * 3.2 + 20) { sorun = "far too long, translate only this text"; return null; }
        if (en > 60 && tr < en * 0.3) { sorun = "part of the text is missing"; return null; }
        if (o.M.Tur == MetinTuru.Gorsel && string.Equals(c.Trim(), o.E.Temiz.Trim(), StringComparison.OrdinalIgnoreCase)) return s;                                   // marka, logo: resim olduğu gibi kalır
        if (o.M.Tur == MetinTuru.Gorsel && o.Deneme == 0 && o.E.Temiz.Trim().Split('\n').Length is > 1 and var sn && c.Trim().Split('\n').Length != sn) { sorun = $"the picture has {sn} lines; give {sn} lines separated by \\n, each one the Turkish of that line"; return null; }
        if (Suzgec.IngilizceKalmis(o.E.Temiz, c)) { sorun = "English words were left untranslated"; return null; }
        if (o.Sinif == 0 && en < 30 && Mastar.IsMatch(c.Trim()) && !Regex.IsMatch(o.E.Temiz, @"^to ", RegexOptions.IgnoreCase) && !c.Trim().EndsWith("ekmek", StringComparison.OrdinalIgnoreCase) && !c.Trim().EndsWith("yemek", StringComparison.OrdinalIgnoreCase) && !c.Trim().EndsWith("parmak", StringComparison.OrdinalIgnoreCase)) { sorun = "a button must be a command or noun, not an infinitive in -mek/-mak"; return null; }
        if (o.Deneme == 0 && SoruEksik(o.E.Temiz, c)) { sorun = "this is a question: make the Turkish a real question (mi/mı, ister misin, ne, neden...), not a statement or command followed by '?'"; return null; }
        if (string.Equals(c.Trim(), o.E.Temiz.Trim(), StringComparison.OrdinalIgnoreCase) && Suzgec.Ingilizce(o.E.Temiz) && !Suzgec.OzelAd(o.E.Temiz, adlar) && o.Deneme == 0) { sorun = "left in English; translate it unless it is a proper name"; return null; }
        return s;
    }

    /// <summary>Çeviriyi aynı metnin farklı boşluklu/etiketli eşlerine de yazar.</summary>
    static void EsYaz(Oge o, string c, List<(string, int, CeviriKaydi)> yaz) { if (o.Esler == null) return; foreach (var x in o.Esler) if (x.E.Geri(c, out _) is string t) { x.Sonuc = new() { Hedef = t, Kaynakci = o.Sonuc.Kaynakci, Kalite = o.Sonuc.Kalite, Sorun = x.E.Sigar(t) ? null : "uzun" }; yaz.Add((x.Kaynak, x.Sinif, x.Sonuc)); } }
    static readonly HashSet<string> _yumusakSorun = new() { "English words were left untranslated", "left in English; translate it unless it is a proper name", "far too long, translate only this text" };
    void Isle(Saglayici s, List<Oge> y, string[] c)
    {
        var yaz = new List<(string, int, CeviriKaydi)>(); var geri = new List<Oge>(); var adlar = _k?.Adlar;
        for (int i = 0; i < y.Count; i++)
        {
            var o = y[i]; string sorun = "missing from the answer"; var t = c[i] == null ? null : Denetle(o, c[i], adlar, out sorun);
            if (t == null)
            {
                o.Sorun = sorun; o.Deneme++; if (o.Deneme % 2 == 0 || !s.Sohbet) o.Deneyen.Add(s.Kod);
                // biçimi sağlam ama içeriği kuşkulu çeviri (çoğu özel ad): üç farklı denemede de böyle geldiyse doğrudur
                if (sorun != null && _yumusakSorun.Contains(sorun) && o.E.Geri(c[i], out _) is string ad && (o.Aday == null || o.Aday.Kalite < Math.Min(72, s.Kalite))) o.Aday = new() { Hedef = ad, Kaynakci = s.Kod, Kalite = Math.Min(72, s.Kalite) };
                if (o.Deneme >= 3 && o.Aday != null) { o.Sonuc = o.Aday; o.Sorun = null; yaz.Add((o.Kaynak, o.Sinif, o.Aday)); continue; }
                geri.Add(o); continue;
            }
            var k = new CeviriKaydi { Hedef = t, Kaynakci = s.Kod, Kalite = s.Kalite, Sorun = o.E.Sigar(t) ? null : "uzun" };
            if (o.Sonuc is { } eski && eski.Kalite > k.Kalite) k = eski; o.Sonuc = k; o.Sorun = null; yaz.Add((o.Kaynak, o.Sinif, k));
        }
        int biten = yaz.Count; foreach (var o in y.Where(o => o.Esler != null && o.Sonuc != null)) { int i = y.IndexOf(o); if (c[i] != null) EsYaz(o, c[i], yaz); }
        _p.CeviriYaz(yaz); _sayac.AddOrUpdate(s.Kod, biten, (_, n) => n + biten);
        int b;
        lock (_kilit)
        {
            _elde -= y.Count; _biten += biten; b = _biten;
            foreach (var o in geri) if (!_s.All(x => o.Deneyen.Contains(x.Kod))) { if (s.Yerel) _kuyruk.AddLast(o); else _kuyruk.AddFirst(o); }
        }
        if (geri.Count > 0) _g.Ayrinti($"{s.Ad}: {geri.Count} çeviri denetimden geçmedi (ör. \"{Kis(geri[0].Kaynak)}\": {geri[0].Sorun})");
        _g.Ilerle("Çeviri", b / (double)_toplam);
    }
    static string Kis(string s) { s = s.Replace('\n', ' '); return s.Length > 60 ? s[..60] + "…" : s; }

    // ---------------- gözden geçirme ----------------
    /// <summary>
    /// Zayıf kaynaktan gelen çevirileri iyi bir sohbet modeline okutur; model yalnız düzelttiklerini döndürür (az jeton harcar).
    /// Kota varken çalışır; kota biterse sessizce bırakır.
    /// </summary>
    /// <param name="sure">Bu kadar sürer; kalanlar bir sonraki çalışmada gözden geçirilir (oyunun kurulmasını saatlerce bekletmesin).</param>
    public async Task<int> Gozden(CancellationToken iptal, int altinda = 83, TimeSpan? sure = null)
    {
        int duzelen = 0, biten = 0; var kuyruk = new LinkedList<Oge>(Sirala(_hepsi.Where(o => o.Sonuc != null && o.Sonuc.Kalite >= EnAzKalite && o.Sonuc.Kalite < altinda && !o.E.Bos && o.Sonuc.Kaynakci != "elle"))); int toplam = kuyruk.Count; if (toplam == 0) return 0; var son = DateTime.UtcNow + (sure ?? TimeSpan.FromMinutes(4)); var kaynak = _s.Where(s => s.Sohbet && !s.Yerel && !s.Engelli && s.Kalite >= 88).ToList(); if (kaynak.Count == 0) return 0; _g.Ilerle("Gözden geçiriliyor", 0);
        // her kaynak kendi hızında çalışır; biri dolarsa ötekiler sürdürür
        await Task.WhenAll(kaynak.Select(s => Task.Run(async () =>
        {
            int hata = 0; while (!iptal.IsCancellationRequested && DateTime.UtcNow < son)
            {
                var y = new List<Oge>(); lock (kuyruk) { int harf = 0; while (kuyruk.First is { } o && y.Count < s.YiginMetin && (y.Count == 0 || harf <= s.YiginHarf * 0.7)) { y.Add(o.Value); harf += o.Value.E.Temiz.Length * 2; kuyruk.RemoveFirst(); } } if (y.Count == 0) return; void Geri() { lock (kuyruk) for (int i = y.Count - 1; i >= 0; i--) kuyruk.AddFirst(y[i]); }
                try
                {
                    var terim = _k?.Gecenler(y.Select(o => o.E.Temiz)).ToDictionary(t => t.En, t => t.Tr); var tas = y.Select((o, i) => new { i = i + 1, en = o.E.Temiz, tr = Taslak(o), type = TurAdi(o.M), who = o.M.Konusan }).ToList();
                    var c = CevapOku(await s.Sor(Yonerge.Gozden + (_k == null ? "" : $"\nGame: {_p.Ad}. {_k.Ozet} {_k.Ton}"), JsonSerializer.Serialize(new { glossary = terim is { Count: > 0 } ? terim : null, items = tas }, Kunye.Duz), iptal), y.Count); var yaz = new List<(string, int, CeviriKaydi)>(); int d = 0;
                    for (int i = 0; i < y.Count; i++)
                    {
                        var o = y[i]; var t = c?[i] == null ? o.Sonuc.Hedef : Denetle(o, c[i], _k?.Adlar, out _) ?? o.Sonuc.Hedef; if (t != o.Sonuc.Hedef) d++;
                        o.Sonuc = new() { Hedef = t, Kaynakci = o.Sonuc.Kaynakci + "+" + s.Kod, Kalite = Math.Min(s.Kalite, 86), Sorun = o.E.Sigar(t) ? null : "uzun" }; yaz.Add((o.Kaynak, o.Sinif, o.Sonuc)); if (c?[i] != null && t != null) EsYaz(o, c[i], yaz);
                    }
                    _p.CeviriYaz(yaz); Interlocked.Add(ref duzelen, d); int b1 = Interlocked.Add(ref biten, y.Count); _g.Ilerle("Gözden geçiriliyor", b1 / (double)toplam); hata = 0; if (s.Ara > TimeSpan.Zero) await Task.Delay(s.Ara, iptal);
                }
                catch (KotaHatasi e) { s.Engelle(e.Sure, e.Message); Geri(); if (e.Sure > TimeSpan.FromSeconds(70) || DateTime.UtcNow + e.Sure > son) return; await Task.Delay(e.Sure, iptal); }
                catch (Exception e) when (e is HttpRequestException or JsonException or YiginBuyuk or IOException || e is OperationCanceledException && !iptal.IsCancellationRequested) { Geri(); _g.Ayrinti($"{s.Ad}: gözden geçirme ({e.Message})"); if (++hata >= 2) return; await Task.Delay(2000, iptal); }
            }
        }, iptal))); iptal.ThrowIfCancellationRequested(); int kalan = toplam - biten; if (kalan > 0 && biten > 0) _g.Ayrinti($"{kalan:N0} çeviri bir sonraki seferde gözden geçirilecek."); return duzelen;
    }
    static string Taslak(Oge o) => Etiket.Coz(o.Sonuc.Hedef).Temiz;

    // ---------------- adlar ----------------
    static bool AdMi(Oge o) => o.M.Tur == MetinTuru.Ad && !o.E.Bos && o.E.Temiz.Length is > 1 and < 60;
    void AdlariSozlugeKat() { if (_k != null) foreach (var o in _hepsi) if (AdMi(o) && o.Sonuc is { Kalite: >= EnAzKalite } && !o.E.Temiz.Contains('<')) _k.AdEkle(o.E.Temiz.Trim(), Taslak(o).Trim()); }
    /// <summary>
    /// Adların topluca denetimi: yanlış anlam, yazım hatası, iki ayrı ada verilmiş aynı karşılık. Adlar kısa olduğundan birkaç istekte biter;
    /// yanlış bir ad geçtiği her cümleyi bozacağı için çeviriden önce yapılır.
    /// </summary>
    public async Task<int> AdlariDenetle(CancellationToken iptal)
    {
        const string im = "+ad"; int n = 0; var l = _hepsi.Where(o => AdMi(o) && o.Sonuc is { Kalite: >= EnAzKalite } && o.Sonuc.Kaynakci is not ("elle" or "aynen")).OrderBy(o => o.M.Yer, StringComparer.Ordinal).ThenBy(o => o.Sira).ToList(); if (!l.Any(o => !o.Sonuc.Kaynakci.EndsWith(im))) return 0;
        var ayni = l.GroupBy(o => Taslak(o).Trim().ToLower(Tr)).Where(g => g.Select(o => o.E.Temiz.Trim().ToLowerInvariant()).Distinct().Count() > 1).SelectMany(g => g.Select(o => (o, g.First(x => x.E.Temiz.Trim() != o.E.Temiz.Trim()).E.Temiz))).DistinctBy(x => x.o).ToDictionary(x => x.o, x => x.Item2);
        l = l.Where(o => !o.Sonuc.Kaynakci.EndsWith(im)).ToList(); _g.Ilerle("Adlar denetleniyor", double.NaN);
        foreach (var s in _s.Where(s => s.Sohbet && !s.Engelli && s.Kalite >= 80).OrderByDescending(s => s.Kalite))
        {
            while (l.Count > 0 && !iptal.IsCancellationRequested)
            {
                var y = l.Take(Math.Min(140, s.YiginMetin * 2)).ToList();
                try
                {
                    var c = CevapOku(await s.Sor(Yonerge.AdDenetimi + (_k == null ? "" : $"\nGame: {_p.Ad}. {_k.Ozet} {_k.Ton}"), JsonSerializer.Serialize(new { items = y.Select((o, i) => new { i = i + 1, en = o.E.Temiz, tr = Taslak(o), key = o.M.Anahtar, clash = ayni.GetValueOrDefault(o) }) }, Kunye.Duz), iptal), y.Count);
                    var yaz = new List<(string, int, CeviriKaydi)>();
                    for (int i = 0; i < y.Count; i++)
                    {
                        var o = y[i]; var t = c?[i] == null ? null : Denetle(o, c[i], _k?.Adlar, out _); if (t != null && t != o.Sonuc.Hedef) { n++; _g.Ayrinti($"ad: {o.E.Temiz} = {Taslak(o)} → {c[i]}"); }
                        o.Sonuc = new() { Hedef = t ?? o.Sonuc.Hedef, Kaynakci = o.Sonuc.Kaynakci + im, Kalite = Math.Max(o.Sonuc.Kalite, Math.Min(s.Kalite, 90)), Sorun = o.E.Sigar(t ?? o.Sonuc.Hedef) ? null : "uzun" }; yaz.Add((o.Kaynak, o.Sinif, o.Sonuc)); if (t != null) EsYaz(o, c[i], yaz);
                    }
                    _p.CeviriYaz(yaz); l.RemoveRange(0, y.Count); if (s.Ara > TimeSpan.Zero) await Task.Delay(s.Ara, iptal);
                }
                catch (KotaHatasi e) { s.Engelle(e.Sure, e.Message); if (e.Sure < TimeSpan.FromSeconds(50)) { await Task.Delay(e.Sure, iptal); continue; } break; }
                catch (Exception e) when (e is HttpRequestException or JsonException or YiginBuyuk or IOException) { _g.Ayrinti($"{s.Ad}: ad denetimi durdu ({e.Message})"); break; }
            }
            if (l.Count == 0) break;
        }
        return n;
    }
    static readonly System.Globalization.CultureInfo Tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR");

    // ---------------- sığmayanlar ----------------
    /// <summary>Kutusuna sığmayan çevirileri anlamını koruyarak kısalttırır.</summary>
    public async Task<int> Kisalt(CancellationToken iptal)
    {
        // iki farklı kaynağın da kısaltamadığı çeviri "uzun*" olarak işaretlenir; her çalışmada yeniden denenmez
        int n = 0, deneyen = 0; var l = _hepsi.Where(o => o.Sonuc is { Sorun: "uzun" } && o.Sonuc.Kaynakci != "elle").ToList(); if (l.Count == 0) return 0; var son = DateTime.UtcNow.AddMinutes(2.5); _g.Ilerle("Uzun çeviriler kısaltılıyor", double.NaN);
        foreach (var s in _s.Where(s => s.Sohbet && !s.Engelli).OrderByDescending(s => s.Kalite))
        {
            if (l.Count == 0 || deneyen >= 2 || DateTime.UtcNow > son) break; var kal = new List<Oge>(); bool durdu = false; for (int bas = 0; bas < l.Count;)
            {
                var y = l.Skip(bas).Take(Math.Min(40, s.YiginMetin)).ToList(); if (DateTime.UtcNow > son) { durdu = true; break; }
                try
                {
                    var c = CevapOku(await s.Sor("You shorten Turkish game text so it fits its text box. Keep the meaning and the tone, natural Turkish, no abbreviations. \"max\" is the hard limit in letters. Keep <1>...</1>, <1/>, {0}, ⟪1⟫ exactly once each. Reply with ONLY {\"t\":[{\"i\":1,\"tr\":\"...\"}]}.",
                        JsonSerializer.Serialize(new { items = y.Select((o, i) => new { i = i + 1, en = o.E.Temiz, tr = Taslak(o), max = o.E.EnFazlaHarf }) }, Kunye.Duz), iptal), y.Count); var yaz = new List<(string, int, CeviriKaydi)>();
                    for (int i = 0; i < y.Count; i++) { var t = c?[i] == null ? null : Denetle(y[i], c[i], _k?.Adlar, out _); if (t == null || !y[i].E.Sigar(t)) { kal.Add(y[i]); continue; } y[i].Sonuc = new() { Hedef = t, Kaynakci = y[i].Sonuc.Kaynakci, Kalite = y[i].Sonuc.Kalite }; yaz.Add((y[i].Kaynak, y[i].Sinif, y[i].Sonuc)); n++; }
                    _p.CeviriYaz(yaz); bas += y.Count; if (bas < l.Count && s.Ara > TimeSpan.Zero) await Task.Delay(s.Ara, iptal);
                }
                catch (KotaHatasi e) { s.Engelle(e.Sure, e.Message); if (e.Sure < TimeSpan.FromSeconds(40) && DateTime.UtcNow + e.Sure < son) { await Task.Delay(e.Sure, iptal); continue; } durdu = true; kal.AddRange(l.Skip(bas)); break; }
                catch (Exception e) when (e is HttpRequestException or JsonException or YiginBuyuk or IOException || e is OperationCanceledException && !iptal.IsCancellationRequested) { _g.Ayrinti($"{s.Ad}: kısaltma durdu ({e.Message})"); durdu = true; kal.AddRange(l.Skip(bas)); break; }
            }
            l = kal; if (!durdu) deneyen++;
        }
        if (deneyen >= 2 && l.Count > 0) _p.CeviriYaz(l.Select(o => { o.Sonuc = new() { Hedef = o.Sonuc.Hedef, Kaynakci = o.Sonuc.Kaynakci, Kalite = o.Sonuc.Kalite, Sorun = "uzun*" }; return (o.Kaynak, o.Sinif, o.Sonuc); }).ToList()); return n;
    }
}
