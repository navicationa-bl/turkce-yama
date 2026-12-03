using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TurkceYamaArac
{
    /// <summary>
    /// Oyunların "anahtar,dil1,dil2,..." biçimindeki CSV metin dosyaları (GameMaker load_csv vb.).
    /// Dosya biçimini (tırnaklar, boşluklar, satır sonları) bozmadan yalnızca seçilen sütunu değiştirir.
    /// </summary>
    internal sealed class MetinCsv
    {
        public sealed class Alan { public int Bas, Son; public string Deger; public bool Tirnakli; }
        public sealed class Kayit { public List<Alan> Alanlar = new List<Alan>(); }

        public string Metin;
        public List<Kayit> Kayitlar = new List<Kayit>();

        public static MetinCsv Oku(string yol)
        {
            var c = new MetinCsv { Metin = File.ReadAllText(yol, new UTF8Encoding(false)) };
            var s = c.Metin; int i = 0;
            while (i < s.Length)
            {
                var k = new Kayit();
                while (true)
                {
                    var a = new Alan { Bas = i };
                    // baştaki boşluklar alanın parçası sayılır ama tırnak tespitinde atlanır
                    int j = i; while (j < s.Length && s[j] == ' ') j++;
                    if (j < s.Length && s[j] == '"')
                    {
                        a.Tirnakli = true; var sb = new StringBuilder(); j++;
                        while (j < s.Length)
                        {
                            if (s[j] == '"')
                            {
                                if (j + 1 < s.Length && s[j + 1] == '"') { sb.Append('"'); j += 2; continue; }
                                // Hoşgörülü: tırnak yalnızca ardından (boşluklardan sonra) virgül/satır sonu/dosya sonu geliyorsa kapatır
                                int q = j + 1; while (q < s.Length && (s[q] == ' ' || s[q] == '\t')) q++;
                                if (q >= s.Length || s[q] == ',' || s[q] == '\r' || s[q] == '\n') { j++; break; }
                                sb.Append('"'); j++; continue;
                            }
                            sb.Append(s[j++]);
                        }
                        while (j < s.Length && s[j] != ',' && s[j] != '\n' && s[j] != '\r') j++;
                        a.Deger = sb.ToString();
                    }
                    else
                    {
                        while (j < s.Length && s[j] != ',' && s[j] != '\n' && s[j] != '\r') j++;
                        a.Deger = s.Substring(i, j - i).Trim();
                    }
                    a.Son = j; k.Alanlar.Add(a); i = j;
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    break;
                }
                while (i < s.Length && (s[i] == '\r' || s[i] == '\n')) i++;
                if (k.Alanlar.Count > 1 || k.Alanlar[0].Deger.Length > 0) c.Kayitlar.Add(k);
            }
            return c;
        }

        /// <summary>
        /// sutun: değiştirilecek alanın sırası (0 = anahtar). degistir: (anahtar, eski) -> yeni ya da null.
        /// beklenenAlan: kayıttaki normal alan sayısı; bundan farklı (tırnakları bozuk) kayıtlara dokunulmaz,
        /// yalnızca "ham" sözlüğünde anahtarı varsa kayıt baştan sona o metinle değiştirilir.
        /// </summary>
        public string Yaz(int sutun, Func<string, string, string> degistir, out int sayi, int beklenenAlan = 0, IDictionary<string, string> ham = null)
        {
            var sb = new StringBuilder(Metin.Length + 1024); int konum = 0; sayi = 0;
            foreach (var k in Kayitlar)
            {
                if (beklenenAlan > 0 && k.Alanlar.Count != beklenenAlan)
                {
                    if (ham != null && ham.TryGetValue(k.Alanlar[0].Deger.Trim(), out var tam))
                    {
                        sb.Append(Metin, konum, k.Alanlar[0].Bas - konum).Append(tam);
                        konum = k.Alanlar[^1].Son; sayi++;
                    }
                    continue;
                }
                if (k.Alanlar.Count <= sutun) continue;
                var a = k.Alanlar[sutun];
                var yeni = degistir(k.Alanlar[0].Deger.Trim(), a.Deger);
                if (yeni == null || yeni == a.Deger) continue;
                sb.Append(Metin, konum, a.Bas - konum);
                int bosluk = 0; while (a.Bas + bosluk < a.Son && Metin[a.Bas + bosluk] == ' ') bosluk++;
                // Oyunların CSV okuyucuları çift tırnağı farklı yorumlayabildiği için düz tırnak yerine tipografik tırnak kullanılır
                sb.Append(' ', bosluk).Append('"').Append(TirnakDuzelt(yeni)).Append('"');
                konum = a.Son; sayi++;
            }
            sb.Append(Metin, konum, Metin.Length - konum);
            return sb.ToString();
        }

        static string TirnakDuzelt(string s)
        {
            if (s.IndexOf('"') < 0) return s;
            var sb = new StringBuilder(s.Length); bool ac = true;
            foreach (var c in s) { if (c == '"') { sb.Append(ac ? '“' : '”'); ac = !ac; } else sb.Append(c); }
            return sb.ToString();
        }
    }
}
