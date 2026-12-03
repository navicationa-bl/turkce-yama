using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TurkceYamaArac
{
    internal static class Program
    {
        static int Main(string[] a)
        {
            Console.OutputEncoding = Encoding.UTF8;
            if (a.Length == 0) { Yardim(); return 1; }
            try
            {
                switch (a[0].ToLowerInvariant())
                {
                    case "locres-dok": LocresDokYaz(a[1], a[2], a.Length > 3 ? a[3] : null, null); return 0;
                    case "locres-yaz": LocresYaz(a[1], a[2], a[3]); return 0;
                    case "unreal-dok": Unreal.Dok(a[1], a[2], Secenek(a, "--aes")); return 0;
                    case "unreal-kur": Unreal.Kur(a[1], a[2], Secenek(a, "--aes"), false); return 0;
                    case "unreal-uret": Unreal.Kur(a[1], a[2], Secenek(a, "--aes"), true); return 0;
                    case "unreal-kaldir": Unreal.Kaldir(a[1]); return 0;
                    case "bellek-dok": Bellek.Dok(a[1], a[2], a[3]); return 0;
                    case "csv-dok": // csv-dok <metin.csv> <sütun> <çıktı.txt>   — çeviri şablonu (Orijinal=)
                        {
                            var c = MetinCsv.Oku(a[1]); int s = int.Parse(a[2]);
                            var gor = new HashSet<string>(); var sb = new StringBuilder();
                            foreach (var k in c.Kayitlar)
                            {
                                if (k.Alanlar.Count <= s) continue; var d = k.Alanlar[s].Deger;
                                if (d.Trim().Length == 0 || !d.Any(char.IsLetter) || !gor.Add(d)) continue;
                                sb.Append("// ").Append(k.Alanlar[0].Deger.Trim()).Append('\n').Append(Sozluk.Kac(d)).Append("=\n");
                            }
                            File.WriteAllText(a[3], sb.ToString(), new UTF8Encoding(false));
                            Console.WriteLine($"{c.Kayitlar.Count} kayıt, {gor.Count} benzersiz metin -> {a[3]}");
                            return 0;
                        }
                    case "kaynak-dene": return MakineCeviri.KaynaklariDene();            // kaynak-dene: ayarlı çeviri kaynaklarını örnek metinle dener
                    case "cevir-otomatik":
                        if (a.Contains("--yenile")) Environment.SetEnvironmentVariable("TY_MT_YENILE", "1");
                        return MakineCeviri.Calistir(a[1], a[2], a[3]);   // cevir-otomatik <şablon> <paket Ceviri klasörü> <çıktı 00_otomatik.txt>
                    case "unity-dok": Unity.Dok(a[1], a[2]); return 0;          // unity-dok <oyun klasörü> <çalışma klasörü>
                    case "arac-hazirla": Console.WriteLine(AracYoneticisi.Hazirla(a[1])); return 0;   // arac-hazirla <assetstudio|gdre|repak|retoc|kelimeler|unity-il2cpp>
                    case "unityfs-ac": foreach (var (ad, yol) in UnityFS.Ac(a[1], a[2])) Console.WriteLine($"{ad} -> {yol}"); return 0;   // unityfs-ac <bundle> <klasör> (inceleme)
                    case "unity-kur": return Unity.Kur(a[1], a[2]);             // unity-kur <oyun klasörü> <paket klasörü>
                    case "unity-kaldir": return Unity.Kaldir(a[1]);              // unity-kaldir <paket klasörü>
                    case "godot-dok": Godot.Dok(a[1], a[2]); return 0;          // godot-dok <pck/exe> <çalışma klasörü>
                    case "godot-kur": return Godot.Kur(a[1], a[2]);              // godot-kur <oyun klasörü> <paket klasörü>
                    case "godot-kaldir": return Godot.Kaldir(a[1]);              // godot-kaldir <paket klasörü>
                    case "paket-kur": Paket.Kur(a[1], a[2]); return 0;      // paket-kur <oyun klasörü> <paket klasörü>
                    case "paket-kaldir": Paket.Kaldir(a[1]); return 0;      // paket-kaldir <paket klasörü>
                    case "csv-denetle": // csv-denetle <metin.csv> <beklenen alan sayısı>
                        {
                            var c = MetinCsv.Oku(a[1]); int s = int.Parse(a[2]); int n = 0;
                            foreach (var k in c.Kayitlar)
                                if (k.Alanlar.Count != s)
                                {
                                    n++;
                                    if (n <= 30) Console.WriteLine($"{k.Alanlar.Count} alan: {c.Metin.Substring(k.Alanlar[0].Bas, Math.Min(160, k.Alanlar[^1].Son - k.Alanlar[0].Bas)).Replace("\r", "").Replace("\n", "⏎")}");
                                }
                            Console.WriteLine($"{c.Kayitlar.Count} kayıt, {n} tanesi {s} alanlı değil.");
                            return 0;
                        }
                    case "csv-yaz": // csv-yaz <metin.csv> <sütun> <sözlük klasörü> <çıktı.csv>
                        {
                            var c = MetinCsv.Oku(a[1]); int s = int.Parse(a[2]); var soz = Sozluk.Yukle(a[3]);
                            var eksik = new SortedSet<string>(StringComparer.Ordinal);
                            // Tırnakları bozuk kayıtlar için elle yazılmış tam kayıtlar: <sözlük>\ham_kayitlar.tsv (anahtar<TAB>kayıt)
                            var ham = new Dictionary<string, string>();
                            var hamYol = Path.Combine(a[3], "ham_kayitlar.tsv");
                            if (File.Exists(hamYol))
                                foreach (var l in File.ReadAllLines(hamYol, Encoding.UTF8))
                                { var p = l.Split('\t'); if (p.Length == 2 && !l.StartsWith("//")) ham[p[0]] = Sozluk.Coz(p[1]); }
                            int alan = c.Kayitlar.GroupBy(k => k.Alanlar.Count).OrderByDescending(g => g.Count()).First().Key;
                            var yeni = c.Yaz(s, (k, d) => { var t = soz.Cevir(d); if (t == null && d.Any(char.IsLetter)) eksik.Add(d); return t; }, out int n, alan, ham);
                            File.WriteAllText(a[4], yeni, new UTF8Encoding(false));
                            Console.WriteLine($"{n} alan çevrildi, {eksik.Count} metin çevrilmedi -> {a[4]}");
                            return 0;
                        }
                    case "ceviri-bol": // ceviri-bol <şablon.txt (// anahtar + Orijinal=)> <çıktı klasörü> <parça başı karakter>
                        {
                            var satirlar = File.ReadAllLines(a[1], Encoding.UTF8); Directory.CreateDirectory(a[2]);
                            int sinir = int.Parse(a[3]), no = 0, parca = 1, boy = 0; string anahtar = "";
                            var sb = new StringBuilder();
                            void Bitir() { if (sb.Length == 0) return; File.WriteAllText(Path.Combine(a[2], $"parca_{parca:D2}.txt"), sb.ToString(), new UTF8Encoding(false)); parca++; sb.Clear(); boy = 0; }
                            foreach (var s in satirlar)
                            {
                                if (s.StartsWith("// ")) { anahtar = s.Substring(3); continue; }
                                if (!s.EndsWith("=")) continue;
                                no++; var m = s.Substring(0, s.Length - 1);
                                sb.Append(no).Append(" [").Append(anahtar).Append("] ").Append(m).Append('\n'); boy += m.Length;
                                if (boy >= sinir) Bitir();
                            }
                            Bitir(); Console.WriteLine($"{no} metin, {parca - 1} parça -> {a[2]}"); return 0;
                        }
                    case "ceviri-birlestir": // ceviri-birlestir <şablon.txt> <çeviri klasörü (N=Türkçe)> <çıktı sözlük.txt>
                        {
                            var orj = new List<string>();
                            foreach (var s in File.ReadAllLines(a[1], Encoding.UTF8)) if (!s.StartsWith("// ") && s.EndsWith("=")) orj.Add(s.Substring(0, s.Length - 1));
                            var tr = new Dictionary<int, string>();
                            foreach (var f in Directory.GetFiles(a[2], "*.txt").OrderBy(x => x))
                                foreach (var s in File.ReadAllLines(f, Encoding.UTF8))
                                {
                                    int e = s.IndexOf('='); if (e <= 0 || !int.TryParse(s.Substring(0, e).Trim(), out int n)) continue;
                                    tr[n] = s.Substring(e + 1);
                                }
                            var sb = new StringBuilder(); int say = 0;
                            for (int i = 0; i < orj.Count; i++) if (tr.TryGetValue(i + 1, out var t) && t.Trim().Length > 0) { sb.Append(orj[i]).Append('=').Append(t).Append('\n'); say++; }
                            File.WriteAllText(a[3], sb.ToString(), new UTF8Encoding(false));
                            var eksik = Enumerable.Range(1, orj.Count).Where(i => !tr.ContainsKey(i)).ToList();
                            Console.WriteLine($"{say}/{orj.Count} çeviri birleştirildi -> {a[3]}" + (eksik.Count > 0 ? $"  eksik: {eksik.Count} (ilk: {string.Join(",", eksik.Take(15))})" : ""));
                            return 0;
                        }
                    case "font-tr":// font-tr <giriş.ttf> <çıkış.ttf>
                        {
                            var f = FontYama.Oku(a[1]); int n = f.TurkceTamamla();
                            foreach (var r in f.Rapor) Console.WriteLine("  " + r);
                            if (n > 0) { f.Yaz(a[2]); Console.WriteLine($"{n} harf eklendi -> {a[2]}"); } else Console.WriteLine("Eksik Türkçe harf yok.");
                            return 0;
                        }
                    case "izle-dok":// izle-dok <süreç> <adres> <aranan metin> <çıktı klasörü>
                        Directory.CreateDirectory(a[4]);
                        HataAyiklayici.Durunca = h => Bellek.MetinBloguDok(h, a[3], a[4]);
                        HataAyiklayici.Izle(a[1], new[] { Convert.ToInt64(a[2], 16) }, Path.Combine(a[4], "kayit.txt"), 1, 90); return 0;
                    case "izle":HataAyiklayici.Izle(a[1], a[2].Split(',').Select(x => Convert.ToInt64(x, 16)).ToArray(), a[3], int.Parse(a[4]), a.Length > 5 ? int.Parse(a[5]) : 60); return 0;
                    case "bellek-yakala": Bellek.Yakala(a[1], a[2], a[3], a.Length > 4 ? int.Parse(a[4]) : 60); return 0;
                    default: Yardim(); return 1;
                }
            }
            catch (Exception e) { Console.Error.WriteLine("HATA: " + e); return 2; }
        }

        static string Secenek(string[] a, string ad)
        {
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == ad) return a[i + 1];
            return null;
        }

        static void Yardim()
        {
            Console.WriteLine("TurkceYamaArac komutları:");
            Console.WriteLine("  unreal-dok <oyun klasörü> <paket klasörü> [--aes anahtar]   metinleri <hedef>.tsv olarak çıkarır");
            Console.WriteLine("  unreal-kur <oyun klasörü> <paket klasörü> [--aes anahtar]   çeviriyi pak'layıp Paks\\~mods'a kurar");
            Console.WriteLine("  unreal-uret <oyun klasörü> <paket klasörü>                   yalnızca üretir, kurmaz");
            Console.WriteLine("  unreal-kaldir <oyun klasörü>                                 yamayı kaldırır");
            Console.WriteLine("  locres-dok <kaynak(en).locres> <cikti.tsv> [mevcut(tr).locres]");
            Console.WriteLine("  locres-yaz <sablon.locres> <ceviri.tsv> <cikti.locres>");
        }

        /// <summary>TSV: AdAlani \t Anahtar \t Kaynak \t Ceviri  (\n, \t, \\ kaçışlı)</summary>
        public static void LocresDokYaz(string kaynak, string cikti, string mevcut, string hedefAdi)
        {
            var en = Locres.Oku(kaynak);
            var tr = mevcut != null && File.Exists(mevcut) ? Locres.Oku(mevcut) : null;
            var trSoz = new Dictionary<string, string>();
            if (tr != null) foreach (var g in tr.Hepsi()) trSoz[g.AdAlani + "\u0001" + g.Anahtar] = g.Metin;
            var sb = new StringBuilder();
            sb.Append("#AdAlani\tAnahtar\tKaynak\tCeviri\n");
            int n = 0;
            foreach (var g in en.Hepsi())
            {
                trSoz.TryGetValue(g.AdAlani + "\u0001" + g.Anahtar, out var t);
                sb.Append(Tsv.Kac(g.AdAlani)).Append('\t').Append(Tsv.Kac(g.Anahtar)).Append('\t')
                  .Append(Tsv.Kac(g.Metin)).Append('\t').Append(Tsv.Kac(t ?? "")).Append('\n');
                n++;
            }
            File.WriteAllText(cikti, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine($"{n} girdi döküldü (locres sürüm {en.Surum}) -> {cikti}");
        }

        static void LocresYaz(string sablon, string tsv, string cikti)
        {
            var l = Locres.Oku(sablon);
            var c = Tsv.Oku(tsv);
            int deg = 0, bos = 0;
            foreach (var g in l.Hepsi())
            {
                if (c.TryGetValue(g.AdAlani + "\u0001" + g.Anahtar, out var t) && t.Length > 0) { g.Metin = t; deg++; }
                else bos++;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(cikti)));
            l.Yaz(cikti);
            Console.WriteLine($"{deg} çeviri yazıldı, {bos} girdi orijinal kaldı -> {cikti}");
        }
    }

    internal static class Tsv
    {
        public static string Kac(string s) => s.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");
        public static string Coz(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char c = s[++i];
                    sb.Append(c == 'n' ? '\n' : c == 't' ? '\t' : c == 'r' ? '\r' : c);
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }
        /// <summary>AdAlani\u0001Anahtar -> Ceviri</summary>
        public static Dictionary<string, string> Oku(string yol)
        {
            var d = new Dictionary<string, string>();
            foreach (var satir in File.ReadAllLines(yol, Encoding.UTF8))
            {
                if (satir.Length == 0 || satir[0] == '#') continue;
                var p = satir.Split('\t');
                if (p.Length < 4) continue;
                d[Coz(p[0]) + "\u0001" + Coz(p[1])] = Coz(p[3]);
            }
            return d;
        }
    }
}
