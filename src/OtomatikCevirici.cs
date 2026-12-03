using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace TurkceYama
{
    /// <summary>
    /// İSTEĞE BAĞLI (varsayılan kapalı): sözlükte bulunmayan metinleri makine çevirisiyle doldurur.
    /// Sonuçlar "Ceviri\zz_otomatik.txt" dosyasına yazılır; dosya elle düzeltilebilir,
    /// elle yazılmış çeviriler her zaman otomatik olanlardan önce gelir.
    /// </summary>
    internal static class OtomatikCevirici
    {
        static readonly Queue<string> Kuyruk = new Queue<string>();
        static readonly HashSet<string> Istenen = new HashSet<string>(StringComparer.Ordinal);
        static string _dosya;
        static bool _calisiyor;
        static int _hata;

        public static void Baslat(string dosya) { _dosya = dosya; }

        public static void Istek(string s)
        {
            if (!Plugin.OtomatikCeviri || _dosya == null || s.Length > 1000) return;
            if (!Istenen.Add(s)) return;
            Kuyruk.Enqueue(s);
            var ev = Plugin.Ev;
            if (!_calisiyor && ev != null) ev.StartCoroutine(Isle());
        }

        static IEnumerator Isle()
        {
            _calisiyor = true;
            bool degisti = false;
            while (Kuyruk.Count > 0 && _hata < 10)
            {
                string s = Kuyruk.Dequeue();
                string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=" + Plugin.KaynakDil + "&tl=tr&dt=t&q=" + Uri.EscapeDataString(s);
                using (var r = UnityWebRequest.Get(url))
                {
                    r.timeout = 15;
                    yield return r.SendWebRequest();
                    if (r.result != UnityWebRequest.Result.Success) { _hata++; Plugin.Log.LogWarning("Otomatik çeviri hatası: " + r.error); yield return new WaitForSecondsRealtime(3f); continue; }
                    string tr = Ayikla(r.downloadHandler.text);
                    if (!string.IsNullOrEmpty(tr) && tr != s)
                    {
                        Ceviri.Ekle(s, tr);
                        try { File.AppendAllText(_dosya, Ceviri.Kacir(s) + "=" + Ceviri.Kacir(tr) + "\n", new UTF8Encoding(false)); } catch { }
                        degisti = true;
                    }
                }
                yield return new WaitForSecondsRealtime(0.4f);
                if (degisti && Kuyruk.Count == 0) { MetinKancalari.HepsiniYenile(); degisti = false; }
            }
            if (degisti) MetinKancalari.HepsiniYenile();
            if (_hata >= 10) Plugin.Log.LogWarning("Otomatik çeviri çok fazla hata verdi, bu oturum için durduruldu.");
            _calisiyor = false;
        }

        // Yanıt: [[["çeviri","kaynak",...],["devamı","...",...]],...]
        static string Ayikla(string json)
        {
            var sb = new StringBuilder();
            var m = Regex.Matches(json, "\\[\"((?:[^\"\\\\]|\\\\.)*)\",\"(?:[^\"\\\\]|\\\\.)*\"");
            foreach (Match x in m) sb.Append(Regex.Unescape(x.Groups[1].Value));
            return sb.ToString();
        }
    }
}
