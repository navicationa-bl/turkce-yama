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
    /// Godot (3.x / 4.x) oyunları için geri alınabilir Türkçe yama. Açık kaynak GDRE Tools kullanılır.
    ///
    /// Yöntem: oyunun .pck dosyasına DOKUNULMAZ. Yamalı bir kopya üretilir (orijinal içerik + eklenen dosyalar):
    ///   res://tr_yama/tr.po     sözlükteki tüm "English=Türkçe" çiftleri (Godot tr() bunlarla Türkçeleştirir;
    ///                           Label/Button metinleri Godot'da otomatik tr()'den geçer, .po'su olmayan oyunlarda da çalışır)
    ///   res://override.cfg      proje ayarlarına tr.po'yu ve "tr" dilini ekler (Godot bunu project.binary'den sonra okur)
    ///   fontlar                 Türkçe harfi eksik TrueType fontlar aynı yolla, harfleri eklenmiş hâliyle
    ///   .tres/.tscn             CFF gibi düzenlenemeyen fontlara (Godot 3 DynamicFont) Türkçe destekli yedek font bağlanır
    /// Oyun "--main-pack &lt;kopya&gt;" ile açan masaüstü kısayoluyla başlatılır. Kaldırma: kopya + kısayol silinir.
    ///
    /// oyun.ini:
    ///   [Oyun]  Ad=...  Exe=oyun.exe  Pck=oyun.pck (exe'ye gömülüyse exe adı)
    ///   [Godot] Calisma=D:\TurkceYama\Calisma\Oyun   Cikti=D:\TurkceYama\Kurulu\Oyun\oyun_tr.pck   Kisayol=Oyun (Türkçe)
    /// </summary>
    public static class Godot
    {
        public static string Gdre => Environment.GetEnvironmentVariable("TY_GDRE") ?? AracYoneticisi.Hazirla("gdre");
        // Godot 3, yamayla pck'ye eklenen YENİ bir klasördeki dosyayı göremiyor: tr.po mevcut .po klasörüne, yoksa köke konur.
        static string TrPo = "res://tr_yama.po";
        static void TrPoBelirle(string proje)
        {
            var po = Directory.GetFiles(proje, "*.po", SearchOption.AllDirectories).FirstOrDefault(p => !Path.GetRelativePath(proje, p).Replace('\\', '/').StartsWith("addons/"));
            TrPo = po == null ? "res://tr_yama.po" : "res://" + Path.GetRelativePath(proje, Path.Combine(Path.GetDirectoryName(po), "tr.po")).Replace('\\', '/');
        }
        const string TurkceHarfler = "çÇğĞıİöÖşŞüÜ";

        static string Calistir(params string[] args)
        {
            var psi = new ProcessStartInfo(Gdre) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8 };
            psi.ArgumentList.Add("--headless");
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            var err = p.StandardError.ReadToEndAsync();
            string o = p.StandardOutput.ReadToEnd(); p.WaitForExit();
            if (p.ExitCode != 0) throw new Exception($"GDRE hata ({p.ExitCode}): {o}\n{err.Result}");
            return o;
        }

        static string ResYol(string proje, string res) => Path.Combine(proje, res.Substring("res://".Length).Replace('/', Path.DirectorySeparatorChar));

        /// <summary>Projeyi (bir kez) çalışma klasörüne çıkarır; proje klasörünü döndürür.</summary>
        static string Proje(string pck, string calisma)
        {
            string proje = Path.Combine(calisma, "proje");
            if (!File.Exists(Path.Combine(proje, "project.godot")))
            {
                Console.WriteLine("  Godot projesi çıkarılıyor (GDRE)...");
                Calistir("--recover=" + pck, "--output=" + proje);
            }
            return proje;
        }

        // ---------------- PO ----------------
        static string PoAc(string s) => s.Replace("\\n", "\n").Replace("\\t", "\t").Replace("\\\"", "\"").Replace("\\\\", "\\");
        static string PoKac(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\t", "\\t").Replace("\r", "");

        /// <summary>.po dosyasındaki (msgid, msgstr) çiftleri (çok satırlı biçim destekli).</summary>
        public static List<(string id, string str)> PoOku(string yol)
        {
            var r = new List<(string, string)>();
            string alan = null; var id = new StringBuilder(); var str = new StringBuilder(); bool var = false;
            void Bitir() { if (var) r.Add((id.ToString(), str.ToString())); id.Clear(); str.Clear(); var = false; alan = null; }
            foreach (var ham in File.ReadAllLines(yol, Encoding.UTF8))
            {
                var s = ham.Trim();
                if (s.StartsWith("msgid ")) { Bitir(); alan = "id"; var = true; id.Append(PoAc(Tirnak(s.Substring(6)))); }
                else if (s.StartsWith("msgstr ")) { alan = "str"; str.Append(PoAc(Tirnak(s.Substring(7)))); }
                else if (s.StartsWith("\"") && alan != null) (alan == "id" ? id : str).Append(PoAc(Tirnak(s)));
                else if (s.StartsWith("msgctxt") || s.StartsWith("msgid_plural") || s.StartsWith("msgstr[")) alan = null;
            }
            Bitir();
            return r;
        }
        static string Tirnak(string s) { s = s.Trim(); return s.Length >= 2 && s[0] == '"' && s[^1] == '"' ? s[1..^1] : s; }

        // ---------------- dök ----------------
        /// <summary>godot-dok &lt;pck/exe&gt; &lt;çalışma klasörü&gt;: çevrilecek İngilizce metinlerin şablonunu yazar.</summary>
        public static void Dok(string pck, string calisma)
        {
            Directory.CreateDirectory(calisma);
            string proje = Proje(pck, calisma);
            var metinler = new List<(string kaynak, string metin)>();
            var gor = new HashSet<string>();
            void Ekle(string k, string m) { if (m.Any(char.IsLetter) && gor.Add(m)) metinler.Add((k, m)); }

            // 1) Oyunun kendi .po dosyaları: İngilizce (ya da kaynak) msgid'ler
            var polar = Directory.GetFiles(proje, "*.po", SearchOption.AllDirectories).Where(p => !p.Contains("tr_yama")).ToList();
            var tercih = polar.OrderBy(p => Path.GetFileNameWithoutExtension(p).StartsWith("en") ? 0 : 1).ToList();
            foreach (var po in tercih)
                foreach (var (id, _) in PoOku(po)) if (id.Length > 0) Ekle(Path.GetFileName(po), id);
            int poSay = metinler.Count;
            // 2) Sahnelerdeki görünen metinler (çeviri sistemi olmayan oyunlar için de)
            var ozellik = new Regex("^(text|hint_tooltip|tooltip_text|placeholder_text|bbcode_text|title|dialog_text) = \"((?:[^\"\\\\]|\\\\.)*)\"\\s*$");
            foreach (var f in Directory.GetFiles(proje, "*.tscn", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(proje, f).Replace('\\', '/');
                if (rel.StartsWith("addons/")) continue;
                foreach (var l in File.ReadLines(f, Encoding.UTF8))
                {
                    var m = ozellik.Match(l);
                    if (m.Success) Ekle(rel, PoAc(m.Groups[2].Value));
                }
            }
            var sb = new StringBuilder();
            string onceki = null;
            foreach (var (k, m) in metinler)
            {
                if (k != onceki) { sb.Append("// ").Append(k).Append('\n'); onceki = k; }
                sb.Append(Sozluk.Kac(m)).Append("=\n");
            }
            string sablon = Path.Combine(calisma, "sablon_en.txt");
            File.WriteAllText(sablon, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine($"{metinler.Count} metin ({poSay} .po, {metinler.Count - poSay} sahne) -> {sablon}");
            FontRaporu(proje);
        }

        static List<string> Fontlar(string proje) =>
            Directory.GetFiles(proje, "*.*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
                .Where(f => !Path.GetRelativePath(proje, f).Replace('\\', '/').StartsWith("addons/")).ToList();

        /// <summary>Font dosyasında eksik Türkçe harfler; null = font okunamadı (CFF vb.).</summary>
        static string Eksik(string font)
        {
            try { var k = FontYama.Karakterler(font); return new string(TurkceHarfler.Where(c => !k.Contains(c)).ToArray()); }
            catch { return null; }
        }

        static void FontRaporu(string proje)
        {
            foreach (var f in Fontlar(proje))
            {
                var e = Eksik(f);
                Console.WriteLine($"  font {Path.GetFileName(f)}: " + (e == null ? "CFF/okunamadı -> yedek font gerekir" : e.Length == 0 ? "Türkçe tam" : "eksik " + e));
            }
        }

        // ---------------- kur ----------------
        static Dictionary<string, Dictionary<string, string>> Ini(string yol)
        {
            var r = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> b = null;
            foreach (var ham in File.ReadAllLines(yol, Encoding.UTF8))
            {
                var s = ham.Trim();
                if (s.Length == 0 || s[0] == ';') continue;
                if (s[0] == '[') { b = new(StringComparer.OrdinalIgnoreCase); r[s.Trim('[', ']')] = b; continue; }
                int i = s.IndexOf('=');
                if (i > 0 && b != null) b[s[..i].Trim()] = Environment.ExpandEnvironmentVariables(s[(i + 1)..].Trim());
            }
            return r;
        }

        public static int Kur(string oyunKok, string paket)
        {
            var ini = Ini(Path.Combine(paket, "oyun.ini"));
            var oyun = ini["Oyun"]; var gd = ini["Godot"];
            string exe = Path.Combine(oyunKok, oyun["Exe"]);
            string pck = Path.Combine(oyunKok, oyun.TryGetValue("Pck", out var p) ? p : Path.ChangeExtension(oyun["Exe"], ".pck"));
            if (!File.Exists(exe) || !File.Exists(pck)) { Console.Error.WriteLine($"Oyun bulunamadı: {exe} / {pck}"); return 3; }
            string calisma = gd["Calisma"]; string cikti = gd["Cikti"];
            string proje = Proje(pck, calisma);
            TrPoBelirle(proje);
            string yamaK = Path.Combine(calisma, "yama"); if (Directory.Exists(yamaK)) Directory.Delete(yamaK, true); Directory.CreateDirectory(yamaK);
            var dosyalar = new List<(string kaynak, string res)>();
            Console.WriteLine($"{oyun["Ad"]}: Türkçe pck hazırlanıyor (orijinal {Path.GetFileName(pck)} değişmez)...");

            // 1) tr.po
            var soz = Sozluk.Yukle(Path.Combine(paket, "Ceviri"));
            var po = new StringBuilder();
            po.Append("msgid \"\"\nmsgstr \"\"\n\"Language: tr\\n\"\n\"MIME-Version: 1.0\\n\"\n\"Content-Type: text/plain; charset=UTF-8\\n\"\n\"Content-Transfer-Encoding: 8bit\\n\"\n\"Plural-Forms: nplurals=2; plural=(n != 1);\\n\"\n\n");
            int n = 0; var yazilan = new HashSet<string>();
            foreach (var (en, tr) in soz.Ciftler().Append(("Turkish", "Türkçe")))
            {
                if (en.Length == 0 || !yazilan.Add(en)) continue;
                po.Append("msgid \"").Append(PoKac(en)).Append("\"\nmsgstr \"").Append(PoKac(tr)).Append("\"\n\n"); n++;
            }
            string poDosya = Path.Combine(yamaK, "tr.po");
            File.WriteAllText(poDosya, po.ToString(), new UTF8Encoding(false));
            dosyalar.Add((poDosya, TrPo));
            Console.WriteLine($"  tr.po: {n} çeviri");

            // 2) override.cfg (dil kaydı)
            string cfg = OverrideCfg(proje);
            string cfgDosya = Path.Combine(yamaK, "override.cfg");
            File.WriteAllText(cfgDosya, cfg, new UTF8Encoding(false));
            dosyalar.Add((cfgDosya, "res://override.cfg"));

            // 3) fontlar
            var yedekGereken = new List<string>(); string yedekFont = null; int yedekPuan = -1;
            foreach (var f in Fontlar(proje))
            {
                string res = "res://" + Path.GetRelativePath(proje, f).Replace('\\', '/');
                var eksik = Eksik(f);
                if (eksik == null) { yedekGereken.Add(res); continue; }
                string kullanilacak = f;
                if (eksik.Length > 0)
                {
                    FontYama fy;
                    try { fy = FontYama.Oku(f); }
                    catch { yedekGereken.Add(res); Console.WriteLine($"  font {Path.GetFileName(f)}: CFF, eksik {eksik} -> yedek font"); continue; }
                    fy.TurkceTamamla();
                    string yeni = Path.Combine(yamaK, "font", Path.GetFileName(f));
                    Directory.CreateDirectory(Path.GetDirectoryName(yeni)); fy.Yaz(yeni);
                    var kalan = Eksik(yeni);
                    if (kalan != null && kalan.Length == 0) { dosyalar.Add((yeni, res)); kullanilacak = yeni; Console.WriteLine($"  font {Path.GetFileName(f)}: {eksik} eklendi"); }
                    else { yedekGereken.Add(res); Console.WriteLine($"  font {Path.GetFileName(f)}: eklenemeyen {kalan} -> yedek font"); continue; }
                }
                // Yedek font adayı: Türkçesi tam olanlar arasında en çok kullanılan (kalın/yuvarlak başlık fontları için iyi bir eş)
                int puan = KullanimSayisi(proje, res);
                if (puan > yedekPuan) { yedekPuan = puan; yedekFont = res; }
            }
            // 4) düzenlenemeyen fontlara yedek font (Godot 3 DynamicFont)
            if (yedekGereken.Count > 0)
            {
                if (yedekFont == null) Console.WriteLine("  UYARI: Türkçe destekli yedek font bulunamadı; bazı harfler görünmeyebilir.");
                else
                {
                    int dz = 0;
                    foreach (var f in Directory.GetFiles(proje, "*.*", SearchOption.AllDirectories).Where(x => x.EndsWith(".tres") || x.EndsWith(".tscn")))
                    {
                        var metin = File.ReadAllText(f, Encoding.UTF8);
                        if (!yedekGereken.Any(r => metin.Contains(r))) continue;
                        var yeni = YedekFontEkle(metin, yedekGereken, yedekFont);
                        if (yeni == null) continue;
                        string rel = Path.GetRelativePath(proje, f);
                        string hedef = Path.Combine(yamaK, "kaynak", rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(hedef));
                        File.WriteAllText(hedef, yeni, new UTF8Encoding(false));
                        dosyalar.Add((hedef, "res://" + rel.Replace('\\', '/'))); dz++;
                    }
                    Console.WriteLine($"  {string.Join(", ", yedekGereken.Select(Path.GetFileName))}: {dz} kaynağa yedek font ({Path.GetFileName(yedekFont)}) bağlandı");
                }
            }

            // 5) yamalı pck
            Directory.CreateDirectory(Path.GetDirectoryName(cikti));
            string gecici = cikti + ".yaziliyor.pck";
            var args = new List<string> { "--pck-patch=" + pck, "--output=" + gecici };
            args.AddRange(dosyalar.Select(d => $"--patch-file={d.kaynak}={d.res}"));
            Calistir(args.ToArray());
            File.Move(gecici, cikti, true);
            var kurulan = new List<string> { cikti };
            // Godot "--main-pack" ile açılınca override.cfg'yi pck'nin İÇİNDEN değil, pck dosyasının yanındaki
            // klasörden okur (ProjectSettings::_setup). Bu yüzden ayar dosyası kopyanın yanına da yazılır.
            string disCfg = Path.Combine(Path.GetDirectoryName(cikti), "override.cfg");
            File.Copy(cfgDosya, disCfg, true); kurulan.Add(disCfg);
            if (gd.TryGetValue("Kisayol", out var ad) && ad.Length > 0) kurulan.Add(Kisayol(ad, exe, $"--main-pack \"{cikti}\"", oyunKok, oyun["Ad"]));
            File.WriteAllLines(Path.Combine(paket, "kurulum.kayit"), kurulan, new UTF8Encoding(false));
            Console.WriteLine($"Kuruldu: {cikti}\nOyunu masaüstündeki kısayolla aç. Steam başlatma seçeneği olarak: --main-pack \"{cikti}\"");
            return 0;
        }

        public static int Kaldir(string paket)
        {
            var kayit = Path.Combine(paket, "kurulum.kayit");
            if (!File.Exists(kayit)) { Console.WriteLine("Kurulu değil."); return 0; }
            foreach (var f in File.ReadAllLines(kayit).Where(x => x.Length > 0)) if (File.Exists(f)) { File.Delete(f); Console.WriteLine("  Silindi: " + f); }
            File.Delete(kayit); Console.WriteLine("Kaldırıldı; oyun orijinal hâliyle açılır."); return 0;
        }

        public static string Kisayol(string ad, string exe, string arg, string kok, string oyunAdi)
        {
            string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), ad + ".lnk");
            dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic k = sh.CreateShortcut(lnk);
            k.TargetPath = exe; k.Arguments = arg; k.WorkingDirectory = kok; k.IconLocation = exe + ",0";
            k.Description = oyunAdi + " — Türkçe yama (orijinal dosyalar değiştirilmedi)"; k.Save();
            Console.WriteLine("  Kısayol: " + lnk);
            return lnk;
        }

        static int KullanimSayisi(string proje, string res)
        {
            int n = 0;
            foreach (var f in Directory.GetFiles(proje, "*.*", SearchOption.AllDirectories).Where(x => x.EndsWith(".tres") || x.EndsWith(".tscn")))
                if (File.ReadAllText(f).Contains(res)) n++;
            return n;
        }

        /// <summary>project.godot'taki dil ayarlarına tr.po ve "tr" eklenmiş override.cfg üretir (Godot 3 ve 4).</summary>
        static string OverrideCfg(string proje)
        {
            var satirlar = File.ReadAllLines(Path.Combine(proje, "project.godot"), Encoding.UTF8);
            bool g4 = satirlar.Any(s => s.Trim() == "config_version=5");
            string bolum = g4 ? "internationalization" : "locale";
            string anahtar = g4 ? "locale/translations" : "translations";
            string dizi = g4 ? "PackedStringArray" : "PoolStringArray";
            string aktif = null; string ceviriler = null; string filtre = null;
            foreach (var s in satirlar)
            {
                if (s.StartsWith("[")) { aktif = s.Trim('[', ']', ' '); continue; }
                if (aktif != bolum) continue;
                if (s.StartsWith(anahtar + "=")) ceviriler = s[(anahtar.Length + 1)..];
                if (s.StartsWith((g4 ? "locale/locale_filter" : "locale_filter") + "=")) filtre = s[(s.IndexOf('=') + 1)..];
            }
            var yollar = new List<string>();
            if (ceviriler != null) yollar.AddRange(Regex.Matches(ceviriler, "\"([^\"]+)\"").Select(m => m.Groups[1].Value));
            if (!yollar.Contains(TrPo)) yollar.Add(TrPo);
            var sb = new StringBuilder();
            sb.Append('[').Append(bolum).Append("]\n\n");
            sb.Append(anahtar).Append('=').Append(dizi).Append("( ").Append(string.Join(", ", yollar.Select(y => $"\"{y}\""))).Append(" )\n");
            // locale_filter: [ mod, [ diller ] ] — mod 1 = yalnız listedekiler; listeye "tr" eklenir
            if (filtre != null)
            {
                var m = Regex.Match(filtre, @"^\[\s*(\d+)\s*,\s*\[(.*)\]\s*\]\s*$");
                if (m.Success && m.Groups[1].Value == "1" && !m.Groups[2].Value.Contains("\"tr\""))
                {
                    string liste = m.Groups[2].Value.Trim();
                    sb.Append(g4 ? "locale/locale_filter" : "locale_filter").Append("=[ 1, [ ").Append(liste.Length > 0 ? liste + ", " : "").Append("\"tr\" ] ]\n");
                }
            }
            return sb.ToString();
        }

        /// <summary>
        /// Godot 3 metin kaynağında, verilen fontları kullanan DynamicFont'lara "fallback/N" olarak yedek fontu ekler.
        /// Değişiklik yoksa null döner.
        /// </summary>
        static string YedekFontEkle(string metin, List<string> gerekenler, string yedek)
        {
            var satir = metin.Replace("\r\n", "\n").Split('\n').ToList();
            var extId = new Dictionary<string, string>();   // id -> yol
            var subData = new Dictionary<string, string>(); // DynamicFontData sub id -> yol
            var extRx = new Regex(@"^\[ext_resource path=""([^""]+)"" type=""([^""]+)"" id=(\d+|""[^""]+"")\]");
            int sonExt = -1; string bolumTip = null, bolumId = null; int maxId = 0;
            for (int i = 0; i < satir.Count; i++)
            {
                var m = extRx.Match(satir[i]);
                if (m.Success) { extId[m.Groups[3].Value.Trim('"')] = m.Groups[1].Value; sonExt = i; if (int.TryParse(m.Groups[3].Value, out var v)) maxId = Math.Max(maxId, v); continue; }
                var sm = Regex.Match(satir[i], @"^\[sub_resource type=""([^""]+)"" id=(\S+?)\]");
                if (sm.Success) { bolumTip = sm.Groups[1].Value; bolumId = sm.Groups[2].Value.Trim('"'); continue; }
                if (satir[i].StartsWith("[")) { bolumTip = null; continue; }
                if (bolumTip == "DynamicFontData")
                {
                    var fp = Regex.Match(satir[i], @"^font_path = ""([^""]+)""");
                    if (fp.Success) subData[bolumId] = fp.Groups[1].Value;
                }
            }
            if (!extId.Values.Concat(subData.Values).Any(gerekenler.Contains)) return null;
            if (sonExt < 0 && !metin.StartsWith("[gd_")) return null;
            // yedek font ext_resource'u
            string yedekId = extId.FirstOrDefault(k => k.Value == yedek).Key;
            bool eklenecek = yedekId == null;
            if (eklenecek) yedekId = (maxId + 1).ToString();
            // DynamicFont bölümlerinde font_data gerekenlerden birini gösteriyorsa fallback ekle
            bool degisti = false; bool dynamicBolum = false; bool fallbackVar = false; int fontDataSatir = -1;
            var ekle = new List<int>();
            void BolumBitir() { if (dynamicBolum && fontDataSatir >= 0 && !fallbackVar) ekle.Add(fontDataSatir); dynamicBolum = false; fallbackVar = false; fontDataSatir = -1; }
            bool tekKaynakDynamic = Regex.IsMatch(satir[0], @"^\[gd_resource type=""DynamicFont""");
            for (int i = 0; i < satir.Count; i++)
            {
                var s = satir[i];
                if (s.StartsWith("["))
                {
                    BolumBitir();
                    dynamicBolum = s.StartsWith("[sub_resource type=\"DynamicFont\"") || (tekKaynakDynamic && s == "[resource]");
                    continue;
                }
                if (!dynamicBolum) continue;
                if (s.StartsWith("fallback/")) fallbackVar = true;
                var fd = Regex.Match(s, @"^font_data = (ExtResource|SubResource)\( ?""?([^ ""\)]+)""? ?\)");
                if (fd.Success)
                {
                    string yol = fd.Groups[1].Value == "ExtResource" ? extId.GetValueOrDefault(fd.Groups[2].Value) : subData.GetValueOrDefault(fd.Groups[2].Value);
                    if (yol != null && gerekenler.Contains(yol)) fontDataSatir = i;
                }
            }
            BolumBitir();
            if (ekle.Count == 0) return null;
            foreach (var i in ekle.OrderByDescending(x => x)) { satir.Insert(i + 1, $"fallback/0 = ExtResource( {yedekId} )"); degisti = true; }
            if (eklenecek)
            {
                int yer = sonExt >= 0 ? sonExt + 1 : 1;
                satir.Insert(yer, $"[ext_resource path=\"{yedek}\" type=\"DynamicFontData\" id={yedekId}]");
                var ls = Regex.Match(satir[0], @"load_steps=(\d+)");
                if (ls.Success) satir[0] = satir[0].Replace(ls.Value, "load_steps=" + (int.Parse(ls.Groups[1].Value) + 1));
            }
            return degisti ? string.Join("\n", satir) : null;
        }
    }
}
