using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UndertaleModLib;
using UndertaleModLib.Models;
using TurkceYamaArac;

namespace GmArac
{
    /// <summary>
    /// GameMaker (VM, data.win) adaptörü — açık kaynak UndertaleModLib ile.
    /// Orijinal data.win'e dokunulmaz; değiştirilmiş kopya ayrı bir dosyaya yazılır.
    /// </summary>
    internal static class Program
    {
        static int Main(string[] a)
        {
            Console.OutputEncoding = Encoding.UTF8;
            try
            {
                switch (a[0])
                {
                    case "api":
                        foreach (var tn in a.Skip(1))
                        {
                            var t = typeof(UndertaleData).Assembly.GetType(tn);
                            Console.WriteLine("== " + tn + (t == null ? " (yok)" : ""));
                            if (t == null) continue;
                            foreach (var m in t.GetMembers(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly))
                                if (m is System.Reflection.MethodInfo mi && !mi.IsSpecialName || m is System.Reflection.PropertyInfo || m is System.Reflection.ConstructorInfo) Console.WriteLine("  " + m);
                        }
                        return 0;
                    case "analiz": Analiz(a[1], a[2]); return 0;
                    case "yama": Yama(a[1], a[2], a[3], a[4]); return 0;
                    case "metin-dok": MetinDok(a[1], a[2], a[3]); return 0;   // metin-dok <data.win> <kod adı deseni (ENUS)> <şablon.txt>
                    case "doku-dok": Console.WriteLine(GmDoku.Dok(Yukle(a[1]), a[2]) + " doku döküldü"); return 0;   // doku-dok <data.win> <çıktı klasörü>
                    case "fontlar": Console.Write(a.Length > 3 ? GmFont.Ayrinti(Yukle(a[1]), a[2], a[3]) : GmFont.Rapor(Yukle(a[1]))); return 0;   // fontlar <data.win>
                    case "kur": return Kurulum.Kur(a[1], a[2], a.Contains("--yerinde") ? true : a.Contains("--kopya") ? false : null); // kur <oyun> <paket> [--yerinde|--kopya]
                    case "kaldir": return Kurulum.Kaldir(a[1]);      // kaldir <paket klasörü>
                    default: Console.WriteLine("komutlar: analiz | yama | metin-dok | kur <oyun klasörü> <paket> | kaldir <paket>"); return 1;
                }
            }
            catch (Exception e) { Console.Error.WriteLine("HATA: " + e); return 2; }
        }

        public static UndertaleData Yukle(string yol)
        {
            using var fs = File.OpenRead(yol);
            return UndertaleIO.Read(fs, (w, _) => { }, _ => { });
        }

        /// <summary>Kod girdisi -> kullandığı metinler (string push). Alt (child) girdiler atlanır.</summary>
        public static Dictionary<string, List<UndertaleString>> KodMetinleri(UndertaleData d)
        {
            var r = new Dictionary<string, List<UndertaleString>>();
            if (d.Code == null) return r;   // YYC: kod yerel olarak derlenmiş, data.win yalnız varlıkları taşır
            foreach (var c in d.Code)
            {
                if (c == null || c.ParentEntry != null) continue;
                var l = new List<UndertaleString>();
                foreach (var ins in c.Instructions)
                {
                    if (ins.Kind == UndertaleInstruction.Opcode.Push && ins.Type1 == UndertaleInstruction.DataType.String && ins.ValueString?.Resource != null)
                        l.Add(ins.ValueString.Resource);
                }
                if (l.Count > 0) r[c.Name.Content] = l;
            }
            return r;
        }

        /// <summary>Seçilen kodların kullandığı metinleri, kod sırasıyla, "// kod" + "Orijinal=" şablonu olarak yazar.</summary>
        static void MetinDok(string win, string desen, string cikti)
        {
            var d = Yukle(win);
            var km = KodMetinleri(d);
            var gor = new HashSet<string>(); var sb = new StringBuilder(); int n = 0;
            foreach (var kv in km.Where(k => k.Key.Contains(desen)).OrderBy(k => k.Key))
            {
                foreach (var s in kv.Value)
                {
                    var m = s.Content;
                    if (!m.Any(char.IsLetter) || !gor.Add(m)) continue;
                    sb.Append("// ").Append(kv.Key.Replace("gml_GlobalScript_", "").Replace("gml_Script_", "")).Append('\n');
                    sb.Append(Sozluk.Kac(m)).Append("=\n"); n++;
                }
            }
            File.WriteAllText(cikti, sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine($"{n} benzersiz metin -> {cikti}");
        }

        static readonly System.Text.RegularExpressions.Regex Kod = new System.Text.RegularExpressions.Regex(@"[%$^~&*]\d+_", System.Text.RegularExpressions.RegexOptions.Compiled);
        static int Gorunen(string s) => Kod.Replace(s, "").Length;

        /// <summary>
        /// Türkçe metni, orijinaldeki '#' (satır sonu) düzenine göre kutu genişliğine sarar.
        /// Çevirideki '#' korunur; her parça orijinalin en uzun satırını aşmayacak şekilde boşluklardan bölünür.
        /// </summary>
        /// <summary>Portreli konuşma kutusunun bir satırına sığan karakter (Heartbound: ~33).</summary>
        public static int VarsayilanSinir = 33;

        public static string Sar(string orj, string tr)
        {
            if (orj.Contains('@')) return tr;   // seçim satırları (@) elle hizalanır
            if (orj.Contains("   ") || orj.Contains("#  ")) return tr; // boşlukla hizalı/ortalanmış metin ve "#  Seçenek" satırları elle düzenlenir
            // '#' içermeyen metinde kutu genişliği bilinmez: portreli kutunun genişliği güvenli sınırdır
            int sinir = orj.Contains('#') ? orj.Split('#').Max(Gorunen) : VarsayilanSinir;
            if (!orj.Contains('#') && Gorunen(tr) <= sinir) return tr;
            if (sinir < 20) sinir = 20;
            var parcalar = tr.Split('#');
            var sb = new StringBuilder();
            for (int p = 0; p < parcalar.Length; p++)
            {
                if (p > 0) sb.Append('#');
                var kelimeler = parcalar[p].Split(' ');
                int satir = 0; bool ilk = true;
                foreach (var w in kelimeler)
                {
                    int wl = Gorunen(w);
                    // görünmeyen kod parçaları ($1_ gibi) satır kırdırmaz; yoksa boş satır oluşur
                    if (!ilk && wl > 0 && satir + 1 + wl > sinir) { sb.Append(" #"); satir = 0; sb.Append(w); satir = wl; continue; }
                    if (!ilk) { sb.Append(' '); satir++; }
                    sb.Append(w); satir += wl; ilk = false;
                }
            }
            return sb.ToString().Replace(" # ", " #");
        }

        /// <summary>
        /// Sembol (uydurma alfabe) fontlarına geçen kodlar, ör. Heartbound'da "*2_ *3_ *4_". Bu kodlardan sonra gelen bölüm
        /// (bir sonraki "*1_" koduna kadar) yalnızca İngilizce harf, rakam ve boşluk içerebilir: oyunun glyph tablosunda
        /// olmayan karakter (ş, ı, noktalama) "undefined" döndürüp oyunu çökertir. Türkçe harfler en yakın ASCII'ye indirilir.
        /// </summary>
        public static string[] SembolKodlari = Array.Empty<string>();
        public static string SembolGuvenli = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 #";

        static readonly Dictionary<char, char> Ascii = new()
        {
            ['ş'] = 's', ['Ş'] = 'S', ['ğ'] = 'g', ['Ğ'] = 'G', ['ı'] = 'i', ['İ'] = 'I', ['ö'] = 'o', ['Ö'] = 'O',
            ['ü'] = 'u', ['Ü'] = 'U', ['ç'] = 'c', ['Ç'] = 'C', ['â'] = 'a', ['Â'] = 'A', ['î'] = 'i', ['Î'] = 'I', ['û'] = 'u', ['Û'] = 'U',
        };

        public static string SembolBolumleri(string s)
        {
            if (SembolKodlari.Length == 0 || !SembolKodlari.Any(s.Contains)) return s;
            var sb = new StringBuilder(); bool sembol = false; int i = 0;
            while (i < s.Length)
            {
                var m = Kod.Match(s, i);
                if (m.Success && m.Index == i)
                {
                    if (m.Value.StartsWith("*")) sembol = SembolKodlari.Contains(m.Value);
                    sb.Append(m.Value); i += m.Length; continue;
                }
                char c = s[i++];
                if (sembol)
                {
                    if (Ascii.TryGetValue(c, out var a)) c = a;
                    if (SembolGuvenli.IndexOf(c) < 0) continue;   // noktalama vb. atılır
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>
        /// "@A@B@" alternatif metinleri: oyun ikisini aynı uzunlukta bekler (farklıysa çöker).
        /// Her çiftin kısa olanı sonuna boşluk eklenerek eşitlenir.
        /// </summary>
        public static string EsitleAt(string s)
        {
            if (!s.Contains('@')) return s;
            var p = s.Split('@');
            for (int i = 1; i + 1 < p.Length; i += 3)
            {
                int n = Math.Max(p[i].Length, p[i + 1].Length);
                p[i] = p[i].PadRight(n); p[i + 1] = p[i + 1].PadRight(n);
            }
            return string.Join("@", p);
        }

        /// <summary>Kutu 3 satır alır; orijinalden fazla satıra taşan ya da sınırı aşan metinleri raporlar.</summary>
        static string SarSorunu(string orj, string sonuc)
        {
            if (orj.Contains('@') || orj.Contains("   ") || orj.Contains("#  ")) return null;
            int izin = Math.Max(3, orj.Split('#').Length);
            int satir = sonuc.Split('#').Length;
            if (satir > izin) return $"{satir} satır (izin {izin})";
            return null;
        }

        /// <summary>yama &lt;data.win&gt; &lt;sözlük klasörü&gt; &lt;kod deseni&gt; &lt;çıktı.win&gt; [font_haritası]</summary>
        public static (int cevrilen, int eksik) YamaCalistir(string win, string sozlukK, string desen, string cikti) => Yama(win, sozlukK, desen, cikti);

        static (int, int) Yama(string win, string sozlukK, string desen, string cikti)
        {
            var d = Yukle(win);
            var soz = Sozluk.Yukle(sozlukK);
            var km = KodMetinleri(d);
            var uyarilar = new List<string>();
            var islenen = new HashSet<UndertaleString>(); int n = 0; var eksik = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var kv in km.Where(k => k.Key.Contains(desen)))
                foreach (var s in kv.Value)
                {
                    if (!islenen.Add(s) || !s.Content.Any(char.IsLetter)) continue;
                    var t = soz.Cevir(s.Content);
                    if (t == null) { eksik.Add(s.Content); continue; }
                    var sarili = EsitleAt(SembolBolumleri(Sar(s.Content, t)));
                    var sorun = SarSorunu(s.Content, sarili);
                    if (sorun != null) uyarilar.Add($"{sorun}\t{Sozluk.Kac(s.Content)}\t{sarili}");
                    s.Content = SpriteFont.MetneUygula(sarili); n++;
                }
            Console.WriteLine($"{n} metin Türkçeleştirildi, {eksik.Count} çevrilmedi");
            var uyariDosya = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(cikti)), "sarma_uyarilari.txt");
            File.WriteAllLines(uyariDosya, uyarilar, new UTF8Encoding(false));
            Console.WriteLine($"{uyarilar.Count} metin kutuya sığmıyor olabilir -> {uyariDosya}");
            // Sprite font haritası: oyunun font_add_sprite_ext'e verdiği karakter dizisi
            var harita = d.Strings.Select(x => x?.Content).FirstOrDefault(x => x != null && x.StartsWith(" abcdefghijklmnopqrstuvwxyz"));
            if (harita != null)
            {
                int f = SpriteFont.Uygula(d, harita, s => s.Name.Content.StartsWith("spr_font"), Console.WriteLine);
                Console.WriteLine($"{f} sprite fonta Türkçe harf eklendi");
            }
            int bf = GmFont.Uygula(d, Console.WriteLine);
            // Çevrilmiş dokular (paket\Dokular, DokuArac çıktısı)
            GmDoku.Uygula(d, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(sozlukK.TrimEnd('\\'))), "Dokular"), Console.WriteLine);
            Console.WriteLine($"{bf} bitmap fonta Türkçe harf eklendi");
            using (var fs = File.Create(cikti)) UndertaleIO.Write(fs, d);
            Console.WriteLine($"Yazıldı: {cikti} (orijinal dosyaya dokunulmadı)");
            return (n, eksik.Count);
        }

        static void Analiz(string win, string cikti)
        {
            var d = Yukle(win);
            Directory.CreateDirectory(cikti);
            var km = KodMetinleri(d);
            Console.WriteLine($"{d.Code.Count} kod, {km.Count} metin kullanan kök kod, {d.Strings.Count} metin, {d.Fonts.Count} font");
            // Hangi kod hangi dil?
            var diller = new[] { "ENUS", "JAJP", "FRFR", "PTBR", "ESMX", "RURU" };
            var sb = new StringBuilder();
            foreach (var kv in km.OrderBy(k => k.Key))
            {
                var dil = diller.FirstOrDefault(x => kv.Key.EndsWith("_" + x)) ?? "-";
                int harfli = kv.Value.Count(s => s.Content.Contains(' ') && s.Content.Any(char.IsLetter));
                sb.Append(dil).Append('\t').Append(kv.Key).Append('\t').Append(kv.Value.Count).Append('\t').Append(harfli).Append('\n');
            }
            File.WriteAllText(Path.Combine(cikti, "kodlar.tsv"), sb.ToString(), new UTF8Encoding(false));
            Console.WriteLine("kodlar.tsv yazıldı");
        }
    }
}
