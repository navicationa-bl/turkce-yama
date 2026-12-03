using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace TurkceYama
{
    internal enum YaziTipiModu
    {
        /// <summary>Eksik harf varsa önce yedek yazı tipi denenir, olmazsa harf benzeri ile değiştirilir.</summary>
        Otomatik,
        /// <summary>Oyunun yazı tipine hiç dokunulmaz; eksik Türkçe harfler en yakın harfle yazılır (ş→s, ğ→g, ı→i).</summary>
        HarfDonustur,
        /// <summary>Hiçbir işlem yapılmaz.</summary>
        Kapali
    }

    internal static class Yazitipi
    {
        public static readonly char[] TurkceHarfler = "şŞğĞıİöÖüÜçÇâÂîÎûÛ".ToCharArray();

        static readonly Dictionary<char, char> Benzer = new Dictionary<char, char>
        {
            {'ş','s'},{'Ş','S'},{'ğ','g'},{'Ğ','G'},{'ı','i'},{'İ','I'},{'ö','o'},{'Ö','O'},
            {'ü','u'},{'Ü','U'},{'ç','c'},{'Ç','C'},{'â','a'},{'Â','A'},{'î','i'},{'Î','I'},{'û','u'},{'Û','U'}
        };

        // Yazı tipi örneği -> eksik harfler
        static readonly Dictionary<int, HashSet<char>> Eksikler = new Dictionary<int, HashSet<char>>();
        static readonly HashSet<int> Raporlanan = new HashSet<int>();

        public static string Uyarla(object bilesen, string metin)
        {
            if (Plugin.YaziModu == YaziTipiModu.Kapali || !TurkceVar(metin)) return metin;
            HashSet<char> eksik = null;
            try
            {
                if (bilesen is UnityEngine.UI.Text ui) eksik = LegacyEksik(ui.font);
                else if (bilesen is TextMesh tm) eksik = LegacyEksik(tm.font);
                else if (TmpYardimci.Var && TmpYardimci.TmpMi(bilesen)) eksik = TmpYardimci.Eksik(bilesen, metin);
            }
            catch (Exception e) { Plugin.Log.LogDebug("Yazitipi: " + e.Message); }
            if (eksik == null || eksik.Count == 0) return metin;
            return Donustur(metin, eksik);
        }

        public static bool TurkceVar(string s)
        {
            foreach (char c in s) if (c > 127 && Benzer.ContainsKey(c)) return true;
            return false;
        }

        public static string Donustur(string s, ICollection<char> eksik)
        {
            var sb = new StringBuilder(s.Length);
            foreach (char c in s) sb.Append(eksik.Contains(c) && Benzer.TryGetValue(c, out var b) ? b : c);
            return sb.ToString();
        }

        static HashSet<char> LegacyEksik(Font f)
        {
            if (f == null) return null;
            int id = f.GetInstanceID();
            if (Eksikler.TryGetValue(id, out var e)) return e;
            e = new HashSet<char>();
            // Dinamik yazı tiplerinde Unity eksik harfi sistem yazı tiplerinden kendisi tamamlar.
            if (Plugin.YaziModu == YaziTipiModu.HarfDonustur || !f.dynamic)
                foreach (var c in TurkceHarfler) if (!f.HasCharacter(c)) e.Add(c);
            Eksikler[id] = e;
            if (Raporlanan.Add(id))
                Plugin.Log.LogInfo($"Yazı tipi '{f.name}' (dinamik={f.dynamic}) eksik Türkçe harf: {(e.Count == 0 ? "yok" : new string(new List<char>(e).ToArray()))}");
            return e;
        }

        public static void Sifirla() { Eksikler.Clear(); TmpYardimci.Sifirla(); }
    }
}
