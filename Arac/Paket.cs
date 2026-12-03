using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TurkceYamaArac
{
    /// <summary>
    /// Oyuna özel çeviri paketi (Oyunlar\&lt;oyun&gt;\oyun.ini) kurulumu.
    /// Kurulan her dosya bir kayıt dosyasına yazılır; kaldırma tam olarak bunları siler, oyun dosyalarına hiç dokunulmaz.
    ///
    /// oyun.ini örneği:
    ///   [Oyun]   Ad=...  Motor=gamemaker|unreal|unity  Exe=ScarecrowRun.exe
    ///   [Metin]  Tur=csv  Kaynak=Kaynak\GameText.csv  Sutun=2  Hedef=%APPDATA%\X\GameText.csv  Sil=%APPDATA%\X\GameTextAll.csv
    ///   [Font]   Dosyalar=Font1.ttf,Font3.ttf  Hedef=%APPDATA%\X
    /// </summary>
    internal static class Paket
    {
        public static Dictionary<string, Dictionary<string, string>> IniOku(string yol)
        {
            var d = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> b = null;
            foreach (var s0 in File.ReadAllLines(yol, Encoding.UTF8))
            {
                var s = s0.Trim();
                if (s.Length == 0 || s.StartsWith(";") || s.StartsWith("//")) continue;
                if (s.StartsWith("[") && s.EndsWith("]")) { d[s.Substring(1, s.Length - 2)] = b = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); continue; }
                int e = s.IndexOf('='); if (e <= 0 || b == null) continue;
                b[s.Substring(0, e).Trim()] = s.Substring(e + 1).Trim();
            }
            return d;
        }

        static string Yol(string s) => Environment.ExpandEnvironmentVariables(s);
        static string KayitDosyasi(string paket)
        {
            var k = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TurkceYama", "kurulumlar");
            Directory.CreateDirectory(k);
            return Path.Combine(k, Path.GetFileName(paket.TrimEnd('\\')) + ".txt");
        }

        public static void Kur(string oyunKok, string paket)
        {
            var ini = IniOku(Path.Combine(paket, "oyun.ini"));
            var kurulan = new List<string>();
            var silinecek = new List<string>();
            Console.WriteLine($"Paket: {ini["Oyun"].GetValueOrDefault("Ad", Path.GetFileName(paket))}");

            if (ini.TryGetValue("Metin", out var m) && m.GetValueOrDefault("Tur") == "csv")
            {
                var c = MetinCsv.Oku(Path.Combine(paket, m["Kaynak"]));
                var soz = Sozluk.Yukle(Path.Combine(paket, "Ceviri"));
                var ham = new Dictionary<string, string>();
                var hamYol = Path.Combine(paket, "Ceviri", "ham_kayitlar.tsv");
                if (File.Exists(hamYol))
                    foreach (var l in File.ReadAllLines(hamYol, Encoding.UTF8))
                    { var p = l.Split('\t'); if (p.Length == 2 && !l.StartsWith("//")) ham[p[0]] = Sozluk.Coz(p[1]); }
                int alan = c.Kayitlar.GroupBy(k => k.Alanlar.Count).OrderByDescending(g => g.Count()).First().Key;
                var yeni = c.Yaz(int.Parse(m["Sutun"]), (k, d) => soz.Cevir(d), out int n, alan, ham);
                var hedef = Yol(m["Hedef"]);
                Directory.CreateDirectory(Path.GetDirectoryName(hedef));
                File.WriteAllText(hedef, yeni, new UTF8Encoding(false));
                kurulan.Add(hedef);
                Console.WriteLine($"  Metin: {n} alan Türkçe -> {hedef}");
                if (m.TryGetValue("Sil", out var sil))
                    foreach (var s in sil.Split(',').Select(x => Yol(x.Trim())))
                    {
                        if (File.Exists(s)) File.Delete(s);   // oyunun önceki çevirisinden ürettiği önbellek
                        silinecek.Add(s);                      // oyun tekrar üretecek; kaldırırken de silinmeli
                    }
            }

            if (ini.TryGetValue("Font", out var f))
            {
                var hedefK = Yol(f["Hedef"]);
                Directory.CreateDirectory(hedefK);
                foreach (var ad in f["Dosyalar"].Split(',').Select(x => x.Trim()))
                {
                    var kaynak = Path.Combine(oyunKok, ad);
                    if (!File.Exists(kaynak)) { Console.WriteLine($"  Font bulunamadı: {ad}"); continue; }
                    try
                    {
                        var fy = FontYama.Oku(kaynak);
                        if (fy.TurkceTamamla() == 0) { Console.WriteLine($"  {ad}: Türkçe harfler zaten tam"); continue; }
                        var h = Path.Combine(hedefK, ad);
                        fy.Yaz(h); kurulan.Add(h);
                        Console.WriteLine($"  {ad}: eksik Türkçe harfler eklendi -> {h}");
                    }
                    catch (Exception e) { Console.WriteLine($"  {ad}: {e.Message}"); }
                }
            }

            File.WriteAllLines(KayitDosyasi(paket), kurulan.Concat(silinecek).Distinct(), new UTF8Encoding(false));
            Console.WriteLine("Kurulum tamam. Oyun dosyalarının hiçbiri değiştirilmedi.");
        }

        public static void Kaldir(string paket)
        {
            var k = KayitDosyasi(paket);
            if (!File.Exists(k)) { Console.WriteLine("Bu paket kurulu görünmüyor."); return; }
            int n = 0;
            foreach (var s in File.ReadAllLines(k)) if (File.Exists(s)) { File.Delete(s); n++; }
            File.Delete(k);
            Console.WriteLine($"{n} dosya kaldırıldı; oyun orijinal haline döndü.");
        }
    }
}
