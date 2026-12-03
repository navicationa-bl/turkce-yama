using System;
using System.Collections;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TurkceYama
{
    [BepInPlugin(GUID, "Türkçe Yama", Surum)]
    public class Plugin : BaseUnityPlugin
    {
        public const string GUID = "tr.turkceyama";
        public const string Surum = "1.0.0";

        internal static Plugin I;
        internal static ManualLogSource Log;
        internal static bool Aktif = true;
        internal static YaziTipiModu YaziModu = YaziTipiModu.Otomatik;
        internal static string[] YedekYaziTipleri = { "Segoe UI", "Arial", "Tahoma" };
        internal static bool OtomatikCeviri;
        internal static string KaynakDil = "en";

        ConfigEntry<bool> _etkin;
        ConfigEntry<KeyboardShortcut> _gecis, _yenile, _dokuDok, _metinDok;
        ConfigEntry<float> _taramaAraligi;

        string _kok, _ceviriKlasoru, _dokuKlasoru, _dokumKlasoru;
        float _sonrakiTarama, _sonrakiDoku;

        void Awake()
        {
            I = this; Log = Logger;
            _kok = Path.GetDirectoryName(Info.Location);
            _ceviriKlasoru = Path.Combine(_kok, "Ceviri");
            _dokuKlasoru = Path.Combine(_kok, "Dokular");
            _dokumKlasoru = Path.Combine(_kok, "Dokum");
            Directory.CreateDirectory(_dokumKlasoru);

            _etkin = Config.Bind("Genel", "Etkin", true, "Oyun Türkçe başlasın mı? (Oyun içinde geçiş tuşuyla anında değiştirilebilir.)");
            _gecis = Config.Bind("Genel", "GecisTusu", new KeyboardShortcut(KeyCode.F10), "Türkçe / Orijinal arasında anında geçiş.");
            _yenile = Config.Bind("Genel", "YenidenYukleTusu", new KeyboardShortcut(KeyCode.F9), "Çeviri dosyalarını ve dokuları oyunu kapatmadan yeniden yükler.");
            var kaydet = Config.Bind("Genel", "CevrilmemisleriKaydet", true, "Ekranda görülen ama sözlükte olmayan metinleri Dokum\\Cevrilmemis.txt dosyasına yazar.");
            _taramaAraligi = Config.Bind("Genel", "TaramaAraligi", 3f, "Sahneye gömülü metinlerin kaç saniyede bir taranacağı (0 = kapalı).");
            var mod = Config.Bind("YaziTipi", "Mod", YaziTipiModu.Otomatik,
                "Otomatik: Oyunun yazı tipinde ş/ğ/ı yoksa yedek yazı tipi eklenir, olmazsa harf dönüştürülür.\n" +
                "HarfDonustur: Oyunun yazı tipine hiç dokunma, eksik harfleri benzeriyle yaz (ş→s).\nKapali: Hiçbir şey yapma.");
            var yedek = Config.Bind("YaziTipi", "YedekYaziTipleri", "Segoe UI,Arial,Tahoma", "TextMeshPro için eksik harflerde kullanılacak sistem yazı tipleri (sırayla denenir).");
            _dokuDok = Config.Bind("Doku", "DokumTusu", new KeyboardShortcut(KeyCode.F11), "Bellekteki arayüz dokularını Dokum\\Dokular klasörüne PNG olarak döker.");
            _metinDok = Config.Bind("Metin", "DokumTusu", new KeyboardShortcut(KeyCode.F11, KeyCode.LeftShift), "Tüm oyun metinlerini Dokum\\Metinler.tsv dosyasına döker.");
            var oto = Config.Bind("OtomatikCeviri", "Etkin", false, "Sözlükte olmayan metinleri internetten makine çevirisiyle doldur (sonuçlar Ceviri\\zz_otomatik.txt).");
            var dil = Config.Bind("OtomatikCeviri", "KaynakDil", "en", "Oyunun orijinal dili (en, ja, zh-CN, ru, ...).");

            Aktif = _etkin.Value;
            YaziModu = mod.Value;
            YedekYaziTipleri = yedek.Value.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
            OtomatikCeviri = oto.Value;
            KaynakDil = dil.Value;

            Ceviri.Yukle(_ceviriKlasoru);
            if (kaydet.Value) Ceviri.KayitAc(Path.Combine(_dokumKlasoru, "Cevrilmemis.txt"));
            OtomatikCevirici.Baslat(Path.Combine(_ceviriKlasoru, "zz_otomatik.txt"));
            Dokular.Baslat(_dokuKlasoru);
            KaynakAlanlariniYukle();

            var h = new Harmony(GUID);
            MetinKancalari.Uygula(h);

            CalistiriciKur();
            SceneManager.sceneLoaded += (s, m) => { if (_calistirici == null) CalistiriciKur(); KaynakCeviri.Uygula(); _sonrakiTarama = Time.realtimeSinceStartup + 0.5f; _sonrakiDoku = Time.realtimeSinceStartup + 0.5f; };
            Log.LogInfo($"Türkçe Yama {Surum} hazır. Durum: {(Aktif ? "Türkçe" : "Orijinal")} — {_gecis.Value} ile geçiş.");

            var test = Path.Combine(_kok, "ototest.txt");
            // Coroutine yerine Update ile sürülür: bazı oyunlar sahne geçişinde eklenti nesnesinin coroutine'lerini durduruyor
            if (File.Exists(test)) { _oto = OtoTest(File.ReadAllLines(test)); _otoZaman = 0; }
        }

        IEnumerator _oto;
        float _otoZaman;

        void OtoAdim()
        {
            if (_oto == null || Time.realtimeSinceStartup < _otoZaman) return;
            try
            {
                if (!_oto.MoveNext()) { _oto = null; return; }
                if (_oto.Current is float sn) _otoZaman = Time.realtimeSinceStartup + sn;
            }
            catch (Exception e) { Log.LogWarning("[OtoTest] " + e.Message); _oto = null; }
        }

        /// <summary>
        /// Bazı oyunlar (ör. ULTRAKILL) BepInEx'in yönetici nesnesini kapatıyor/yok ediyor; o zaman eklentinin Update'i hiç çalışmaz.
        /// Kendi gizli, sahneler arası kalıcı nesnemiz Update'i sürer (hangisi önce çalışırsa o kare için iş yapılır).
        /// </summary>
        sealed class Calistirici : MonoBehaviour
        {
            int _n;
            void Update()
            {
                _n++;
                // Unity'nin "==" işleci yok edilmiş eklenti nesnesini null sayar; yönetilen nesne hâlâ kullanılabilir
                try { if (!ReferenceEquals(I, null)) I.Guncelle(); } catch (Exception e) { if (_n < 5) Log.LogWarning("Güncelle hatası: " + e); }
            }
        }

        int _sonKare = -1;
        DateTime _ceviriZamani;
        GameObject _calistirici;

        /// <summary>Coroutine başlatmak için canlı bir MonoBehaviour (eklenti nesnesi oyun tarafından yok edilmiş olabilir).</summary>
        internal static MonoBehaviour Ev
        {
            get
            {
                if (I != null) return I;
                if (ReferenceEquals(I, null)) return null;
                if (I._calistirici == null) I.CalistiriciKur();
                return I._calistirici != null ? I._calistirici.GetComponent<Calistirici>() : null;
            }
        }

        void Update() => Guncelle();

        void CalistiriciKur()
        {
            if (_calistirici != null) return;
            try
            {
                _calistirici = new GameObject("TurkceYama_Calistirici") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(_calistirici);
                _calistirici.AddComponent<Calistirici>();
            }
            catch (Exception e) { Log.LogWarning("Çalıştırıcı kurulamadı: " + e.Message); }
        }

        internal void Guncelle()
        {
            if (Time.frameCount == _sonKare) return;
            _sonKare = Time.frameCount;
            if (_calistirici == null) CalistiriciKur();
            float now = Time.realtimeSinceStartup;
            OtoAdim();
            if (_gecis.Value.IsDown()) Gecis();
            if (_yenile.Value.IsDown()) YenidenYukle();
            if (_metinDok.Value.IsDown()) MetinDok();
            else if (_dokuDok.Value.IsDown()) DokuDok();

            if (_taramaAraligi.Value > 0 && now >= _sonrakiTarama)
            {
                _sonrakiTarama = now + _taramaAraligi.Value;
                MetinKancalari.Tara();
            }
            if (now >= _sonrakiDoku)
            {
                _sonrakiDoku = now + 10f;
                // Kurucu arka planda çeviriyi bitirip dosyaları güncellediyse oyunu kapatmadan yükle
                try
                {
                    var son = Directory.Exists(_ceviriKlasoru) ? Directory.GetFiles(_ceviriKlasoru, "*.txt").Where(f => !Path.GetFileName(f).StartsWith("zz_")).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty().Max() : default;
                    if (_ceviriZamani == default) _ceviriZamani = son;
                    else if (son > _ceviriZamani) { _ceviriZamani = son; Log.LogMessage("Çeviri dosyaları değişti, yeniden yükleniyor."); YenidenYukle(); }
                }
                catch { }
                KaynakCeviri.Uygula();
                Dokular.Uygula();
            }
        }

        internal void Gecis()
        {
            Aktif = !Aktif;
            if (!Aktif) { MetinKancalari.TextMeshleriGeriAl(); Dokular.GeriAl(); KaynakCeviri.GeriAl(); }
            else KaynakCeviri.Uygula();
            MetinKancalari.HepsiniYenile();
            if (Aktif) Dokular.Uygula();
            Log.LogMessage(Aktif ? "Türkçe açıldı." : "Orijinal dile dönüldü.");
        }

        internal void YenidenYukle()
        {
            KaynakCeviri.GeriAl();
            Ceviri.Yukle(_ceviriKlasoru);
            KaynakAlanlariniYukle();
            KaynakCeviri.Uygula();
            Yazitipi.Sifirla();
            Dokular.GeriAl();
            Dokular.Yenile();
            MetinKancalari.HepsiniYenile();
            Dokular.Uygula();
            Log.LogMessage("Çeviriler yeniden yüklendi.");
        }

        /// <summary>
        /// Oyuna özel "KaynakAlanlari.txt": bellekte çevrilecek, yalnızca görüntüleme amaçlı alan adları (satır başına bir tane).
        /// </summary>
        void KaynakAlanlariniYukle()
        {
            var yol = Path.Combine(_kok, "KaynakAlanlari.txt");
            var liste = File.Exists(yol)
                ? string.Join(",", File.ReadAllLines(yol).Select(x => x.Trim()).Where(x => x.Length > 0 && !x.StartsWith("//")).ToArray())
                : "";
            KaynakCeviri.Ayarla(liste);
        }

        void MetinDok()
        {
            int n = MetinDokumu.Dok(Path.Combine(_dokumKlasoru, "Metinler.tsv"), true);
            Log.LogMessage($"{n} metin Dokum\\Metinler.tsv dosyasına yazıldı.");
        }

        void DokuDok()
        {
            int n = Dokular.Dok(Path.Combine(_dokumKlasoru, "Dokular"), true);
            Log.LogMessage($"{n} doku Dokum\\Dokular klasörüne yazıldı.");
        }

        /// <summary>Geliştirme/deneme için: ototest.txt içindeki komutları sırayla çalıştırır.</summary>
        IEnumerator OtoTest(string[] satirlar)
        {
            foreach (var ham in satirlar)
            {
                var s = ham.Trim();
                if (s.Length == 0 || s.StartsWith("#")) continue;
                var p = s.Split(new[] { ' ' }, 2);
                var arg = p.Length > 1 ? p[1] : "";
                Log.LogInfo("[OtoTest] " + s);
                switch (p[0])
                {
                    case "bekle": yield return float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture); break;
                    case "ekran": ScreenCapture.CaptureScreenshot(Path.Combine(_dokumKlasoru, arg + ".png")); yield return null; yield return null; break;
                    case "gecis": Gecis(); yield return null; break;
                    case "metindok": MetinDok(); break;
                    case "dokudok": DokuDok(); break;
                    case "yenile": YenidenYukle(); break;
                    case "cagir": TestCagir(arg); yield return null; break;
                    case "tikla": TestTikla(arg); yield return null; break;
                    case "bul": TestBul(arg); break;
                    case "deger": TestDeger(arg); break;
                    case "cagirf": TestCagirAlanla(arg); yield return null; break;
                    case "ayarla": TestAyarla(arg); yield return null; break;
                    case "tmplist": if (TmpYardimci.Var) TmpYardimci.Listele(); break;
                    case "tmpyaz": if (TmpYardimci.Var) TmpYardimci.Yaz(arg); yield return null; break;
                    case "cikis": Application.Quit(); yield break;
                }
            }
        }

        /// <summary>Üzerindeki (orijinal) yazı ya da nesne adı verilen metni içeren ilk etkin butona tıklar.</summary>
        void TestTikla(string arg)
        {
            foreach (var b in FindObjectsOfType<UnityEngine.UI.Button>())
            {
                if (!b.isActiveAndEnabled || !b.interactable) continue;
                bool eslesti = b.name.IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!eslesti)
                    foreach (var t in b.GetComponentsInChildren<Component>())
                    {
                        if (!(t is UnityEngine.UI.Text) && !(TmpYardimci.Var && TmpYardimci.TmpMi(t))) continue;
                        var yazi = t.GetType().GetProperty("text")?.GetValue(t, null) as string;
                        if (yazi != null && yazi.IndexOf(arg, StringComparison.OrdinalIgnoreCase) >= 0) { eslesti = true; break; }
                    }
                if (!eslesti) continue;
                Log.LogInfo($"[OtoTest] tıklandı: {b.name}");
                b.onClick.Invoke();
                return;
            }
            Log.LogWarning("[OtoTest] buton bulunamadı: " + arg);
        }

        /// <summary>"Tip.Metot alanAdi [sıra]" — Tip'in (alanı dolu) bir örneğinde, kendi alanını argüman vererek metodu çağırır.</summary>
        void TestCagirAlanla(string arg)
        {
            try
            {
                var p = arg.Split(' ');
                int nokta = p[0].LastIndexOf('.');
                var tip = AccessTools.TypeByName(p[0].Substring(0, nokta));
                var m = AccessTools.Method(tip, p[0].Substring(nokta + 1));
                var f = AccessTools.Field(tip, p[1]);
                int sira = p.Length > 2 ? int.Parse(p[2]) : 0;
                var adaylar = FindObjectsOfType(tip, false).Where(o => f.GetValue(o) as UnityEngine.Object != null).ToArray();
                if (adaylar.Length == 0) { Log.LogWarning("[OtoTest] uygun örnek yok: " + arg); return; }
                var hedef = adaylar[Math.Min(sira, adaylar.Length - 1)];
                Log.LogInfo($"[OtoTest] {hedef.name}.{m.Name}({f.GetValue(hedef)})");
                m.Invoke(hedef, new[] { f.GetValue(hedef) });
            }
            catch (Exception e) { Log.LogWarning("[OtoTest] cagirf hatası: " + e); }
        }

        /// <summary>"Tip.alan.altalan deger" — Tip'in ilk örneğinde iç içe alanı ayarlar.</summary>
        void TestAyarla(string arg)
        {
            try
            {
                var p = arg.Split(new[] { ' ' }, 2);
                var yol = p[0].Split('.');
                var tip = AccessTools.TypeByName(yol[0]);
                object o = FindObjectsOfType(tip, true).FirstOrDefault();
                for (int i = 1; i < yol.Length - 1; i++) o = Traverse.Create(o).Field(yol[i]).GetValue();
                var t = Traverse.Create(o).Field(yol[yol.Length - 1]);
                if (!t.FieldExists()) t = Traverse.Create(o).Property(yol[yol.Length - 1]);
                t.SetValue(Convert.ChangeType(p[1], t.GetValueType(), System.Globalization.CultureInfo.InvariantCulture));
            }
            catch (Exception e) { Log.LogWarning("[OtoTest] ayarla hatası: " + e); }
        }

        /// <summary>"Tip nesneAdıParçası alan[0].alt[1]._x" — bellekteki varlıkların alan değerini yazar.</summary>
        void TestDeger(string arg)
        {
            try
            {
                var p = arg.Split(' ');
                var tip = AccessTools.TypeByName(p[0]);
                foreach (var o in Resources.FindObjectsOfTypeAll(tip))
                {
                    if (o.name.IndexOf(p[1], StringComparison.OrdinalIgnoreCase) < 0) continue;
                    object v = o;
                    foreach (var parca in p[2].Split('.'))
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(parca, @"^(\w+)(?:\[(\d+)\])?$");
                        v = Traverse.Create(v).Field(m.Groups[1].Value).GetValue();
                        if (m.Groups[2].Success) v = ((System.Collections.IList)v)[int.Parse(m.Groups[2].Value)];
                    }
                    Log.LogInfo($"[Deger] {o.name} (id {o.GetInstanceID()}): {v}");
                }
            }
            catch (Exception e) { Log.LogWarning("[OtoTest] deger hatası: " + e.Message); }
        }

        void TestBul(string arg)
        {
            var f = AccessTools.Field(typeof(UnityEngine.UI.Text), "m_Text");
            foreach (var t in Resources.FindObjectsOfTypeAll<UnityEngine.UI.Text>())
            {
                var ham = (string)f.GetValue(t);
                if (ham == null || (ham.IndexOf(arg, StringComparison.OrdinalIgnoreCase) < 0 && (t.text ?? "").IndexOf(arg, StringComparison.OrdinalIgnoreCase) < 0)) continue;
                Log.LogInfo($"[Bul] {t.name} aktif={t.isActiveAndEnabled} sahne={t.gameObject.scene.name} ham='{ham}' text='{t.text}' tip={t.GetType().FullName}");
            }
        }

        /// <summary>"Tip.Metot" ya da "Tip.Metot arg" — sahnede bulunan ilk örnek üzerinde (veya statik) çağırır.</summary>
        void TestCagir(string arg)
        {
            try
            {
                var parca = arg.Split(new[] { ' ' }, 2);
                int nokta = parca[0].LastIndexOf('.');
                var tip = AccessTools.TypeByName(parca[0].Substring(0, nokta));
                var m = AccessTools.Method(tip, parca[0].Substring(nokta + 1));
                object hedef = m.IsStatic ? null : FindObjectsOfType(tip, true).FirstOrDefault();
                var prm = m.GetParameters();
                object[] args = prm.Length == 0 ? null : new object[] { Convert.ChangeType(parca.Length > 1 ? parca[1] : null, prm[0].ParameterType) };
                m.Invoke(hedef, args);
            }
            catch (Exception e) { Log.LogWarning("[OtoTest] çağrı hatası: " + e); }
        }
    }
}
