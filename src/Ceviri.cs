using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace TurkceYama
{
    /// <summary>
    /// Sözlük tabanlı çeviri motoru.
    /// Dosya biçimi XUnity.AutoTranslator ile uyumludur:
    ///   Orijinal=Çeviri            (\n, \r, \t, \=, \\ kaçışları)
    ///   Level {0}=Seviye {0}        (sayılar otomatik {0},{1}.. olarak eşlenir)
    ///   r:"^Equip: (.+)$"=Kuşan: $1 (gruplar da ayrıca çevrilmeye çalışılır)
    ///   // yorum satırı
    /// </summary>
    internal static class Ceviri
    {
        static readonly Dictionary<string, string> Tam = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> Kalip = new Dictionary<string, string>(StringComparer.Ordinal);
        // BÜYÜK HARFLİ arayüz metinleri için harf duyarsız yedek ("PLAY" -> "Play=Oyna" -> "OYNA")
        static readonly Dictionary<string, string> TamHarfsiz = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly List<KeyValuePair<Regex, string>> Regexler = new List<KeyValuePair<Regex, string>>();
        static readonly HashSet<string> Ceviriler = new HashSet<string>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> Onbellek = new Dictionary<string, string>(StringComparer.Ordinal);
        static string[] SiraliAnahtarlar = new string[0];
        static bool _siraliKirli;

        static readonly HashSet<string> Kaydedilen = new HashSet<string>(StringComparer.Ordinal);
        static StreamWriter _kayitci;

        static readonly Regex SayiRx = new Regex(@"\d+(?:[.,]\d+)*", RegexOptions.Compiled);
        static readonly Regex YerTutucuRx = new Regex(@"\{(\d+)\}", RegexOptions.Compiled);
        static readonly Regex EtiketRx = new Regex(@"<[^<>]{1,64}>", RegexOptions.Compiled);

        const string Sus = " -=*~[]•·>:_|█▌";

        public static int Sayi =>Tam.Count + Kalip.Count + Regexler.Count;
        public static event Action Degisti;

        public static void Yukle(string klasor)
        {
            Tam.Clear(); TamHarfsiz.Clear(); Kalip.Clear(); Regexler.Clear(); Ceviriler.Clear(); Onbellek.Clear();
            if (!Directory.Exists(klasor)) Directory.CreateDirectory(klasor);
            // Alfabetik sırayla yüklenir; aynı anahtar sonraki dosyada varsa üzerine yazılır.
            foreach (var dosya in Directory.GetFiles(klasor, "*.txt", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                try { DosyaOku(dosya); }
                catch (Exception e) { Plugin.Log.LogError($"Çeviri dosyası okunamadı: {dosya}: {e.Message}"); }
            }
            foreach (var kv in Tam) if (!TamHarfsiz.ContainsKey(kv.Key)) TamHarfsiz[kv.Key] = kv.Value;
            SiraliAnahtarlar = Tam.Keys.Where(k => k.Length >= 4).OrderBy(k => k, StringComparer.Ordinal).ToArray();
            Plugin.Log.LogInfo($"Çeviri yüklendi: {Tam.Count} tam, {Kalip.Count} kalıp, {Regexler.Count} regex.");
            Degisti?.Invoke();
        }

        static void DosyaOku(string dosya)
        {
            foreach (var hamSatir in File.ReadAllLines(dosya, Encoding.UTF8))
            {
                var satir = hamSatir;
                if (satir.Length == 0 || satir.StartsWith("//")) continue;
                int esit = EsittirBul(satir);
                if (esit <= 0) continue;
                string anahtar = satir.Substring(0, esit);
                string deger = Coz(satir.Substring(esit + 1));
                if (deger.Length == 0) continue; // boş çeviri = henüz çevrilmemiş

                if (anahtar.StartsWith("r:\"") && anahtar.EndsWith("\"") && anahtar.Length > 4)
                {
                    try
                    {
                        // Regex desenlerinde ters eğik çizgi regex'e aittir; yalnızca \= çözülür.
                        var desen = anahtar.Substring(3, anahtar.Length - 4).Replace("\\=", "=");
                        var rx = new Regex(desen, RegexOptions.Compiled | RegexOptions.Singleline);
                        Regexler.Add(new KeyValuePair<Regex, string>(rx, deger));
                    }
                    catch (Exception e) { Plugin.Log.LogWarning($"Geçersiz regex: {anahtar}: {e.Message}"); }
                    continue;
                }
                anahtar = Coz(anahtar);
                if (anahtar.Trim().Length == 0) continue;
                var hedef = YerTutucuRx.IsMatch(anahtar) ? Kalip : Tam;
                hedef[anahtar] = deger;
                // Motor baş/son boşlukları kırparak arar; kırpılmış hali de eklenir.
                var kAnahtar = anahtar.Trim();
                if (kAnahtar.Length != anahtar.Length && !hedef.ContainsKey(kAnahtar)) hedef[kAnahtar] = deger.Trim();
                Ceviriler.Add(deger);
                Ceviriler.Add(deger.Trim());
            }
        }

        static int EsittirBul(string s)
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
            if (s.IndexOf('\\') < 0) return s;
            var sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    switch (n)
                    {
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        default: sb.Append(n); break; // \= \\ vb.
                    }
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }

        public static string Kacir(string s) =>
            s.Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t").Replace("=", "\\=");

        static bool TumuBuyuk(string s)
        {
            bool harf = false;
            foreach (char c in s) { if (char.IsLower(c)) return false; if (char.IsLetter(c)) harf = true; }
            return harf;
        }

        /// <summary>Türkçe kurallı büyük harf (i→İ, ı→I); kültür verisine bağlı değil.</summary>
        public static string TrBuyuk(string s)
        {
            var sb = new StringBuilder(s.Length);
            bool etiket = false;
            foreach (char c in s)
            {
                if (c == '<') etiket = true; else if (c == '>') etiket = false;
                sb.Append(etiket ? c : c == 'i' ? 'İ' : c == 'ı' ? 'I' : char.ToUpperInvariant(c));
            }
            return sb.ToString();
        }

        static bool HarfVar(string s)
        {
            foreach (char c in s) if (char.IsLetter(c)) return true;
            return false;
        }

        /// <summary>Çeviri döndürür; değişiklik yoksa null.</summary>
        public static string Cevir(string s) => Cevir(s, true);

        public static string Cevir(string s, bool kaydet)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 6000 || !HarfVar(s)) return null;
            if (Onbellek.TryGetValue(s, out var o)) return o;
            if (!kaydet)
            {
                // Kayıt yapmadan yalnızca birebir/kalıp eşleşmesine bak (önbelleğe yazma).
                return Tam.TryGetValue(s, out var t0) ? t0 : Butun(s);
            }
            if (Ceviriler.Contains(s)) { Onbellek[s] = null; return null; }

            var eksik = new List<string>();
            string r = Tam.TryGetValue(s, out var tamEslesme) ? tamEslesme : (Butun(s) ?? Satirlar(s, eksik));
            if (r == null && eksik.Count == 0) eksik.Add(s);
            if (eksik.Count > 0) foreach (var e in eksik) Kaydet(e);
            if (r == s) r = null;
            if (Onbellek.Count > 50000) Onbellek.Clear();
            Onbellek[s] = r;
            return r;
        }

        /// <summary>Metni bir bütün olarak çevirmeyi dener (baş/son boşluklar korunur).</summary>
        static string Butun(string s)
        {
            int bas = 0, son = s.Length;
            while (bas < son && char.IsWhiteSpace(s[bas])) bas++;
            while (son > bas && char.IsWhiteSpace(s[son - 1])) son--;
            if (bas >= son) return null;
            string cekirdek = s.Substring(bas, son - bas);
            string t = Cekirdek(cekirdek);
            if (t == null) return null;
            return s.Substring(0, bas) + t + s.Substring(son);
        }

        static string Cekirdek(string c)
        {
            if (Tam.TryGetValue(c, out var t)) return t;
            // (çevirisi kendisiyle aynı olan marka adları - Discord=Discord - Türkçe büyük harfe çevrilmez: DİSCORD olmasın)
            if (TumuBuyuk(c) && TamHarfsiz.TryGetValue(c, out var tb))
                return string.Equals(tb, c, StringComparison.OrdinalIgnoreCase) ? c : TrBuyuk(tb);

            // Süslü başlıklar: "--DIFFICULTY--", "[ PAUSED ]", "* NEW *", "> Start" -> süs korunur, çekirdek çevrilir
            int sb0 = 0, ss0 = c.Length;
            while (sb0 < ss0 && Sus.IndexOf(c[sb0]) >= 0) sb0++;
            while (ss0 > sb0 && Sus.IndexOf(c[ss0 - 1]) >= 0) ss0--;
            if ((sb0 > 0 || ss0 < c.Length) && ss0 - sb0 >= 2)
            {
                var ic = Cekirdek(c.Substring(sb0, ss0 - sb0));
                if (ic != null) return c.Substring(0, sb0) + ic + c.Substring(ss0);
            }

            if (Kalip.Count > 0 && SayiRx.IsMatch(c))
            {
                var sayilar = new List<string>();
                string kalip = SayiRx.Replace(c, m => { sayilar.Add(m.Value); return "{" + (sayilar.Count - 1) + "}"; });
                if (Kalip.TryGetValue(kalip, out var kt))
                    return YerTutucuRx.Replace(kt, m => { int i = int.Parse(m.Groups[1].Value); return i < sayilar.Count ? sayilar[i] : m.Value; });
            }

            foreach (var kv in Regexler)
            {
                var m = kv.Key.Match(c);
                if (!m.Success) continue;
                string sonuc = Regex.Replace(kv.Value, @"\$(\d+)", g =>
                {
                    int i = int.Parse(g.Groups[1].Value);
                    if (i >= m.Groups.Count) return g.Value;
                    string grup = m.Groups[i].Value;
                    return Butun(grup) ?? grup;
                });
                return c.Substring(0, m.Index) + sonuc + c.Substring(m.Index + m.Length);
            }
            return null;
        }

        /// <summary>Satır satır, satır içinde de zengin metin etiketlerinin arasındaki parçalar halinde çevirir.</summary>
        static string Satirlar(string s, List<string> eksik)
        {
            bool degisti = false;
            var satirlar = s.Split('\n');
            if (satirlar.Length > 1)
            {
                for (int i = 0; i < satirlar.Length; i++)
                {
                    var sat = satirlar[i];
                    if (!HarfVar(sat)) continue;
                    var t = Butun(sat) ?? Parcalar(sat, eksik);
                    if (t != null) { satirlar[i] = t; degisti = true; }
                }
                return degisti ? string.Join("\n", satirlar) : null;
            }
            return Parcalar(s, eksik);
        }

        static string Parcalar(string s, List<string> eksik)
        {
            var eslesmeler = EtiketRx.Matches(s);
            if (eslesmeler.Count == 0) { if (HarfVar(s)) eksik.Add(s.Trim()); return null; }
            var sb = new StringBuilder(s.Length + 16);
            int konum = 0; bool degisti = false, eksikVar = false;
            void Parca(string p)
            {
                if (p.Length == 0) return;
                if (!HarfVar(p)) { sb.Append(p); return; }
                var t = Butun(p);
                if (t != null) { sb.Append(t); degisti = true; }
                else { sb.Append(p); eksikVar = true; }
            }
            foreach (Match m in eslesmeler)
            {
                Parca(s.Substring(konum, m.Index - konum));
                sb.Append(m.Value);
                konum = m.Index + m.Length;
            }
            Parca(s.Substring(konum));
            // Eksik parça varsa cümlenin tamamı (etiketleriyle) kaydedilir: "Enemies <color=red>can hurt</color> other..."
            // tek parça olarak çevrilince Türkçe söz dizimi korunur.
            if (eksikVar) eksik.Add(s.Trim());
            return degisti ? sb.ToString() : null;
        }

        /// <summary>Daktilo efekti için: verilen önekle başlayan bir sözlük anahtarı bulur.</summary>
        public static string OnekAnahtari(string onek)
        {
            if (_siraliKirli) { _siraliKirli = false; SiraliAnahtarlar = Tam.Keys.Where(k => k.Length >= 4).OrderBy(k => k, StringComparer.Ordinal).ToArray(); }
            var dizi = SiraliAnahtarlar;
            int lo = 0, hi = dizi.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (string.CompareOrdinal(dizi[mid], onek) < 0) lo = mid + 1; else hi = mid;
            }
            if (lo < dizi.Length && dizi[lo].StartsWith(onek, StringComparison.Ordinal)) return dizi[lo];
            return null;
        }

        public static bool TamVar(string anahtar) => Tam.ContainsKey(anahtar);

        // ---------- Çevrilmemiş metinlerin kaydı ----------
        public static void KayitAc(string dosya)
        {
            try
            {
                if (File.Exists(dosya))
                    foreach (var l in File.ReadAllLines(dosya, Encoding.UTF8))
                    {
                        int e = EsittirBul(l);
                        if (e > 0) Kaydedilen.Add(Coz(l.Substring(0, e)));
                    }
                _kayitci = new StreamWriter(dosya, true, new UTF8Encoding(false)) { AutoFlush = true };
            }
            catch (Exception e) { Plugin.Log.LogWarning("Kayıt dosyası açılamadı: " + e.Message); }
        }

        static readonly char[] TurkceOzel = "şŞğĞıİ".ToCharArray();

        static void Kaydet(string s)
        {
            if (_kayitci == null || string.IsNullOrEmpty(s) || s.Length > 3000 || !HarfVar(s)) return;
            if (s.IndexOfAny(TurkceOzel) >= 0) return; // zaten Türkçe (kaynakta çevrilmiş metnin parçası)
            // Sayılar kalıba dönüştürülerek kaydedilir: "Level 12" -> "Level {0}"
            int n = 0;
            string k = SayiRx.Replace(s, m => "{" + (n++) + "}");
            if (Tam.ContainsKey(s) || Kalip.ContainsKey(k) || Ceviriler.Contains(s)) return;
            if (!Kaydedilen.Add(k)) return;
            try { _kayitci.WriteLine(Kacir(k) + "="); } catch { }
            OtomatikCevirici.Istek(s);
        }

        /// <summary>Çalışma anında yeni çeviri ekler (otomatik çeviri vb.).</summary>
        public static void Ekle(string anahtar, string deger)
        {
            if (string.IsNullOrEmpty(deger)) return;
            if (YerTutucuRx.IsMatch(anahtar)) Kalip[anahtar] = deger; else { Tam[anahtar] = deger; _siraliKirli = true; }
            Ceviriler.Add(deger);
            Onbellek.Clear();
        }

        public static void OnbellekTemizle() => Onbellek.Clear();
    }
}
