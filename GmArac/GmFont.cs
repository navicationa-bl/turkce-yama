using System;
using System.Collections.Generic;
using System.Linq;
using ImageMagick;
using UndertaleModLib;
using UndertaleModLib.Models;
using UndertaleModLib.Util;

namespace GmArac
{
    /// <summary>
    /// GameMaker bitmap fontlarına (FONT bölümü) eksik Türkçe harfleri ekler. Harfler fontun kendi gliflerinden
    /// piksel düzeyinde üretilir; yazı tipi her boyutta/ağırlıkta kendi görünümünü korur.
    ///   ş Ş  = s/S + çengel (ç−c)          ö Ö / ü Ü = o/u + iki nokta (ü−u, ä−a, ë−e ...)
    ///   ğ Ğ  = g/G + breve (ă−a, ŭ−u, й−и; yoksa ters çevrilmiş şapka â−a; yoksa çizilir)
    ///   ı    = i'nin noktasız gövdesi       İ = I + i'nin noktası (büyük harf aksan yüksekliğinde)
    ///   ç Ç  = c/C + çengel (ş−s ya da çizilir)
    /// Fontun doku sayfası yeni harflerle birlikte yeni bir sayfaya kopyalanır; mevcut glifler aynı yerde kalır.
    /// </summary>
    internal static class GmFont
    {
        const string Turkce = "çÇğĞıİöÖşŞüÜ";

        sealed class Kare
        {
            public int W, H; public byte[] P;
            public bool Dolu(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && P[(y * W + x) * 4 + 3] > 24;
            public Kare(int w, int h) { W = w; H = h; P = new byte[Math.Max(1, w * h * 4)]; }
            public Kare Kopya() { var k = new Kare(W, H); Array.Copy(P, k.P, P.Length); return k; }
            public (int x0, int y0, int x1, int y1) Kutu()
            {
                int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
                for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (Dolu(x, y)) { x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y); }
                return (x0, y0, x1, y1);
            }
            public bool Bos => Kutu().x1 < 0;
        }

        public static string Ayrinti(UndertaleData d, string ad, string harfler)
        {
            var sb = new System.Text.StringBuilder();
            var f = d.Fonts.First(x => x.Name.Content == ad);
            sb.Append($"{ad}: ascender {f.Ascender} lineheight {f.LineHeight} tex {f.Texture.SourceWidth}x{f.Texture.SourceHeight}\n");
            foreach (var c in harfler)
            {
                var g = f.Glyphs.FirstOrDefault(x => x.Character == c);
                sb.Append(g == null ? $"  {c}: yok\n" : $"  {c}: src ({g.SourceX},{g.SourceY}) {g.SourceWidth}x{g.SourceHeight} shift {g.Shift} offset {g.Offset}\n");
            }
            return sb.ToString();
        }

        public static string Rapor(UndertaleData d)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var f in d.Fonts.Where(f => f != null))
            {
                var var = new HashSet<int>(f.Glyphs.Select(g => (int)g.Character));
                var eksik = new string(Turkce.Where(c => !var.Contains(c)).ToArray());
                sb.Append($"  {f.Name.Content} ({f.DisplayName?.Content} {f.EmSize}{(f.Bold ? " kalın" : "")}): {f.Glyphs.Count} glif, eksik: {(eksik.Length == 0 ? "yok" : eksik)}\n");
            }
            return sb.ToString();
        }

        /// <summary>Tüm fontlara eksik Türkçe harfleri ekler. Dönüş: düzeltilen font sayısı.</summary>
        public static int Uygula(UndertaleData d, Action<string> log)
        {
            using var tw = new TextureWorker();
            int n = 0;
            foreach (var f in d.Fonts.Where(f => f != null && f.Texture != null && f.Glyphs.Count > 0))
            {
                var var = f.Glyphs.ToDictionary(g => (int)g.Character, g => g);
                var eksik = Turkce.Where(c => !var.ContainsKey(c)).ToList();
                if (!var.ContainsKey('a') && !var.ContainsKey('A')) continue; // harf içermeyen (sayı/simge) font
                try { if (Tamamla(d, tw, f, var, eksik, log)) n++; }
                catch (Exception e) { log($"  {f.Name.Content}: atlandı ({e.Message})"); }
            }
            return n;
        }

        static bool Tamamla(UndertaleData d, TextureWorker tw, UndertaleFont f, Dictionary<int, UndertaleFont.Glyph> var, List<char> eksik, Action<string> log)
        {
            using var img = tw.GetTextureFor(f.Texture, "font", false);   // glif koordinatları kaynak dikdörtgene göredir
            int SW = (int)img.Width, SH = (int)img.Height;
            var sayfa = new Kare(SW, SH) { P = img.GetPixels().ToByteArray(PixelMapping.RGBA) };

            Kare G(char c)
            {
                if (!var.TryGetValue(c, out var g)) return null;
                var k = new Kare(g.SourceWidth, g.SourceHeight);
                for (int y = 0; y < g.SourceHeight; y++)
                    for (int x = 0; x < g.SourceWidth; x++)
                    {
                        int sx = g.SourceX + x, sy = g.SourceY + y;
                        if (sx < SW && sy < SH) Array.Copy(sayfa.P, (sy * SW + sx) * 4, k.P, (y * k.W + x) * 4, 4);
                    }
                return k;
            }
            // a'da olup b'de olmayan pikseller (aksan). İki glif aynı yükseklikte, sola hizalı karşılaştırılır.
            Kare Fark(char a, char b)
            {
                var A = G(a); var B = G(b); if (A == null || B == null) return null;
                var r = new Kare(A.W, A.H);
                // gövdeyi en iyi örtüşen yatay kaymayla eşle
                int enIyi = 0, enAz = int.MaxValue;
                for (int dx = -2; dx <= 2; dx++)
                {
                    int fark = 0;
                    for (int y = 0; y < A.H; y++) for (int x = 0; x < A.W; x++) if (A.Dolu(x, y) != B.Dolu(x - dx, y)) fark++;
                    if (fark < enAz) { enAz = fark; enIyi = dx; }
                }
                for (int y = 0; y < A.H; y++) for (int x = 0; x < A.W; x++)
                        if (A.Dolu(x, y) && !B.Dolu(x - enIyi, y)) Array.Copy(A.P, (y * A.W + x) * 4, r.P, (y * A.W + x) * 4, 4);
                return r.Bos ? null : r;
            }
            Kare IlkFark(params (char a, char b)[] l) { foreach (var (a, b) in l) { var k = Fark(a, b); if (k != null) return k; } return null; }

            // Üst / alt aksan parçaları
            var (iGovde, iNokta) = NoktaAyir(G('i'));
            if (iNokta == null && G('.') is Kare nokta && !nokta.Bos) iNokta = Tasi(nokta, Math.Max(0, (Ust(G('i')) ?? Ust(G('x')) ?? 4) - YukseklikOf(nokta) - 1));   // 'i' noktasızsa '.' kullanılır
            var dots = IlkFark(('ü', 'u'), ('ä', 'a'), ('ë', 'e'), ('ö', 'o'), ('ï', 'ı'));
            var Dots = IlkFark(('Ü', 'U'), ('Ä', 'A'), ('Ë', 'E'), ('Ö', 'O')) ?? dots;
            var cengel = IlkFark(('ç', 'c'), ('ş', 's'), ('ţ', 't'), ('ȩ', 'e'));
            var Cengel = IlkFark(('Ç', 'C'), ('Ş', 'S'), ('Ţ', 'T')) ?? cengel;
            var breve = IlkFark(('ă', 'a'), ('ŭ', 'u'), ('ĕ', 'e'), ('й', 'и'), ('ğ', 'g'));
            var Breve = IlkFark(('Ă', 'A'), ('Ŭ', 'U'), ('Ĕ', 'E'), ('Й', 'И'), ('Ğ', 'G'));
            if (breve == null) { var sapka = IlkFark(('â', 'a'), ('ê', 'e'), ('ô', 'o'), ('û', 'u'), ('î', 'ı')); if (sapka != null) breve = DikeyCevir(sapka); }
            if (Breve == null) { var sapka = IlkFark(('Â', 'A'), ('Ê', 'E'), ('Ô', 'O'), ('Û', 'U')); Breve = sapka != null ? DikeyCevir(sapka) : null; }
            // Aksan yükseklikleri: küçük harf aksanı ü noktaları (yoksa i noktası), büyük harf aksanı Ü noktaları
            int kucukY = Ust(dots) ?? Ust(iNokta) ?? 0;
            int buyukY = Ust(Dots != dots ? Dots : null) ?? Math.Max(0, (Ust(G('I')) ?? 2) - 2 - YukseklikOf(iNokta));
            var gNoktaKalin = iNokta != null ? Math.Max(1, iNokta.Kutu().x1 - iNokta.Kutu().x0 + 1) : 2;
            if (breve == null && G('u') != null) breve = BreveCiz(G('u').W, gNoktaKalin, kucukY);
            Breve ??= breve != null ? Tasi(breve, buyukY) : null;
            if (dots == null && iNokta != null) dots = IkiNokta(iNokta, G('u')?.W ?? 6);
            Dots ??= dots != null ? Tasi(dots, buyukY) : null;
            if (cengel == null && G('c') != null) cengel = CengelCiz(G('c'), gNoktaKalin);
            Cengel ??= cengel;

            var yeni = new List<(char c, Kare k, UndertaleFont.Glyph taban)>();
            void Uret(char hedef, char taban, Kare aksan, int? hedefUstY = null)
            {
                if (!eksik.Contains(hedef) || !var.TryGetValue(taban, out var tg)) return;
                var b = G(taban); if (b == null || aksan == null) return;
                var a = hedefUstY.HasValue ? Tasi(aksan, hedefUstY.Value) : aksan;
                yeni.Add((hedef, Birlestir(b, a), tg));
            }
            Uret('ş', 's', cengel); Uret('Ş', 'S', Cengel);
            Uret('ç', 'c', cengel); Uret('Ç', 'C', Cengel);
            Uret('ö', 'o', dots); Uret('Ö', 'O', Dots);
            Uret('ü', 'u', dots); Uret('Ü', 'U', Dots);
            Uret('ğ', 'g', breve); Uret('Ğ', 'G', Breve);
            Uret('İ', 'I', iNokta, buyukY);
            if (eksik.Contains('ı') && iGovde != null && var.TryGetValue('i', out var ig)) yeni.Add(('ı', iGovde, ig));
            if (yeni.Count == 0)
            {
                if (BuyukHarfKurali(f, G, log)) { var s2 = f.Glyphs.OrderBy(g => g.Character).ToList(); f.Glyphs.Clear(); foreach (var g in s2) f.Glyphs.Add(g); return true; }
                if (eksik.Count > 0) log($"  {f.Name.Content}: aksan kaynağı yok, atlandı");
                return false;
            }

            // Yeni doku: eski sayfa + altına yeni glifler
            int pad = 2, gx = 0, gy = SH + pad, satirH = 0;
            var yer = new List<(int x, int y)>();
            int W = Math.Max(64, SW);
            foreach (var y in yeni)
            {
                if (gx + y.k.W + pad > W) { gx = 0; gy += satirH + pad; satirH = 0; }
                yer.Add((gx, gy)); gx += y.k.W + pad; satirH = Math.Max(satirH, y.k.H);
            }
            int H = gy + satirH + pad;
            var buyuk = new byte[W * H * 4];
            for (int y = 0; y < SH; y++) Array.Copy(sayfa.P, y * SW * 4, buyuk, y * W * 4, SW * 4);
            for (int i = 0; i < yeni.Count; i++)
            {
                var k = yeni[i].k; var (px, py) = yer[i];
                for (int y = 0; y < k.H; y++) Array.Copy(k.P, y * k.W * 4, buyuk, ((py + y) * W + px) * 4, k.W * 4);
            }
            using var mi = new MagickImage(buyuk, new PixelReadSettings((uint)W, (uint)H, StorageType.Char, PixelMapping.RGBA));
            var onizleme = Environment.GetEnvironmentVariable("TY_FONT_PNG");
            if (!string.IsNullOrEmpty(onizleme))
            {
                System.IO.Directory.CreateDirectory(onizleme);
                // yeni gliflerin olduğu alt şerit, siyah zemin üstünde
                using var serit = (MagickImage)mi.Clone();
                serit.Crop(new MagickGeometry(0, SH, (uint)W, (uint)(H - SH)));
                serit.BackgroundColor = MagickColors.Black; serit.Alpha(AlphaOption.Remove);
                serit.Write(System.IO.Path.Combine(onizleme, f.Name.Content + ".png"), MagickFormat.Png);
            }
            var tex = new UndertaleEmbeddedTexture { Name = d.Strings.MakeString("TurkceYama_" + f.Name.Content) };
            tex.TextureData.Image = GMImage.FromMagickImage(mi).ConvertToPng();
            tex.TextureWidth = W; tex.TextureHeight = H;
            d.EmbeddedTextures.Add(tex);
            d.TextureGroupInfo?.FirstOrDefault()?.TexturePages?.Add(new UndertaleResourceById<UndertaleEmbeddedTexture, UndertaleChunkTXTR> { Resource = tex });
            var it = new UndertaleTexturePageItem
            {
                Name = d.Strings.MakeString("TurkceYama_" + f.Name.Content + "_sayfa"),
                SourceX = 0, SourceY = 0, SourceWidth = (ushort)W, SourceHeight = (ushort)H,
                TargetX = 0, TargetY = 0, TargetWidth = (ushort)W, TargetHeight = (ushort)H,
                BoundingWidth = (ushort)W, BoundingHeight = (ushort)H, TexturePage = tex
            };
            d.TexturePageItems.Add(it);
            f.Texture = it;
            for (int i = 0; i < yeni.Count; i++)
            {
                var (c, k, t) = yeni[i]; var (px, py) = yer[i];
                f.Glyphs.Add(new UndertaleFont.Glyph
                {
                    Character = c, SourceX = (ushort)px, SourceY = (ushort)py, SourceWidth = (ushort)k.W, SourceHeight = (ushort)k.H,
                    Shift = t.Shift, Offset = t.Offset, Kerning = new()
                });
            }
            BuyukHarfKurali(f, G, log);
            // Çalışma zamanı glifleri karakter koduna göre sıralı bekler
            var sirali = f.Glyphs.OrderBy(g => g.Character).ToList();
            f.Glyphs.Clear(); foreach (var g in sirali) f.Glyphs.Add(g);
            f.RangeEnd = Math.Max(f.RangeEnd, sirali.Max(g => (uint)g.Character));
            log($"  {f.Name.Content}: {string.Concat(yeni.Select(y => y.c))} eklendi");
            return true;
        }

        static bool BuyukHarfKurali(UndertaleFont f, Func<char, Kare> G, Action<string> log)
        {
            // Yalnız büyük harf çizen fontlarda (küçük harfler büyük harf gibi) Türkçe kural: i -> İ, ı -> I.
            // Aksi hâlde "Yeni" kelimesi "YENI" görünür.
            if (!TumuBuyuk(G)) return false;
            {
                var gI = f.Glyphs.FirstOrDefault(g => g.Character == 'İ'); var gi = f.Glyphs.FirstOrDefault(g => g.Character == 'i');
                var gBuyukI = f.Glyphs.FirstOrDefault(g => g.Character == 'I'); var gDotless = f.Glyphs.FirstOrDefault(g => g.Character == 'ı');
                if (gI != null && gi != null) { gi.SourceX = gI.SourceX; gi.SourceY = gI.SourceY; gi.SourceWidth = gI.SourceWidth; gi.SourceHeight = gI.SourceHeight; gi.Shift = gI.Shift; gi.Offset = gI.Offset; }
                if (gBuyukI != null)
                {
                    if (gDotless == null) { gDotless = new UndertaleFont.Glyph { Character = 'ı', Kerning = new() }; f.Glyphs.Add(gDotless); }
                    gDotless.SourceX = gBuyukI.SourceX; gDotless.SourceY = gBuyukI.SourceY; gDotless.SourceWidth = gBuyukI.SourceWidth;
                    gDotless.SourceHeight = gBuyukI.SourceHeight; gDotless.Shift = gBuyukI.Shift; gDotless.Offset = gBuyukI.Offset;
                }
                log($"  {f.Name.Content}: büyük harfli font, i→İ ve ı→I eşlendi");
                return true;
            }
        }

        /// <summary>Küçük harfler büyük harflerle piksel piksel aynıysa font yalnız büyük harf çizer.</summary>
        static bool TumuBuyuk(Func<char, Kare> G)
        {
            int ayni = 0;
            foreach (var (k, b) in new[] { ('a', 'A'), ('e', 'E'), ('r', 'R'), ('n', 'N') })
            {
                var x = G(k); var y = G(b); if (x == null || y == null) return false;
                if (x.W == y.W && x.H == y.H && x.P.SequenceEqual(y.P)) ayni++;
            }
            return ayni == 4;
        }

        static int? Ust(Kare k) { if (k == null) return null; var b = k.Kutu(); return b.x1 < 0 ? null : b.y0; }
        static int YukseklikOf(Kare k) { if (k == null) return 1; var b = k.Kutu(); return b.x1 < 0 ? 1 : b.y1 - b.y0 + 1; }

        /// <summary>Aksanı, üst kenarı hedefUstY olacak şekilde dikeyde taşır.</summary>
        static Kare Tasi(Kare a, int hedefUstY)
        {
            var b = a.Kutu(); if (b.x1 < 0) return a;
            int dy = hedefUstY - b.y0;
            var r = new Kare(a.W, a.H);
            for (int y = 0; y < a.H; y++) for (int x = 0; x < a.W; x++)
                {
                    int ny = y + dy; if (!a.Dolu(x, y) || ny < 0 || ny >= a.H) continue;
                    Array.Copy(a.P, (y * a.W + x) * 4, r.P, (ny * a.W + x) * 4, 4);
                }
            return r;
        }

        static Kare DikeyCevir(Kare a)
        {
            var b = a.Kutu(); var r = new Kare(a.W, a.H);
            for (int y = b.y0; y <= b.y1; y++) for (int x = 0; x < a.W; x++)
                    Array.Copy(a.P, (y * a.W + x) * 4, r.P, ((b.y1 - (y - b.y0)) * a.W + x) * 4, 4);
            return r;
        }

        /// <summary>
        /// taban üstüne aksanı ekler; aksan tabanın görünen gövdesine göre yatayda ortalanır. Pikseller "daha opak olan
        /// kazanır" kuralıyla birleşir (parlamalı/haleli fontlarda aksanın yarı saydam halesi gövdeyi silmez).
        /// Aksan gövdenin dolu piksellerine değiyorsa yer olduğu sürece uzaklaştırılır (üst aksan yukarı, çengel aşağı).
        /// </summary>
        static Kare Birlestir(Kare taban, Kare aksan)
        {
            var kt = taban.Kutu(); var ka = aksan.Kutu();
            int W = Math.Max(taban.W, aksan.W), H = Math.Max(taban.H, aksan.H);
            var r = new Kare(W, H);
            for (int y = 0; y < taban.H; y++) Array.Copy(taban.P, y * taban.W * 4, r.P, y * W * 4, taban.W * 4);
            if (ka.x1 < 0) return r;
            int dx = kt.x1 >= 0 ? ((kt.x0 + kt.x1) - (ka.x0 + ka.x1)) / 2 : 0;
            bool ust = kt.x1 < 0 || (ka.y0 + ka.y1) < (kt.y0 + kt.y1);
            bool Sert(Kare k, int x, int y) => x >= 0 && y >= 0 && x < k.W && y < k.H && k.P[(y * k.W + x) * 4 + 3] > 160;
            bool Degiyor(int dy)
            {
                for (int y = ka.y0; y <= ka.y1; y++) for (int x = ka.x0; x <= ka.x1; x++)
                        if (Sert(aksan, x, y) && (Sert(taban, x + dx, y + dy) || Sert(taban, x + dx, y + dy + (ust ? 1 : -1)))) return true;
                return false;
            }
            int kay = 0;
            for (int adim = 0; adim < H / 4 && Degiyor(kay); adim++)
            {
                int yeniKay = kay + (ust ? -1 : 1);
                if (ka.y0 + yeniKay < 0 || ka.y1 + yeniKay >= H) break;
                kay = yeniKay;
            }
            for (int y = 0; y < aksan.H; y++) for (int x = 0; x < aksan.W; x++)
                {
                    int ia = (y * aksan.W + x) * 4; byte a = aksan.P[ia + 3]; if (a == 0) continue;
                    int nx = x + dx, ny = y + kay; if (nx < 0 || nx >= W || ny < 0 || ny >= H) continue;
                    int ir = (ny * W + nx) * 4;
                    if (a > r.P[ir + 3]) Array.Copy(aksan.P, ia, r.P, ir, 4);
                }
            return r;
        }
        /// <summary>i → (noktasız gövde, nokta). En üstteki bağlı bileşen nokta sayılır.</summary>
        static (Kare govde, Kare nokta) NoktaAyir(Kare k)
        {
            if (k == null) return (null, null);
            var et = new int[k.W * k.H]; int n = 0; var y0s = new List<int>();
            for (int y = 0; y < k.H; y++) for (int x = 0; x < k.W; x++)
                {
                    if (!k.Dolu(x, y) || et[y * k.W + x] != 0) continue;
                    n++; var q = new Queue<(int, int)>(); q.Enqueue((x, y)); et[y * k.W + x] = n; int ust = y;
                    while (q.Count > 0)
                    {
                        var (cx, cy) = q.Dequeue(); ust = Math.Min(ust, cy);
                        foreach (var (ax, ay) in new[] { (cx + 1, cy), (cx - 1, cy), (cx, cy + 1), (cx, cy - 1), (cx + 1, cy + 1), (cx - 1, cy - 1), (cx + 1, cy - 1), (cx - 1, cy + 1) })
                            if (k.Dolu(ax, ay) && et[ay * k.W + ax] == 0) { et[ay * k.W + ax] = n; q.Enqueue((ax, ay)); }
                    }
                    y0s.Add(ust);
                }
            if (n < 2) return (null, null);
            int noktaId = Enumerable.Range(1, n).OrderBy(i => y0s[i - 1]).First();
            var g = new Kare(k.W, k.H); var d = new Kare(k.W, k.H);
            for (int i = 0; i < et.Length; i++) if (et[i] != 0) Array.Copy(k.P, i * 4, et[i] == noktaId ? d.P : g.P, i * 4, 4);
            return (g, d);
        }

        /// <summary>Tek noktadan (i noktası ya da '.') iki nokta üretir; genişlik harf genişliğine göre.</summary>
        static Kare IkiNokta(Kare nokta, int genislik)
        {
            var b = nokta.Kutu(); int w = b.x1 - b.x0 + 1;
            int bosluk = Math.Max(w + 1, (int)Math.Round(genislik * 0.36));
            var r = new Kare(Math.Max(genislik, bosluk + w * 2 + 2), nokta.H);
            int merkez = r.W / 2;
            foreach (int hedefX in new[] { merkez - bosluk / 2 - w / 2 - (w % 2 == 0 ? 0 : 0), merkez + (bosluk + 1) / 2 - w / 2 })
                for (int y = b.y0; y <= b.y1; y++) for (int x = b.x0; x <= b.x1; x++)
                    {
                        int nx = hedefX + (x - b.x0) - w / 2; if (nx < 0 || nx >= r.W || !nokta.Dolu(x, y)) continue;
                        Array.Copy(nokta.P, (y * nokta.W + x) * 4, r.P, (y * r.W + nx) * 4, 4);
                    }
            return r;
        }
        /// <summary>Kaynak yoksa breve'yi yay (parabol) olarak çizer: genişlik harfin ~%55'i, kalınlık i noktası kadar.</summary>
        static Kare BreveCiz(int w, int t, int ustY)
        {
            int bw = Math.Max(3, (int)Math.Round(w * 0.55)); int h = Math.Max(2, Math.Max(t + 1, bw / 3));
            var r = new Kare(Math.Max(w, bw + 2), ustY + h + t + 2);
            int x0 = (r.W - bw) / 2; double yari = (bw - 1) / 2.0;
            void Px(int x, int y) { if (x >= 0 && y >= 0 && x < r.W && y < r.H) { int o = (y * r.W + x) * 4; r.P[o] = r.P[o + 1] = r.P[o + 2] = 255; r.P[o + 3] = 255; } }
            for (int i = 0; i < bw; i++)
            {
                double u = (i - yari) / Math.Max(0.5, yari);           // -1..1
                int y = ustY + (int)Math.Round((h - 1) * (1 - u * u));  // uçlar yukarıda, orta aşağıda
                for (int k = 0; k < t; k++) Px(x0 + i, y + k);
            }
            return r;
        }
        /// <summary>Kaynak yoksa çengeli çizer: harfin alt ortasından aşağı küçük bir kanca.</summary>
        static Kare CengelCiz(Kare c, int t)
        {
            var b = c.Kutu(); int cx = (b.x0 + b.x1) / 2;
            var r = new Kare(c.W, c.H + t * 3 + 2);
            void Px(int x, int y) { if (x >= 0 && y >= 0 && x < r.W && y < r.H) { int o = (y * r.W + x) * 4; r.P[o] = r.P[o + 1] = r.P[o + 2] = 255; r.P[o + 3] = 255; } }
            int y0 = b.y1 + 1;
            for (int k = 0; k < t; k++) { Px(cx + k, y0); Px(cx + k, y0 + 1); Px(cx + t + k, y0 + 2); Px(cx + k - 1, y0 + 3); }
            return r;
        }
    }
}
