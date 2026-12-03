using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace GmArac
{
    /// <summary>
    /// GameMaker VM (data.win) oyunları için geri alınabilir kurulum. İki yöntem:
    ///  1) Kopya (varsayılan): oyun klasörüne hiçbir şey yazılmaz. Türkçe data.win kopyası paketin belirttiği yere
    ///     yazılır; oyun "-game &lt;kopya&gt;" parametreli masaüstü kısayoluyla açılır.
    ///  2) Yerinde (--yerinde ya da oyun.ini [Veri] Yerinde=1): orijinal data.win D:\TurkceYama\Yedek altına yedeklenir
    ///     ve oyunun data.win'i Türkçesiyle değiştirilir; oyun Steam'den doğrudan Türkçe açılır. Kaldırınca yedek geri konur.
    /// Kaynak olarak her zaman ORİJİNAL data.win kullanılır (yedek varsa yedek). Oyun klasöründeki data.win zaten
    /// değiştirilmişse kurulum durur ve Steam'den dosya doğrulaması istenir.
    /// Kurulan her şey paket\kurulum.kayit dosyasına yazılır.
    ///
    /// oyun.ini:
    ///   [Oyun]  Ad=...  Exe=Heartbound.exe  Veri=data.win
    ///   [Veri]  Desen=_ENUS  Cikti=D:\TurkceYama\Kurulu\Heartbound\data_tr.win  Kisayol=Heartbound (Türkçe)  Yerinde=0
    /// </summary>
    internal static class Kurulum
    {
        static Dictionary<string, Dictionary<string, string>> Ini(string yol)
        {
            var r = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> b = null;
            foreach (var ham in File.ReadAllLines(yol, Encoding.UTF8))
            {
                var s = ham.Trim();
                if (s.Length == 0 || s[0] == ';') continue;
                if (s[0] == '[') { b = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); r[s.Trim('[', ']')] = b; continue; }
                int i = s.IndexOf('=');
                if (i > 0 && b != null) b[s[..i].Trim()] = Environment.ExpandEnvironmentVariables(s[(i + 1)..].Trim());
            }
            return r;
        }

        static string KayitYolu(string paket) => Path.Combine(paket, "kurulum.kayit");
        static string Ozet(string f) { using var s = File.OpenRead(f); return Convert.ToHexString(SHA256.HashData(s)); }

        public static int Kur(string oyunKok, string paket, bool? yerindeIstek = null)
        {
            var ini = Ini(Path.Combine(paket, "oyun.ini"));
            var oyun = ini["Oyun"]; var v = ini["Veri"];
            string exe = Path.Combine(oyunKok, oyun["Exe"]);
            string veri = Path.Combine(oyunKok, oyun.TryGetValue("Veri", out var vv) ? vv : "data.win");
            if (!File.Exists(exe) || !File.Exists(veri)) { Console.Error.WriteLine($"Oyun bulunamadı: {exe}"); return 3; }
            bool yerinde = yerindeIstek ?? (v.TryGetValue("Yerinde", out var y) && y == "1");
            if (v.TryGetValue("SembolKodlari", out var sk)) Program.SembolKodlari = sk.Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);

            // Önceki kurulum varsa önce geri al (yerinde kurulumda orijinal geri gelir)
            if (File.Exists(KayitYolu(paket))) Kaldir(paket);

            string yedekK = Path.Combine(TurkceYamaArac.Yollar.Yedek, Kurulu.Guvenli(oyun["Ad"]));
            string yedek = Path.Combine(yedekK, Path.GetFileName(veri));
            string ozetDosya = Path.Combine(paket, "orijinal_veri.sha256");
            string kaynak = veri;
            if (File.Exists(yedek) && File.Exists(ozetDosya) && Ozet(yedek) == File.ReadAllText(ozetDosya).Trim()) kaynak = yedek;

            string cikti = v["Cikti"];
            Directory.CreateDirectory(Path.GetDirectoryName(cikti));
            var kurulan = new List<string>();
            Console.WriteLine($"{oyun["Ad"]}: Türkçe veri hazırlanıyor (kaynak: {kaynak})...");
            string gecici = cikti + ".yaziliyor";
            var (n, eksik) = Program.YamaCalistir(kaynak, Path.Combine(paket, "Ceviri"), v["Desen"], gecici);
            if (n > 0 && n < (n + eksik) * 0.05)   // sözlük var ama neredeyse hiç İngilizce metin eşleşmiyor: kaynak zaten değiştirilmiş
            {
                File.Delete(gecici);
                Console.Error.WriteLine($"HATA: Kaynak data.win orijinal değil (yalnızca {n}/{n + eksik} metin İngilizce bulundu).\n" +
                    "Oyun klasöründeki data.win daha önce değiştirilmiş görünüyor. Steam'de oyuna sağ tık > Özellikler >\n" +
                    "Yüklü Dosyalar > \"Oyun dosyalarının bütünlüğünü doğrula\" ile orijinali geri yükleyip tekrar dene.");
                return 4;
            }
            if (!File.Exists(ozetDosya) || kaynak == veri) File.WriteAllText(ozetDosya, Ozet(kaynak));
            File.Move(gecici, cikti, true);
            kurulan.Add(cikti);

            if (yerinde)
            {
                Directory.CreateDirectory(yedekK);
                if (kaynak == veri) File.Copy(veri, yedek, true);   // orijinalin yedeği
                File.Copy(cikti, veri, true);
                kurulan.Add($"YERINDE|{veri}|{yedek}");
                Console.WriteLine($"  Yerinde kuruldu: {veri} (orijinal yedeği: {yedek})");
            }
            else if (v.TryGetValue("Kisayol", out var ad) && ad.Length > 0)
            {
                string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ad + ".lnk");
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic k = sh.CreateShortcut(lnk);
                k.TargetPath = exe; k.Arguments = $"-game \"{cikti}\""; k.WorkingDirectory = oyunKok; k.IconLocation = exe + ",0";
                k.Description = oyun["Ad"] + " — Türkçe yama (orijinal dosyalar değiştirilmedi)"; k.Save();
                kurulan.Add(lnk);
                Console.WriteLine($"  Kısayol: {lnk}");
            }
            File.WriteAllLines(KayitYolu(paket), kurulan, new UTF8Encoding(false));
            Console.WriteLine(yerinde ? "Kuruldu. Oyun Steam'den doğrudan Türkçe açılır." :
                $"Kuruldu. Masaüstündeki kısayolu kullan (Steam başlatma seçeneği: -game \"{cikti}\").");
            return 0;
        }

        public static int Kaldir(string paket)
        {
            var kayit = KayitYolu(paket);
            if (!File.Exists(kayit)) { Console.WriteLine("Kurulu değil."); return 0; }
            foreach (var f in File.ReadAllLines(kayit).Where(x => x.Length > 0))
            {
                if (f.StartsWith("YERINDE|"))
                {
                    var p = f.Split('|');
                    if (File.Exists(p[2])) { File.Copy(p[2], p[1], true); Console.WriteLine($"  Orijinal geri yüklendi: {p[1]}"); }
                    else Console.WriteLine($"  UYARI: yedek yok ({p[2]}); Steam'den dosya doğrulaması yapın.");
                }
                else if (File.Exists(f)) { File.Delete(f); Console.WriteLine($"  Silindi: {f}"); }
            }
            File.Delete(kayit);
            Console.WriteLine("Kaldırıldı; oyun orijinal hâliyle açılır.");
            return 0;
        }
    }

    internal static class Kurulu
    {
        public static string Guvenli(string s) => string.Join("_", s.Split(Path.GetInvalidFileNameChars()));
    }
}
