using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace TurkceYama
{
    /// <summary>
    /// Metin bileşenlerine kanca atar. Temel ilke:
    ///  - Bileşene metin YAZILIRKEN (setter) Türkçesi ekrana konur,
    ///  - Oyun kodu metni OKURKEN (getter) orijinal İngilizce döndürülür.
    /// Böylece "text == beklenen" gibi oyun mantığı ve kayıt/çok oyunculu veriler bozulmaz;
    /// oyunun hiçbir dosyası değiştirilmez.
    /// </summary>
    internal static class MetinKancalari
    {
        internal sealed class Kayit
        {
            public string Orijinal;
            public string Cevrilmis;
            public string DaktiloAnahtari;
            public bool? Atla;
        }

        static readonly ConditionalWeakTable<object, Kayit> Kayitlar = new ConditionalWeakTable<object, Kayit>();
        static readonly List<WeakReference> Izlenen = new List<WeakReference>();
        static readonly ConditionalWeakTable<object, object> IzlenenIsaret = new ConditionalWeakTable<object, object>();
        internal static bool Atlat; // true iken kancalar devre dışı (iç kullanım)

        public static void Uygula(Harmony h)
        {
            var on = new HarmonyMethod(typeof(MetinKancalari), nameof(YazOnce));
            var son = new HarmonyMethod(typeof(MetinKancalari), nameof(OkuSonra));

            // UnityEngine.UI.Text
            var uiText = AccessTools.TypeByName("UnityEngine.UI.Text");
            if (uiText != null)
            {
                Yama(h, AccessTools.PropertySetter(uiText, "text"), on, null);
                Yama(h, AccessTools.PropertyGetter(uiText, "text"), null, son);
                Yama(h, AccessTools.Method(uiText, "OnEnable"), null, new HarmonyMethod(typeof(MetinKancalari), nameof(EtkinSonra)));
                // Text, çizerken kendi "text" özelliğini okur: çizim sırasında getter ham (çevrilmiş) metni vermeli.
                var cizim = AccessTools.Method(uiText, "OnPopulateMesh", new[] { AccessTools.TypeByName("UnityEngine.UI.VertexHelper") });
                if (cizim != null)
                    try { h.Patch(cizim, prefix: new HarmonyMethod(typeof(MetinKancalari), nameof(CizimOnce)), finalizer: new HarmonyMethod(typeof(MetinKancalari), nameof(CizimSonra))); }
                    catch (Exception e) { Plugin.Log.LogWarning("OnPopulateMesh kancası: " + e.Message); }
                Plugin.Log.LogInfo("UI.Text kancaları kuruldu.");
            }

            // TextMeshPro (varsa)
            var tmp = AccessTools.TypeByName("TMPro.TMP_Text");
            if (tmp != null)
            {
                Yama(h, AccessTools.PropertySetter(tmp, "text"), on, null);
                Yama(h, AccessTools.PropertyGetter(tmp, "text"), null, son);
                Yama(h, AccessTools.Method(tmp, "SetText", new[] { typeof(string), typeof(bool) }), new HarmonyMethod(typeof(MetinKancalari), nameof(SetTextOnce)), null);
                foreach (var ad in new[] { "TMPro.TextMeshProUGUI", "TMPro.TextMeshPro" })
                {
                    var t = AccessTools.TypeByName(ad);
                    var m = t == null ? null : AccessTools.DeclaredMethod(t, "OnEnable");
                    if (m != null) Yama(h, m, null, new HarmonyMethod(typeof(MetinKancalari), nameof(EtkinSonra)));
                }
                TmpYardimci.YedekMalzemeKancasi(h);
                Plugin.Log.LogInfo("TextMeshPro kancaları kuruldu.");
            }
        }

        static void Yama(Harmony h, MethodBase m, HarmonyMethod on, HarmonyMethod son)
        {
            if (m == null) return;
            try { h.Patch(m, prefix: on, postfix: son); }
            catch (Exception e) { Plugin.Log.LogWarning($"Kanca kurulamadı {m.DeclaringType?.Name}.{m.Name}: {e.Message}"); }
        }

        // ------------------------------------------------------------------
        static void YazOnce(object __instance, ref string value) => Isle(__instance, ref value);
        static void SetTextOnce(object __instance, ref string sourceText) => Isle(__instance, ref sourceText);

        [ThreadStatic] static int _cizimde;
        static void CizimOnce() => _cizimde++;
        static Exception CizimSonra(Exception __exception) { _cizimde--; return __exception; }

        static void OkuSonra(object __instance, ref string __result)
        {
            if (__result == null || _cizimde > 0) return;
            if (Kayitlar.TryGetValue(__instance, out var k) && k.Cevrilmis != null && string.Equals(__result, k.Cevrilmis, StringComparison.Ordinal))
                __result = k.Orijinal;
        }

        static void EtkinSonra(object __instance)
        {
            if (!Plugin.Aktif || Atlat) return;
            try { MetniYenile(__instance as Component); } catch { }
        }

        static void Isle(object bilesen, ref string deger)
        {
            if (Atlat || deger == null) return;
            try
            {
                var k = Kayitlar.GetOrCreateValue(bilesen);
                if (!Plugin.Aktif)
                {
                    k.Orijinal = deger; k.Cevrilmis = null; k.DaktiloAnahtari = null;
                    return;
                }
                if (k.Atla == null) k.Atla = AtlanmaliMi(bilesen as Component);
                if (k.Atla == true) return;

                string onceki = k.Orijinal;
                // Getter orijinali döndürdüğü için bu durum normalde oluşmaz; yine de korunma:
                if (k.Cevrilmis != null && deger == k.Cevrilmis) return;

                // Görünmez kuyruklu daktilo: "Yazılan<alpha=#00>henüz görünmeyen" (satır düzeni baştan sabit kalsın diye metnin
                // tamamı yazılır, kalanı saydam yapılır). Tam metin çevrilir, aynı oranda görünür + kalanı saydam bırakılır.
                int gizli = deger.IndexOf("<alpha=#00>", StringComparison.OrdinalIgnoreCase);
                if (gizli >= 0)
                {
                    string gorunen = ImlecIsaretsiz(deger.Substring(0, gizli));
                    string tam = gorunen + deger.Substring(gizli + 11);
                    string ttam = Ceviri.Cevir(tam);
                    if (ttam != null)
                    {
                        var (on, kalan) = KismiBol(ttam, (double)GorunurUzunluk(gorunen) / Math.Max(1, GorunurUzunluk(tam)));
                        var sonuc = Yazitipi.Uyarla(bilesen, on + (kalan.Length > 0 ? "<alpha=#00>" + kalan : ""));
                        k.Orijinal = deger; k.Cevrilmis = sonuc; deger = sonuc; Izle(bilesen);
                        return;
                    }
                }

                // Daktilo efekti: metin harf harf (bazen sonunda yanıp sönen "█" imleçle) yazılır.
                // Ara adımlar kaydedilmez; sözlükte bu önekle başlayan cümle aranır, çevirisi aynı oranda gösterilir.
                string govde = Imlecsiz(deger, out string imlec);
                string oncekiGovde = onceki == null ? null : Imlecsiz(onceki, out _);
                bool daktiloOlasi = oncekiGovde != null && (
                    govde.Length > oncekiGovde.Length && govde.Length - oncekiGovde.Length <= 24 && govde.StartsWith(oncekiGovde, StringComparison.Ordinal) ||
                    govde.Length <= 2 && govde.Length < oncekiGovde.Length ||
                    govde == oncekiGovde && k.DaktiloAnahtari != null);
                string tr = Ceviri.Cevir(govde, !daktiloOlasi);
                if (tr == null && daktiloOlasi) tr = Daktilo(govde, k);
                else if (tr != null) k.DaktiloAnahtari = null;
                if (tr != null && imlec.Length > 0) tr += imlec;

                k.Orijinal = deger;
                if (tr != null)
                {
                    tr = Yazitipi.Uyarla(bilesen, tr);
                    k.Cevrilmis = tr;
                    deger = tr;
                }
                else k.Cevrilmis = null;
                Izle(bilesen);
            }
            catch (Exception e) { Plugin.Log.LogDebug("Isle hata: " + e); }
        }

        static void Izle(object o)
        {
            if (!(o is UnityEngine.Object)) return;
            if (IzlenenIsaret.TryGetValue(o, out _)) return;
            IzlenenIsaret.Add(o, o);
            Izlenen.Add(new WeakReference(o));
        }

        /// <summary>
        /// Harf harf yazılan metinler (diyalog daktilo efekti) için: önceki değerin bir harf uzatılmış
        /// hali geliyorsa, sözlükte bu önekle başlayan cümleyi bulup çevirisini aynı oranda gösterir.
        /// </summary>
        static string Daktilo(string deger, Kayit k)
        {
            if (deger.Length == 0) return null;
            // Yazılırken açık etiketleri kapatan daktilolar ("...<color=yellow>Rec</color>") için sondaki kapanış etiketleri atılır
            deger = SonKapanislarsiz(deger);
            string anahtar = k.DaktiloAnahtari;
            if (anahtar == null || !anahtar.StartsWith(deger, StringComparison.Ordinal))
                anahtar = Ceviri.OnekAnahtari(deger);
            k.DaktiloAnahtari = anahtar;
            if (anahtar != null)
            {
                string tam = Ceviri.Cevir(anahtar);
                if (tam != null) return KismiZengin(tam, (double)GorunurUzunluk(deger) / Math.Max(1, GorunurUzunluk(anahtar)));
            }
            // Sözlükte yalnız satır satır karşılık varsa: biten satırlar tam, yazılmakta olan son satır önekle çevrilir.
            if (deger.IndexOf('\n') < 0) return null;
            var satirlar = deger.Split('\n');
            bool degisti = false;
            for (int i = 0; i < satirlar.Length; i++)
            {
                var s = satirlar[i];
                if (s.Trim().Length == 0) continue;
                string t = Ceviri.Cevir(s, false);
                if (t == null && i == satirlar.Length - 1)
                {
                    string g = s.Trim();
                    string a = GorunurUzunluk(g) >= 4 ? Ceviri.OnekAnahtari(g) : null;
                    string ta = a == null ? null : Ceviri.Cevir(a, false);
                    if (ta != null) t = KismiZengin(ta, (double)GorunurUzunluk(g) / Math.Max(1, GorunurUzunluk(a)));
                }
                if (t != null) { satirlar[i] = t; degisti = true; }
            }
            return degisti ? string.Join("\n", satirlar) : null;
        }

        const string Imlecler = "█▌▐▋▊▉■▮_|";

        /// <summary>Sondaki daktilo imlecini ("█", "_") ayırır.</summary>
        static string Imlecsiz(string s, out string imlec)
        {
            int son = s.Length;
            while (son > 0 && Imlecler.IndexOf(s[son - 1]) >= 0) son--;
            // "_" ya da "|" tek başına bir metin olabilir; yalnız harften sonra gelirse imleç sayılır
            if (son == 0) { imlec = ""; return s; }
            imlec = s.Substring(son);
            return s.Substring(0, son);
        }

        static readonly System.Text.RegularExpressions.Regex MarkImlec =
            new System.Text.RegularExpressions.Regex("<mark=#[0-9A-Fa-f]{6,8}>(.)</mark>", System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>"&lt;mark=#fff&gt;x&lt;/mark&gt;" biçimli imleci harfin kendisine çevirir.</summary>
        static string ImlecIsaretsiz(string s) => s.IndexOf("<mark", StringComparison.OrdinalIgnoreCase) < 0 ? s : MarkImlec.Replace(s, "$1");

        /// <summary>Metni görünür karakterlerin belirli oranında ikiye böler (etiketler bölünmez).</summary>
        static (string on, string kalan) KismiBol(string s, double oran)
        {
            int hedef = (int)Math.Ceiling(GorunurUzunluk(s) * Math.Min(1.0, oran)), say = 0, i = 0;
            for (; i < s.Length && say < hedef; i++)
            {
                if (s[i] == '<') { int j = s.IndexOf('>', i); if (j > i) { i = j; continue; } }
                say++;
            }
            return (s.Substring(0, i), s.Substring(i));
        }

        static string SonKapanislarsiz(string s)
        {
            while (s.EndsWith(">"))
            {
                int i = s.LastIndexOf("</", StringComparison.Ordinal);
                if (i < 0 || s.IndexOf('>', i) != s.Length - 1) break;
                s = s.Substring(0, i);
            }
            return s;
        }

        static int GorunurUzunluk(string s)
        {
            int n = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '<') { int j = s.IndexOf('>', i); if (j > i) { i = j; continue; } }
                n++;
            }
            return n;
        }

        /// <summary>Zengin metin etiketlerini bölmeden, görünür karakterlerin belirli oranını döndürür.</summary>
        static string KismiZengin(string s, double oran)
        {
            int gorunur = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '<') { int j = s.IndexOf('>', i); if (j > i) { i = j; continue; } }
                gorunur++;
            }
            int hedef = (int)Math.Ceiling(gorunur * Math.Min(1.0, oran));
            var sb = new StringBuilder();
            var acik = new Stack<string>();
            int say = 0;
            for (int i = 0; i < s.Length && say < hedef; i++)
            {
                if (s[i] == '<')
                {
                    int j = s.IndexOf('>', i);
                    if (j > i)
                    {
                        string etiket = s.Substring(i, j - i + 1);
                        sb.Append(etiket);
                        if (etiket.StartsWith("</")) { if (acik.Count > 0) acik.Pop(); }
                        else if (!etiket.EndsWith("/>"))
                        {
                            string ad = etiket.Substring(1, etiket.Length - 2);
                            int es = ad.IndexOfAny(new[] { '=', ' ' });
                            if (es >= 0) ad = ad.Substring(0, es);
                            acik.Push(ad);
                        }
                        i = j; continue;
                    }
                }
                sb.Append(s[i]); say++;
            }
            while (acik.Count > 0) sb.Append("</" + acik.Pop() + ">");
            return sb.ToString();
        }

        /// <summary>Oyuncunun yazı yazdığı giriş kutularının metin bileşenlerine dokunulmaz.</summary>
        static bool AtlanmaliMi(Component c)
        {
            if (c == null) return false;
            try
            {
                var uiInput = c.GetComponentInParent<UnityEngine.UI.InputField>(true);
                if (uiInput != null && ReferenceEquals(uiInput.textComponent, c)) return true;
            }
            catch { }
            try { if (TmpYardimci.Var && TmpYardimci.GirisMetniMi(c)) return true; } catch { }
            return false;
        }

        // ------------------------------------------------------------------
        static readonly Dictionary<Type, PropertyInfo> MetinOzelligi = new Dictionary<Type, PropertyInfo>();

        static PropertyInfo Ozellik(Type t)
        {
            if (!MetinOzelligi.TryGetValue(t, out var p))
                MetinOzelligi[t] = p = t.GetProperty("text", BindingFlags.Public | BindingFlags.Instance);
            return p;
        }

        /// <summary>Bileşenin metnini (orijinalinden) yeniden işler.</summary>
        public static void MetniYenile(Component c)
        {
            if (c == null) return;
            var p = Ozellik(c.GetType());
            if (p == null) return;
            var mevcut = (string)p.GetValue(c, null); // getter orijinali verir
            if (string.IsNullOrEmpty(mevcut)) return;
            p.SetValue(c, mevcut, null);
        }

        /// <summary>Tüm izlenen bileşenleri yeniden çevirir veya (pasifken) orijinale döndürür.</summary>
        public static void HepsiniYenile()
        {
            Ceviri.OnbellekTemizle();
            for (int i = Izlenen.Count - 1; i >= 0; i--)
            {
                var o = Izlenen[i].Target as Component;
                if (o == null) { Izlenen.RemoveAt(i); continue; }
                try
                {
                    if (!Kayitlar.TryGetValue(o, out var k) || k.Orijinal == null) continue;
                    k.Cevrilmis = null; k.DaktiloAnahtari = null;
                    var p = Ozellik(o.GetType());
                    p?.SetValue(o, k.Orijinal, null);
                }
                catch { }
            }
            Tara();
        }

        /// <summary>Sahnedeki (hiç setter'dan geçmemiş, sahneye gömülü) metinleri tarar.</summary>
        public static void Tara()
        {
            if (!Plugin.Aktif) return;
            try
            {
                foreach (var t in UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.Text>(true)) IlkKez(t);
            }
            catch (Exception e) { Plugin.Log.LogDebug("Tara(UI): " + e.Message); }
            if (TmpYardimci.Var)
                try { foreach (var t in TmpYardimci.Hepsi()) IlkKez(t); } catch (Exception e) { Plugin.Log.LogDebug("Tara(TMP): " + e.Message); }
            try
            {
                // TextMesh (3B metin) yerel bir özellik; kanca atılamadığı için tarama ile çevrilir.
                foreach (var t in UnityEngine.Object.FindObjectsOfType<TextMesh>(true)) TextMeshIsle(t);
            }
            catch { }
        }

        static void IlkKez(Component c)
        {
            if (Kayitlar.TryGetValue(c, out var k) && k.Orijinal != null) return;
            MetniYenile(c);
        }

        static void TextMeshIsle(TextMesh t)
        {
            var k = Kayitlar.GetOrCreateValue(t);
            string simdiki = t.text;
            if (simdiki == null || (k.Cevrilmis != null && simdiki == k.Cevrilmis)) return;
            k.Orijinal = simdiki;
            var tr = Ceviri.Cevir(simdiki);
            if (tr == null) { k.Cevrilmis = null; return; }
            tr = Yazitipi.Uyarla(t, tr);
            k.Cevrilmis = tr;
            t.text = tr;
        }

        public static void TextMeshleriGeriAl()
        {
            foreach (var t in UnityEngine.Object.FindObjectsOfType<TextMesh>(true))
                if (Kayitlar.TryGetValue(t, out var k) && k.Cevrilmis != null && t.text == k.Cevrilmis) { t.text = k.Orijinal; k.Cevrilmis = null; }
        }
    }
}
