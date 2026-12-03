using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TurkceYamaArac
{
    /// <summary>
    /// Unity (özellikle IL2CPP) oyunları:
    ///  unity-dok: oyunun seri hâle getirilmiş varlık dosyalarındaki (level*, sharedassets*, resources.assets ...)
    ///             uzunluk-önekli UTF-8 metinleri ve IL2CPP global-metadata.dat kod metinlerini tarayıp
    ///             insan diline benzeyenlerden çeviri şablonu üretir (tür bilgisi gerekmez).
    ///  unity-kur: açık kaynak BepInEx 6 (IL2CPP) + XUnity.AutoTranslator kurar; sözlük Translation\tr\Text'e,
    ///             Türkçe karakterli TextMeshPro yedek fontu (arialuni) devreye girer. Oyunun kendi dosyası değişmez;
    ///             eklenen her dosya kayda yazılır, unity-kaldir yalnız onları siler.
    /// </summary>
    public static class Unity
    {
        public static string Sablon => Environment.GetEnvironmentVariable("TY_UNITY_IL2CPP") ?? AracYoneticisi.Hazirla("unity-il2cpp");

        /// <summary>Şablonun ilk satırı; çıkarıcı iyileştikçe artar, eski şablonlar Kurucu'da yeniden çıkarılır.</summary>
        public const string SablonSurumu = "// TY-sablon 2";

        // ---------------- dök ----------------
        public static void Dok(string oyunKok, string calisma)
        {
            Directory.CreateDirectory(calisma);
            var veri = Directory.GetDirectories(oyunKok, "*_Data").FirstOrDefault() ?? throw new Exception("*_Data klasörü yok; Unity oyunu değil.");
            var metinler = new Dictionary<string, (string kaynak, int adet)>(StringComparer.Ordinal);
            void Ekle(string m, string k) { if (metinler.TryGetValue(m, out var v)) metinler[m] = (v.kaynak, v.adet + 1); else metinler[m] = (k, 1); }

            var dosyalar = Directory.GetFiles(veri).Where(f =>
            {
                var ad = Path.GetFileName(f).ToLowerInvariant(); var ext = Path.GetExtension(ad);
                return ext is ".assets" || ad.StartsWith("level") && ext == "" || ad == "globalgamemanagers" || ad.EndsWith(".bundle") || ad == "data.unity3d";
            }).OrderBy(f => f).ToList();
            var aa = Path.Combine(veri, "StreamingAssets", "aa");
            if (Directory.Exists(aa)) dosyalar.AddRange(Directory.GetFiles(aa, "*.bundle", SearchOption.AllDirectories));
            // Addressables / AssetBundle paketleri (StreamingAssets altında her yerde)
            var sa = Path.Combine(veri, "StreamingAssets");
            if (Directory.Exists(sa))
                foreach (var f in Directory.GetFiles(sa, "*", SearchOption.AllDirectories))
                    if (!dosyalar.Contains(f) && new FileInfo(f).Length > 64 && UnityFS.Mi(f)) dosyalar.Add(f);
            var gecici = Path.Combine(calisma, "_gecici");
            foreach (var f in dosyalar.Distinct())
            {
                int once = metinler.Count;
                if (UnityFS.Mi(f))
                {
                    try
                    {
                        foreach (var (ad, yol) in UnityFS.Ac(f, gecici))
                        {
                            foreach (var m in DosyaMetinleri(yol)) Ekle(m, Path.GetFileName(f));
                            File.Delete(yol);
                        }
                    }
                    catch (Exception e) { Console.WriteLine($"  {Path.GetFileName(f)}: açılamadı ({e.Message})"); }
                }
                else foreach (var m in DosyaMetinleri(f)) Ekle(m, Path.GetFileName(f));
                if (metinler.Count > once) Console.WriteLine($"  {Path.GetFileName(f)}: {metinler.Count - once} yeni metin");
            }
            if (Directory.Exists(gecici)) Directory.Delete(gecici, true);
            // IL2CPP kod metinleri
            var meta = Path.Combine(veri, "il2cpp_data", "Metadata", "global-metadata.dat");
            if (File.Exists(meta))
            {
                int once = metinler.Count;
                foreach (var m in MetadataMetinleri(meta)) if (InsanMetni(m, true)) Ekle(m, "kod");
                Console.WriteLine($"  global-metadata.dat: {metinler.Count - once} yeni metin");
            }
            // StreamingAssets'teki dil tabloları (csv/json/txt) yalnızca bilgi için listelenir
            var sb = new StringBuilder(SablonSurumu + "\n");
            foreach (var grup in metinler.GroupBy(k => k.Value.kaynak).OrderBy(g => g.Key == "kod" ? 1 : 0).ThenBy(g => g.Key))
            {
                sb.Append("// ").Append(grup.Key).Append('\n');
                foreach (var kv in grup) sb.Append(Sozluk.Kac(kv.Key)).Append("=\n");
            }
            var sablon = Path.Combine(calisma, "sablon_en.txt");
            File.WriteAllText(sablon, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine($"{metinler.Count} metin -> {sablon}");
        }

        /// <summary>Unity seri dosyasında 4 bayt hizalı "int32 uzunluk + UTF-8" metinleri (dosya akışla taranır).</summary>
        static IEnumerable<string> DosyaMetinleri(string yol)
        {
            const int Parca = 64 << 20, Ek = 8192;
            using var fs = File.OpenRead(yol);
            var tampon = new byte[Parca + Ek];
            long taban = 0;
            var utf8 = new UTF8Encoding(false, true);
            while (taban < fs.Length)
            {
                fs.Position = taban;
                int okunan = 0, n;
                while (okunan < tampon.Length && (n = fs.Read(tampon, okunan, tampon.Length - okunan)) > 0) okunan += n;
                int sinir = Math.Min(okunan - 4, Parca);
                for (int i = (int)((4 - taban % 4) % 4); i < sinir; i += 4)
                {
                    int L = BitConverter.ToInt32(tampon, i);
                    if (L < 2 || L > 4000 || i + 4 + L > okunan) continue;
                    // hızlı ön eleme: ilk bayt yazdırılabilir olmalı
                    byte b0 = tampon[i + 4]; if (b0 < 0x20 || b0 == 0x7F) continue;
                    string s;
                    try { s = utf8.GetString(tampon, i + 4, L); } catch { continue; }
                    if (InsanMetni(s, false)) yield return s.Replace("\r\n", "\n");
                }
                taban += Parca;
            }
        }

        static bool IsUnityFs(FileStream fs)
        {
            var b = new byte[8]; fs.Position = 0; fs.ReadExactly(b); fs.Position = 0;
            return Encoding.ASCII.GetString(b, 0, 7) == "UnityFS";
        }

        static readonly Regex Tanimlayici = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);
        static readonly Regex Nesne = new(@"\(\d+\)$|\(Clone\)$|^(Text|Image|Button|Panel|Canvas|Main Camera|Directional Light|Point Light|Spot Light|EventSystem|Audio Source|Cube|Sphere|Plane|Quad|Capsule|Cylinder)\b", RegexOptions.Compiled);

        /// <summary>Metnin oyuncunun göreceği doğal dil olup olmadığına dair sezgi.</summary>
        static readonly Regex Etiket = new(@"</?[a-zA-Z][a-zA-Z0-9\-]*(=[^<>]{0,60})?>|<#[0-9a-fA-F]{3,8}>", RegexOptions.Compiled);
        static readonly Regex TumBuyukKelime = new(@"^[A-Z][A-Z']{2,19}[!?.]?$", RegexOptions.Compiled);

        public static bool InsanMetni(string s, bool kod)
        {
            if (s.Length < 2) return false;
            // Zengin metin etiketleri (<color=red>..</color>, <b>) yargıyı bozmasın: "</color>"daki "/" kod sanılıyordu
            if (s.IndexOf('<') >= 0)
            {
                var duz = Etiket.Replace(s, "");
                if (duz.Length != s.Length) return duz.Trim().Length >= 2 && InsanMetni(duz, kod);
            }
            // "--DIFFICULTY--", "[ PAUSED ]", "* NEW *" gibi süslü başlıklar: süsü atıp çekirdeğe bak
            var cekirdek = s.Trim(' ', '-', '=', '*', '[', ']', '~', '•', '·', '>', '<', ':');
            if (cekirdek.Length != s.Length && cekirdek.Length >= 2 && s.Length - cekirdek.Length <= 8) return InsanMetni(cekirdek, kod);
            // BÜYÜK HARFLİ tek kelime arayüz yazıları (HARMLESS, GLUTTONY, CHALLENGE)
            if (!kod && TumBuyukKelime.IsMatch(s)) return s.Any(c => "AEIOUY".IndexOf(c) >= 0);
            int harf = 0, bosluk = 0, kontrol = 0, buyuk = 0;
            foreach (var c in s)
            {
                if (char.IsLetter(c)) { harf++; if (char.IsUpper(c)) buyuk++; }
                else if (c == ' ') bosluk++;
                else if (c < 0x20 && c != '\n' && c != '\r' && c != '\t') kontrol++;
                else if (c == '\uFFFD') return false;
            }
            if (kontrol > 0 || harf < 3 || harf < s.Length * 0.5) return false;
            if (s.Contains(" -> ") || s.StartsWith("Base Layer") || s.Contains(", Assembly-") || s.Contains("|") && s.Contains("Armature")) return false;
            if (!s.Any(c => "aeiouyAEIOUY".IndexOf(c) >= 0) && s.All(c => c < 0x80)) return false;   // ünlüsüz Latin dizgi (kod parçası)
            if (s.Contains('/') || s.Contains('\\') || s.Contains("::") || s.Contains("_") && bosluk == 0) return false;
            if (Regex.IsMatch(s, @"\.(png|jpg|wav|ogg|mp3|mp4|prefab|asset|mat|shader|cs|dll|json|txt|unity|fbx|anim|controller)$", RegexOptions.IgnoreCase)) return false;
            if (Nesne.IsMatch(s)) return false;
            if (bosluk == 0)
            {
                // tek kelime: Büyük harfle başlayan kısa arayüz sözcükleri (Settings, Continue) kalır, tanımlayıcılar elenir
                if (!Tanimlayici.IsMatch(s)) return s.Length <= 20 && char.IsUpper(s[0]) && s.Skip(1).All(c => char.IsLower(c) || c == '!' || c == '?' || c == '.' || c == '\'');
                if (s.Length > 16 || !char.IsUpper(s[0])) return false;
                // CamelCase (MainMenu) tanımlayıcı sayılır
                if (s.Skip(1).Any(char.IsUpper)) return false;
                return !kod;   // koddaki tek kelimeler çoğunlukla anahtar/ad
            }
            if (kod && !Regex.IsMatch(s, @"[a-zA-Z]{2,}\s+[a-zA-Z]{2,}")) return false;
            return true;
        }

        /// <summary>IL2CPP global-metadata.dat'taki metin değişmezleri (string literal tablosu).</summary>
        static IEnumerable<string> MetadataMetinleri(string yol)
        {
            var b = File.ReadAllBytes(yol);
            if (BitConverter.ToUInt32(b, 0) != 0xFAB11BAF) yield break;
            int litOfs = BitConverter.ToInt32(b, 8), litBoy = BitConverter.ToInt32(b, 12);
            int verOfs = BitConverter.ToInt32(b, 16);
            var utf8 = new UTF8Encoding(false, true);
            for (int i = 0; i + 8 <= litBoy; i += 8)
            {
                int L = BitConverter.ToInt32(b, litOfs + i), idx = BitConverter.ToInt32(b, litOfs + i + 4);
                if (L <= 1 || L > 4000 || verOfs + idx + L > b.Length) continue;
                string s; try { s = utf8.GetString(b, verOfs + idx, L); } catch { continue; }
                yield return s;
            }
        }

        // ---------------- kur ----------------
        static string KayitYolu(string paket) => Path.Combine(paket, "kurulum.kayit");

        public static int Kur(string oyunKok, string paket)
        {
            if (!Directory.Exists(Sablon)) { Console.Error.WriteLine($"BepInEx/XUnity şablonu yok: {Sablon}"); return 3; }
            if (File.Exists(KayitYolu(paket))) Kaldir(paket);
            bool il2cpp = File.Exists(Path.Combine(oyunKok, "GameAssembly.dll"));
            if (!il2cpp) { Console.Error.WriteLine("Bu oyun Mono; Kur.ps1 (TurkceYama eklentisi) kullanılır."); return 4; }
            bool bepVardi = Directory.Exists(Path.Combine(oyunKok, "BepInEx", "core"));
            var kurulan = new List<string>();
            Console.WriteLine("BepInEx 6 (IL2CPP) + XUnity.AutoTranslator kuruluyor...");
            foreach (var f in Directory.GetFiles(Sablon, "*", SearchOption.AllDirectories))
            {
                var rel = Path.GetRelativePath(Sablon, f);
                var hedef = Path.Combine(oyunKok, rel);
                if (File.Exists(hedef)) continue;   // oyunda zaten olan dosyaya dokunulmaz
                Directory.CreateDirectory(Path.GetDirectoryName(hedef));
                File.Copy(f, hedef);
                kurulan.Add(hedef);
            }
            // Sözlük: XUnity "Orijinal=Çeviri" biçimini doğrudan okur
            var hedefK = Path.Combine(oyunKok, "BepInEx", "Translation", "tr", "Text");
            Directory.CreateDirectory(hedefK);
            int n = 0;
            foreach (var f in Directory.GetFiles(Path.Combine(paket, "Ceviri"), "*.txt"))
            {
                var h = Path.Combine(hedefK, "TurkceYama_" + Path.GetFileName(f));
                File.Copy(f, h, true); kurulan.Add(h); n++;
            }
            // Altyazı varyantları: oyun "Konuşan: metin | devamı" satırını ekrana farklı biçimlerde basabilir
            // (adı ayrı kutuda, '|' yerine satır sonu ya da parça parça). XUnity tam eşleşme arar; hepsi eklenir.
            var varyant = Varyantlar(Sozluk.Yukle(Path.Combine(paket, "Ceviri")));
            if (varyant.Length > 0)
            {
                var vh = Path.Combine(hedefK, "TurkceYama_zz_varyantlar.txt");
                File.WriteAllText(vh, varyant, new UTF8Encoding(false)); kurulan.Add(vh);
            }
            // BepInEx ilk açılışta oyuna özel interop/önbellek klasörleri üretir; kaldırırken onlar da silinir
            if (!bepVardi)
                foreach (var d in new[] { "BepInEx\\interop", "BepInEx\\unity-libs", "BepInEx\\cache", "BepInEx\\LogOutput.log", "BepInEx\\Translation" })
                    kurulan.Add("SONRADAN|" + Path.Combine(oyunKok, d));
            File.WriteAllLines(KayitYolu(paket), kurulan.Append(bepVardi ? "BEPINEX_VARDI" : "BEPINEX_BIZIM").Append("KOK|" + oyunKok), new UTF8Encoding(false));
            Console.WriteLine($"Kuruldu: {kurulan.Count(k => !k.StartsWith("SONRADAN"))} dosya, {n} sözlük dosyası.");
            Console.WriteLine("İlk açılışta BepInEx oyuna uyum dosyalarını üretir (bir kez, 1-3 dakika sürebilir).");
            return 0;
        }

        static readonly Regex Konusan = new(@"^([A-Z][A-Za-z.'’ ]{0,24}?(?:\([^)]*\))?):\s+(.+)$", RegexOptions.Singleline | RegexOptions.Compiled);

        static string Varyantlar(Sozluk s)
        {
            var sb = new StringBuilder(); var gor = new HashSet<string>(s.Anahtarlar, StringComparer.Ordinal);
            void Ekle(string en, string tr) { en = en.Trim(); tr = tr.Trim(); if (en.Length > 1 && tr.Length > 0 && gor.Add(en)) sb.Append(Sozluk.Kac(en)).Append('=').Append(Sozluk.Kac(tr)).Append('\n'); }
            foreach (var (en, tr) in s.Ciftler())
            {
                string e = en, t = tr;
                var me = Konusan.Match(en); var mt = Konusan.Match(tr);
                if (me.Success && mt.Success) { e = me.Groups[2].Value; t = mt.Groups[2].Value; Ekle(e, t); }
                if (e.Contains('|') && t.Contains('|'))
                {
                    Ekle(Regex.Replace(e, @"\s*\|\s*", "\n"), Regex.Replace(t, @"\s*\|\s*", "\n"));
                    Ekle(Regex.Replace(e, @"\s*\|\s*", " "), Regex.Replace(t, @"\s*\|\s*", " "));
                    if (me.Success) Ekle(Regex.Replace(en, @"\s*\|\s*", "\n"), Regex.Replace(tr, @"\s*\|\s*", "\n"));
                    var pe = e.Split('|'); var pt = t.Split('|');
                    if (pe.Length == pt.Length) for (int i = 0; i < pe.Length; i++) Ekle(pe[i], pt[i]);
                }
            }
            return sb.ToString();
        }

        public static int Kaldir(string paket)
        {
            var kayit = KayitYolu(paket);
            if (!File.Exists(kayit)) { Console.WriteLine("Kurulu değil."); return 0; }
            var satirlar = File.ReadAllLines(kayit);
            bool bizim = satirlar.Contains("BEPINEX_BIZIM");
            string kok = satirlar.FirstOrDefault(s => s.StartsWith("KOK|"))?.Substring(4);
            foreach (var s in satirlar)
            {
                if (s.StartsWith("SONRADAN|")) { if (bizim) Sil(s.Substring(9)); continue; }
                if (s.StartsWith("KOK|") || s.StartsWith("BEPINEX_")) continue;
                Sil(s);
            }
            // boş kalan klasörleri temizle (yalnız bizim kurduğumuz BepInEx'te)
            if (bizim && kok != null)
                foreach (var d in new[] { "BepInEx", "dotnet" }.Select(x => Path.Combine(kok, x)).Where(Directory.Exists))
                    foreach (var alt in Directory.GetDirectories(d, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length).Append(d))
                        if (Directory.Exists(alt) && !Directory.EnumerateFileSystemEntries(alt).Any()) Directory.Delete(alt);
            File.Delete(kayit);
            Console.WriteLine("Kaldırıldı; oyun orijinal hâliyle açılır.");
            return 0;

            static void Sil(string y)
            {
                try
                {
                    if (Directory.Exists(y)) { Directory.Delete(y, true); Console.WriteLine("  Silindi: " + y); }
                    else if (File.Exists(y)) { File.Delete(y); }
                }
                catch (Exception e) { Console.WriteLine($"  Silinemedi: {y} ({e.Message})"); }
            }
        }
    }
}
