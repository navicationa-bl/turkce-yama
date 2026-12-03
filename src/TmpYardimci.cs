using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace TurkceYama
{
    /// <summary>
    /// TextMeshPro'ya özgü işler. TMP tipleri yalnızca bu sınıfta geçer; oyunda TMP yoksa
    /// bu sınıfın metotları hiç çağrılmaz (Var == false), böylece eklenti TMP'siz oyunlarda da çalışır.
    /// </summary>
    internal static class TmpYardimci
    {
        public static readonly bool Var = AccessTools.TypeByName("TMPro.TMP_Text") != null;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool TmpMi(object o) => o is TMPro.TMP_Text;

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static bool GirisMetniMi(Component c)
        {
            if (!(c is TMPro.TMP_Text)) return false;
            var g = c.GetComponentInParent<TMPro.TMP_InputField>(true);
            return g != null && ReferenceEquals(g.textComponent, c);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static IEnumerable<Component> Hepsi()
        {
            foreach (var t in UnityEngine.Object.FindObjectsOfType<TMPro.TMP_Text>(true)) yield return t;
        }

        static object _yedek; // TMP tipi alan olarak tutulmaz (TMP'siz oyunlarda sınıf yüklenebilsin diye)
        static bool _yedekDenendi;
        static readonly HashSet<int> YedekEklenen = new HashSet<int>();
        static readonly HashSet<int> Raporlanan = new HashSet<int>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static HashSet<char> Eksik(object bilesen, string metin)
        {
            var t = (TMPro.TMP_Text)bilesen;
            var fa = t.font;
            if (fa == null) return null;
            var eksik = new HashSet<char>();
            foreach (char c in metin)
                if (c > 127 && Array.IndexOf(Yazitipi.TurkceHarfler, c) >= 0 && !eksik.Contains(c) && !fa.HasCharacter(c, true, true))
                    eksik.Add(c);

            if (eksik.Count > 0 && Plugin.YaziModu == YaziTipiModu.Otomatik && YedekEklenen.Add(fa.GetInstanceID()))
            {
                var y = Yedek();
                if (y != null)
                {
                    if (fa.fallbackFontAssetTable == null) fa.fallbackFontAssetTable = new List<TMPro.TMP_FontAsset>();
                    if (!fa.fallbackFontAssetTable.Contains(y)) fa.fallbackFontAssetTable.Add(y);
                    eksik.RemoveWhere(c => fa.HasCharacter(c, true, true));
                }
            }
            if (YedekKalinDuzeltilen.Add(fa.GetInstanceID())) YedekKalinDuzelt(fa, 0);
            if (Raporlanan.Add(fa.GetInstanceID()))
                Plugin.Log.LogInfo($"TMP yazı tipi '{fa.name}': harf dönüştürülecek eksikler: {(eksik.Count == 0 ? "yok" : new string(new List<char>(eksik).ToArray()))}");
            return eksik;
        }

        static TMPro.TMP_FontAsset Yedek()
        {
            if (_yedekDenendi) return (TMPro.TMP_FontAsset)_yedek;
            _yedekDenendi = true;
            foreach (var ad in Plugin.YedekYaziTipleri)
            {
                try
                {
                    var f = Font.CreateDynamicFontFromOSFont(ad, 64);
                    if (f == null) continue;
                    var fa = TMPro.TMP_FontAsset.CreateFontAsset(f);
                    if (fa == null) continue;
                    fa.name = "TurkceYama_Yedek_" + ad;
                    if (!fa.HasCharacter('ş', false, true)) continue;
                    // Kalın (<b>) metinde TMP, yedek yazı tipinde kalın yüz yoksa "yapay kalın" çizer; yedeğin malzemesi ana yazı
                    // tipinden kopyalandığı için bu harfler içi boş/görünmez çıkıyor (ULTRAKILL'in kırmızı uyarı yazısı).
                    // Gerçek kalın yüzü ağırlık tablosuna koyunca TMP onu kullanır.
                    KalinEkle(fa, ad);
                    _yedek = fa;
                    Plugin.Log.LogInfo("TMP yedek yazı tipi oluşturuldu: " + ad);
                    break;
                }
                catch (Exception e) { Plugin.Log.LogDebug($"Yedek yazı tipi '{ad}' olmadı: {e.Message}"); }
            }
            if (_yedek == null) Plugin.Log.LogWarning("TMP yedek yazı tipi oluşturulamadı; eksik harfler dönüştürülecek.");
            return (TMPro.TMP_FontAsset)_yedek;
        }

        static readonly HashSet<int> YedekKalinDuzeltilen = new HashSet<int>();

        /// <summary>
        /// Kalın (<b>) metinde ana yazı tipinde olmayan harf yedek yazı tipinden gelir ve TMP onu "yapay kalın" çizer (SDF'yi genişletir).
        /// Yedeğin atlas boşluğu (padding) dar olunca bu harfler içi boş / görünmez çıkar (ULTRAKILL'in kırmızı uyarısındaki ı, ö).
        /// Kalın yüzü olmayan yedeklerde kalın yüz olarak kendisi gösterilir: TMP yapay kalını uygulamaz, harf düzgün (normal kalınlıkta) görünür.
        /// </summary>
        static void YedekKalinDuzelt(TMPro.TMP_FontAsset ana, int derinlik)
        {
            if (ana == null || derinlik > 4) return;
            var liste = new List<TMPro.TMP_FontAsset>();
            if (ana.fallbackFontAssetTable != null) liste.AddRange(ana.fallbackFontAssetTable);
            if (derinlik == 0) try { if (TMPro.TMP_Settings.fallbackFontAssets != null) liste.AddRange(TMPro.TMP_Settings.fallbackFontAssets); } catch { }
            foreach (var y in liste)
            {
                if (y == null || y == ana) continue;
                try
                {
                    var tablo = y.fontWeightTable;
                    if (tablo != null && tablo.Length > 7 && tablo[7].regularTypeface == null)
                    {
                        tablo[7].regularTypeface = y;
                        if (tablo[6].regularTypeface == null) tablo[6].regularTypeface = y;
                        Plugin.Log.LogInfo($"TMP yedek '{y.name}': kalın metinde yapay kalın yerine normal yüz kullanılacak.");
                    }
                }
                catch { }
                YedekKalinDuzelt(y, derinlik + 1);
            }
        }

        static void KalinEkle(TMPro.TMP_FontAsset fa, string ad)
        {
            try
            {
                var f = Font.CreateDynamicFontFromOSFont(new[] { ad + " Bold", ad + " Semibold", "Arial Bold", "Segoe UI Bold" }, 64);
                if (f == null) return;
                var kalin = TMPro.TMP_FontAsset.CreateFontAsset(f);
                if (kalin == null) return;
                kalin.name = "TurkceYama_Yedek_" + ad + "_Kalin";
                var tablo = fa.fontWeightTable;
                if (tablo == null || tablo.Length < 8) return;
                tablo[7].regularTypeface = kalin;   // 700 = Bold
                tablo[6].regularTypeface = kalin;   // 600 = SemiBold
                Plugin.Log.LogInfo($"TMP yedek kalın yüz eklendi: {f.name}");
            }
            catch (Exception e) { Plugin.Log.LogDebug("Kalın yedek: " + e.Message); }
        }

        /// <summary>
        /// TMP yedek malzemeyi ana yazı tipinin malzemesinden kopyalarken SDF oranlarını (ScaleRatio) eski bırakabiliyor;
        /// kalın/gölgeli metinde yedek harfler bozuk çıkar. Oranlar yedek malzemenin kendi değerleriyle yeniden hesaplanır.
        /// </summary>
        public static void YedekMalzemeKancasi(Harmony h)
        {
            try
            {
                var m = AccessTools.Method(AccessTools.TypeByName("TMPro.TMP_MaterialManager"), "GetFallbackMaterial",
                    new[] { typeof(Material), typeof(Material) });
                if (m == null) return;
                h.Patch(m, postfix: new HarmonyMethod(typeof(TmpYardimci), nameof(YedekMalzemeSonra)));
            }
            catch (Exception e) { Plugin.Log.LogDebug("Yedek malzeme kancası: " + e.Message); }
        }

        static void YedekMalzemeSonra(Material __result)
        {
            try { if (__result != null) TMPro.ShaderUtilities.UpdateShaderRatios(__result); } catch { }
        }

        public static void Sifirla() { Raporlanan.Clear(); }

        // ---------- deneme komutları (ototest.txt) ----------
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Listele()
        {
            foreach (var t in UnityEngine.Object.FindObjectsOfType<TMPro.TMP_Text>())
                Plugin.Log.LogInfo($"[TMP] {t.name} font={t.font?.name} mat={t.fontSharedMaterial?.name} stil={t.fontStyle} text='{(t.text ?? "").Replace("\n", "⏎")}'");
        }

        /// <summary>"nesne adı parçası|metin": eşleşen ilk etkin TMP metnine çeviri kancasını atlayarak yazar.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Yaz(string arg)
        {
            var p = arg.Split(new[] { '|' }, 2);
            foreach (var t in UnityEngine.Object.FindObjectsOfType<TMPro.TMP_Text>())
            {
                if (t.name.IndexOf(p[0], StringComparison.OrdinalIgnoreCase) < 0 && (t.text ?? "").IndexOf(p[0], StringComparison.OrdinalIgnoreCase) < 0) continue;
                MetinKancalari.Atlat = true;
                try { t.text = p[1].Replace("\\n", "\n"); } finally { MetinKancalari.Atlat = false; }
                Plugin.Log.LogInfo($"[TMP] yazıldı: {t.name}");
                return;
            }
            Plugin.Log.LogWarning("[TMP] bulunamadı: " + p[0]);
        }
    }
}
