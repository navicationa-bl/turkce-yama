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
    /// Sprite tabanlı GameMaker fontlarına Türkçe harf ekler. Harfler, aynı fontun kendi karelerinden
    /// piksel farkıyla üretilir (ör. ş = s + (ç − c)). Kodu değiştirmemek için oyunun Türkçede kullanılmayan
    /// "ev sahibi" karakterlerinin kareleri yeni harflerle değiştirilir; metinde Türkçe harf o karaktere çevrilir.
    /// </summary>
    internal static class SpriteFont
    {
        // Türkçe harf -> (ev sahibi karakter)
        public static readonly Dictionary<char, char> EvSahibi = new Dictionary<char, char>
        {
            ['ş'] = 'ъ', ['ğ'] = 'ы', ['ı'] = 'ь', ['ö'] = 'э',
            ['Ş'] = 'Ъ', ['Ğ'] = 'Ы', ['İ'] = 'Ь', ['Ö'] = 'Э',
        };

        public static string MetneUygula(string s)
        {
            var c = s.ToCharArray();
            for (int i = 0; i < c.Length; i++) if (EvSahibi.TryGetValue(c[i], out var h)) c[i] = h;
            return new string(c);
        }

        sealed class Kare { public int W, H; public byte[] P; public bool Dolu(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && P[(y * W + x) * 4 + 3] > 0; }

        static Kare Oku(TextureWorker tw, UndertaleTexturePageItem it)
        {
            var img = tw.GetTextureFor(it, "k", true);
            var k = new Kare { W = (int)img.Width, H = (int)img.Height };
            k.P = img.GetPixels().ToByteArray(PixelMapping.RGBA);
            return k;
        }

        static Kare Kopya(Kare a) => new Kare { W = a.W, H = a.H, P = (byte[])a.P.Clone() };

        /// <summary>a'da olup b'de olmayan pikseller (aksan).</summary>
        static Kare Fark(Kare a, Kare b)
        {
            var r = new Kare { W = a.W, H = a.H, P = new byte[a.P.Length] };
            for (int y = 0; y < a.H; y++) for (int x = 0; x < a.W; x++)
                    if (a.Dolu(x, y) && !b.Dolu(x, y)) Array.Copy(a.P, (y * a.W + x) * 4, r.P, (y * a.W + x) * 4, 4);
            return r;
        }

        static (int x0, int y0, int x1, int y1) Kutu(Kare k)
        {
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            for (int y = 0; y < k.H; y++) for (int x = 0; x < k.W; x++) if (k.Dolu(x, y)) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
            return (x0, y0, x1, y1);
        }

        /// <summary>taban üstüne aksanı ekler; aksan yatayda tabanın ortasına hizalanır, dikeyde dy kaydırılır.</summary>
        static Kare Birlestir(Kare taban, Kare aksan, int dy, bool ortala)
        {
            var r = Kopya(taban);
            var kt = Kutu(taban); var ka = Kutu(aksan);
            if (ka.x1 < 0) return r;
            int dx = ortala && kt.x1 >= 0 ? ((kt.x0 + kt.x1) - (ka.x0 + ka.x1)) / 2 : 0;
            for (int y = 0; y < aksan.H; y++) for (int x = 0; x < aksan.W; x++)
                {
                    if (!aksan.Dolu(x, y)) continue;
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= r.W || ny >= r.H) continue;
                    Array.Copy(aksan.P, (y * aksan.W + x) * 4, r.P, (ny * r.W + nx) * 4, 4);
                }
            return r;
        }

        /// <summary>Bağlı bileşenler; en üstteki küçük bileşeni (i'nin noktası) ayırır.</summary>
        static (Kare govde, Kare nokta) NoktaAyir(Kare k)
        {
            var etiket = new int[k.W * k.H]; int n = 0; var kutular = new List<(int y0, int y1, int adet)>();
            for (int y = 0; y < k.H; y++) for (int x = 0; x < k.W; x++)
                {
                    if (!k.Dolu(x, y) || etiket[y * k.W + x] != 0) continue;
                    n++; var q = new Queue<(int, int)>(); q.Enqueue((x, y)); etiket[y * k.W + x] = n; int y0 = y, y1 = y, adet = 0;
                    while (q.Count > 0)
                    {
                        var (cx, cy) = q.Dequeue(); adet++; y0 = Math.Min(y0, cy); y1 = Math.Max(y1, cy);
                        foreach (var (ax, ay) in new[] { (cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1) })
                            if (k.Dolu(ax, ay) && etiket[ay * k.W + ax] == 0) { etiket[ay * k.W + ax] = n; q.Enqueue((ax, ay)); }
                    }
                    kutular.Add((y0, y1, adet));
                }
            var govde = new Kare { W = k.W, H = k.H, P = new byte[k.P.Length] };
            var nokta = new Kare { W = k.W, H = k.H, P = new byte[k.P.Length] };
            if (n < 2) { govde = Kopya(k); return (govde, nokta); }
            int ust = Enumerable.Range(1, n).OrderBy(i => kutular[i - 1].y0).First();
            for (int i = 0; i < etiket.Length; i++)
            {
                if (etiket[i] == 0) continue;
                Array.Copy(k.P, i * 4, etiket[i] == ust ? nokta.P : govde.P, i * 4, 4);
            }
            return (govde, nokta);
        }

        /// <summary>
        /// harita: fontun karakter dizisi (kare sırası). Dönüş: düzeltilen sprite sayısı.
        /// </summary>
        public static int Uygula(UndertaleData d, string harita, Func<UndertaleSprite, bool> secici, Action<string> log)
        {
            int Ind(char c) => harita.IndexOf(c);
            using var tw = new TextureWorker();
            var yeniler = new List<(UndertaleSprite spr, int kare, Kare img)>();
            foreach (var spr in d.Sprites.Where(s => s != null && secici(s)))
            {
                if (spr.Textures.Count < harita.Length - 5) { log($"  {spr.Name.Content}: kare sayısı ({spr.Textures.Count}) haritaya uymuyor, atlandı"); continue; }
                Kare K(char c) { int i = Ind(c); return i >= 0 && i < spr.Textures.Count && spr.Textures[i].Texture != null ? Oku(tw, spr.Textures[i].Texture) : null; }
                var s = K('s'); var S = K('S'); var c = K('c'); var C = K('C'); var cc = K('ç'); var CC = K('Ç');
                var g = K('g'); var G = K('G'); var ii = K('i'); var I = K('I'); var o = K('o'); var O = K('O');
                var e = K('e'); var E = K('E'); var ee = K('ë'); var EE = K('Ë'); var EA = K('É');
                var cyI = K('и'); var cyJ = K('й'); var cyII = K('И'); var cyJJ = K('Й');
                if (new[] { s, S, c, C, cc, CC, g, G, ii, I, o, O, e, E, ee, EE }.Any(x => x == null)) { log($"  {spr.Name.Content}: gerekli kareler yok, atlandı"); continue; }
                var cedilla = Fark(cc, c); var Cedilla = Fark(CC, C);
                var dia = Fark(ee, e); var Dia = Fark(EE, E);
                var breve = cyJ != null && cyI != null ? Fark(cyJ, cyI) : null;
                var Breve = cyJJ != null && cyII != null ? Fark(cyJJ, cyII) : breve;
                var (iGovde, iNokta) = NoktaAyir(ii);
                // İ'nin noktası: büyük harf aksan yüksekliğine (É'nin aksanı) taşınır
                int noktaDy = 0;
                if (EA != null) { var acc = Fark(EA, E); var ka = Kutu(acc); var kn = Kutu(iNokta); if (ka.y1 >= 0 && kn.y1 >= 0) noktaDy = ka.y1 - kn.y1; }
                else { var kI = Kutu(I); var kn = Kutu(iNokta); if (kI.y0 >= 0 && kn.y1 >= 0) noktaDy = (kI.y0 - 2) - kn.y1; }
                var uret = new Dictionary<char, Kare>
                {
                    ['ş'] = Birlestir(s, cedilla, 0, true),
                    ['Ş'] = Birlestir(S, Cedilla, 0, true),
                    ['ö'] = Birlestir(o, dia, 0, true),
                    ['Ö'] = Birlestir(O, Dia, 0, true),
                    ['ı'] = iGovde,
                    ['İ'] = Birlestir(I, iNokta, noktaDy, true),
                };
                if (breve != null) { uret['ğ'] = Birlestir(g, breve, 0, true); uret['Ğ'] = Birlestir(G, Breve, 0, true); }
                foreach (var kv in uret)
                {
                    int hi = Ind(EvSahibi[kv.Key]);
                    if (hi < 0 || hi >= spr.Textures.Count) continue;
                    yeniler.Add((spr, hi, kv.Value));
                }
                log($"  {spr.Name.Content}: {uret.Count} Türkçe harf üretildi");
            }
            if (yeniler.Count == 0) return 0;

            // Yeni doku sayfası: kareleri yan yana diz
            int pad = 2, gx = 0, satirH = 0, gy = 0, sayfaW = 2048;
            var yer = new List<(int x, int y)>();
            foreach (var y in yeniler)
            {
                if (gx + y.img.W + pad > sayfaW) { gx = 0; gy += satirH + pad; satirH = 0; }
                yer.Add((gx, gy)); gx += y.img.W + pad; satirH = Math.Max(satirH, y.img.H);
            }
            int sayfaH = gy + satirH + pad; int p2 = 1; while (p2 < sayfaH) p2 *= 2; sayfaH = Math.Max(p2, 16);
            var sayfa = new byte[sayfaW * sayfaH * 4];
            for (int i = 0; i < yeniler.Count; i++)
            {
                var k = yeniler[i].img; var (px, py) = yer[i];
                for (int y = 0; y < k.H; y++) Array.Copy(k.P, y * k.W * 4, sayfa, ((py + y) * sayfaW + px) * 4, k.W * 4);
            }
            using var mi = new MagickImage(sayfa, new PixelReadSettings((uint)sayfaW, (uint)sayfaH, StorageType.Char, PixelMapping.RGBA));
            var dbg = Environment.GetEnvironmentVariable("TY_GLIF_PNG");
            if (!string.IsNullOrEmpty(dbg)) { using var buyuk = (MagickImage)mi.Clone(); buyuk.FilterType = FilterType.Point; buyuk.Resize((uint)(sayfaW * 4), (uint)(sayfaH * 4)); buyuk.Write(dbg, MagickFormat.Png); }
            var tex = new UndertaleEmbeddedTexture();
            tex.Name = d.Strings.MakeString("TurkceYama_Font");
            tex.TextureData.Image = GMImage.FromMagickImage(mi).ConvertToPng();
            tex.TextureWidth = sayfaW; tex.TextureHeight = sayfaH;
            d.EmbeddedTextures.Add(tex);
            // varsayılan doku grubuna ekle (GMS2.3+)
            var grup = d.TextureGroupInfo?.FirstOrDefault();
            grup?.TexturePages?.Add(new UndertaleResourceById<UndertaleEmbeddedTexture, UndertaleChunkTXTR> { Resource = tex });
            for (int i = 0; i < yeniler.Count; i++)
            {
                var (spr, kare, k) = yeniler[i]; var (px, py) = yer[i];
                var it = new UndertaleTexturePageItem
                {
                    Name = d.Strings.MakeString("TurkceYama_Glif" + i),
                    SourceX = (ushort)px, SourceY = (ushort)py, SourceWidth = (ushort)k.W, SourceHeight = (ushort)k.H,
                    TargetX = 0, TargetY = 0, TargetWidth = (ushort)k.W, TargetHeight = (ushort)k.H,
                    BoundingWidth = (ushort)k.W, BoundingHeight = (ushort)k.H, TexturePage = tex
                };
                d.TexturePageItems.Add(it);
                spr.Textures[kare].Texture = it;
            }
            return yeniler.Select(y => y.spr).Distinct().Count();
        }
    }
}
