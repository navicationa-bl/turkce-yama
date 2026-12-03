using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace TurkceYama
{
    /// <summary>
    /// Bellekteki tüm oyun varlıklarının (ScriptableObject, MonoBehaviour, prefab'lerdeki metin bileşenleri)
    /// içindeki yazıları tek dosyaya döker. Çevirmenin elinde oyunun tüm metni olsun diye.
    /// Çıktı biçimi: Kaynak \t Metin (kaçışlı)
    /// </summary>
    internal static class MetinDokumu
    {
        static readonly HashSet<string> Disla = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "UnityEngine", "Unity", "TMPro", "Mirror", "BepInEx", "0Harmony", "System", "mscorlib", "Steamworks", "Mono", "TurkceYama" };

        public static int Dok(string dosya, bool resourcesYukle)
        {
            if (resourcesYukle)
            {
                try { Resources.LoadAll<ScriptableObject>(""); } catch (Exception e) { Plugin.Log.LogWarning("Resources.LoadAll: " + e.Message); }
                try { Resources.LoadAll<GameObject>(""); } catch (Exception e) { Plugin.Log.LogWarning("Resources.LoadAll(GO): " + e.Message); }
            }
            var gorulen = new HashSet<string>(StringComparer.Ordinal);
            var sb = new StringBuilder();
            int n = 0;
            void Ekle(string kaynak, string s)
            {
                if (string.IsNullOrEmpty(s)) return;
                bool harf = false; foreach (char c in s) if (char.IsLetter(c)) { harf = true; break; }
                if (!harf) return;
                // Aynı metin farklı alanlarda geçebilir; alan bazında tekilleştir (nesne adı hariç)
                string alan = System.Text.RegularExpressions.Regex.Replace(kaynak, @"\(.*?\)\)?|\[\d+\]", "");
                if (!gorulen.Add(alan + "\u0001" + s)) return;
                sb.Append(kaynak).Append('\t').Append(Ceviri.Kacir(s)).Append('\n');
                n++;
            }

            foreach (var o in Resources.FindObjectsOfTypeAll<UnityEngine.Object>())
            {
                if (o == null) continue;
                var t = o.GetType();
                if (o is UnityEngine.UI.Text ui) { Ekle("Text:" + Yol(ui), ui.text); continue; }
                if (o is TextMesh tm) { Ekle("TextMesh:" + Yol(tm), tm.text); continue; }
                if (TmpYardimci.Var && TmpYardimci.TmpMi(o)) { Ekle("TMP:" + Yol((Component)o), (string)t.GetProperty("text").GetValue(o, null)); continue; }
                if (!(o is ScriptableObject) && !(o is MonoBehaviour)) continue;
                var asm = t.Assembly.GetName().Name;
                if (DislaMi(asm)) continue;
                try { Gez(o, t.Name + "(" + o.name + ")", 0, Ekle, new HashSet<object>()); } catch { }
            }
            File.WriteAllText(dosya, sb.ToString(), new UTF8Encoding(false));
            return n;
        }

        static bool DislaMi(string asm)
        {
            foreach (var d in Disla) if (asm.StartsWith(d, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static string Yol(Component c)
        {
            try
            {
                var t = c.transform; var s = t.name; int i = 0;
                while (t.parent != null && i++ < 3) { t = t.parent; s = t.name + "/" + s; }
                return s;
            }
            catch { return "?"; }
        }

        static void Gez(object o, string yol, int derinlik, Action<string, string> ekle, HashSet<object> ziyaret)
        {
            if (o == null || derinlik > 6) return;
            var t = o.GetType();
            if (!t.IsValueType && !ziyaret.Add(o)) return;
            for (var tt = t; tt != null && tt != typeof(object) && tt != typeof(MonoBehaviour) && tt != typeof(ScriptableObject); tt = tt.BaseType)
            {
                foreach (var f in tt.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (!f.IsPublic && f.GetCustomAttributes(typeof(SerializeField), true).Length == 0) continue;
                    if (f.IsNotSerialized) continue;
                    object v;
                    try { v = f.GetValue(o); } catch { continue; }
                    Deger(v, f.FieldType, yol + "." + f.Name, derinlik, ekle, ziyaret);
                }
            }
        }

        static void Deger(object v, Type ft, string yol, int derinlik, Action<string, string> ekle, HashSet<object> ziyaret)
        {
            if (v == null) return;
            if (v is string s) { ekle(yol, s); return; }
            if (v is UnityEngine.Object) return; // başka varlığa referans; o ayrıca gezilir
            if (v is IList liste)
            {
                int i = 0;
                foreach (var e in liste) { if (i > 2000) break; Deger(e, e?.GetType(), yol + "[" + i + "]", derinlik + 1, ekle, ziyaret); i++; }
                return;
            }
            var t = v.GetType();
            if (t.IsPrimitive || t.IsEnum || t.Namespace?.StartsWith("UnityEngine") == true) return;
            if (t.GetCustomAttributes(typeof(SerializableAttribute), false).Length == 0) return;
            Gez(v, yol, derinlik + 1, ekle, ziyaret);
        }
    }
}
