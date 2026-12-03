using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ImageMagick;
using UndertaleModLib;
using UndertaleModLib.Models;
using UndertaleModLib.Util;

namespace GmArac
{
    /// <summary>
    /// GameMaker doku (sprite karesi / arka plan) çevirisi.
    ///  Dok:    her sprite karesini "spriteAdı__kare.png", her arka planı "bg__ad.png" olarak döker (tam sınır boyutunda).
    ///  Uygula: paketin Dokular klasöründeki aynı adlı PNG'leri yeni doku sayfalarına dizer ve ilgili kareyi
    ///          yeni sayfa öğesine bağlar. Orijinal sayfalar yerinde kalır; yalnız kopya data.win değişir.
    /// </summary>
    internal static class GmDoku
    {
        public static int Dok(UndertaleData d, string cikti)
        {
            Directory.CreateDirectory(cikti);
            using var tw = new TextureWorker();
            int n = 0;
            foreach (var s in d.Sprites.Where(s => s != null))
            {
                var ad = s.Name.Content;
                if (ad.StartsWith("spr_font", StringComparison.OrdinalIgnoreCase) || ad.Contains("font", StringComparison.OrdinalIgnoreCase)) continue;
                for (int i = 0; i < s.Textures.Count; i++)
                {
                    var t = s.Textures[i]?.Texture; if (t == null || t.BoundingWidth < 8 || t.BoundingHeight < 6) continue;
                    try { using var img = tw.GetTextureFor(t, ad, true); img.Write(Path.Combine(cikti, $"{ad}__{i}.png"), MagickFormat.Png); n++; }
                    catch { }
                }
            }
            foreach (var b in d.Backgrounds.Where(b => b?.Texture != null))
            {
                try { using var img = tw.GetTextureFor(b.Texture, b.Name.Content, true); img.Write(Path.Combine(cikti, $"bg__{b.Name.Content}.png"), MagickFormat.Png); n++; }
                catch { }
            }
            return n;
        }

        public static int Uygula(UndertaleData d, string klasor, Action<string> log)
        {
            if (!Directory.Exists(klasor)) return 0;
            var dosyalar = Directory.GetFiles(klasor, "*.png").Where(f => !Path.GetFileName(f).StartsWith("onizleme_")).ToList();
            if (dosyalar.Count == 0) return 0;
            var spritelar = d.Sprites.Where(s => s != null).ToDictionary(s => s.Name.Content, s => s);
            var arkalar = d.Backgrounds.Where(b => b != null).ToDictionary(b => b.Name.Content, b => b);
            var isler = new List<(MagickImage img, Action<UndertaleTexturePageItem> bagla)>();
            foreach (var f in dosyalar)
            {
                var ad = Path.GetFileNameWithoutExtension(f);
                Action<UndertaleTexturePageItem> bagla = null;
                if (ad.StartsWith("bg__") && arkalar.TryGetValue(ad[4..], out var bg)) bagla = it => bg.Texture = it;
                else
                {
                    int k = ad.LastIndexOf("__");
                    if (k > 0 && int.TryParse(ad[(k + 2)..], out int kare) && spritelar.TryGetValue(ad[..k], out var spr) && kare < spr.Textures.Count)
                        bagla = it => spr.Textures[kare].Texture = it;
                }
                if (bagla == null) continue;
                isler.Add((new MagickImage(f), bagla));
            }
            // Basit raf yerleştirme, 2048 genişliğinde sayfalar
            const int W = 2048, pad = 2;
            int sayfaNo = 0, i = 0;
            while (i < isler.Count)
            {
                int x = 0, y = 0, satirH = 0; var yer = new List<(int idx, int x, int y)>();
                for (; i < isler.Count; i++)
                {
                    var (img, _) = isler[i]; int w = (int)img.Width, h = (int)img.Height;
                    if (w > W) { i++; continue; }
                    if (x + w + pad > W) { x = 0; y += satirH + pad; satirH = 0; }
                    if (y + h + pad > W) break;
                    yer.Add((i, x, y)); x += w + pad; satirH = Math.Max(satirH, h);
                }
                int H = 1; while (H < y + satirH + pad) H *= 2;
                using var sayfa = new MagickImage(MagickColors.Transparent, W, (uint)H);
                foreach (var (idx, px, py) in yer) sayfa.Composite(isler[idx].img, px, py, CompositeOperator.Copy);
                var tex = new UndertaleEmbeddedTexture { Name = d.Strings.MakeString($"TurkceYama_Doku{sayfaNo++}") };
                tex.TextureData.Image = GMImage.FromMagickImage(sayfa).ConvertToPng();
                tex.TextureWidth = W; tex.TextureHeight = H;
                d.EmbeddedTextures.Add(tex);
                d.TextureGroupInfo?.FirstOrDefault()?.TexturePages?.Add(new UndertaleResourceById<UndertaleEmbeddedTexture, UndertaleChunkTXTR> { Resource = tex });
                foreach (var (idx, px, py) in yer)
                {
                    var img = isler[idx].img; ushort w = (ushort)img.Width, h = (ushort)img.Height;
                    var it = new UndertaleTexturePageItem
                    {
                        Name = d.Strings.MakeString($"TurkceYama_DokuOge{idx}"),
                        SourceX = (ushort)px, SourceY = (ushort)py, SourceWidth = w, SourceHeight = h,
                        TargetX = 0, TargetY = 0, TargetWidth = w, TargetHeight = h, BoundingWidth = w, BoundingHeight = h, TexturePage = tex
                    };
                    d.TexturePageItems.Add(it);
                    isler[idx].bagla(it);
                }
            }
            foreach (var (img, _) in isler) img.Dispose();
            log($"{isler.Count} çevrilmiş doku uygulandı ({sayfaNo} yeni sayfa)");
            return isler.Count;
        }
    }
}
