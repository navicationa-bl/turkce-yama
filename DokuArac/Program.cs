using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text;
using System.Text.RegularExpressions;
using TurkceYamaArac;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using System.Runtime.InteropServices.WindowsRuntime;

namespace DokuArac
{
    /// <summary>
    /// Doku (texture) çevirisi: üzerinde yazı olan oyun görsellerini bulur, yazıyı Türkçe olarak yeniden çizer.
    ///   doku-cevir &lt;girdi PNG klasörü&gt; &lt;çıktı klasörü&gt; &lt;sözlük klasörü&gt; [--makine]
    /// 1) Windows'un yerleşik OCR'ı (Windows.Media.Ocr, en-US) ile satırlar ve kelime kutuları bulunur
    ///    (küçük görseller OCR için büyütülür).
    /// 2) Gerçek İngilizce satırlar süzülür; çeviri önce sözlükten, yoksa makine çevirisiyle yapılır.
    /// 3) Yazının altındaki zemin çevresinden örneklenerek silinir (düz zemin: medyan renk, desenli: satır satır
    ///    kenarlar arası geçiş), yazı rengi/kalınlığı/hizası ölçülür, Türkçe metin kutuya sığdırılarak çizilir.
    /// 4) Çıktı: aynı adla PNG + doku_rapor.tsv + onizleme_*.png (önce/sonra).
    /// </summary>
    internal static class Program
    {
        static OcrEngine Ocr;
        static readonly HashSet<string> Sozcukler = new(StringComparer.Ordinal);
        static bool SadeceBul;
        static readonly ConcurrentBag<string> Bekleyen = new();
        // logo, filigran, açılış ekranı: marka yazıları çevrilmez
        static readonly Regex Atla = new(@"(?i)unity|watermark|splash|logo|font|atlas", RegexOptions.Compiled); static readonly List<string> Bulunan = new();

        static int Main(string[] a)
        {
            Console.OutputEncoding = Encoding.UTF8;
            if (a.Length < 4 || a[0] != "doku-cevir") { Console.WriteLine("doku-cevir <girdi> <çıktı> <sözlük klasörü> [--makine]"); return 1; }
            Ocr = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US")) ?? OcrEngine.TryCreateFromUserProfileLanguages();
            if (Ocr == null) { Console.Error.WriteLine("Windows OCR kullanılamıyor."); return 2; }
            string girdi = a[1], cikti = a[2]; bool makine = a.Contains("--makine"); SadeceBul = a.Contains("--bul");
            Directory.CreateDirectory(cikti);
            var soz = Sozluk.Yukle(a[3]);
            MakineCeviri.YerelModelKullan = false;   // dokularda zayıf çeviri istemiyoruz: sözlük ya da Google
            var kelimeDosyasi = Environment.GetEnvironmentVariable("TY_KELIMELER") ?? AracYoneticisi.Kelimeler();
            if (File.Exists(kelimeDosyasi)) foreach (var k in File.ReadLines(kelimeDosyasi)) if (k.Length >= 3) Sozcukler.Add(k.Trim());
            var dosyalar = Directory.GetFiles(girdi, "*.png", SearchOption.AllDirectories).ToList();
            Console.WriteLine($"{dosyalar.Count} görsel taranıyor...");
            var rapor = new ConcurrentBag<string>(); var onizleme = new ConcurrentBag<(string ad, Bitmap once, Bitmap sonra)>();
            int bitti = 0, cevrilen = 0;
            Parallel.ForEach(dosyalar, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount / 2) }, f =>
            {
                try
                {
                    var r = Isle(f, soz, makine);
                    if (r != null)
                    {
                        var hedef = Path.Combine(cikti, Path.GetRelativePath(girdi, f));
                        Directory.CreateDirectory(Path.GetDirectoryName(hedef));
                        r.Value.sonuc.Save(hedef, ImageFormat.Png);
                        foreach (var (en, tr) in r.Value.satirlar) rapor.Add($"{Path.GetRelativePath(girdi, f)}\t{en}\t{tr}");
                        if (onizleme.Count < 400) onizleme.Add((Path.GetFileNameWithoutExtension(f), r.Value.once, r.Value.sonuc)); else { r.Value.once.Dispose(); r.Value.sonuc.Dispose(); }
                        Interlocked.Increment(ref cevrilen);
                    }
                }
                catch (Exception e) { Console.WriteLine($"  {Path.GetFileName(f)}: {e.Message}"); }
                int n = Interlocked.Increment(ref bitti); if (n % 200 == 0) Console.WriteLine($"  {n}/{dosyalar.Count}");
            });
            File.WriteAllLines(Path.Combine(cikti, "doku_rapor.tsv"), rapor.OrderBy(x => x), new UTF8Encoding(false));
            if (!SadeceBul) File.WriteAllLines(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(cikti).TrimEnd('\\')), "doku_bekleyen.tsv"),
                Bekleyen.OrderBy(x => x).Prepend("# Görsellerde bulunan ama çevirisi olmayan yazılar. Ceviri\\*.txt içine \"Orijinal=Türkçe\" ekleyip tekrar çalıştırın."), new UTF8Encoding(false));
            var onizK = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(cikti).TrimEnd('\\')), "doku_onizleme");
            Directory.CreateDirectory(onizK); foreach (var e in Directory.GetFiles(onizK, "onizleme_*.png")) File.Delete(e);
            OnizlemeYaz(onizK, onizleme.OrderBy(o => o.ad).ToList());
            if (SadeceBul) File.WriteAllLines(Path.Combine(cikti, "ocr_bulunan.tsv"), Bulunan.OrderBy(x => x), new UTF8Encoding(false));
            Console.WriteLine($"{cevrilen} görselde yazı çevrildi -> {cikti}");
            return 0;
        }

        // ---------------- OCR ----------------
        sealed class Satir { public RectangleF Kutu; public string Metin; public List<RectangleF> Kelimeler = new(); }

        static List<Satir> OcrYap(Bitmap bmp)
        {
            // OCR küçük yazıda zayıf: kısa kenarı 600 pikselin altındaysa büyüt (en çok 4x)
            float olcek = Math.Clamp(600f / Math.Min(bmp.Width, bmp.Height), 1f, 4f);
            if (bmp.Width * olcek > 4000 || bmp.Height * olcek > 4000) olcek = Math.Max(1f, Math.Min(4000f / bmp.Width, 4000f / bmp.Height));
            using var b = new Bitmap((int)(bmp.Width * olcek), (int)(bmp.Height * olcek), PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            {
                // saydam alanlar OCR'ı şaşırtır: yazı rengine zıt bir zemin üstüne bas
                g.Clear(OrtalamaParlaklik(bmp) > 0.5 ? Color.Black : Color.White);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(bmp, 0, 0, b.Width, b.Height);
            }
            var ms = new MemoryStream(); b.Save(ms, ImageFormat.Png); ms.Position = 0;
            var ras = new InMemoryRandomAccessStream();
            ras.WriteAsync(ms.ToArray().AsBuffer()).AsTask().Wait(); ras.Seek(0);
            var dec = BitmapDecoder.CreateAsync(ras).AsTask().Result;
            using var sb = dec.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied).AsTask().Result;
            OcrResult res;
            lock (Ocr) res = Ocr.RecognizeAsync(sb).AsTask().Result;
            var l = new List<Satir>();
            foreach (var line in res.Lines)
            {
                // baştaki/sondaki tek harfli "kelimeler" çoğunlukla desen gürültüsüdür (ör. uyarı şeritleri): at
                var ws = line.Words.ToList();
                while (ws.Count > 1 && ws[0].Text.Trim().Length == 1 && !char.IsDigit(ws[0].Text.Trim()[0])) ws.RemoveAt(0);
                while (ws.Count > 1 && ws[^1].Text.Trim().Length == 1 && !char.IsDigit(ws[^1].Text.Trim()[0])) ws.RemoveAt(ws.Count - 1);
                var s = new Satir { Metin = string.Join(" ", ws.Select(w => w.Text)) };
                foreach (var w in ws)
                    s.Kelimeler.Add(new RectangleF((float)w.BoundingRect.X / olcek, (float)w.BoundingRect.Y / olcek, (float)w.BoundingRect.Width / olcek, (float)w.BoundingRect.Height / olcek));
                if (s.Kelimeler.Count == 0) continue;
                s.Kutu = s.Kelimeler.Aggregate(RectangleF.Union);
                l.Add(s);
            }
            return l;
        }

        static double OrtalamaParlaklik(Bitmap b)
        {
            double t = 0; int n = 0;
            for (int y = 0; y < b.Height; y += Math.Max(1, b.Height / 40)) for (int x = 0; x < b.Width; x += Math.Max(1, b.Width / 40))
                { var c = b.GetPixel(x, y); if (c.A < 40) continue; t += c.GetBrightness(); n++; }
            return n == 0 ? 0.5 : t / n;
        }

        static readonly Regex Kelime = new(@"[A-Za-z]{2,}", RegexOptions.Compiled);
        /// <summary>OCR satırı gerçek (çevrilecek) İngilizce yazı mı? Gürültü, tek harf, sayı, isim elenir.</summary>
        static bool GercekYazi(string s)
        {
            var kel = Kelime.Matches(s).Select(m => m.Value).ToList();
            int harf = s.Count(char.IsLetter);
            if (harf < 3 || harf < s.Replace(" ", "").Length * 0.7) return false;
            if (!kel.Any(k => k.Length >= 3 && k.Any(c => "aeiouyAEIOUY".Contains(c)))) return false;
            // tek kelime ise en az 4 harf ve sözlüğe benzeyen bir yapı (rastgele harf öbeği değil)
            if (kel.Count == 1 && kel[0].Length < 4) return false;
            // Kelimelerin çoğu gerçek İngilizce kelime olmalı (OCR'ın piksel fontlardaki anlamsız okumalarını eler)
            if (Sozcukler.Count > 0)
            {
                var uzun = kel.Where(k => k.Length >= 3).ToList();
                int gecerli = uzun.Count(k => Sozcukler.Contains(k.ToLowerInvariant()));
                if (uzun.Count == 0 || gecerli < Math.Ceiling(uzun.Count * 0.75)) return false;
            }
            return true;
        }

        // ---------------- işleme ----------------
        static (Bitmap once, Bitmap sonuc, List<(string, string)> satirlar)? Isle(string yol, Sozluk soz, bool makine)
        {
            if (Atla.IsMatch(Path.GetFileNameWithoutExtension(yol))) return null;
            using var ham = new Bitmap(yol);
            if (ham.Width < 16 || ham.Height < 8 || ham.Width * ham.Height > 4096 * 4096) return null;
            var bmp = new Bitmap(ham.Width, ham.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp)) g.DrawImage(ham, 0, 0, ham.Width, ham.Height);
            var satirlar = OcrYap(bmp).Where(s => GercekYazi(s.Metin) && s.Kutu.Height >= 5).ToList();
            if (satirlar.Count == 0) { bmp.Dispose(); return null; }
            if (SadeceBul) { lock (Bulunan) foreach (var s in satirlar) Bulunan.Add($"{Path.GetFileName(yol)}\t{s.Metin}"); bmp.Dispose(); return null; }
            var once = (Bitmap)bmp.Clone();
            var yapilan = new List<(string, string)>();
            foreach (var par in Paragraflar(satirlar))
            {
                string en = string.Join(" ", par.Select(s => s.Metin.Trim()));
                string tr = Cevir(en, soz, makine);
                if (tr == null) { Bekleyen.Add($"{Path.GetFileName(yol)}\t{en}"); continue; }
                if (string.Equals(tr.Trim(), en.Trim(), StringComparison.OrdinalIgnoreCase)) continue; // isim/logo: dokunma
                if (par.Count == 1) Yeniden(bmp, par[0], tr);
                else ParagrafYeniden(bmp, par, tr);
                yapilan.Add((en, tr));
            }
            if (yapilan.Count == 0) { bmp.Dispose(); once.Dispose(); return null; }
            return (once, bmp, yapilan);
        }

        static string Cevir(string en, Sozluk soz, bool makine)
        {
            var t = soz.Cevir(en) ?? soz.Cevir(en.ToLowerInvariant()) ?? SozlukBuyukHarf(soz, en);
            if (t != null) return t;
            if (!makine) return null;
            try { return MakineCeviri.MetinCevir(en, p => MakineCeviri.Cevir(p)); } catch { return null; }
        }

        static string SozlukBuyukHarf(Sozluk soz, string en)
        {
            if (!en.Any(char.IsLetter) || en.Where(char.IsLetter).Any(char.IsLower)) return null;
            var ti = new System.Globalization.CultureInfo("en-US").TextInfo;
            var t = soz.Cevir(ti.ToTitleCase(en.ToLowerInvariant())) ?? soz.Cevir(char.ToUpper(en[0]) + en[1..].ToLowerInvariant());
            return t?.ToUpper(new System.Globalization.CultureInfo("tr-TR"));
        }

        /// <summary>Alt alta, aynı hizada ve benzer boydaki satırları paragraf olarak birleştirir.</summary>
        static List<List<Satir>> Paragraflar(List<Satir> l)
        {
            var sirali = l.OrderBy(s => s.Kutu.Top).ThenBy(s => s.Kutu.Left).ToList();
            var gruplar = new List<List<Satir>>();
            foreach (var s in sirali)
            {
                var g = gruplar.LastOrDefault(gr =>
                {
                    var son = gr[^1]; float h = Math.Max(son.Kutu.Height, s.Kutu.Height);
                    float bosluk = s.Kutu.Top - son.Kutu.Bottom;
                    bool hizali = Math.Abs(s.Kutu.Left - son.Kutu.Left) < h * 1.5f || Math.Abs((s.Kutu.Left + s.Kutu.Right) / 2 - (son.Kutu.Left + son.Kutu.Right) / 2) < h * 1.5f;
                    bool benzer = s.Kutu.Height / son.Kutu.Height is > 0.7f and < 1.4f;
                    return bosluk > -h * 0.3f && bosluk < h * 0.9f && hizali && benzer && !son.Metin.TrimEnd().EndsWith(":");
                });
                if (g != null) g.Add(s); else gruplar.Add(new List<Satir> { s });
            }
            return gruplar;
        }

        /// <summary>Paragrafın her satırını siler, Türkçe metni satırların birleşik kutusuna kaydırarak sığdırır.</summary>
        static void ParagrafYeniden(Bitmap bmp, List<Satir> par, string tr)
        {
            var renk = new List<(Color yazi, Color zemin, double doluluk)>();
            foreach (var s in par) renk.Add(Sil(bmp, s.Kutu));
            var birlesik = par.Select(s => s.Kutu).Aggregate(RectangleF.Union);
            var yazi = renk[0].yazi; bool kalin = renk.Average(r => r.doluluk) > 0.33;
            bool buyuk = par.All(s => s.Metin.Where(char.IsLetter).All(char.IsUpper));
            if (buyuk) tr = tr.ToUpper(new System.Globalization.CultureInfo("tr-TR"));
            float satirBoy = par.Average(s => s.Kutu.Height);
            using var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var aile = new FontFamily(kalin ? "Arial Black" : "Segoe UI Semibold");
            var hedef = RectangleF.Inflate(birlesik, 2, Math.Max(2, satirBoy * 0.2f));
            float boy = satirBoy * 0.95f;
            // satır ortaları aynı hizadaysa ortalı, sol kenarlar hizalıysa sola dayalı
            float ortaFark = par.Max(s => (s.Kutu.Left + s.Kutu.Right) / 2) - par.Min(s => (s.Kutu.Left + s.Kutu.Right) / 2);
            float solFark = par.Max(s => s.Kutu.Left) - par.Min(s => s.Kutu.Left);
            var fmt = new StringFormat { Alignment = ortaFark < solFark ? StringAlignment.Center : StringAlignment.Near, LineAlignment = StringAlignment.Center };
            Font font;
            while (true)
            {
                font = new Font(aile, Math.Max(4f, boy), FontStyle.Regular, GraphicsUnit.Pixel);
                var olc = g.MeasureString(tr, font, (int)hedef.Width, fmt);
                if (olc.Height <= hedef.Height || boy <= 4) break;
                font.Dispose(); boy *= 0.93f;
            }
            using (var br = new SolidBrush(yazi)) g.DrawString(tr, font, br, hedef, fmt);
            font.Dispose();
        }

        /// <summary>Kutunun yazısını zeminden örnekleyerek siler; (yazı rengi, zemin rengi, doluluk) döndürür.</summary>
        static (Color yazi, Color zemin, double doluluk) Sil(Bitmap bmp, RectangleF kutu)
        {
            // Kutu içi iki renk kümesine ayrılır (k-means): kalabalık küme zemin, az olan yazı.
            // Yalnız yazı pikselleri (1-2 px genişletilerek) silinir; kutudaki şerit/çerçeve gibi zemin desenleri korunur.
            float pay = Math.Max(1, kutu.Height * 0.08f);
            var k = Rectangle.Round(RectangleF.Inflate(kutu, pay, pay));
            k.Intersect(new Rectangle(0, 0, bmp.Width, bmp.Height));
            if (k.Width < 2 || k.Height < 2) return (Color.Black, Color.White, 0);
            int W = k.Width, H = k.Height;
            var px = new Color[W, H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) px[x, y] = bmp.GetPixel(k.Left + x, k.Top + y);
            var hepsi = new List<Color>(W * H); foreach (var c in px) hepsi.Add(c);
            Color a = hepsi.MinBy(c => c.A < 40 ? 2f : c.GetBrightness()), b = hepsi.MaxBy(c => c.A < 40 ? -1f : c.GetBrightness());
            var etiket = new bool[W, H];   // true: b kümesi
            for (int tur = 0; tur < 8; tur++)
            {
                var la = new List<Color>(); var lb = new List<Color>();
                for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { bool bb = Uzaklik(px[x, y], b) < Uzaklik(px[x, y], a); etiket[x, y] = bb; (bb ? lb : la).Add(px[x, y]); }
                if (la.Count == 0 || lb.Count == 0) break;
                a = Ortalama(la); b = Ortalama(lb);
            }
            int nb = 0; foreach (var e in etiket) if (e) nb++;
            bool yaziB = nb < W * H - nb;
            var zemin = yaziB ? a : b; var yazi = yaziB ? b : a;
            if (Uzaklik(zemin, yazi) < 40) return (yazi, zemin, 0);   // belirgin yazı yok
            var maske = new bool[W, H]; int r = Math.Max(1, (int)Math.Round(kutu.Height / 16f)), dolu = 0;
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
                {
                    // kenar yumuşatma pikselleri de yazıdan sayılır: zemine uzaklığı yazı-zemin farkının %30'undan fazlaysa
                    if (Uzaklik(px[x, y], zemin) < Uzaklik(zemin, yazi) * 0.3) continue; dolu++;
                    for (int dy = -r; dy <= r; dy++) for (int dx = -r; dx <= r; dx++) { int xx = x + dx, yy = y + dy; if (xx >= 0 && yy >= 0 && xx < W && yy < H) maske[xx, yy] = true; }
                }
            // zemin kümesinin düzgünlüğü: düzse tek renk, değilse satırdaki en yakın zemin pikselleri arasında geçiş
            var zl = new List<Color>(); for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (!maske[x, y]) zl.Add(px[x, y]);
            double sapma = zl.Count == 0 ? 0 : zl.Average(c => Uzaklik(c, zemin));
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (!maske[x, y]) continue;
                    Color c = zemin;
                    if (sapma >= 14)
                    {
                        int sl = x; while (sl >= 0 && maske[sl, y]) sl--;
                        int sg = x; while (sg < W && maske[sg, y]) sg++;
                        if (sl >= 0 && sg < W) { float t = (x - sl) / (float)(sg - sl); Color p = px[sl, y], q = px[sg, y]; c = Color.FromArgb((int)(p.A + (q.A - p.A) * t), (int)(p.R + (q.R - p.R) * t), (int)(p.G + (q.G - p.G) * t), (int)(p.B + (q.B - p.B) * t)); }
                        else if (sl >= 0) c = px[sl, y]; else if (sg < W) c = px[sg, y];
                    }
                    bmp.SetPixel(k.Left + x, k.Top + y, c);
                }
            return (yazi, zemin, dolu / (double)(W * H));
        }

        static Color Ortalama(List<Color> l) => Color.FromArgb((int)l.Average(c => c.A), (int)l.Average(c => c.R), (int)l.Average(c => c.G), (int)l.Average(c => c.B));

        /// <summary>Satırın yazısını silip Türkçesini aynı biçimde çizer.</summary>
        static void Yeniden(Bitmap bmp, Satir s, string tr)
        {
            var (yazi, zemin, doluluk) = Sil(bmp, s.Kutu);
            if (doluluk == 0) return;
            // 2) çiz: kalınlık doluluk oranından, hiza kutunun görsel içindeki konumundan
            bool kalin = doluluk > 0.33;
            bool buyuk = s.Metin.Where(char.IsLetter).All(char.IsUpper);
            if (buyuk) tr = tr.ToUpper(new System.Globalization.CultureInfo("tr-TR"));
            var hedef = RectangleF.Inflate(s.Kutu, 1, 1);
            float merkez = (s.Kutu.Left + s.Kutu.Right) / 2f;
            var hiza = Math.Abs(merkez - bmp.Width / 2f) < bmp.Width * 0.08f ? StringAlignment.Center : (s.Kutu.Left < bmp.Width * 0.15f ? StringAlignment.Near : StringAlignment.Center);
            using var gg = Graphics.FromImage(bmp);
            gg.SmoothingMode = SmoothingMode.AntiAlias; gg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; gg.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var aile = new FontFamily(kalin ? "Arial Black" : "Segoe UI Semibold");
            float boy = hedef.Height * 0.95f;
            var fmt = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap };
            // Önce yüksekliği koruyarak yatayda en çok %65'e kadar sıkıştır; yetmezse yazıyı küçült
            Font font; float sx = 1f; SizeF olc;
            while (true)
            {
                font = new Font(aile, Math.Max(4f, boy), FontStyle.Regular, GraphicsUnit.Pixel);
                olc = gg.MeasureString(tr, font, 100000, fmt);
                sx = Math.Min(1f, hedef.Width * 1.02f / Math.Max(1f, olc.Width));
                if (sx >= 0.65f || boy <= 4) break;
                font.Dispose(); boy *= 0.93f;
            }
            using var yol = new GraphicsPath();
            yol.AddString(tr, aile, (int)FontStyle.Regular, font.Size, new PointF(0, 0), fmt);
            var pb = yol.GetBounds();
            float genislik = pb.Width * sx;
            float x0 = hiza == StringAlignment.Center ? hedef.Left + (hedef.Width - genislik) / 2f : hedef.Left;
            float y0 = hedef.Top + (hedef.Height - pb.Height) / 2f;
            using (var m = new Matrix()) { m.Translate(x0, y0); m.Scale(sx, 1f); m.Translate(-pb.Left, -pb.Top); yol.Transform(m); }
            if (Environment.GetEnvironmentVariable("TY_DOKU_DEBUG") == "1") Console.WriteLine($"[{tr}] kutu={s.Kutu} hedef={hedef} zemin={zemin} yazi={yazi} boy={font.Size} sx={sx} pb={pb} son={yol.GetBounds()}");
            // yazı ile zemin kontrastı düşükse ince bir kontür ekle
            if (Uzaklik(yazi, zemin) < 120)
            {
                using var p = new Pen(zemin.GetBrightness() > 0.5 ? Color.FromArgb(200, 0, 0, 0) : Color.FromArgb(200, 255, 255, 255), Math.Max(1f, font.Size / 12f)) { LineJoin = LineJoin.Round };
                gg.DrawPath(p, yol);
            }
            using (var br = new SolidBrush(yazi)) gg.FillPath(br, yol);
            font.Dispose();
        }

        static Color Medyan(List<Color> l)
        {
            int M(Func<Color, int> f) { var v = l.Select(f).OrderBy(x => x).ToList(); return v[v.Count / 2]; }
            return Color.FromArgb(M(c => c.A), M(c => c.R), M(c => c.G), M(c => c.B));
        }
        static double Uzaklik(Color a, Color b) => Math.Sqrt((a.R - b.R) * (a.R - b.R) + (a.G - b.G) * (a.G - b.G) + (a.B - b.B) * (a.B - b.B) + (a.A - b.A) * (a.A - b.A) * 0.5);

        /// <summary>Önce/sonra karşılaştırma sayfaları (her biri en fazla 12 görsel).</summary>
        static void OnizlemeYaz(string cikti, List<(string ad, Bitmap once, Bitmap sonra)> l)
        {
            for (int s = 0; s * 12 < l.Count; s++)
            {
                var grup = l.Skip(s * 12).Take(12).ToList();
                int W = 1400, satirH = 180;
                using var sayfa = new Bitmap(W, grup.Count * satirH + 10);
                using var g = Graphics.FromImage(sayfa);
                g.Clear(Color.FromArgb(40, 40, 46));
                int y = 5;
                foreach (var (ad, once, sonra) in grup)
                {
                    g.DrawString(ad, new Font("Segoe UI", 9), Brushes.Gold, 4, y);
                    float olcek = Math.Min(660f / once.Width, (satirH - 24f) / once.Height);
                    g.DrawImage(once, 4, y + 18, once.Width * olcek, once.Height * olcek);
                    g.DrawImage(sonra, 710, y + 18, sonra.Width * olcek, sonra.Height * olcek);
                    y += satirH;
                }
                sayfa.Save(Path.Combine(cikti, $"onizleme_{s + 1:D2}.png"), ImageFormat.Png);
            }
            foreach (var (_, o, sn) in l) { o.Dispose(); sn.Dispose(); }
        }
    }

    internal static class MakineCeviriYardimci
    {
        static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
        static readonly ConcurrentDictionary<string, string> Onbellek = new();
        public static string Cevir(string metin) => Onbellek.GetOrAdd(metin, m =>
        {
            var url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=tr&dt=t&q={Uri.EscapeDataString(m)}";
            using var d = System.Text.Json.JsonDocument.Parse(Http.GetStringAsync(url).Result);
            var sb = new StringBuilder();
            foreach (var c in d.RootElement[0].EnumerateArray()) if (c[0].ValueKind == System.Text.Json.JsonValueKind.String) sb.Append(c[0].GetString());
            return sb.ToString();
        });
    }
}
