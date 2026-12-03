using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace Kurucu
{
    /// <summary>
    /// Otomatik güncelleme: GitHub'daki son sürümü (releases/latest) denetler; yeniyse "TurkceYama-x.y.z.zip" paketini indirir,
    /// Kurucu kapanınca dosyaları yerine koyan küçük bir betik çalıştırır ve Kurucu'yu yeniden açar.
    /// Kullanıcı verisine (Oyunlar, Araclar, Calisma, Kurulu, Yedek, ayarlar) dokunulmaz.
    /// </summary>
    internal static class Guncelleyici
    {
        public const string Depo = "navicationa-bl/turkce-yama";
        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
        static readonly string[] Korunan = { "Oyunlar", "Araclar", "Calisma", "Kurulu", "Yedek" };

        public static Version Surum => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0);
        public static string SurumYazi => $"{Surum.Major}.{Surum.Minor}.{Surum.Build}";

        public sealed record Yeni(Version Surum, string Etiket, string Notlar, string ZipUrl);

        /// <summary>Daha yeni sürüm varsa bilgisini, yoksa null döner (ağ hatasında da null).</summary>
        public static async Task<Yeni> DenetleAsync()
        {
            try
            {
                using var istek = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{Depo}/releases/latest");
                istek.Headers.UserAgent.Add(new ProductInfoHeaderValue("TurkceYamaKurucu", SurumYazi));
                istek.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
                using var y = await Http.SendAsync(istek);
                if (!y.IsSuccessStatusCode) return null;
                using var d = JsonDocument.Parse(await y.Content.ReadAsStringAsync());
                var etiket = d.RootElement.GetProperty("tag_name").GetString() ?? "";
                if (!Version.TryParse(etiket.TrimStart('v', 'V'), out var v)) return null;
                if (v <= Surum) return null;
                string zip = null;
                foreach (var a in d.RootElement.GetProperty("assets").EnumerateArray())
                {
                    var ad = a.GetProperty("name").GetString() ?? "";
                    if (ad.StartsWith("TurkceYama-", StringComparison.OrdinalIgnoreCase) && ad.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        zip = a.GetProperty("browser_download_url").GetString();
                }
                if (zip == null) return null;
                var notlar = d.RootElement.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
                return new Yeni(v, etiket, notlar, zip);
            }
            catch { return null; }
        }

        /// <summary>İndirir, açar, güncelleme betiğini başlatır. true dönerse Kurucu hemen kapanmalı.</summary>
        public static async Task<bool> UygulaAsync(Yeni y, Action<string> yaz)
        {
            var kok = TurkceYamaArac.Yollar.Kok;
            // geliştirme düzeninde (kaynak klasörü) kendini güncellemez
            if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "Kur.ps1")))
            {
                yaz("Bu kopya kaynak koddan çalışıyor; otomatik güncelleme yalnız yayın paketinde yapılır.");
                return false;
            }
            var gecici = Path.Combine(Path.GetTempPath(), "TurkceYama_guncelleme_" + y.Surum);
            if (Directory.Exists(gecici)) Directory.Delete(gecici, true);
            Directory.CreateDirectory(gecici);
            var zip = Path.Combine(gecici, "paket.zip");
            yaz($"Güncelleme indiriliyor: {y.Etiket}...");
            using (var r = await Http.GetAsync(y.ZipUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                r.EnsureSuccessStatusCode();
                await using var s = await r.Content.ReadAsStreamAsync();
                await using var f = File.Create(zip);
                await s.CopyToAsync(f);
            }
            var acik = Path.Combine(gecici, "acik");
            ZipFile.ExtractToDirectory(zip, acik, true);
            // zip tek klasör içeriyorsa onun içini al
            var ic = Directory.GetFiles(acik, "TurkceYamaKurucu.exe", SearchOption.AllDirectories).FirstOrDefault();
            if (ic == null) { yaz("Güncelleme paketinde TurkceYamaKurucu.exe yok; iptal edildi."); return false; }
            var kaynak = Path.GetDirectoryName(ic);

            // Kurucu kapanınca kopyala ve yeniden başlat (robocopy: korunan veri klasörleri hariç)
            var betik = Path.Combine(gecici, "guncelle.ps1");
            var haric = string.Join(" ", Korunan.Select(k => $"'{k}'"));
            File.WriteAllText(betik,
                $"$ErrorActionPreference='SilentlyContinue'\n" +
                $"Wait-Process -Id {Environment.ProcessId} -Timeout 60\n" +
                $"Start-Sleep -Milliseconds 500\n" +
                $"robocopy '{kaynak}' '{kok}' /E /R:3 /W:1 /NFL /NDL /NJH /NJS /XD {haric} | Out-Null\n" +
                $"Start-Process '{Path.Combine(kok, "TurkceYamaKurucu.exe")}' -ArgumentList '--guncellendi'\n",
                new UTF8Encoding(true));
            Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{betik}\"")
            { UseShellExecute = false, CreateNoWindow = true });
            yaz("Güncelleme hazır; Kurucu yeniden başlatılıyor...");
            return true;
        }

        /// <summary>
        /// Oyunlara kurulmuş Unity Mono eklentisini paketteki yeni sürümle değiştirir (yalnız DLL; çeviriler kullanıcıda kalır).
        /// Oyun açıksa dosya kilitlidir, sonraki açılışta yeniden denenir.
        /// </summary>
        public static IEnumerable<string> EklentileriGuncelle(IEnumerable<Paket> paketler)
        {
            var yeni = Path.Combine(TurkceYamaArac.Yollar.Kok, "Eklenti", "TurkceYama.dll");
            if (!File.Exists(yeni)) yield break;
            var yeniOzet = Ozet(yeni);
            foreach (var p in paketler)
            {
                if (p.Motor != "unity-mono" || p.Konum == null) continue;
                var eski = Path.Combine(p.Konum, "BepInEx", "plugins", "TurkceYama", "TurkceYama.dll");
                if (!File.Exists(eski) || Ozet(eski) == yeniOzet) continue;
                string sonuc;
                try { File.Copy(yeni, eski, true); sonuc = $"{p.Ad}: oyundaki Türkçe Yama eklentisi güncellendi."; }
                catch { sonuc = $"{p.Ad}: eklenti güncellenemedi (oyun açık olabilir); sonraki açılışta denenecek."; }
                yield return sonuc;
            }
        }

        static string Ozet(string yol)
        {
            using var f = File.OpenRead(yol);
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(f));
        }
    }
}
