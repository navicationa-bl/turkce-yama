using SkiaSharp;
using TurkceYama;
using TurkceYama.Gorsel;

namespace TyTest;

/// <summary>Geliştirme: görsel çeviri hattını tek resimde dener, önce/sonra yan yana kaydeder.</summary>
static class ResimDeneme
{
    static SKTypeface F(string ad) => SKTypeface.FromFile(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), ad));
    static byte[] Ciz(int w, int h, Action<SKCanvas> f) { using var b = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Premul)); using (var c = new SKCanvas(b)) { c.Clear(SKColors.Transparent); f(c); } using var u = new SKBitmap(new SKImageInfo(w, h, SKColorType.Rgba8888, SKAlphaType.Unpremul)); b.CopyTo(u, SKColorType.Rgba8888); using var p = b.PeekPixels(); var r = new byte[w * h * 4]; var s = b.GetPixelSpan(); for (int i = 0; i < w * h; i++) { int a = s[i * 4 + 3]; for (int q = 0; q < 3; q++) r[i * 4 + q] = a == 0 ? (byte)0 : (byte)Math.Min(255, s[i * 4 + q] * 255 / a); r[i * 4 + 3] = (byte)a; } return r; }
    static void Yazi(SKCanvas c, string t, float x, float y, string font, float boy, SKColor renk, SKColor? cizgi = null, float cEn = 0, SKColor? alt = null, bool aa = true) { using var f = new SKFont(F(font), boy) { Edging = aa ? SKFontEdging.Antialias : SKFontEdging.Alias }; if (cizgi is { } cz) { using var pc = new SKPaint { Color = cz, IsAntialias = aa, Style = SKPaintStyle.StrokeAndFill, StrokeWidth = cEn * 2, StrokeJoin = SKStrokeJoin.Round }; c.DrawText(t, x, y, SKTextAlign.Center, f, pc); } using var p = new SKPaint { Color = renk, IsAntialias = aa }; if (alt is { } a) p.Shader = SKShader.CreateLinearGradient(new(0, y - boy * 0.7f), new(0, y), new[] { renk, a }, SKShaderTileMode.Clamp); c.DrawText(t, x, y, SKTextAlign.Center, f, p); }

    public static void Ornekler(string k)
    {
        Directory.CreateDirectory(k); void K(string ad, int w, int h, Action<SKCanvas> f) => File.WriteAllBytes(Path.Combine(k, ad + ".png"), ResimDosyasi.Kodla(Ciz(w, h, f), w, h, ".png"));
        K("saydam", 420, 110, c => Yazi(c, "GAME OVER", 210, 78, "impact.ttf", 72, new SKColor(255, 220, 60), new SKColor(90, 10, 10), 4, new SKColor(230, 90, 20)));
        K("dugme", 360, 96, c => { using var p = new SKPaint { IsAntialias = true, Shader = SKShader.CreateLinearGradient(new(0, 0), new(0, 96), new[] { new SKColor(70, 130, 220), new SKColor(25, 55, 130) }, SKShaderTileMode.Clamp) }; c.DrawRoundRect(4, 4, 352, 88, 20, 20, p); Yazi(c, "New Game", 180, 62, "arialbd.ttf", 42, SKColors.White); });
        K("tabela", 512, 320, c => { c.Clear(new SKColor(40, 90, 50)); c.RotateDegrees(-9, 256, 160); Yazi(c, "KEEP OUT", 256, 140, "BAUHS93.TTF", 74, new SKColor(240, 235, 210)); Yazi(c, "DANGER ZONE", 256, 220, "BAUHS93.TTF", 52, new SKColor(240, 235, 210)); });
        K("ahsap", 480, 200, c => { var r = new Random(4); for (int y = 0; y < 200; y++) for (int x = 0; x < 480; x += 3) { double d = Math.Sin(y * 0.35 + Math.Sin(x * 0.02) * 3) * 22 + r.Next(-14, 14); using var p = new SKPaint { Color = new SKColor((byte)(140 + d), (byte)(92 + d * 0.8), (byte)(48 + d * 0.5)) }; c.DrawRect(x, y, 3, 1, p); } Yazi(c, "Potion Shop", 240, 122, "COOPBL.TTF", 64, new SKColor(35, 18, 8)); });
        K("poster", 400, 520, c => { c.Clear(new SKColor(225, 214, 190)); Yazi(c, "WANTED", 200, 110, "ROCKB.TTF", 84, new SKColor(60, 35, 20)); Yazi(c, "Dead or Alive", 200, 170, "georgia.ttf", 34, new SKColor(60, 35, 20)); using var p = new SKPaint { Color = new SKColor(150, 120, 90) }; c.DrawRect(90, 200, 220, 200, p); Yazi(c, "Reward: 500 Gold", 200, 460, "georgiab.ttf", 34, new SKColor(120, 20, 20)); });
        K("piksel", 96, 24, c => Yazi(c, "START", 48, 17, "consolab.ttf", 16, SKColors.White, aa: false));
    }

    /// <summary>resimhepsi &lt;proje başı&gt; &lt;çıktı klasörü&gt; [ad süzgeci]: projede saklı asıl resimleri kayıtlı çevirilerle yeniden çizer; oyuna ve projeye yazmaz.</summary>
    public static int Hepsi(string[] a)
    {
        var ad = Directory.GetDirectories(Path.Combine(Yollar.Veri, "Projeler")).Select(Path.GetFileName).First(x => x.StartsWith(a[1], StringComparison.OrdinalIgnoreCase)); using var pr = new TurkceYama.Ceviri.Proje(ad); var cv = pr.Ceviriler(); YaziDegistirici.Zorla = a.Contains("zorla"); if (a.Contains("izle")) YaziDegistirici.Izle = s => Console.WriteLine("      " + s); Directory.CreateDirectory(a[2]); foreach (var f in Directory.GetFiles(a[2], "*.png")) File.Delete(f); using var o = new Ocr(); var oy = TurkceYama.Motorlar.Oyunlar.Hepsi().FirstOrDefault(x => TurkceYama.Ceviri.Proje.KlasorYolu(x.Ad).Equals(pr.Klasor, StringComparison.OrdinalIgnoreCase)); var fl = new List<byte[]>(); if (oy != null) { using var tc = new TurkceYama.Isler.Turkcelestirici(oy, Gunluk.Konsol(false)); tc.OyunFontlari(fl, default); } Console.WriteLine($"{fl.Count} oyun yazı tipi"); using var yt = new YaziTipleri(fl); using var d = new YaziDegistirici(yt, o, null); var gor = new HashSet<string>(); int no = 0;
        foreach (var v in pr.Gorseller().Values.Where(v => v.Durum != "yok" && v.Kaynak != null).OrderBy(v => v.Ad))
        {
            if (!gor.Add(v.Ozet)) continue; var k = System.Text.Json.JsonSerializer.Deserialize<TurkceYama.Isler.ResimKaydi>(v.Kaynak); if (a.Length > 3 && a[3] is not ("zorla" or "izle" or "yeniden" or "parca") && k.Ad?.Contains(a[3], StringComparison.OrdinalIgnoreCase) != true) continue; var dosya = Path.Combine(pr.Klasor, "gorsel", v.Ozet + "_asil.png"); if (!File.Exists(dosya)) { Console.WriteLine($"{k.Ad}: aslı saklı değil"); continue; } var p = ResimDosyasi.Coz(File.ReadAllBytes(dosya)); var asil = (byte[])p.Clone(); no++; if (a.FirstOrDefault(x => x.StartsWith("no=")) is { } sno && !sno[3..].Split(',').Contains(no.ToString())) continue; Console.WriteLine($"{no:000} {k.Ad} {k.En}x{k.Boy}");
            // yeniden: resim yeni okuyucuyla okunur (projeye yazılmaz)
            var bl = k.Blok.Select(TurkceYama.Isler.ResimKaydi.Ac).ToList(); var dg = TurkceYama.Isler.ResimKaydi.Kutular(k.Diger).ToList(); if (a.Contains("yeniden")) { var yk = TurkceYama.Isler.ResimTarayici.Kayit(o, p, k.Ad, k.En, k.Boy, false, default); bl = yk.Blok.Select(TurkceYama.Isler.ResimKaydi.Ac).ToList(); dg = TurkceYama.Isler.ResimKaydi.Kutular(yk.Diger).ToList(); Console.WriteLine("   okunan: " + string.Join(" | ", bl.Select(x => x.Metin.Replace('\n', '/')))); if (bl.Count == 0 || a.Contains("okuma")) continue; }
            var tr = bl.Select(x => cv.GetValueOrDefault((x.Metin, TurkceYama.Ceviri.Proje.Sinif(TurkceYama.MetinTuru.Gorsel)))?.Hedef).ToArray(); for (int n = 0; n < bl.Count; n++) if (tr[n] == null) Console.WriteLine($"   [{bl[n].Metin.Replace('\n', '/')}] çevirisi yok"); var z = System.Diagnostics.Stopwatch.StartNew(); TurkceYama.Isler.ResimYazici.Ciz(d, p, k.En, k.Boy, bl, tr, dg, null, !a.Contains("parca"), (n, s) => { if (n < 0) { Console.WriteLine("   = " + s.Neden); return; } Console.WriteLine($"   [{bl[n].Metin.Replace('\n', '/')}] → [{tr[n].Replace('\n', '/')}] {(s.Oldu ? "tamam" : "OLMADI: " + s.Neden)} [{s.YaziTipi} {s.Benzerlik:0.00}, ölçek {s.Olcek:0.00}] {z.ElapsedMilliseconds} ms"); z.Restart(); }, default);
            // yalnız yazıların çevresi, yan yana
            var kt = bl.Select(b => b.Kutu).Aggregate(SKRect.Union); kt.Inflate(Math.Max(40, kt.Height * 0.8f), Math.Max(30, kt.Height * 0.8f)); int L = Math.Max(0, (int)kt.Left), T = Math.Max(0, (int)kt.Top), W = Math.Min(k.En, (int)kt.Right) - L, H = Math.Min(k.Boy, (int)kt.Bottom) - T; float ol = Math.Min(1.5f, 440f / W); int w = Math.Max(1, (int)(W * ol)), h = Math.Max(1, (int)(H * ol)); var t = new byte[(w * 2 + 6) * h * 4]; void Koy(byte[] q, int ox) { for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int sx0 = L + (int)(x / ol), sy0 = T + (int)(y / ol), sx1 = Math.Max(sx0 + 1, L + (int)((x + 1) / ol)), sy1 = Math.Max(sy0 + 1, T + (int)((y + 1) / ol)); float r0 = 0, r1 = 0, r2 = 0; int n = 0, zz = ((x / 10 + y / 10) & 1) == 0 ? 70 : 100; for (int yy = sy0; yy < Math.Min(k.Boy, sy1); yy++) for (int xx = sx0; xx < Math.Min(k.En, sx1); xx++) { int i = (yy * k.En + xx) * 4; float al = q[i + 3] / 255f; r0 += q[i] * al + zz * (1 - al); r1 += q[i + 1] * al + zz * (1 - al); r2 += q[i + 2] * al + zz * (1 - al); n++; } int j = (y * (w * 2 + 6) + x + ox) * 4; if (n > 0) { t[j] = (byte)(r0 / n); t[j + 1] = (byte)(r1 / n); t[j + 2] = (byte)(r2 / n); } } } for (int i = 3; i < t.Length; i += 4) t[i] = 255; Koy(asil, 0); Koy(p, w + 6); File.WriteAllBytes(Path.Combine(a[2], $"{no:000}.png"), ResimDosyasi.Kodla(t, w * 2 + 6, h, ".png"));
        }
        return 0;
    }

    public static int Degistir(string[] a)
    {
        // <png> <çıktı.png> "EN=TR" ...
        var v = File.ReadAllBytes(a[1]); var (en, boy) = ResimDosyasi.Olcu(v).Value; var p = ResimDosyasi.Coz(v); var asil = (byte[])p.Clone(); var soz = a.Skip(3).Select(x => x.Split('=', 2)).DistinctBy(x => Ocr.Yalin(x[0])).ToDictionary(x => Ocr.Yalin(x[0]), x => x[1]); var g = Gunluk.Konsol(true); var z = System.Diagnostics.Stopwatch.StartNew(); using var o = new Ocr(); using var yt = new YaziTipleri(null); Console.WriteLine($"hazırlık {z.ElapsedMilliseconds} ms, {yt.Sayi} yazı tipi"); z.Restart(); var l = o.Oku(p, en, boy); Console.WriteLine($"okuma {z.ElapsedMilliseconds} ms"); using var d = new YaziDegistirici(yt, o, g);
        foreach (var b in YaziBlogu.Grupla(l)) { Console.WriteLine($"[{b.Metin.Replace('\n', '/')}] boy {b.Boy:0} açı {b.Aci:0.0} güven {b.Satirlar.Average(s => s.Guven):0.00}"); if (!soz.TryGetValue(Ocr.Yalin(b.Metin), out var tr)) continue; z.Restart(); var s = d.Degistir(p, en, boy, b, tr.Replace("\\n", "\n")); Console.WriteLine($"   → {(s.Oldu ? "tamam" : "OLMADI: " + s.Neden)} [{s.YaziTipi} {s.Benzerlik:0.00}, ölçek {s.Olcek:0.00}] {z.ElapsedMilliseconds} ms"); }
        int kat = Math.Max(1, 420 / Math.Max(en, 1)); var t = new byte[en * kat * (boy * kat * 2 + 6) * 4]; void Koy(byte[] q, int oy) { for (int y = 0; y < boy * kat; y++) for (int x = 0; x < en * kat; x++) { int i = (y / kat * en + x / kat) * 4, k = ((y + oy) * en * kat + x) * 4, al = q[i + 3]; int zz = ((x / 12 + y / 12) & 1) == 0 ? 70 : 100; for (int c = 0; c < 3; c++) t[k + c] = (byte)((q[i + c] * al + zz * (255 - al)) / 255); t[k + 3] = 255; } } for (int i = 3; i < t.Length; i += 4) t[i] = 255; Koy(asil, 0); Koy(p, boy * kat + 6); File.WriteAllBytes(a[2], ResimDosyasi.Kodla(t, en * kat, boy * kat * 2 + 6, ".png")); return 0;
    }
}

/// <summary>Geliştirme: adı uyan resimleri klasöre kaydeder.</summary>
sealed class ResimKaydet(string klasor, System.Text.RegularExpressions.Regex ad) : TurkceYama.Motorlar.IResimAlici
{
    public int Say; public bool Ilgili(string a, int en, int boy) => ad.IsMatch(a ?? "");
    public byte[] Al(TurkceYama.Motorlar.Resim r) { if (!ad.IsMatch(r.Ad ?? "") || r.Piksel() is not { } p || p.Length != r.En * r.Boy * 4) return null; File.WriteAllBytes(Path.Combine(klasor, $"{Say++:000}_{string.Concat((r.Ad ?? "").Split(Path.GetInvalidFileNameChars()))}.png"), ResimDosyasi.Kodla(p, r.En, r.Boy, ".png")); return null; }
}
sealed class BosAlici : TurkceYama.IMetinAlici { public string Al(TurkceYama.Metin m) => null; }
