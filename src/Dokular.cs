using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace TurkceYama
{
    /// <summary>
    /// Üzerinde yazı bulunan dokuların (logo, buton, tabela vb.) Türkçeleştirilmesi.
    /// Oyun dosyaları değiştirilmez: oyun bir dokuyu belleğe yüklediğinde, "Dokular" klasöründe
    /// aynı isimde bir PNG varsa dokunun içeriği bellekte o resimle değiştirilir.
    /// Orijinal piksel verisi saklanır, F10 ile orijinale anında geri dönülebilir.
    /// </summary>
    internal static class Dokular
    {
        static string _klasor;
        static readonly Dictionary<string, string> Dosyalar = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<int, WeakReference> Degistirilen = new Dictionary<int, WeakReference>();
        static readonly Dictionary<int, byte[]> Orijinaller = new Dictionary<int, byte[]>();

        public static void Baslat(string klasor)
        {
            _klasor = klasor;
            Directory.CreateDirectory(klasor);
            Yenile();
        }

        public static void Yenile()
        {
            Dosyalar.Clear();
            foreach (var f in Directory.GetFiles(_klasor, "*.png", SearchOption.AllDirectories))
            {
                var ad = Path.GetFileNameWithoutExtension(f);
                if (ad.StartsWith("onizleme_")) continue;
                // AssetStudio aynı adlı dokulara " #yolKimliği" ekler; oyundaki ad eki içermez
                var m = System.Text.RegularExpressions.Regex.Match(ad, @"^(.*) #-?\d+$");
                if (m.Success) { ad = m.Groups[1].Value; if (ad.StartsWith("Texture2D")) continue; if (Dosyalar.ContainsKey(ad)) continue; }
                Dosyalar[ad] = f;
            }
            Plugin.Log.LogInfo($"Doku klasöründe {Dosyalar.Count} değiştirme resmi var.");
        }

        public static void Uygula()
        {
            if (Dosyalar.Count == 0 || !Plugin.Aktif) return;
            Texture2D[] hepsi;
            try { hepsi = Resources.FindObjectsOfTypeAll<Texture2D>(); } catch { return; }
            foreach (var t in hepsi)
            {
                if (t == null || string.IsNullOrEmpty(t.name)) continue;
                int id = t.GetInstanceID();
                if (Degistirilen.TryGetValue(id, out var eski) && ReferenceEquals(eski.Target, t)) continue;
                if (!Dosyalar.TryGetValue(t.name, out var yol)) continue;
                try
                {
                    // Geri alabilmek için orijinali PNG olarak bellekte sakla
                    if (!Orijinaller.ContainsKey(id)) Orijinaller[id] = PngAl(t);
                    var veri = File.ReadAllBytes(yol);
                    var w = t.width; var h = t.height;
                    if (ImageConversion.LoadImage(t, veri, false))
                    {
                        Degistirilen[id] = new WeakReference(t);
                        if (t.width != w || t.height != h)
                            Plugin.Log.LogWarning($"Doku '{t.name}' boyutu farklı ({w}x{h} -> {t.width}x{t.height}); hizalama bozulabilir.");
                        else Plugin.Log.LogInfo($"Doku değiştirildi: {t.name}");
                    }
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Doku '{t.name}' değiştirilemedi: {e.Message}"); }
            }
        }

        public static void GeriAl()
        {
            foreach (var kv in Degistirilen)
            {
                var t = kv.Value.Target as Texture2D;
                if (t != null && Orijinaller.TryGetValue(kv.Key, out var png) && png != null)
                    try { ImageConversion.LoadImage(t, png, false); } catch { }
            }
            Degistirilen.Clear();
        }

        /// <summary>Okunamaz (GPU'da) dokuyu bile RenderTexture üzerinden PNG'ye çevirir.</summary>
        public static byte[] PngAl(Texture t)
        {
            var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var onceki = RenderTexture.active;
            try
            {
                Graphics.Blit(t, rt);
                RenderTexture.active = rt;
                var oku = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false);
                oku.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0);
                oku.Apply();
                var png = ImageConversion.EncodeToPNG(oku);
                UnityEngine.Object.Destroy(oku);
                return png;
            }
            finally
            {
                RenderTexture.active = onceki;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        /// <summary>
        /// Şu an bellekte olan, arayüzde kullanılan dokuları "Dokum\Dokular" klasörüne PNG olarak döker.
        /// Üzerinde yazı olanları düzenleyip aynı isimle "Dokular" klasörüne koymak yeterlidir.
        /// </summary>
        public static int Dok(string hedef, bool sadeceArayuz)
        {
            Directory.CreateDirectory(hedef);
            var adlar = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (sadeceArayuz)
            {
                foreach (var s in Resources.FindObjectsOfTypeAll<Sprite>()) if (s != null && s.texture != null) adlar.Add(s.texture.name);
            }
            int n = 0;
            foreach (var t in Resources.FindObjectsOfTypeAll<Texture2D>())
            {
                if (t == null || string.IsNullOrEmpty(t.name) || t.width < 16 || t.height < 16 || t.width > 4096 || t.height > 4096) continue;
                if (sadeceArayuz && !adlar.Contains(t.name)) continue;
                string ad = string.Join("_", t.name.Split(Path.GetInvalidFileNameChars()));
                string yol = Path.Combine(hedef, ad + ".png");
                if (File.Exists(yol)) continue;
                try { File.WriteAllBytes(yol, PngAl(t)); n++; } catch { }
            }
            return n;
        }
    }
}
