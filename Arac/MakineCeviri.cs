using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace TurkceYamaArac
{
    /// <summary>
    /// Şablondaki (Orijinal=) çevrilmemiş metinleri makine çevirisiyle doldurur.
    ///  - Oyun kodları, zengin metin etiketleri, yer tutucular, satır sonları ASLA çeviriye gönderilmez:
    ///    metin bunların arasından parçalara bölünür, yalnızca düz yazı parçaları çevrilir ve aynı yerlerine konur.
    ///  - Elle yapılmış çeviriler (paketin Ceviri klasörü) her zaman önceliklidir; burada yalnız eksikler doldurulur.
    ///  - Sonuç "00_otomatik.txt" olarak yazılır (sözlük dosyaları alfabetik yüklenir; sonraki elle çeviriler bunu ezer).
    ///  - Önbellek (otomatik_onbellek.tsv) sayesinde yarıda kesilirse kaldığı yerden devam eder.
    /// Sağlayıcı: Google Translate (ücretsiz uç nokta). Erişilemezse yerel Ollama (TY_OLLAMA_MODEL) denenir.
    /// </summary>
    public static class MakineCeviri
    {
        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
        public static string KaynakDil = "en";

        // Çevrilmeyecek parçalar: zengin metin etiketleri, {0} {{A}} %s %.1f %%, GameMaker kodları ($40_ %2_ ^123_ ...),
        // [E] tuş göstergeleri, \n \t (kaçışlı), gerçek satır sonları, | ve # ayraçları, @...@ alternatifleri, URL'ler
        static readonly Regex Korunan = new(
            @"(<[^<>]{1,80}>|\{\{?[A-Za-z0-9_:.,#]*\}?\}|%(?:\d+\$)?[-+ #0]*\d*(?:\.\d+)?[sdifxXeEgGcpu%]|[%$^~&*]\d+_|\[[A-Za-z0-9 _+-]{1,20}\]|\\[ntr]|\r?\n|\||#|https?://\S+|[\w.-]+\.(?:com|land|net|org)\S*)",
            RegexOptions.Compiled);

        public static int Calistir(string sablon, string paketCeviri, string cikti, int paralel = 4)
        {
            var orijinaller = new List<string>();
            // şablon tek dosya ya da şablon dosyaları içeren bir klasör olabilir (Unreal: dil dosyası başına bir şablon)
            var sablonlar = Directory.Exists(sablon) ? Directory.GetFiles(sablon, "*.txt", SearchOption.AllDirectories).Where(f => !f.Contains("otomatik")).ToArray() : new[] { sablon };
            // sablon_en.txt'nin yanındaki sablon_*.txt'ler de (ör. sablon_oyun.txt: oyun oynarken ekranda görülüp sözlükte bulunamayanlar)
            if (File.Exists(sablon))
                sablonlar = sablonlar.Concat(Directory.GetFiles(Path.GetDirectoryName(Path.GetFullPath(sablon)), "sablon_*.txt")
                    .Where(f => !string.Equals(Path.GetFullPath(f), Path.GetFullPath(sablon), StringComparison.OrdinalIgnoreCase))).ToArray();
            foreach (var sd in sablonlar)
                foreach (var s in File.ReadAllLines(sd, Encoding.UTF8))
                    if (!s.StartsWith("// ") && s.EndsWith("=") && s.Length > 1 && !s.EndsWith("\\=")) orijinaller.Add(Sozluk.Coz(s[..^1]));
            // elle yapılmış çeviriler (otomatik dosyanın kendisi hariç; 10_elle.txt vb.)
            var mevcut = new HashSet<string>(StringComparer.Ordinal);
            if (Directory.Exists(paketCeviri))
                foreach (var f in Directory.GetFiles(paketCeviri, "*.txt", SearchOption.AllDirectories))
                {
                    if (string.Equals(Path.GetFullPath(f), Path.GetFullPath(cikti), StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (var k in OkuCiftler(f).Keys) mevcut.Add(k);
                }
            var oto = File.Exists(cikti) ? OkuCiftler(cikti) : new Dictionary<string, string>();
            var yapilacak = orijinaller.Distinct().Where(o => !mevcut.Contains(o) && Cevrilebilir(o)).ToList();
            Console.WriteLine($"{orijinaller.Count} metin, {orijinaller.Count - yapilacak.Count} zaten çevrili/çevrilmeyecek, {yapilacak.Count} makine çevirisine gidiyor.");

            var onbellekYolu = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(cikti)), "otomatik_onbellek.tsv");
            var onbellek = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
            var kaynaklar = new Dictionary<string, string>(StringComparer.Ordinal);
            if (File.Exists(onbellekYolu))
                foreach (var l in File.ReadAllLines(onbellekYolu, Encoding.UTF8))
                {
                    // biçim: ingilizce <TAB> türkçe [<TAB> kaynak]
                    var s = l.Split('\t');
                    if (s.Length < 2 || s[0].Length == 0) continue;
                    var en = Sozluk.Coz(s[0]);
                    onbellek[en] = Sozluk.Coz(s[1]);
                    kaynaklar[en] = s.Length > 2 ? s[2] : "";
                }
            // TY_MT_YENILE=1: elimizdekinden daha iyi bir kaynak varsa, daha zayıf kaynaktan gelmiş çevirileri yeniden çevir
            if (Environment.GetEnvironmentVariable("TY_MT_YENILE") == "1")
            {
                int enIyi = EnIyiKalite(), n = 0;
                foreach (var kv in kaynaklar) if (KaliteOf(kv.Value) < enIyi && onbellek.TryRemove(kv.Key, out _)) n++;
                Console.WriteLine($"  {n} çeviri daha iyi kaynakla yenilenecek.");
            }
            var ortak = OrtakUygula(onbellek);
            foreach (var k in ortak) kaynaklar[k] = "elle";   // ortak sözlük gözden geçirilmez
            var yazici = new StreamWriter(onbellekYolu, true, new UTF8Encoding(false)) { AutoFlush = true };
            int hata = 0;
            var sonuc = new ConcurrentDictionary<string, string>(oto, StringComparer.Ordinal);

            // 1) Çevrilecek benzersiz yazı parçaları (kodlar/etiketler hariç)
            var parcalar = new List<string>(); var gor = new HashSet<string>(StringComparer.Ordinal);
            foreach (var o in yapilacak)
                MetinCevir(o, p => { if (!onbellek.ContainsKey(p) && gor.Add(p)) parcalar.Add(p); return p; });
            Console.WriteLine($"{parcalar.Count} benzersiz yazı parçası çevrilecek ({onbellek.Count} önbellekte).");
            // kısa metinler (menü, düğme, başlık) en çok görülenlerdir: önce onlar çevrilsin
            // anlamsız parçaları (kod adları, kısaltmalar) ele: kelimelerinin çoğu gerçek İngilizce olmalı
            var sozcuk = IngilizceKelimeler();
            if (sozcuk.Count > 0)
            {
                int once = parcalar.Count;
                parcalar = parcalar.Where(p =>
                {
                    var kel = Regex.Matches(p, @"[A-Za-z]{2,}").Select(m => m.Value.ToLowerInvariant()).ToList();
                    if (kel.Count == 0) return false;
                    return kel.Count(k => sozcuk.Contains(k)) >= Math.Ceiling(kel.Count * 0.6);
                }).ToList();
                Console.WriteLine($"  {once - parcalar.Count} anlamsız parça atlandı, {parcalar.Count} kaldı.");
            }
            // önce kısa metinler (menü/düğme), ama dosyadaki sıralarıyla: aynı ekrandaki komşular aynı pakete düşer ve
            // yapay zekâ kaynakları belirsiz kelimeleri (PRIMARY, Act, Charge...) bu bağlamla doğru yorumlar
            parcalar = parcalar.Where(p => p.Length <= 40).Concat(parcalar.Where(p => p.Length > 40)).ToList();
            // TY_MT_SADECE_ONBELLEK=1: yeni istek yapma, eldeki önbellekle çıktıyı hemen yaz (yarım kalan çeviriyi kullanıma almak için)
            if (Environment.GetEnvironmentVariable("TY_MT_SADECE_ONBELLEK") == "1") { Console.WriteLine("  Yalnız önbellek kullanılıyor."); parcalar.Clear(); }

            // 2) Toplu çeviri: parçalar satır satır birleştirilip tek istekte gönderilir (istek sayısı ~30 kat azalır)
            int bitti = 0; var paket = new List<string>(); int uzunluk = 0;
            void Gonder()
            {
                if (paket.Count == 0) return;
                var (cevap, kaynak) = TopluCevir(paket);
                for (int i = 0; i < paket.Count; i++)
                {
                    var c = cevap?[i]; var k = kaynak;
                    if (string.IsNullOrWhiteSpace(c)) { try { (c, k) = ParcaCevir(paket[i]); } catch { Interlocked.Increment(ref hata); continue; } }
                    onbellek[paket[i]] = c;
                    yazici.WriteLine(Sozluk.Kac(paket[i]) + "\t" + Sozluk.Kac(c) + "\t" + k);
                }
                bitti += paket.Count; paket.Clear(); uzunluk = 0;
                Console.WriteLine($"  {bitti}/{parcalar.Count}");
            }
            // TY_MT_SURE_DK: en çok bu kadar dakika çevir, sonra eldekini yaz (kalan sonraki çalıştırmada / oyun içinde)
            var sure = System.Diagnostics.Stopwatch.StartNew();
            int sinirDk = int.TryParse(Environment.GetEnvironmentVariable("TY_MT_SURE_DK"), out var sdk) ? sdk : 0;
            foreach (var p in parcalar)
            {
                if (sinirDk > 0 && sure.Elapsed.TotalMinutes > sinirDk) { Console.WriteLine($"  Süre sınırı ({sinirDk} dk) doldu; kalanlar sonraki çalıştırmada çevrilecek."); paket.Clear(); break; }
                if (p.Contains('\n') || p.Length > 1500) { try { var (c, k) = ParcaCevir(p); onbellek[p] = c; yazici.WriteLine(Sozluk.Kac(p) + "\t" + Sozluk.Kac(c) + "\t" + k); } catch { hata++; } continue; }
                var ilk = IlkHazir();
                if (ilk == null) { Console.WriteLine("  Kullanılabilir çeviri kaynağı kalmadı; kalanlar sonraki çalıştırmada çevrilecek."); paket.Clear(); break; }
                if (paket.Count > 0 && (uzunluk + p.Length > ilk.PaketKarakter || paket.Count >= ilk.PaketSayi)) Gonder();
                paket.Add(p); uzunluk += p.Length + 1;
            }
            Gonder();

            // 2b) Gözden geçirme: kısa arayüz metinleri klasik çeviriden (DeepL/Google/yerel) geldiyse, bir yapay zekâ kaynağı
            // onları oyun adı ve komşu metinlerle birlikte kontrol edip yanlış anlam seçimlerini düzeltir.
            if (Environment.GetEnvironmentVariable("TY_MT_INCELEME") != "0" && Environment.GetEnvironmentVariable("TY_MT_SADECE_ONBELLEK") != "1")
            {
                var sirali = new List<string>(); var gor2 = new HashSet<string>(StringComparer.Ordinal);
                foreach (var o in yapilacak) MetinCevir(o, p => { if (gor2.Add(p)) sirali.Add(p); return p; });
                GozdenGecir(sirali, onbellek, kaynaklar, yazici, sozcuk, () => sinirDk > 0 && sure.Elapsed.TotalMinutes > sinirDk);
            }
            yazici.Dispose();

            // 3) Metinleri önbellekteki parçalardan birleştir
            foreach (var o in yapilacak)
            {
                bool tamam = true;
                var tr = MetinCevir(o, p => onbellek.TryGetValue(p, out var c) ? c : (tamam = false) ? p : p);
                if (tamam && tr != o) sonuc[o] = tr;
                else if (tamam) sonuc.TryRemove(o, out _);   // artık çevrilmeyecek (ör. marka adı): eski otomatik çeviriyi sil
            }
            OllamaKapat();
            var sb = new StringBuilder("// Makine çevirisi (otomatik). Elle yapılan çeviriler bunun üzerine yazar.\n");
            foreach (var o in orijinaller.Distinct()) if (sonuc.TryGetValue(o, out var t)) sb.Append(Sozluk.Kac(o)).Append('=').Append(Sozluk.Kac(t)).Append('\n');
            File.WriteAllText(cikti, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine($"{sonuc.Count} makine çevirisi -> {cikti}" + (hata > 0 ? $" ({hata} hata)" : ""));
            return hata > parcalar.Count / 2 && parcalar.Count > 0 ? 5 : 0;
        }

        static Dictionary<string, string> OkuCiftler(string yol)
        {
            var s = new Sozluk(); foreach (var l in File.ReadAllLines(yol, Encoding.UTF8)) s.SatirEkle(l);
            return s.Ciftler().ToDictionary(c => c.Item1, c => c.Item2, StringComparer.Ordinal);
        }

        /// <summary>İçinde çevrilecek doğal dil olan metin mi (sayı, tek harf, saf kod değil).</summary>
        public static bool Cevrilebilir(string s)
        {
            if (s.Contains('@')) return false;               // GameMaker @A@B@ alternatifleri: elle hizalanır
            var duz = Korunan.Replace(s, " ");
            return duz.Count(char.IsLetter) >= 2;
        }

        /// <summary>Metni korunan parçalardan böler, yalnız yazı parçalarını çevirip birleştirir.</summary>
        public static string MetinCevir(string s, Func<string, string> cevir)
        {
            if (s.IndexOf('<') >= 0) s = SatirIciBicimleriAt(s);
            var sb = new StringBuilder(); int i = 0;
            foreach (Match m in Korunan.Matches(s))
            {
                if (m.Index > i) sb.Append(YaziCevir(s[i..m.Index], cevir));
                sb.Append(m.Value); i = m.Index + m.Length;
            }
            if (i < s.Length) sb.Append(YaziCevir(s[i..], cevir));
            return sb.ToString();
        }

        static readonly Regex Bicim = new(@"<(/?)(color|b|i|u|s|size|mark|alpha)(=[^<>]{0,40})?>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex HerEtiket = new(@"<[^<>]{1,80}>", RegexOptions.Compiled);

        /// <summary>
        /// "Enemies <color=red>can hurt</color> other enemy types." gibi cümle ORTASINDAKİ biçim etiketleri cümleyi parçalara böler ve
        /// parça parça çeviri bozuk Türkçe verir. Böyle satırlarda iç etiketler atılır (renk vurgusu kaybolur, cümle doğru çevrilir);
        /// satırı baştan sona saran etiketler (<b>..</b>, <color=x>..</color>) korunur. Etiketleri satır içinde dengeli olmayan satırlara dokunulmaz.
        /// </summary>
        public static string SatirIciBicimleriAt(string s)
        {
            var satirlar = s.Split('\n'); bool degisti = false;
            for (int n = 0; n < satirlar.Length; n++)
            {
                var sat = satirlar[n];
                var hepsi = HerEtiket.Matches(sat);
                if (hepsi.Count == 0) continue;
                var bicimler = Bicim.Matches(sat);
                if (bicimler.Count != hepsi.Count) continue;            // <sprite>, <link> vb. varsa dokunma
                // dengeli mi
                var yigin = new Stack<string>(); bool dengeli = true;
                foreach (Match m in bicimler)
                {
                    var ad = m.Groups[2].Value.ToLowerInvariant();
                    if (m.Groups[1].Value == "") yigin.Push(ad);
                    else if (yigin.Count == 0 || yigin.Pop() != ad) { dengeli = false; break; }
                }
                if (!dengeli || yigin.Count > 0) continue;
                // harf içeren parça sayısı (etiketlerle bölünmüş)
                if (HerEtiket.Split(sat).Count(p => p.Any(char.IsLetter)) < 2) continue;
                // baştaki ve sondaki etiket dizileri; dıştan içe eşleşenler korunur
                var bas = new List<Match>(); var son = new List<Match>();
                int k = 0; foreach (Match m in bicimler) { if (m.Index == k) { bas.Add(m); k += m.Length; } else break; }
                int e = sat.Length; for (int j = bicimler.Count - 1; j >= 0; j--) { var m = bicimler[j]; if (m.Index + m.Length == e && m.Index >= k) { son.Insert(0, m); e = m.Index; } else break; }
                int esles = 0;
                while (esles < bas.Count && esles < son.Count && bas[esles].Groups[1].Value == "" && son[son.Count - 1 - esles].Groups[1].Value == "/" &&
                       string.Equals(bas[esles].Groups[2].Value, son[son.Count - 1 - esles].Groups[2].Value, StringComparison.OrdinalIgnoreCase)) esles++;
                int icBas = esles == 0 ? 0 : bas[esles - 1].Index + bas[esles - 1].Length;
                int icSon = esles == 0 ? sat.Length : son[son.Count - esles].Index;
                var ic = Regex.Replace(Bicim.Replace(sat[icBas..icSon], ""), "  +", " ");
                satirlar[n] = sat[..icBas] + ic + sat[icSon..];
                degisti = true;
            }
            return degisti ? string.Join("\n", satirlar) : s;
        }

        static string YaziCevir(string parca, Func<string, string> cevir)
        {
            if (parca.Count(char.IsLetter) < 2) return parca;
            // baştaki/sondaki boşluklar korunur (Google kırpar)
            int bas = parca.Length - parca.TrimStart().Length, son = parca.Length - parca.TrimEnd().Length;
            var ic = parca.Trim();
            // "--DIFFICULTY--", "[ PAUSED ]" gibi süslerle çeviriye gitmesin: süs korunur, çekirdek çevrilir (sözlükteki terimle eşleşsin)
            const string sus = " -=*~[]•·>:_|";
            int sb0 = 0, ss0 = ic.Length;
            while (sb0 < ss0 && sus.IndexOf(ic[sb0]) >= 0) sb0++;
            while (ss0 > sb0 && sus.IndexOf(ic[ss0 - 1]) >= 0) ss0--;
            if ((sb0 > 0 || ss0 < ic.Length) && ic[sb0..ss0].Count(char.IsLetter) >= 2)
            {
                bas += sb0; son += ic.Length - ss0; ic = ic[sb0..ss0];
            }
            var c = cevir(ic);
            // TÜMÜ BÜYÜK HARF kaynak → Türkçe kurallarla büyük harf
            if (ic.Any(char.IsLetter) && ic.Where(char.IsLetter).All(char.IsUpper))
                c = string.Equals(c, ic, StringComparison.OrdinalIgnoreCase) ? ic : c.ToUpper(new System.Globalization.CultureInfo("tr-TR"));
            return parca[..bas] + c + parca[(parca.Length - son)..];
        }

        /// <summary>Ortak arayüz sözlüğü (Ortak\arayuz.txt) makine çevirisinden önce gelir; BÜYÜK/küçük harfli biçimleri de eklenir.</summary>
        static HashSet<string> OrtakUygula(ConcurrentDictionary<string, string> onbellek)
        {
            var anahtarlar = new HashSet<string>(StringComparer.Ordinal);
            var yol = Environment.GetEnvironmentVariable("TY_ORTAK") ?? Path.Combine(AppContext.BaseDirectory, "Ortak");
            if (!Directory.Exists(yol)) return anahtarlar;
            var tr = new System.Globalization.CultureInfo("tr-TR");
            int n = 0;
            foreach (var (en, t) in Sozluk.Yukle(yol).Ciftler())
            {
                onbellek[en] = t;
                bool ayni = string.Equals(en, t, StringComparison.OrdinalIgnoreCase);   // marka adı (Discord=Discord): DİSCORD olmasın
                onbellek[en.ToUpperInvariant()] = ayni ? en.ToUpperInvariant() : t.ToUpper(tr);
                onbellek[en.ToLowerInvariant()] = ayni ? en.ToLowerInvariant() : t.ToLower(tr);
                anahtarlar.Add(en); anahtarlar.Add(en.ToUpperInvariant()); anahtarlar.Add(en.ToLowerInvariant());
                n++;
            }
            Console.WriteLine($"  Ortak arayüz sözlüğü: {n} terim.");
            return anahtarlar;
        }

        static HashSet<string> IngilizceKelimeler()
        {
            var h = new HashSet<string>(StringComparer.Ordinal);
            var yol = Environment.GetEnvironmentVariable("TY_KELIMELER") ?? AracYoneticisi.Kelimeler();
            if (File.Exists(yol)) foreach (var k in File.ReadLines(yol)) { var s = k.Trim(); if (s.Length >= 2) h.Add(s); }
            // listede olmayan ama oyunlarda sık geçen sözcükler
            foreach (var s in new[] { "ok", "ui", "fps", "hud", "fov", "vsync", "online", "offline", "login", "email", "url", "id" }) h.Add(s);
            return h;
        }

        // ===================== Çeviri kaynakları zinciri =====================
        // Kaynaklar ayarlardaki sırayla denenir (Claude → Gemini → DeepL → Groq → OpenRouter → Google → yerel model).
        // Sınıra/kotaya takılan kaynak bir süre atlanır, sıradaki kullanılır.
        /// <summary>false ise yerel model kullanılmaz (doku çevirisi gibi kalitenin önemli olduğu yerler).</summary>
        public static bool YerelModelKullan = true;
        static List<Cevirmen> _zincir;
        static readonly object _zincirKilit = new();
        static string _sonKaynak;

        static List<Cevirmen> Zincir()
        {
            lock (_zincirKilit)
            {
                if (_zincir != null) return _zincir;
                _zincir = CevirmenListesi.Kur(CeviriAyarlari.Yukle(), YerelModelKullan);
                Console.WriteLine("  Çeviri kaynakları (sırayla): " + string.Join(" → ", _zincir.Select(c => c.Ad)));
                return _zincir;
            }
        }

        static void KaynakBildir(Cevirmen c)
        {
            if (_sonKaynak == c.Ad) return;
            _sonKaynak = c.Ad; Console.WriteLine($"  Kullanılan kaynak: {c.Ad}");
        }

        /// <summary>Şu an kullanılabilecek ilk kaynak (paket boyu buna göre seçilir).</summary>
        static Cevirmen IlkHazir() => Zincir().FirstOrDefault(c => !c.Engelli);

        /// <summary>Kullanılabilir kaynakların en yüksek kalitesi (zayıf önbellek kayıtlarını yenileme kararı için).</summary>
        public static int EnIyiKalite() => Zincir().Where(c => !c.Engelli).Select(c => c.Kalite).DefaultIfEmpty(0).Max();

        /// <summary>
        /// Kısa metinlerin (≤4 kelime) klasik makine çevirilerini bir büyük dil modeline, dosya sırasıyla (komşular bağlam olsun)
        /// ve oyun adıyla birlikte gönderir; model doğru olanları aynen bırakır, yanlış anlamları düzeltir.
        /// Sonuç önbelleğe "inceleme-&lt;kaynak&gt;" koduyla yazılır; bir daha incelenmez.
        /// </summary>
        static void GozdenGecir(List<string> sirali, ConcurrentDictionary<string, string> onbellek, Dictionary<string, string> kaynaklar,
                                StreamWriter yazici, HashSet<string> sozcuk, Func<bool> sureDoldu)
        {
            var llm = Zincir().FirstOrDefault(c => c.Sohbetli && !c.Engelli);
            if (llm == null) return;
            bool Klasik(string k) => k is "deepl" or "google" or "ollama" or "" || k == null;
            var aday = sirali.Where(p =>
            {
                if (!onbellek.TryGetValue(p, out var tr) || tr == p) return false;
                kaynaklar.TryGetValue(p, out var k);
                if (!Klasik(k)) return false;
                if (p.Length > 40 || p.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length > 4) return false;
                if (sozcuk.Count > 0)
                {
                    var kel = Regex.Matches(p, @"[A-Za-z]{2,}").Select(m => m.Value.ToLowerInvariant()).ToList();
                    if (kel.Count == 0 || kel.Count(x => sozcuk.Contains(x)) < Math.Ceiling(kel.Count * 0.6)) return false;
                }
                return true;
            }).ToList();
            if (aday.Count == 0) return;
            Console.WriteLine($"  Gözden geçirme: {aday.Count} kısa metin {llm.Ad} ile bağlamında kontrol ediliyor...");
            string sistem =
                "You review English→Turkish machine translations of a video game's UI and short texts.\n" + Cevirmen.OyunBaglami +
                "Input: JSON array of {\"en\",\"tr\"} pairs in the order they appear in the game files (neighbors are from the same screen).\n" +
                "For each pair output the best Turkish text: keep \"tr\" unchanged if it is correct and natural; otherwise fix wrong word sense, " +
                "unnatural or overly literal wording, infinitives on buttons (use \"Çıkış\", not \"Çıkış yapmak\"), and casing (ALL CAPS stays ALL CAPS with Turkish İ/I). " +
                "Keep proper names, made-up words and brand names unchanged. Keep tags, placeholders and punctuation.\n" +
                "Reply with ONLY {\"t\": [...]} — exactly one Turkish string per input pair, same order.";
            int duzelen = 0, bekleme = 0;
            for (int i = 0; i < aday.Count; i += 50)
            {
                if (sureDoldu()) { Console.WriteLine("  Gözden geçirme süre sınırında durdu; kalanı sonraki çalıştırmada."); break; }
                var paket = aday.Skip(i).Take(50).ToList();
                var girdi = JsonSerializer.Serialize(paket.Select(p => new { en = p, tr = onbellek[p] }));
                string[] r;
                try { r = CevapOkuGenel(llm.Sor(sistem, girdi), paket.Count); }
                catch (Exception e)
                {
                    // ücretsiz katmanların dakikalık sınırı: biraz bekleyip aynı kaynakla yeniden dene
                    if (e is KotaHatasi && e.Message.StartsWith("429") && ++bekleme <= 4 && !sureDoldu())
                    {
                        Thread.Sleep(TimeSpan.FromSeconds(25));
                        i -= 50; continue;
                    }
                    bekleme = 0;
                    // sınıra takılan ya da hata veren kaynak atlanır, sıradaki yapay zekâ kaynağı denenir
                    llm.EngelSonu = DateTime.Now + (e is KotaHatasi k ? k.Sure : TimeSpan.FromMinutes(10));
                    Console.WriteLine($"  {llm.Ad}: {Kisa(e.Message.Split('\n')[0])}");
                    llm = Zincir().FirstOrDefault(c => c.Sohbetli && !c.Engelli);
                    if (llm == null) { Console.WriteLine("  Kullanılabilir yapay zekâ kaynağı kalmadı; gözden geçirme sonraki çalıştırmada sürer."); break; }
                    Console.WriteLine($"  Gözden geçirme {llm.Ad} ile sürüyor.");
                    i -= 50; continue;
                }
                bekleme = 0;
                if (r == null) continue;
                for (int j = 0; j < paket.Count; j++)
                {
                    var p = paket[j]; var yeni = r[j];
                    if (string.IsNullOrWhiteSpace(yeni)) continue;
                    if (yeni != onbellek[p]) duzelen++;
                    onbellek[p] = yeni;
                    var kod = "inceleme-" + llm.Kod;
                    kaynaklar[p] = kod;
                    yazici.WriteLine(Sozluk.Kac(p) + "\t" + Sozluk.Kac(yeni) + "\t" + kod);
                }
            }
            Console.WriteLine($"  Gözden geçirme bitti: {duzelen} çeviri düzeltildi.");
        }

        static string[] CevapOkuGenel(string metin, int n)
        {
            if (string.IsNullOrWhiteSpace(metin)) return null;
            var m = Regex.Match(metin, @"```(?:json)?\s*([\s\S]*?)```");
            if (m.Success) metin = m.Groups[1].Value;
            int a = metin.IndexOfAny(new[] { '{', '[' }); if (a > 0) metin = metin[a..];
            try
            {
                var d = System.Text.Json.Nodes.JsonNode.Parse(metin);
                var dizi = d as System.Text.Json.Nodes.JsonArray ?? (d as System.Text.Json.Nodes.JsonObject)?.Select(kv => kv.Value).OfType<System.Text.Json.Nodes.JsonArray>().FirstOrDefault();
                if (dizi == null || dizi.Count != n) return null;
                return dizi.Select(x => x?.GetValueKind() == JsonValueKind.String ? x.GetValue<string>() : null).ToArray();
            }
            catch { return null; }
        }

        public static int KaliteOf(string kod) => kod != null && kod.StartsWith("inceleme-") ? KaliteOf(kod[9..]) : kod switch
        {
            "claude" => 10, "gemini" => 9, "deepl" => 8, "groq" => 7, "openrouter" => 6, "google" => 5, "ollama" => 2, _ => 3,
        };

        /// <summary>Parçaları zincirdeki ilk çalışan kaynakla çevirir. (sonuçlar, kaynak kodu) ya da (null, null).</summary>
        static (string[] r, string kaynak) TopluCevir(List<string> parcalar)
        {
            for (int tur = 0; tur < 2; tur++)
            {
                foreach (var c in Zincir())
                {
                    if (c.Engelli) continue;
                    try
                    {
                        var r = c.Toplu(parcalar);
                        if (r != null && r.Count(x => !string.IsNullOrWhiteSpace(x)) >= Math.Max(1, parcalar.Count / 2)) { KaynakBildir(c); return (r, c.Kod); }
                    }
                    catch (KotaHatasi k)
                    {
                        c.EngelSonu = DateTime.Now + k.Sure;
                        Console.WriteLine($"  {c.Ad}: sınır/kota ({k.Message}); {(k.Sure.TotalHours >= 12 ? "bu çalıştırmada" : $"{(int)k.Sure.TotalMinutes} dk")} atlanıyor.");
                    }
                    catch (Exception e) { Console.WriteLine($"  {c.Ad}: hata ({Kisa(e.Message)})"); }
                }
                // hepsi geçici olarak engelliyse en erken açılanı bekle (en çok 2 dk), sonra bir kez daha dene
                var bekle = Zincir().Where(c => c.Engelli).Select(c => c.EngelSonu - DateTime.Now).Where(t => t < TimeSpan.FromHours(1)).DefaultIfEmpty(TimeSpan.Zero).Min();
                if (tur == 0 && bekle > TimeSpan.Zero && bekle <= TimeSpan.FromMinutes(2)) Thread.Sleep(bekle);
                else break;
            }
            return (null, null);
        }

        static string Kisa(string s) => s.Length > 160 ? s[..160] + "…" : s;

        /// <summary>Tek parça çeviri (sıradaki çalışan kaynakla). Doku aracı da bunu kullanır.</summary>
        public static string Cevir(string metin) => ParcaCevir(metin).r;

        static (string r, string kaynak) ParcaCevir(string metin)
        {
            var (r, k) = TopluCevir(new List<string> { metin });
            if (r == null || string.IsNullOrWhiteSpace(r[0])) throw new Exception("çeviri yapılamadı (kullanılabilir kaynak yok)");
            return (r[0], k);
        }

        public static void OllamaKapat() { if (_zincir != null) foreach (var c in _zincir) c.Kapat(); }

        /// <summary>Her kaynağı birkaç örnekle dener (Kurucu'daki "Kaynakları dene" düğmesi).</summary>
        public static int KaynaklariDene()
        {
            var ornek = new List<string> { "Play", "Quit to Main Menu", "Press any key to continue", "You found a rusty key.", "Discord" };
            var a = CeviriAyarlari.Yukle();
            int calisan = 0;
            foreach (var kod in a.Sira)
            {
                var b = CeviriAyarlari.Bilgi[kod];
                if (!a.Etkin(kod)) { Console.WriteLine($"- {b.Ad}: kapalı"); continue; }
                var c = CevirmenListesi.Kur(new CeviriAyarlari { Sira = new() { kod }, Kaynaklar = a.Kaynaklar }, true).FirstOrDefault();
                if (c == null) { Console.WriteLine($"- {b.Ad}: anahtar girilmemiş"); continue; }
                var sw = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var r = c.Toplu(ornek);
                    if (r == null) Console.WriteLine($"- {c.Ad}: yanıt okunamadı");
                    else { calisan++; Console.WriteLine($"✔ {c.Ad} ({sw.Elapsed.TotalSeconds:0.0} sn): " + string.Join(" | ", r.Select(x => x ?? "∅"))); }
                }
                catch (Exception e) { Console.WriteLine($"✖ {c.Ad}: {Kisa(e.Message)}"); }
                finally { c.Kapat(); }
            }
            Console.WriteLine($"{calisan} kaynak çalışıyor.");
            return calisan > 0 ? 0 : 1;
        }
    }
}
