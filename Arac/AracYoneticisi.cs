using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;

namespace TurkceYamaArac
{
    /// <summary>
    /// Harici açık kaynak araçlar yayın paketine konmaz; ilk gerektiğinde resmî sürüm sayfalarından indirilip
    /// &lt;veri&gt;\Araclar altına açılır. Hepsi serbest lisanslıdır (MIT / Apache / LGPL / Unlicense); lisans dosyaları arşivlerle gelir.
    /// </summary>
    public static class AracYoneticisi
    {
        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(20) };

        sealed record Tanim(string Klasor, string Exe, string Url, string Aciklama);

        static readonly Tanim[] Tanimlar =
        {
            new("AssetStudioCLI", "AssetStudioModCLI.exe",
                "https://github.com/aelurum/AssetStudioMod/releases/download/v0.20.0/AssetStudioModCLI_net10_win64.zip", "AssetStudioMod CLI (MIT) — Unity dokuları"),
            new("GDRE", "gdre_tools.exe",
                "https://github.com/GDRETools/gdsdecomp/releases/download/v2.7.4/GDRE_tools-v2.7.4-windows.zip", "GDRE Tools (MIT) — Godot paketleri"),
            new("repak", "repak.exe",
                "https://github.com/trumank/repak/releases/download/v0.2.3/repak_cli-x86_64-pc-windows-msvc.zip", "repak (MIT/Apache) — Unreal .pak"),
            new("retoc", "retoc.exe",
                "https://github.com/trumank/retoc/releases/download/v0.1.5/retoc_cli-x86_64-pc-windows-msvc.zip", "retoc (MIT) — Unreal IoStore"),
        };

        const string KelimeUrl = "https://raw.githubusercontent.com/dwyl/english-words/master/words_alpha.txt";
        const string BepInEx6Url = "https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip";
        const string XUnityUrl = "https://github.com/bbepis/XUnity.AutoTranslator/releases/download/v5.6.4/XUnity.AutoTranslator-BepInEx-IL2CPP-5.6.4.zip";
        const string TmpFontUrl = "https://github.com/bbepis/XUnity.AutoTranslator/releases/download/v5.6.4/TMP_Font_AssetBundles_2026-12-01.7z";
        const string SevenZrUrl = "https://www.7-zip.org/a/7zr.exe";

        /// <summary>Aracın exe yolunu verir; yoksa indirip kurar. ad: assetstudio, gdre, repak, retoc, kelimeler, unity-il2cpp.</summary>
        public static string Hazirla(string ad)
        {
            ad = ad.ToLowerInvariant();
            if (ad == "kelimeler") return Kelimeler();
            if (ad == "unity-il2cpp") return UnityIl2cpp();
            var t = Tanimlar.FirstOrDefault(x => x.Klasor.ToLowerInvariant().StartsWith(ad)) ?? throw new ArgumentException("Bilinmeyen araç: " + ad);
            var klasor = Path.Combine(Yollar.Araclar, t.Klasor);
            var exe = Path.Combine(klasor, t.Exe);
            if (File.Exists(exe)) return exe;
            Console.WriteLine($"{t.Aciklama} indiriliyor: {t.Url}");
            ZipAc(Indir(t.Url), klasor);
            // arşivin içindeki tek alt klasörü düzleştir
            if (!File.Exists(exe))
            {
                var bulunan = Directory.GetFiles(klasor, t.Exe, SearchOption.AllDirectories).FirstOrDefault();
                if (bulunan != null)
                {
                    var ic = Path.GetDirectoryName(bulunan);
                    foreach (var f in Directory.GetFileSystemEntries(ic))
                    {
                        var h = Path.Combine(klasor, Path.GetFileName(f));
                        if (Directory.Exists(f)) Directory.Move(f, h); else File.Move(f, h, true);
                    }
                }
            }
            if (!File.Exists(exe)) throw new Exception($"{t.Exe} arşivde bulunamadı.");
            return exe;
        }

        public static string Kelimeler()
        {
            var yol = Path.Combine(Yollar.Araclar, "ingilizce_kelimeler.txt");
            if (File.Exists(yol)) return yol;
            try
            {
                Console.WriteLine("İngilizce kelime listesi indiriliyor (dwyl/english-words, Unlicense)...");
                var gecici = Indir(KelimeUrl);
                File.Move(gecici, yol, true);
            }
            catch (Exception e) { Console.WriteLine("  Kelime listesi indirilemedi: " + e.Message); }
            return yol;
        }

        /// <summary>BepInEx 6 (IL2CPP) + XUnity.AutoTranslator + Türkçe karakterli TMP yedek fontu şablonu.</summary>
        static string UnityIl2cpp()
        {
            var k = Path.Combine(Yollar.Araclar, "UnityIL2CPP");
            if (File.Exists(Path.Combine(k, "winhttp.dll")) && Directory.Exists(Path.Combine(k, "BepInEx", "plugins", "XUnity.AutoTranslator"))) return k;
            Console.WriteLine("BepInEx 6 (IL2CPP, LGPL) indiriliyor...");
            ZipAc(Indir(BepInEx6Url), k);
            Console.WriteLine("XUnity.AutoTranslator (MIT) indiriliyor...");
            ZipAc(Indir(XUnityUrl), k);
            // ayarlar (Türkçe, dışarıya çeviri isteği yok) depodaki Sablonlar klasöründen
            var ayar = Path.Combine(Yollar.Kok, "Sablonlar", "UnityIL2CPP");
            if (Directory.Exists(ayar))
                foreach (var f in Directory.GetFiles(ayar, "*", SearchOption.AllDirectories))
                {
                    var h = Path.Combine(k, Path.GetRelativePath(ayar, f));
                    Directory.CreateDirectory(Path.GetDirectoryName(h)); File.Copy(f, h, true);
                }
            // TextMeshPro için Türkçe harfli yedek font (XUnity'nin yayınladığı font paketleri)
            try
            {
                var font = Path.Combine(k, "BepInEx", "arialuni_sdf_u2022");
                if (!File.Exists(font))
                {
                    Console.WriteLine("TextMeshPro yedek fontu indiriliyor...");
                    var yedi = Path.Combine(Yollar.Araclar, "7zr.exe");
                    if (!File.Exists(yedi)) File.Move(Indir(SevenZrUrl), yedi, true);
                    var arsiv = Indir(TmpFontUrl);
                    var cik = Path.Combine(Yollar.Calisma, "_font");
                    Directory.CreateDirectory(cik);
                    var p = Process.Start(new ProcessStartInfo(yedi, $"x -y -o\"{cik}\" \"{arsiv}\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
                    p.StandardOutput.ReadToEnd(); p.WaitForExit();
                    var f = Directory.GetFiles(cik, "arialuni_sdf_u2022*", SearchOption.AllDirectories).FirstOrDefault(x => Path.GetExtension(x) == "");
                    if (f != null) File.Copy(f, font, true);
                    Directory.Delete(cik, true); File.Delete(arsiv);
                }
            }
            catch (Exception e) { Console.WriteLine("  Yedek font alınamadı (Türkçe harfler TMP metinlerinde eksik çıkabilir): " + e.Message); }
            return k;
        }

        static string Indir(string url)
        {
            var gecici = Path.Combine(Path.GetTempPath(), "TurkceYama_" + Guid.NewGuid().ToString("N"));
            using (var r = Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
            {
                r.EnsureSuccessStatusCode();
                using var s = r.Content.ReadAsStream();
                using var f = File.Create(gecici);
                s.CopyTo(f);
            }
            return gecici;
        }

        static void ZipAc(string zip, string hedef)
        {
            Directory.CreateDirectory(hedef);
            ZipFile.ExtractToDirectory(zip, hedef, true);
            File.Delete(zip);
        }
    }
}
