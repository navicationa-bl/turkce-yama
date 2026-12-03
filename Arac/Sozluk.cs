using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TurkceYamaArac
{
    /// <summary>
    /// Tüm motorlar için ortak sözlük (Unity eklentisiyle ve XUnity.AutoTranslator ile aynı biçim):
    ///   Orijinal=Çeviri          (\n \r \t \= \\ kaçışları)
    ///   r:"regex"=$1 ...          (regex; gruplar ayrıca çevrilir)
    ///   // yorum
    /// Eşleşme sırası: tam metin → kırpılmış metin → "@@" / satır parçaları → regex.
    /// </summary>
    public sealed class Sozluk
    {
        readonly Dictionary<string, string> _tam = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly List<(Regex, string)> _regex = new List<(Regex, string)>();
        public int Sayi => _tam.Count + _regex.Count;
        readonly List<string> _anahtarlar = new List<string>();
        /// <summary>Dosyada yazıldığı haliyle anahtarlar (kırpılmış kopyalar hariç).</summary>
        public IEnumerable<string> Anahtarlar => _anahtarlar;
        /// <summary>Dosya sırasıyla (orijinal, çeviri) çiftleri — regex girdileri hariç.</summary>
        public IEnumerable<(string, string)> Ciftler() => _anahtarlar.Distinct().Select(k => (k, _tam[k]));
        public readonly HashSet<string> Kullanilan = new HashSet<string>(StringComparer.Ordinal);

        public static Sozluk Yukle(string klasor)
        {
            var s = new Sozluk();
            if (klasor == null || !Directory.Exists(klasor)) return s;
            foreach (var f in Directory.GetFiles(klasor, "*.txt", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                foreach (var satir in File.ReadAllLines(f, Encoding.UTF8)) s.SatirEkle(satir);
            return s;
        }

        public void SatirEkle(string satir)
        {
            if (string.IsNullOrWhiteSpace(satir) || satir.TrimStart().StartsWith("//")) return;
            int esit = Ayrac(satir);
            if (esit <= 0) return;
            var sol = satir.Substring(0, esit); var sag = Coz(satir.Substring(esit + 1));
            if (sol.StartsWith("r:\"") && sol.EndsWith("\""))
            {
                try { _regex.Add((new Regex(sol.Substring(3, sol.Length - 4).Replace("\\=", "="), RegexOptions.Singleline), sag)); } catch { }
                return;
            }
            var k = Coz(sol);
            if (sag.Length == 0) return;
            _tam[k] = sag;
            _anahtarlar.Add(k);
            var kt = k.Trim();
            if (kt != k && !_tam.ContainsKey(kt)) _tam[kt] = sag.Trim();
        }

        static int Ayrac(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\') { i++; continue; }
                if (s[i] == '=') return i;
            }
            return -1;
        }

        public static string Coz(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char c = s[++i];
                    switch (c) { case 'n': sb.Append('\n'); break; case 'r': sb.Append('\r'); break; case 't': sb.Append('\t'); break; default: sb.Append(c); break; }
                }
                else sb.Append(s[i]);
            }
            return sb.ToString();
        }

        public static string Kac(string s) => s.Replace("\\", "\\\\").Replace("=", "\\=").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");

        /// <summary>Çeviri bulunamazsa null döner.</summary>
        public string Cevir(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            if (_tam.TryGetValue(s, out var t)) { Kullanilan.Add(s); return t; }
            var kt = s.Trim();
            if (kt.Length != s.Length && _tam.TryGetValue(kt, out t))
            {
                Kullanilan.Add(kt);
                int bas = s.Length - s.TrimStart().Length;
                return s.Substring(0, bas) + t + s.Substring(bas + kt.Length);
            }
            foreach (var ay in new[] { "@@", "\r\n", "\n" })
            {
                if (!s.Contains(ay)) continue;
                var p = s.Split(new[] { ay }, StringSplitOptions.None);
                bool hepsi = true; bool biri = false;
                for (int i = 0; i < p.Length; i++)
                {
                    if (p[i].Trim().Length == 0 || !Harf(p[i])) continue;
                    var c = Cevir(p[i]);
                    if (c == null) hepsi = false; else { p[i] = c; biri = true; }
                }
                if (hepsi && biri) return string.Join(ay, p);
            }
            foreach (var (r, sablon) in _regex)
            {
                var m = r.Match(s);
                if (!m.Success || m.Index != 0 || m.Length != s.Length) continue;
                var sonuc = Regex.Replace(sablon, @"\$(\d+)", x =>
                {
                    int g = int.Parse(x.Groups[1].Value);
                    var d = g < m.Groups.Count ? m.Groups[g].Value : "";
                    return Cevir(d) ?? d;
                });
                return sonuc;
            }
            return null;
        }

        static bool Harf(string s) { foreach (var c in s) if (char.IsLetter(c)) return true; return false; }
    }
}
