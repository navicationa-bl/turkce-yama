using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TurkceYamaArac
{
    /// <summary>
    /// Unreal Engine (4/5) adaptörü.
    /// Oyunun .pak/.utoc dosyalarına dokunmaz: çeviriler ayrı bir "TurkceYama_P.pak" (UE5'te +.utoc/.ucas) içine konur,
    /// Paks\~mods klasörüne kopyalanır. Motor _P ekli pak'ları orijinallerden sonra yükler ve aynı yoldaki .locres'i
    /// bizimkiyle değiştirir. Silindiğinde oyun birebir orijinal haline döner.
    /// Araçlar (açık kaynak): repak, retoc — github.com/trumank
    /// </summary>
    internal static class Unreal
    {
        public const string YamaAdi = "TurkceYama_P";

        public sealed class Oyun
        {
            public string Kok, PaksKlasoru, Proje;
            public List<string> Paklar = new List<string>();
            public bool IoStore;
            public string PakSurumu = "V11";
            public string TocSurumu, KonteynerSurumu;
            public string Aes;
        }

        public static Oyun Bul(string kok, string aes)
        {
            var o = new Oyun { Kok = Path.GetFullPath(kok), Aes = aes };
            foreach (var d in Directory.GetDirectories(o.Kok))
            {
                var p = Path.Combine(d, "Content", "Paks");
                if (Directory.Exists(p) && Directory.GetFiles(p, "*.pak").Any(f => !Path.GetFileName(f).StartsWith("TurkceYama")))
                { o.PaksKlasoru = p; o.Proje = Path.GetFileName(d); break; }
            }
            if (o.PaksKlasoru == null) throw new Exception("Content\\Paks klasörü bulunamadı; bu bir Unreal oyunu değil gibi görünüyor.");
            o.Paklar = Directory.GetFiles(o.PaksKlasoru, "*.pak", SearchOption.AllDirectories)
                .Where(f => !f.Contains(Path.DirectorySeparatorChar + "~mods" + Path.DirectorySeparatorChar) && !Path.GetFileName(f).StartsWith("TurkceYama")).ToList();
            var utoc = Directory.GetFiles(o.PaksKlasoru, "*.utoc").FirstOrDefault(f => !Path.GetFileName(f).StartsWith("global") && !Path.GetFileName(f).StartsWith("TurkceYama"));
            o.IoStore = utoc != null;
            var info = Calistir(Araclar.Repak, Aes(o) + $"info \"{o.Paklar[0]}\"");
            var m = Regex.Match(info, @"^version:\s*(\S+)", RegexOptions.Multiline);
            if (m.Success) o.PakSurumu = m.Groups[1].Value;
            if (o.IoStore)
            {
                var ti = Calistir(Araclar.Retoc, AesRetoc(o) + $"info \"{utoc}\"");
                var t = Regex.Match(ti, @"^\s*version:\s*(\S+)", RegexOptions.Multiline);
                var k = Regex.Match(ti, @"container_header_version:\s*Some\((\w+)\)");
                if (t.Success) o.TocSurumu = t.Groups[1].Value;
                if (k.Success) o.KonteynerSurumu = k.Groups[1].Value;
            }
            return o;
        }

        static string Aes(Oyun o) => string.IsNullOrEmpty(o.Aes) ? "" : $"-a {o.Aes} ";
        static string AesRetoc(Oyun o) => string.IsNullOrEmpty(o.Aes) ? "" : $"-a {o.Aes} ";

        /// <summary>Tüm pak'lardaki Localization klasörlerini çalışma klasörüne çıkarır. Dönüş: hedef adı -> (dil -> locres yolu)</summary>
        public static Dictionary<string, Dictionary<string, string>> LocresCikar(Oyun o, string calisma)
        {
            var hedefler = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            var cikis = Path.Combine(calisma, "orijinal");
            Directory.CreateDirectory(cikis);
            foreach (var pak in o.Paklar)
            {
                var liste = Calistir(Araclar.Repak, Aes(o) + $"list \"{pak}\"");
                var locresler = liste.Split('\n').Select(s => s.Trim()).Where(s => s.EndsWith(".locres", StringComparison.OrdinalIgnoreCase)).ToList();
                if (locresler.Count == 0) continue;
                foreach (var onek in locresler.Select(s => s.Substring(0, s.IndexOf("/Localization/", StringComparison.OrdinalIgnoreCase) + 14)).Distinct())
                    Calistir(Araclar.Repak, Aes(o) + $"unpack -q -f -o \"{cikis}\" -i \"{onek}\" \"{pak}\"");
            }
            if (!Directory.Exists(cikis)) return hedefler;
            foreach (var f in Directory.GetFiles(cikis, "*.locres", SearchOption.AllDirectories))
            {
                var dil = Path.GetFileName(Path.GetDirectoryName(f));
                var hedef = Path.GetRelativePath(cikis, Path.GetDirectoryName(Path.GetDirectoryName(f))).Replace('\\', '/');
                if (!hedefler.TryGetValue(hedef, out var d)) hedefler[hedef] = d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                d[dil] = f;
            }
            return hedefler;
        }

        /// <summary>Kaynak dili seçer: en > en-US > ilk bulunan.</summary>
        public static string KaynakDil(Dictionary<string, string> diller)
        {
            foreach (var d in new[] { "en", "en-US", "en-GB" }) if (diller.ContainsKey(d)) return d;
            return diller.Keys.Where(k => k != "tr").OrderBy(k => k).FirstOrDefault();
        }

        public static void Dok(string oyunKok, string cikti, string aes)
        {
            var o = Bul(oyunKok, aes);
            var cal = Path.Combine(Araclar.Calisma, "unreal_" + Guvenli(o.Proje));
            if (Directory.Exists(cal)) Directory.Delete(cal, true);
            var hedefler = LocresCikar(o, cal);
            Directory.CreateDirectory(cikti);
            Console.WriteLine($"Proje: {o.Proje}  pak: {o.PakSurumu}  IoStore: {o.IoStore} {o.TocSurumu}");
            foreach (var kv in hedefler)
            {
                var kd = KaynakDil(kv.Value);
                if (kd == null) continue;
                kv.Value.TryGetValue("tr", out var tr);
                var tsv = Path.Combine(cikti, Guvenli(kv.Key) + ".tsv");
                if (File.Exists(tsv)) { Console.WriteLine($"  {kv.Key}: {tsv} zaten var, üzerine yazılmadı (çeviriler korunur)"); continue; }
                Program.LocresDokYaz(kv.Value[kd], tsv, tr, kv.Key);
                Console.WriteLine($"  {kv.Key}: kaynak={kd}{(tr != null ? ", resmi Türkçe var" : "")}  diller: {string.Join(",", kv.Value.Keys)}");
            }
        }

        /// <summary>
        /// Çeviri TSV'lerinden yama pak'ını üretir ve oyuna kurar.
        /// Oyunda resmi "tr" varsa onun üzerine yazılır (oyun içi dil menüsünden Türkçe/İngilizce geçilebilir);
        /// yoksa kaynak dilin (genelde en) üzerine yazılır.
        /// </summary>
        public static void Kur(string oyunKok, string paket, string aes, bool sadeceUret)
        {
            var o = Bul(oyunKok, aes);
            var cal = Path.Combine(Araclar.Calisma, "unreal_" + Guvenli(o.Proje));
            if (Directory.Exists(cal)) Directory.Delete(cal, true);
            var hedefler = LocresCikar(o, cal);
            var sahne = Path.Combine(cal, "sahne", YamaAdi);
            var sozluk = Sozluk.Yukle(Path.Combine(paket, "Ceviri"));
            var dokum = Path.Combine(paket, "Dokum");
            Console.WriteLine($"Sözlük: {sozluk.Sayi} girdi");
            bool oyundaTrVar = hedefler.Values.Any(v => v.ContainsKey("tr"));
            int toplam = 0;
            foreach (var kv in hedefler)
            {
                var kd = KaynakDil(kv.Value);
                if (kd == null) continue;
                bool trVar = kv.Value.ContainsKey("tr");
                // Oyunun dil menüsünde Türkçe varsa "tr" klasörüne yazılır (oyun içinden İngilizceye geçilebilir),
                // yoksa kaynak dilin (en) yerine geçer.
                string hedefDil = oyundaTrVar ? "tr" : kd;
                string sablon = trVar ? kv.Value["tr"] : kv.Value[kd];
                var tsvYol = Path.Combine(paket, "Unreal", Guvenli(kv.Key) + ".tsv");
                var tsv = File.Exists(tsvYol) ? Tsv.Oku(tsvYol) : new Dictionary<string, string>();
                var l = Locres.Oku(sablon);
                var kaynakMetin = new Dictionary<string, string>();
                foreach (var g in Locres.Oku(kv.Value[kd]).Hepsi()) kaynakMetin[g.AdAlani + "\u0001" + g.Anahtar] = g.Metin;
                int n = 0;
                var eksik = new SortedSet<string>(StringComparer.Ordinal);
                foreach (var g in l.Hepsi())
                {
                    var k = g.AdAlani + "\u0001" + g.Anahtar;
                    kaynakMetin.TryGetValue(k, out var km);
                    string t = null;
                    if (tsv.TryGetValue(k, out var tt) && tt.Length > 0) t = tt;      // 1) anahtara özel çeviri
                    else if (km != null) t = sozluk.Cevir(km);                          // 2) ortak sözlük
                    if (t != null) { if (t != g.Metin) { g.Metin = t; n++; } }
                    else if (!trVar && km != null && km.Any(char.IsLetter)) eksik.Add(km); // 3) resmi Türkçe ya da orijinal kalır
                }
                if (eksik.Count > 0 && !kv.Key.StartsWith("Engine/", StringComparison.OrdinalIgnoreCase))
                {
                    Directory.CreateDirectory(dokum);
                    File.WriteAllLines(Path.Combine(dokum, "Cevrilmemis_" + Guvenli(kv.Key) + ".txt"), eksik.Select(e => Sozluk.Kac(e) + "="), new UTF8Encoding(false));
                }
                if (n == 0) continue;
                var cikis = Path.Combine(sahne, kv.Key.Replace('/', Path.DirectorySeparatorChar), hedefDil, Path.GetFileName(sablon));
                Directory.CreateDirectory(Path.GetDirectoryName(cikis));
                l.Yaz(cikis);
                Console.WriteLine($"  {kv.Key} -> {hedefDil}: {n} değişiklik{(eksik.Count > 0 ? $", {eksik.Count} çevrilmemiş" : "")}");
                toplam += n;
            }
            if (toplam == 0) throw new Exception("Uygulanacak çeviri bulunamadı (paket\\Ceviri\\*.txt sözlüğü boş ya da eşleşmiyor).");
            var kullanilmayan = sozluk.Anahtarlar.Where(k => !sozluk.Kullanilan.Contains(k)).ToList();
            if (kullanilmayan.Count > 0)
            {
                Console.WriteLine($"Uyarı: sözlükte oyunda karşılığı bulunamayan {kullanilmayan.Count} girdi var:");
                foreach (var k in kullanilmayan.Take(30)) Console.WriteLine("   " + Sozluk.Kac(k));
            }
            var ciktiKlasor = Path.Combine(cal, "cikti");
            Directory.CreateDirectory(ciktiKlasor);
            var pak = Path.Combine(ciktiKlasor, YamaAdi + ".pak");
            Calistir(Araclar.Repak, $"pack -q --version {o.PakSurumu} \"{sahne}\" \"{pak}\"");
            if (o.IoStore)
            {
                // UE5: .utoc'u olmayan pak yüklenmez; boş bir IoStore kabı eşliğinde verilir
                var ek = (o.TocSurumu != null ? $"--override-toc-version {o.TocSurumu} " : "") +
                         (o.KonteynerSurumu != null ? $"--override-container-header-version {o.KonteynerSurumu} " : "");
                Calistir(Araclar.Retoc, ek + $"to-zen --version UE5_6 \"{sahne}\" \"{Path.Combine(ciktiKlasor, YamaAdi + ".utoc")}\"");
            }
            Console.WriteLine($"Toplam {toplam} çeviri paketlendi: {ciktiKlasor}");
            if (sadeceUret) return;
            var mods = Path.Combine(o.PaksKlasoru, "~mods");
            Directory.CreateDirectory(mods);
            foreach (var f in Directory.GetFiles(ciktiKlasor)) File.Copy(f, Path.Combine(mods, Path.GetFileName(f)), true);
            Console.WriteLine($"Kuruldu: {mods}");
        }

        public static void Kaldir(string oyunKok)
        {
            var o = Bul(oyunKok, null);
            var mods = Path.Combine(o.PaksKlasoru, "~mods");
            int n = 0;
            if (Directory.Exists(mods))
            {
                foreach (var f in Directory.GetFiles(mods, YamaAdi + ".*")) { File.Delete(f); n++; }
                if (!Directory.EnumerateFileSystemEntries(mods).Any()) Directory.Delete(mods);
            }
            Console.WriteLine(n > 0 ? "Türkçe yama kaldırıldı; oyun orijinal haline döndü." : "Yama zaten kurulu değil.");
        }

        public static string Guvenli(string s) => string.Join("_", s.Split(Path.GetInvalidFileNameChars().Concat(new[] { '/' }).ToArray()));

        public static string Calistir(string exe, string arg)
        {
            var psi = new ProcessStartInfo(exe, arg)
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using var p = Process.Start(psi);
            var hataTask = p.StandardError.ReadToEndAsync();
            var cikti = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            var hata = hataTask.Result;
            if (p.ExitCode != 0) throw new Exception($"{Path.GetFileName(exe)} {arg}\n{hata}{cikti}");
            return cikti + hata;
        }
    }

    internal static class Araclar
    {
        /// <summary>Harici araçlar ilk gerektiğinde indirilir (AracYoneticisi).</summary>
        public static string Repak => AracYoneticisi.Hazirla("repak");
        public static string Retoc => AracYoneticisi.Hazirla("retoc");
        public static string Gdre => AracYoneticisi.Hazirla("gdre");
        public static string Calisma => Yollar.Calisma;
    }
}
