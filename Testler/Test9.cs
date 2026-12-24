using SkiaSharp;
using TurkceYama;
using TurkceYama.Gorsel;
using TurkceYama.Isler;
using TurkceYama.YaziTipi;

namespace TyTest;

/// <summary>Resim çiziminin gerçek oyunlarda bulunan hataları geri gelmesin diye.</summary>
static partial class Program
{
    static byte[] Resim9(int w, int h, Action<SKCanvas> ciz, SKColor? saydamRenk = null)
    {
        using var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul)); using (var c = new SKCanvas(b)) { c.Clear(SKColors.Transparent); ciz(c); } var s = b.GetPixelSpan(); var r = new byte[w * h * 4]; for (int i = 0; i < w * h; i++) { int a = s[i * 4 + 3]; if (a == 0) { if (saydamRenk is { } z) { r[i * 4] = z.Red; r[i * 4 + 1] = z.Green; r[i * 4 + 2] = z.Blue; } continue; } for (int q = 0; q < 3; q++) r[i * 4 + q] = (byte)Math.Min(255, s[i * 4 + q] * 255 / a); r[i * 4 + 3] = (byte)a; } return r;
    }
    static void Yaz9(SKCanvas c, string t, float x, float y, string font, float boy, SKColor renk) { using var tf = SKTypeface.FromFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), font)); using var f = new SKFont(tf, boy) { Edging = SKFontEdging.Antialias }; using var p = new SKPaint { Color = renk, IsAntialias = true }; c.DrawText(t, x, y, SKTextAlign.Center, f, p); }

    /// <summary>Harf atlasından kurulan yazı tipi: aslıyla aynı biçimde, Türkçe harfleri eklenebilir.</summary>
    static void T_AtlastanYaziTipi()
    {
        using var asil = SKTypeface.FromFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arialbd.ttf")); foreach (bool piksel in new[] { false, true })
        {
            float boy = piksel ? 14 : 48; using var f = new SKFont(asil, boy) { Edging = piksel ? SKFontEdging.Alias : SKFontEdging.Antialias, Hinting = SKFontHinting.None, Subpixel = !piksel };
            Glif Bul(char ch)
            {
                if (ch > 126) return null; f.MeasureText(ch.ToString(), out var s); var g = new Glif { Adv = f.MeasureText(ch.ToString()) }; if (ch == ' ') return g; int x0 = (int)MathF.Floor(s.Left), y0 = (int)MathF.Floor(s.Top), W = (int)MathF.Ceiling(s.Right) - x0, H = (int)MathF.Ceiling(s.Bottom) - y0; if (W <= 0 || H <= 0) return null; using var b = new SKBitmap(new SKImageInfo(W, H, SKColorType.Alpha8, SKAlphaType.Premul)); using (var c = new SKCanvas(b)) { c.Clear(); using var p = new SKPaint { IsAntialias = !piksel, Color = SKColors.White }; c.DrawText(ch.ToString(), -x0, -y0, SKTextAlign.Left, f, p); }
                g.W = W; g.H = H; g.Bx = x0; g.By = -y0; g.P = new byte[W * H]; var px = b.GetPixelSpan(); for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) g.P[(H - 1 - y) * W + x] = px[y * b.RowBytes + x]; return g;
            }
            var t = Ttf.Cizimden("Deneme " + piksel, Bul); Dogru(t != null, "kuruldu"); if (t == null) continue; using var y2 = SKTypeface.FromData(SKData.CreateCopy(t)); Dogru(y2 != null && new SKFont(y2, 20).ContainsGlyphs("ABCxyz0189!?"), "açılıyor"); Dogru(Ttf.Turkcelestir(t, out _) is { } tr && new SKFont(SKTypeface.FromData(SKData.CreateCopy(tr)), 20).ContainsGlyphs("ğüşıöçĞÜŞİÖÇ"), "Türkçe harfler");
            // aynı cümle iki yazı tipiyle üst üste binmeli
            SKFont Olc(SKTypeface q) => new(q, 60) { Hinting = SKFontHinting.None, Subpixel = true, LinearMetrics = true }; using var fa = Olc(asil); using var fb = Olc(y2); fb.Size = 60 * fa.MeasureText("Register 28") / fb.MeasureText("Register 28"); byte[] Ciz(SKFont q) { using var b = new SKBitmap(new SKImageInfo(520, 90, SKColorType.Alpha8, SKAlphaType.Premul)); using (var c = new SKCanvas(b)) { c.Clear(); using var p = new SKPaint { IsAntialias = true, Color = SKColors.White }; c.DrawText("Register 28", 10, 66, SKTextAlign.Left, q, p); } var r = new byte[520 * 90]; for (int y = 0; y < 90; y++) b.GetPixelSpan().Slice(y * b.RowBytes, 520).CopyTo(r.AsSpan(y * 520)); return r; } var u = Ciz(fa); var v = Ciz(fb); double mn = 0, mx = 0; for (int i = 0; i < u.Length; i++) { mn += Math.Min(u[i], v[i]); mx += Math.Max(u[i], v[i]); } Dogru(mn / mx > (piksel ? 0.5 : 0.9), $"benzerlik {mn / mx:0.00}");
        }
    }

    static void T_OkumaDuzeltme()
    {
        foreach (var (a, b) in new[] { ("Re9ister", "Register"), ("Instruct ion", "Instruction"), ("Instruct i on Decoder", "Instruction Decoder"), ("violence and 90re", "violence and gore"), ("DO NOT GIVE IN TOGREED", "DO NOT GIVE IN TO GREED"), ("VVIZARD", "VVIZARD"), ("HAKITA", "HAKITA"), ("Serial I/0 Control", "Serial I/O Control"), ("QUALITY . ASSURANCE", "QUALITY ASSURANCE"), ("Press START to begin", "Press START to begin") }) Esit(b, Ocr.Duzelt(a), a);
        YaziBlogu B(params string[] s) => new() { Satirlar = s.Select((x, i) => new OcrSatir { Metin = x, Guven = 1, Kose = new[] { new SKPoint(0, i * 20), new SKPoint(300, i * 20), new SKPoint(300, i * 20 + 16), new SKPoint(0, i * 20 + 16) } }).ToList() };
        Dogru(ResimKurali.Sutunlu(B("Very low, easily sustainable Fairly low, sustainable by Unsustainable.", "by a single person without periodic collection from Requires harvesting", "long term effects.", "Very poor.")), "sütunlar"); Dogru(!ResimKurali.Sutunlu(B("There is a door here. It leads to the garden", "where Alice waits for you every evening", "and nobody else knows about it.", "Go now.")), "düz metin");
    }

    /// <summary>Küçük, saydam zeminli, dikey, derece harfli, levhayı dolduran ve alt alta kutulardaki yazılar.</summary>
    static void T_ResimZor()
    {
        using var o = new Ocr(); using var f = new YaziTipleri(null); using var d = new YaziDegistirici(f, o, null); List<YaziBlogu> Oku(byte[] p, int w, int h) => YaziBlogu.Grupla(o.Oku(p, w, h, default, true), (x, y) => Ocr.Ayri(p, w, h, x, y));
        // saydam pikselleri "görünmez beyaz" olan resimde beyaz yazı reddedilmemeli, rengi beyaz kalmalı
        { var p = Resim9(300, 60, c => Yaz9(c, "Continue", 150, 40, "verdanab.ttf", 28, SKColors.White), SKColors.White); var b = Oku(p, 300, 60); Dogru(b.Count == 1, "görünmez beyaz: blok"); if (b.Count == 1) { var s = d.Degistir(p, 300, 60, b[0], "Devam Et"); Dogru(s.Oldu, "görünmez beyaz: " + s.Neden); int ak = 0, say = 0; for (int i = 0; i < p.Length; i += 4) if (p[i + 3] > 230) { say++; if (p[i] > 235 && p[i + 1] > 235 && p[i + 2] > 235) ak++; } Dogru(say > 200 && ak > say * 0.95, $"renk {ak}/{say}"); } }
        // dikey yazı iki yönde de okunur ve yerinde değişir
        foreach (int yon in new[] { 90, -90 }) { var p = Resim9(70, 320, c => { c.Clear(new SKColor(30, 60, 110)); c.RotateDegrees(yon, 35, 160); Yaz9(c, "WAREHOUSE", 35, 171, "arialbd.ttf", 32, SKColors.White); }); var l = o.Oku(p, 70, 320, default, true); var s = l.FirstOrDefault(x => Ocr.Benzer(x.Metin, "WAREHOUSE") > 0.85f); Dogru(s != null, $"dikey {yon}: {string.Join("|", l.Select(x => x.Metin))}"); if (s == null) continue; Dogru(Math.Abs(s.Aci - yon) < 8, $"yönü {s.Aci:0}"); var r = d.Degistir(p, 70, 320, new YaziBlogu { Satirlar = { s } }, "DEPO"); Dogru(r.Oldu, "dikey değişim: " + r.Neden); }
        // derece harfi taşıyan sözcüğe dokunulmaz
        { var p = Resim9(330, 100, c => { Yaz9(c, "D", 40, 82, "impact.ttf", 92, new SKColor(0, 140, 255)); Yaz9(c, "ESTRUCTIVE", 190, 82, "impact.ttf", 58, SKColors.White); }); var b = Oku(p, 330, 100); if (b.Count == 1 && b[0].Metin.Length > 9) { var s = d.Degistir(p, 330, 100, b[0], "YIKICI"); Dogru(!s.Oldu, "derece harfi korunur"); } }
        // yazı levhayı dolduruyor: zeminin rengi yazı sanılmamalı
        { var p = Resim9(260, 36, c => { c.Clear(new SKColor(255, 0, 220)); Yaz9(c, "CHECKPOINT", 130, 30, "arialbd.ttf", 34, SKColors.White); }); var b = Oku(p, 260, 36); Dogru(b.Count == 1, "bant: blok"); if (b.Count == 1) { var s = d.Degistir(p, 260, 36, b[0], "KONTROL NOKTASI"); if (s.Oldu) { int pembe = 0; for (int x = 0; x < 260; x++) foreach (int y in new[] { 0, 35 }) if (p[(y * 260 + x) * 4 + 1] < 90) pembe++; Dogru(pembe > 400, $"zemin pembe kalır ({pembe}/520)"); } } }
        // çizgiyle ayrılmış satırlar ayrı yazılardır
        { var p = Resim9(260, 120, c => { c.Clear(new SKColor(235, 235, 230)); using var q = new SKPaint { Color = new SKColor(40, 40, 40), StrokeWidth = 2 }; for (int i = 0; i <= 3; i++) c.DrawLine(10, 10 + i * 33, 250, 10 + i * 33, q); for (int i = 0; i < 3; i++) Yaz9(c, new[] { "Stack Pointer", "Program Counter", "Address Latch" }[i], 130, 33 + i * 33, "arial.ttf", 20, new SKColor(20, 20, 20)); }); Esit(3, Oku(p, 260, 120).Count, "çizgili tablo"); }
        // yazının dibindeki satır (başka yazı) bozulmaz, dokulu zeminde eski yazı iz bırakmaz
        {
            var rg = new Random(3); var p = Resim9(320, 90, c => { for (int y = 0; y < 90; y++) for (int x = 0; x < 320; x++) { int k = rg.Next(-9, 10); using var q = new SKPaint { Color = new SKColor((byte)(240 + k / 2), (byte)(190 + k), (byte)(20 + Math.Abs(k))) }; c.DrawRect(x, y, 1, 1, q); } Yaz9(c, "VVIZARD", 160, 44, "georgia.ttf", 34, new SKColor(25, 15, 0)); Yaz9(c, "LEVEL EDITOR", 160, 70, "georgia.ttf", 20, new SKColor(25, 15, 0)); }); var asil = (byte[])p.Clone(); var b = o.Oku(p, 320, 90, default, true); var u = b.FirstOrDefault(x => Ocr.Benzer(x.Metin, "VVIZARD") > 0.7f); var a = b.FirstOrDefault(x => Ocr.Benzer(x.Metin, "LEVEL EDITOR") > 0.8f); Dogru(u != null && a != null, "tabela okundu"); if (u != null && a != null)
            {
                var s = d.Degistir(p, 320, 90, new YaziBlogu { Satirlar = { a } }, "BÖLÜM EDİTÖRÜ", koru: new[] { u.Kutu }); Dogru(s.Oldu, "tabela: " + s.Neden); int fark = 0; for (int y = (int)u.Kutu.Top; y < (int)u.Orta.Y + 6; y++) for (int x = (int)u.Kutu.Left; x < u.Kutu.Right; x++) if (Math.Abs(p[(y * 320 + x) * 4] - asil[(y * 320 + x) * 4]) > 3) fark++; Esit(0, fark, "üstteki ad aynı"); var oku = string.Concat(o.Oku(p, 320, 90, default, true).Where(x => x.Orta.Y > a.Kutu.Top).Select(x => x.Metin)); Dogru(Ocr.Benzer(oku, "BÖLÜM EDİTÖRÜ") > 0.75f, "yeni yazı okunuyor: " + oku);
            }
        }
    }

    /// <summary>Dosya kısa süre kilitliyse yama bekler; hiç açılmıyorsa anlaşılır hata verir ve oyun eski hâline döner.</summary>
    static void T_KilitliDosya()
    {
        var k = Path.Combine(Yollar.Gecici, "tst_kilit_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(k); int eski = Yedek.Sabir; try
        {
            var a = Path.Combine(k, "veri.assets"); var c = Path.Combine(k, "ikinci.assets"); File.WriteAllText(a, "asil"); File.WriteAllText(c, "ikinci asil"); var y = new Yedek(k); var tut = new FileStream(a, FileMode.Open, FileAccess.Read, FileShare.Read); Task.Run(async () => { await Task.Delay(900); tut.Dispose(); }); y.Koy(a, System.Text.Encoding.UTF8.GetBytes("turkce")); Esit("turkce", File.ReadAllText(a), "kilit kalkınca yazıldı");
            Yedek.Sabir = 2; using (new FileStream(c, FileMode.Open, FileAccess.Read, FileShare.Read)) { string hata = null; try { y.Koy(c, System.Text.Encoding.UTF8.GetBytes("turkce 2")); } catch (IOException e) { hata = e.Message; } Dogru(hata?.Contains("ikinci.assets") == true && hata.Contains("kullanılıyor"), "hata: " + hata); }
            Yedek.Sabir = eski; new Yedek(k).GeriAl(); Esit("asil", File.ReadAllText(a), "geri alma"); Esit("ikinci asil", File.ReadAllText(c), "ikinci dosya aynı"); Esit(2, Directory.GetFiles(k, "*", SearchOption.AllDirectories).Length, "artık dosya yok");
        }
        finally { Yedek.Sabir = eski; try { Directory.Delete(k, true); } catch (IOException) { } }
    }

    /// <summary>Programın kendi güncellemesi: paket iner, özeti tutmayan açılmaz; kurulum ya bütünüyle olur ya hiç.</summary>
    static async Task T_Guncelleme()
    {
        var k = Gecici("guncelleme"); string G(int n) => Path.Combine(Yollar.Gecici, "guncelleme_99.0." + n); try
        {
            var pk = Path.Combine(k, "paket"); Directory.CreateDirectory(Path.Combine(pk, "Veri")); void Yaz(string kok, string ad, string s) => File.WriteAllText(Path.Combine(kok, ad), s); string Oku(string kok, string ad) => File.ReadAllText(Path.Combine(kok, ad)); Yaz(pk, "TurkceYama.exe", "yeni exe"); Yaz(pk, "ayni.dll", "değişmeyen"); Yaz(pk, "sonra.dll", "yeni dll"); Yaz(pk, "Veri/ekler.txt", "yeni veri");
            var zip = Path.Combine(k, "p.zip"); System.IO.Compression.ZipFile.CreateFromDirectory(pk, zip); var v = File.ReadAllBytes(zip); var sunucu = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); sunucu.Start(); int port = ((System.Net.IPEndPoint)sunucu.LocalEndpoint).Port;
            var hizmet = Task.Run(async () => { for (int i = 0; i < 2; i++) { using var c = await sunucu.AcceptTcpClientAsync(); var s = c.GetStream(); var b = new byte[8192]; var al = ""; for (int n; !al.Contains("\r\n\r\n") && (n = await s.ReadAsync(b)) > 0;) al += System.Text.Encoding.ASCII.GetString(b, 0, n); await s.WriteAsync(System.Text.Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {v.Length}\r\nConnection: close\r\n\r\n")); await s.WriteAsync(v); } });
            var sur = new Guncelleme.Surum(new(99, 0, 1), $"http://127.0.0.1:{port}/p.zip", "sha256:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(v)), v.Length, ""); double son = 0; var exe = await Guncelleme.Indir(sur, o => son = o, default); Esit("yeni exe", File.ReadAllText(exe), "indirilen program"); Esit(1.0, son, "ilerleme");
            bool red = false; try { await Guncelleme.Indir(sur with { No = new(99, 0, 2), Ozet = "sha256:" + new string('0', 64) }, null, default); } catch (InvalidDataException) { red = true; } Dogru(red && !Directory.Exists(Path.Combine(G(2), "program")), "özeti tutmayan paket açılmamalı"); await hizmet; sunucu.Stop();

            var h = Path.Combine(k, "kurulu dizin"); Directory.CreateDirectory(Path.Combine(h, "Veri")); Yaz(h, "TurkceYama.exe", "eski exe"); Yaz(h, "ayni.dll", "değişmeyen"); Yaz(h, "Veri/ekler.txt", "eski veri"); Yaz(h, "kullanicinin.txt", "dokunma"); int Say() => Directory.GetFiles(h, "*", SearchOption.AllDirectories).Length;
            red = false; using (new FileStream(Path.Combine(h, "Veri", "ekler.txt"), FileMode.Open, FileAccess.Read, FileShare.Read)) try { Guncelleme.YerineKoy(Path.GetDirectoryName(exe), h); } catch (IOException) { red = true; }
            Dogru(red, "kilitli dosyada durmalı"); Esit("eski exe", Oku(h, "TurkceYama.exe"), "geri alınan program"); Esit("eski veri", Oku(h, "Veri/ekler.txt"), "kilitli dosya"); Esit(4, Say(), "yarım kurulumdan artık kalmamalı");
            using (new FileStream(Path.Combine(h, "TurkceYama.exe"), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) Guncelleme.YerineKoy(Path.GetDirectoryName(exe), h);        // çalışan program gibi: silinemez, adı değişir
            Esit("yeni exe", Oku(h, "TurkceYama.exe"), "kullanımdaki program değişti"); Esit("yeni veri", Oku(h, "Veri/ekler.txt")); Esit("yeni dll", Oku(h, "sonra.dll")); Esit("dokunma", Oku(h, "kullanicinin.txt")); Guncelleme.YerineKoy(Path.GetDirectoryName(exe), h); Esit(5, Say(), "artık dosya yok");
        }
        finally { foreach (var d in new[] { k, G(1), G(2) }) try { if (Directory.Exists(d)) Directory.Delete(d, true); } catch (IOException) { } }
    }
}
