using System.Diagnostics;
using System.Text;
using System.Text.Json;
using TurkceYama;
using TurkceYama.Ceviri;
using TurkceYama.Motorlar;
using TurkceYama.Isler;
using TurkceYama.Motorlar.Kod;
using TurkceYama.Motorlar.Unity;

namespace TyTest;

/// <summary>Geliştirme denemeleri: "TyTest dene &lt;ad&gt;".</summary>
static class Deneme
{
    public static async Task<int> Calistir(string[] a)
    {
        switch (a[0])
        {
            case "gdtur":
                {
                    // gdtur <pck>: her betik bellekte değiştirilip yeniden okunur; değişmeyen jetonlar aynı kalmalı (dosyaya yazılmaz)
                    int n = 0, z = 0, kotu = 0; using var p = new TurkceYama.Motorlar.Godot.GodotPck(File.OpenRead(a[1])); foreach (var g in p.Dosyalar.Where(g => g.Yol.EndsWith(".gd") || g.Yol.EndsWith(".gdc"))) try
                        {
                            var b = new TurkceYama.Motorlar.Godot.GodotBetik(p.Oku(g)); var once = b.L.Select(j => j.ToString()).ToList(); var degis = b.Yazilar.ToDictionary(y => b.L.IndexOf(y.J), y => "Türkçe ş " + y.No); var zinc = b.Zincirler.Where(x => !x.Sabit).ToList(); if (zinc.Count > 0) { foreach (var x in zinc) b.Birlestir(x, string.Concat(Enumerable.Range(0, x.Parca.Count(q => q.sabit == null)).Select(i => "{" + i + "} ğ "))); z += zinc.Count; } else foreach (var y in b.Yazilar) b.Degistir(y.J, "Türkçe ş " + y.No);
                            var c = new TurkceYama.Motorlar.Godot.GodotBetik(b.Sonuc()); if (c.Atlanan != b.Atlanan) throw new InvalidDataException("çözülemeyen " + c.Atlanan); if (zinc.Count == 0) for (int i = 0; i < once.Count; i++) if (c.L[i].ToString() != (degis.TryGetValue(i, out var t) ? "Metin:" + t : once[i])) throw new InvalidDataException("jeton " + i + " " + once[i] + " / " + c.L[i]); if (zinc.Count > 0 && c.L.Count(j => j.S == "format") < zinc.Count) throw new InvalidDataException("format"); n++;
                        }
                        catch (Exception e) { if (kotu++ < 5) Console.WriteLine($"{g.Yol}: {e.GetType().Name} {e.Message}"); } Console.WriteLine($"{n} betik sağlam, {z} zincir, {kotu} sorunlu"); return 0;
                }
            case "gdkaynaktur":
                {
                    // gdkaynaktur <pck>: ikili kaynaklarda metinler uzatılır, bellekte yeniden okunur; öteki her şey aynı kalmalı
                    int n = 0, m = 0, kotu = 0; using var p = new TurkceYama.Motorlar.Godot.GodotPck(File.OpenRead(a[1])); foreach (var g in p.Dosyalar.Where(g => g.Boy is > 24 and < 32 << 20 && System.Text.RegularExpressions.Regex.IsMatch(g.Yol, @"\.(?:scn|res|translation|theme|fontdata|tres)$"))) try
                        {
                            var v = p.Oku(g); if (!TurkceYama.Motorlar.Godot.GodotKaynak.Mi(v)) continue; var k = new TurkceYama.Motorlar.Godot.GodotKaynak(v); var yazi = k.Degerler.Where(d => d.T == TurkceYama.Motorlar.Godot.GodotKaynak.Tur.Metin).ToList(); var bek = yazi.Select((d, i) => i % 2 == 0 ? d.Yazi + " ğüşİ" + i : d.Yazi).ToList(); int adet = k.Degerler.Count; var tur = k.Ic.Select(x => x.Tur + x.Oz.Count).ToList(); for (int i = 0; i < yazi.Count; i += 2) k.Yaz(yazi[i], bek[i]);
                            var c = new TurkceYama.Motorlar.Godot.GodotKaynak(k.Sonuc()); if (c.Degerler.Count != adet || !c.Ic.Select(x => x.Tur + x.Oz.Count).SequenceEqual(tur) || !c.Degerler.Where(d => d.T == TurkceYama.Motorlar.Godot.GodotKaynak.Tur.Metin).Select(d => d.Yazi).SequenceEqual(bek)) throw new InvalidDataException("fark"); n++; m += yazi.Count;
                        }
                        catch (Exception e) { if (kotu++ < 5) Console.WriteLine($"{g.Yol}: {e.GetType().Name} {e.Message}"); } Console.WriteLine($"{n} kaynak sağlam, {m} metin, {kotu} sorunlu"); return 0;
                }
            case "md": { var md = new TurkceYama.Motorlar.MetinDosyasi { Dosya = a.Length > 2 ? a[2] : Path.GetFileName(a[1]), Al = m => { Console.WriteLine($"{m.Kimlik} | {m.Kaynak.Replace('\n', '/')} | {m.Anahtar} | {m.Tur} | {m.Konusan}"); return null; } }; md.Gez(File.ReadAllBytes(a[1])); Console.WriteLine($"{md.Sayi} metin, resmî {md.Resmi}, dosyadan {TurkceYama.Ceviri.Dil.Dosyadan(md.Dosya)}, tahmin {TurkceYama.Ceviri.Dil.Tahmin(File.ReadAllText(a[1]))}"); return 0; }
            case "ocrhiz":
                {
                    using var o = new RapidOcrNet.RapidOcr(); var k = Path.Combine(AppContext.BaseDirectory, "models", "v5"); foreach (var th in new[] { 2, 4, 6 }) { using var oo = new RapidOcrNet.RapidOcr(); oo.InitModels(Path.Combine(k, RapidOcrNet.RapidOcr.DefaultDetModelPath), Path.Combine(k, RapidOcrNet.RapidOcr.DefaultClsModelPath), Path.Combine(k, RapidOcrNet.RapidOcr.DefaultRecModelPath), Path.Combine(k, RapidOcrNet.RapidOcr.DefaultKeysFilePath), th); var ay = RapidOcrNet.RapidOcrOptions.PythonCompat with { LimitSideLen = 32, WidthHeightRatio = -1f, MaxSideLen = 4000 };
                        foreach (var n in new[] { 320, 512, 736, 1024, 1280 }) { using var b = new SkiaSharp.SKBitmap(n, n); using (var c = new SkiaSharp.SKCanvas(b)) { c.Clear(new SkiaSharp.SKColor(90, 90, 90)); using var f = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.Default, 30); using var p = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White }; c.DrawText("Hello there", 20, 100, f, p); } oo.DetectBoxesAsync(b, ay).Wait(); var z = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 4; i++) oo.DetectBoxesAsync(b, ay).Wait(); long d = z.ElapsedMilliseconds / 4; z.Restart(); for (int i = 0; i < 4; i++) oo.Detect(b, ay); Console.WriteLine($"iş parçacığı {th}, {n}px: bulma {d} ms, tam okuma {z.ElapsedMilliseconds / 4} ms"); } } return 0;
                }
            case "ikon":
                {
                    // uygulama simgesi: kırmızı kare içinde Türkçe harf ve ok
                    byte[] Ciz(int n) { using var b = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(n, n, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul)); using (var c = new SkiaSharp.SKCanvas(b)) { c.Clear(SkiaSharp.SKColors.Transparent); c.Scale(n / 256f); using var p = new SkiaSharp.SKPaint { IsAntialias = true, Shader = SkiaSharp.SKShader.CreateLinearGradient(new(0, 0), new(256, 256), new[] { new SkiaSharp.SKColor(0xF2, 0x5C, 0x60), new SkiaSharp.SKColor(0xC4, 0x2B, 0x35) }, SkiaSharp.SKShaderTileMode.Clamp) }; c.DrawRoundRect(8, 8, 240, 240, 56, 56, p); using var y = new SkiaSharp.SKPaint { IsAntialias = true, Color = SkiaSharp.SKColors.White }; using var f = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.FromFamilyName("Segoe UI", SkiaSharp.SKFontStyle.Bold), 210); f.MeasureText("ğ", out var k); c.DrawText("ğ", 128 - k.MidX, 128 - k.MidY, SkiaSharp.SKTextAlign.Left, f, y); } using var im = SkiaSharp.SKImage.FromBitmap(b); using var d = im.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100); return d.ToArray(); }
                    File.WriteAllBytes(Path.Combine(a[1], "ikon.png"), Ciz(256)); var l = new[] { 16, 24, 32, 48, 64, 128, 256 }.Select(n => (n, v: Ciz(n))).ToList(); using var m = new MemoryStream(); using var w = new BinaryWriter(m); w.Write((short)0); w.Write((short)1); w.Write((short)l.Count); int yer = 6 + 16 * l.Count; foreach (var (n, v) in l) { w.Write((byte)(n == 256 ? 0 : n)); w.Write((byte)(n == 256 ? 0 : n)); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(v.Length); w.Write(yer); yer += v.Length; } foreach (var (_, v) in l) w.Write(v); File.WriteAllBytes(Path.Combine(a[1], "ikon.ico"), m.ToArray()); return 0;
                }
            case "resimornek": TyTest.ResimDeneme.Ornekler(a[1]); return 0; case "resim": return TyTest.ResimDeneme.Degistir(a); case "resimhepsi": return TyTest.ResimDeneme.Hepsi(a);
            case "fontindir": TurkceYama.Gorsel.YaziTipleri.Indir(TurkceYama.Gunluk.Konsol(true), default).GetAwaiter().GetResult(); return 0;
            case "rubytur": { int n = 0, k = 0; foreach (var f in Directory.GetFiles(a[1])) { var v = File.ReadAllBytes(f); try { if (TurkceYama.Motorlar.RpgMaker.RubyMarshal.Yaz(TurkceYama.Motorlar.RpgMaker.RubyMarshal.Oku(v)).AsSpan().SequenceEqual(v)) n++; else { k++; Console.WriteLine("fark: " + Path.GetFileName(f)); } } catch (Exception e) { k++; Console.WriteLine($"{Path.GetFileName(f)}: {e.Message}"); } } Console.WriteLine($"{n} dosya birebir, {k} sorunlu"); return 0; }
            case "gdcozulmeyen": { using var p = new TurkceYama.Motorlar.Godot.GodotPck(File.OpenRead(a[1])); foreach (var g in p.Dosyalar.Where(g => g.Yol.EndsWith(".gd") || g.Yol.EndsWith(".gdc"))) try { var b = new TurkceYama.Motorlar.Godot.GodotBetik(p.Oku(g)); foreach (var s in b.Cozulemeyen) Console.WriteLine($"{g.Yol}: {s.Replace('\n', ' ')}"); } catch (Exception e) { Console.WriteLine($"{g.Yol}: {e.GetType().Name} {e.Message}"); } return 0; }
            case "gmkare": TurkceYama.Motorlar.GameMaker.GmRapor.Kareler(a[1], a[2], a[3], a[4], a.Length > 5 ? int.Parse(a[5]) : 5); return 0;
            case "suzgec": foreach (var x in a.Skip(1)) { var m = x.Replace("\\n", "\n"); Console.WriteLine($"{m.Replace('\n', '/')} → metin {Suzgec.Metin(m)} ekranda {Suzgec.Metin(m, true)} cümle2 {Suzgec.Cumle(m, 2)} cümle3 {Suzgec.Cumle(m, 3)} ing {Suzgec.Ingilizce(m)} yabancı {Dil.Yabanci(m)}"); } return 0;
            case "lovesurucu": { var o = Oyunlar.Klasorden(Path.GetDirectoryName(Path.GetFullPath(a[1]))); var b = new Baglam { Oyun = o, Yaz = true, G = new TurkceYama.Gunluk(), Yedek = new TurkceYama.Yedek(o.Kok) }; using (var z = new TurkceYama.ZipPaket(a[1], a[1])) { z.Koy("main.lua", Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(z.Oku("main.lua")) + File.ReadAllText(a[2])), "metin"); z.Kaydet(b); } Console.WriteLine("eklendi"); return 0; }
            case "xnb": foreach (var f in Directory.GetFiles(a[1], "*.xnb")) try { var x = TurkceYama.Motorlar.Net.Xnb.Ac(File.ReadAllBytes(f)); Console.Write($"{Path.GetFileName(f)}: {x?.Tur} "); if (x?.Tur == "SpriteFontReader") { Console.Write(x.Karakterler().Length + " harf; "); var y = x.Turkcelestir(out var r); Console.Write(r); if (y != null) { var z = TurkceYama.Motorlar.Net.Xnb.Ac(y); var (en, boy, px, h) = z.FontDokusu(); var sat = "Ağaç şişe öğüt çığ İĞDE ŞÜKÖÇ âî"; int W = 0, H = 0; foreach (var c in sat) if (h.TryGetValue(c, out var q)) { W += q.w + 2; H = Math.Max(H, q.h); } else W += 8; var t = new byte[W * H * 4]; int xx = 0; for (int i = 3; i < t.Length; i += 4) t[i] = 255; foreach (var c in sat) { if (!h.TryGetValue(c, out var q)) { xx += 8; continue; } for (int yy = 0; yy < q.h; yy++) for (int k = 0; k < q.w; k++) { int s = ((q.y + yy) * en + q.x + k) * 4, d = ((H - q.h + yy) * W + xx + k) * 4; int al = px[s + 3]; for (int m = 0; m < 3; m++) t[d + m] = (byte)Math.Min(255, (int)px[s + m]); } xx += q.w + 2; } File.WriteAllBytes(Path.ChangeExtension(f, ".png"), TurkceYama.Gorsel.ResimDosyasi.Kodla(t, W, H, ".png")); } } else if (x?.Resim() is { } rs) Console.Write($"{rs.en}x{rs.boy} {rs.piksel().Length}"); Console.WriteLine(); } catch (Exception e) { Console.WriteLine(Path.GetFileName(f) + ": " + e.Message); } return 0;
            case "asil": { using var f = new TurkceYama.Yedek(a[1]).AsilAc(a[2]); using var y = File.Create(a[3]); f.CopyTo(y); Console.WriteLine(y.Length); return 0; }
            case "hbliste": return HbGezi.Liste(a[1], a[2]);
            case "hbbilgi": return HbGezi.Bilgi(a[1]); case "hbgez": return HbGezi.Kur(a);
            case "gmlkod": TurkceYama.Motorlar.GameMaker.GmRapor.Kod(a[1], a[2], a[3]); return 0;
            case "gml": TurkceYama.Motorlar.GameMaker.GmRapor.Yaz(a[1], a[2], a.Length > 3 ? a[3] : null); return 0;
            case "surucu": return SurucuKos.Calistir(a[1], a[2], a.Length > 3 ? int.Parse(a[3]) : 240);
            case "araclar":
                // sıfırdan bir bilgisayarda araçlar iniyor ve özetleri tutuyor mu (TY_VERI boş bir klasörü göstermeli)
                foreach (var ad in a.Length > 1 ? a[1..] : AracKutusu.Adlar.ToArray()) { var sz = System.Diagnostics.Stopwatch.StartNew(); try { var y = await AracKutusu.Hazirla(ad, Gunluk.Konsol(false), default); Console.WriteLine($"{ad}: {y} {new FileInfo(y).Length:N0} bayt, {sz.Elapsed.TotalSeconds:0.0} sn"); } catch (Exception e) { Console.WriteLine($"{ad}: HATA {e.GetType().Name} {e.Message}"); } } return 0;
            case "resimal":
                {
                    // resimal <oyun> <klasör> <ad ifadesi>: oyunun adı uyan resimlerini PNG olarak çıkarır (oyuna yazmaz)
                    var o = Komut.Bul(a[1]); Directory.CreateDirectory(a[2]); var k = new ResimKaydet(a[2], new System.Text.RegularExpressions.Regex(a[3], System.Text.RegularExpressions.RegexOptions.IgnoreCase)); o.Motor.Gez(new Baglam { Oyun = o, Yedek = new Yedek(o.Kok), G = Gunluk.Konsol(false), Metinler = new BosAlici(), Resimler = k }); Console.WriteLine($"{k.Say} resim"); return 0;
                }
            case "oyunfont":
                {
                    // oyunfont <oyun> <png> <yazı>: resim çizimine verilen oyun yazı tipleri, her satır biri
                    var z = System.Diagnostics.Stopwatch.StartNew(); var l = new List<byte[]>(); using (var tc = new TurkceYama.Isler.Turkcelestirici(Komut.Bul(a[1]), Gunluk.Konsol(true))) tc.OyunFontlari(l, default); Console.WriteLine($"{l.Count} yazı tipi, {z.Elapsed.TotalSeconds:0.0} sn"); int W = 1100, H = Math.Max(1, l.Count) * 46; using var b = new SkiaSharp.SKBitmap(new SkiaSharp.SKImageInfo(W, H, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Premul)); using (var c = new SkiaSharp.SKCanvas(b))
                    {
                        c.Clear(new SkiaSharp.SKColor(25, 25, 45)); using var p = new SkiaSharp.SKPaint { Color = SkiaSharp.SKColors.White, IsAntialias = true }; using var kucuk = new SkiaSharp.SKFont(SkiaSharp.SKTypeface.Default, 11); for (int i = 0; i < l.Count; i++) { using var t = SkiaSharp.SKTypeface.FromData(SkiaSharp.SKData.CreateCopy(l[i])); Console.WriteLine($"{i,3} {t?.FamilyName ?? "AÇILAMADI"} {l[i].Length / 1024} KB"); c.DrawText(t?.FamilyName ?? "-", 4, i * 46 + 12, SkiaSharp.SKTextAlign.Left, kucuk, p); if (t == null) continue; using var f = new SkiaSharp.SKFont(t, 26); c.DrawText(a[3], 10, i * 46 + 38, SkiaSharp.SKTextAlign.Left, f, p); }
                    }
                    File.WriteAllBytes(a[2], TurkceYama.Gorsel.ResimDosyasi.Kodla(b.Bytes, W, H, ".png")); return 0;
                }
            case "ornek":
                {
                    // ornek <oyun> <png> <yazı> [yamali]: oyunun görüntü yazı tipleriyle yazılmış örnek, her satır bir yazı tipi
                    var o = Komut.Bul(a[1]); var bg = new Baglam { Oyun = o, Yedek = new Yedek(o.Kok), G = Gunluk.Konsol(), Yamali = a.Length > 4 }; using var u = new UnityDosya(bg); u.Il2CppYukle(); foreach (var yer in u.Kaynaklar) { var d = u.Ac(yer); u.BetikleriTopla(d); u.Kapat(d); } var yf = new UnityFont(u, bg); var l = new List<(string ad, byte[] g, int w, int h)>();
                    foreach (var yer in u.Kaynaklar) { var d = u.Ac(yer); l.AddRange(yf.Ornek(d, a[3])); u.Kapat(d); } if (l.Count == 0) { Console.WriteLine("yok"); return 1; } int W = Math.Min(2400, l.Max(x => x.w)), H = l.Sum(x => x.h + 4); var p = new byte[W * H]; int sat = 0; foreach (var (ad, g, w, h) in l) { Console.WriteLine($"{sat,5} {ad} {w}x{h}"); for (int j = 0; j < h; j++) Array.Copy(g, j * w, p, (sat + j) * W, Math.Min(w, W)); sat += h + 4; }
                    var renkli = new byte[W * H * 4]; for (int j = 0; j < p.Length; j++) { renkli[j * 4] = renkli[j * 4 + 1] = renkli[j * 4 + 2] = p[j]; renkli[j * 4 + 3] = 255; } File.WriteAllBytes(a[2], TurkceYama.Gorsel.ResimDosyasi.Kodla(renkli, W, H, ".png")); return 0;
                }
            case "glif":
                {
                    // glif <oyun> <harfler> [yamali]: TMP yazı tiplerindeki harflerin atlas ölçüleri
                    var o = Komut.Bul(a[1]); using var u = new UnityDosya(new Baglam { Oyun = o, Yedek = new Yedek(o.Kok), G = Gunluk.Konsol(), Yamali = a.Length > 3 }); foreach (var yer in u.Kaynaklar) { var d = u.Ac(yer); u.BetikleriTopla(d); u.Kapat(d); }
                    foreach (var yer in u.Kaynaklar) { var d = u.Ac(yer); foreach (var v in d.Varliklar) foreach (var i in v.file.GetAssetsOfType(AssetsTools.NET.Extra.AssetClassID.MonoBehaviour)) { if (i.ByteSize < 300 || u.Sablon(d, v, i) is not { } sb || !sb.Children.Any(c => c.Name is "m_GlyphTable" or "m_glyphInfoList")) continue; var x = u.Oku(d, v, i, false); if (x == null) continue; var l = x["m_glyphInfoList"]["Array"]; Console.WriteLine($"{x["m_Name"].AsString}: {(l.IsDummy ? 0 : l.Children.Count)} eski glif; {string.Join("  ", l.IsDummy ? Array.Empty<string>() : l.Children.Where(g => a[2].Contains((char)g["id"].AsInt)).Select(g => $"{(char)g["id"].AsInt}[{g["width"].AsFloat:0.#}x{g["height"].AsFloat:0.#} yo{g["yOffset"].AsFloat:0.#} ad{g["xAdvance"].AsFloat:0.#}]"))}"); } u.Kapat(d); }
                    return 0;
                }
            case "yazitipi":
                {
                    // yazitipi <oyun> <çıktı klasörü> [yamali]: oyundaki TTF yazı tiplerini dosyaya yazar, Türkçe harflerin durumunu gösterir
                    var o = Komut.Bul(a[1]); using var u = new UnityDosya(new Baglam { Oyun = o, Yedek = new Yedek(o.Kok), G = Gunluk.Konsol(), Yamali = a.Length > 3 }); Directory.CreateDirectory(a[2]);
                    Console.WriteLine($"{u.Kaynaklar.Count} dosya"); foreach (var yer in u.Kaynaklar) { var d = u.Ac(yer); foreach (var v in d.Varliklar) foreach (var i in v.file.GetAssetsOfType(AssetsTools.NET.Extra.AssetClassID.Font))
                            {
                                var fs = d.Am.GetTemplateBaseField(v, i).Children.FirstOrDefault(c => c.Name == "m_FontData")?.Children.FirstOrDefault(c => c.Name == "Array"); if (fs != null) fs.ValueType = AssetsTools.NET.AssetValueType.ByteArray; var x = u.Oku(d, v, i, false); if (x == null || x["m_FontData"].IsDummy) { Console.WriteLine($"{d.Ad} {i.PathId}: okunamadı"); continue; } var ham = UnityFont.Bayt(x["m_FontData"]); var ad = x["m_Name"].AsString; if (ham is not { Length: > 1000 }) { Console.WriteLine($"{ad}: gömülü yazı tipi yok ({ham?.Length ?? 0})"); continue; }
                                File.WriteAllBytes(Path.Combine(a[2], string.Concat(ad.Split(Path.GetInvalidFileNameChars())) + (a.Length > 3 ? "_y" : "") + ".ttf"), ham); var k = TurkceYama.YaziTipi.Ttf.Karakterler(ham); Console.WriteLine($"{ad}: {ham.Length:N0} bayt, {k.Count} karakter; Türkçe: {string.Concat(TurkceYama.YaziTipi.Ttf.Harfler.Where(c => k.Contains(c)))}");
                            } u.Kapat(d); }
                    return 0;
                }
            case "neden":
                {
                    // neden <oyun> <Tip.alan>...: alanın neden dokunulmaz sayıldığı
                    var o = Oyunlar.Hepsi().First(x => x.Ad.Contains(a[1], StringComparison.OrdinalIgnoreCase)); var managed = Path.Combine(UnityDosya.VeriKlasoru(o.Kok), "Managed"); var y = new Yedek(o.Kok);
                    using var k = new KodAnaliz(Directory.GetFiles(managed, "*.dll").Where(f => !KodAnaliz.SistemMi(f)).Select(f => (y.Asil(f), f)).Where(x => x.Item1 != null), managed);
                    foreach (var s in a[2..]) { int i = s.LastIndexOf('.'); var kk = k.Alan(s[..i], s[(i + 1)..]); Console.WriteLine($"{s}: {kk?.Kullanim}{(kk?.Okunmuyor == true ? " okunmuyor" : "")}  <- {k.Neden(s[..i], s[(i + 1)..])}  [{string.Join(", ", (kk?.Kisitlar ?? Array.Empty<Kisit>()).Take(12).Select(x => x.Tur + ":" + x.Deger))}]"); }
                    return 0;
                }
            case "il2cpp":
                {
                    // il2cpp <oyun> [Tip.alan]...: derlenmiş kodun çözümlemesi
                    var o = Komut.Bul(a[1]); var g = Gunluk.Konsol(); using var u = new UnityDosya(new Baglam { Oyun = o, Yedek = new Yedek(o.Kok), G = g }); var sw = System.Diagnostics.Stopwatch.StartNew(); Console.WriteLine($"Unity {u.Surum}, yükleme {u.Il2CppYukle()} {sw.Elapsed.TotalSeconds:0.0} sn"); sw.Restart();
                    var k = Il2CppAnaliz.Oku(Console.WriteLine, default); Console.WriteLine($"çözümleme {sw.Elapsed.TotalSeconds:0.0} sn, bellek {System.Diagnostics.Process.GetCurrentProcess().PeakWorkingSet64 >> 20} MB"); if (k == null) return 1;
                    foreach (var s in a[2..]) if (s.StartsWith("?")) Console.WriteLine(k.Dok(s[1..])); else if (s.StartsWith("!")) k.Izle(s[1..], Console.WriteLine); else if (s.StartsWith("=")) { Console.Write(k.Adlandir(k.Yol(s[1..].Replace(".", "::")))); Console.Write(k.Adlandir(k.Yol(s[1..].Replace(".", "::"), Kullanim.Gorunur)).Replace("  yol", "  gör")); } else { int i = s.LastIndexOf('.'); var kk = k.Alan(s[..i], s[(i + 1)..]); Console.WriteLine($"{s}: {(kk == null ? "YOK" : kk.Kullanim)}{(kk?.Okunmuyor == true ? " okunmuyor" : "")}  <- {k.Neden(s[..i], s[(i + 1)..])}  [{string.Join(", ", (kk?.Kisitlar ?? Array.Empty<Kisit>()).Take(12).Select(x => x.Tur + ":" + x.Deger))}]"); }
                    var gir = k.EkranGirisleri(); Console.WriteLine($"ekran girişleri {gir.Count}: {string.Join(", ", gir.Select(x => x.Ad + "@" + x.Maske))}\ncümle çağrıları {k.CumleCagrilari().Count}");
                    { var dll = Path.Combine(o.Kok, "GameAssembly.dll"); var soz = new Dictionary<string, string> { ["Start"] = "Başla", ["Settings"] = "Ayarlar", ["Quit Game"] = "Oyundan Çık" }; var yg = k.YolGirisleri(soz.Keys); Console.WriteLine($"yol girişleri {yg.Count}: " + string.Join(", ", yg.Select(x => $"{x.Ad}({(x.Maske != 0 ? "p" + x.Maske : "")}{(x.Donus ? "d" : "")})"))); var yeni = Il2CppKanca.Tak(File.ReadAllBytes(new Yedek(o.Kok).Asil(dll) ?? dll), soz, gir.Concat(yg), k.CumleCagrilari(), k.IslevSonu, Console.WriteLine); Console.WriteLine($"yamalı {yeni?.Length:N0}; geri okunan: {string.Join(", ", Il2CppKanca.Sozluk(yeni))}"); if (Environment.GetEnvironmentVariable("TY_YAZ") is { } hy) File.WriteAllBytes(hy, yeni); }
                    var gor = k.Sabitler.Values.Where(x => x.Kullanim == Kullanim.Gorunur && !x.Baska).ToList(); Console.WriteLine($"görünür sabit {gor.Count}, başka kodda da geçen {k.Sabitler.Values.Count(x => x.Baska)}"); foreach (var x in gor.Take(60)) Console.WriteLine($"  {x.Yerler[0]}: {x.Metin.Replace("\n", "/")}");
                    return 0;
                }
            case "alanlar":
                {
                    // alanlar <oyun> <betik türü> [en çok]: bu türdeki nesnelerin metin alanları
                    var o = Komut.Bul(a[1]); using var u = new UnityDosya(new Baglam { Oyun = o, Yedek = new Yedek(o.Kok), G = Gunluk.Konsol() }); u.Il2CppYukle(); int en = a.Length > 3 ? int.Parse(a[3]) : 6, n = 0; foreach (var y in u.Kaynaklar) { var d = u.Ac(y); u.BetikleriTopla(d); u.Kapat(d); }
                    void Gez(AssetsTools.NET.AssetTypeValueField f, string yol) { foreach (var c in f.Children) { if (c.TemplateField.ValueType == AssetsTools.NET.AssetValueType.String) { if (c.AsString.Length > 0) Console.WriteLine($"    {yol}{c.FieldName} = {c.AsString.Replace("\n", "/")}"); } else if (c.Children != null) Gez(c, yol + c.FieldName + "."); } }
                    void Sablon(AssetsTools.NET.AssetTypeTemplateField f, int g) { foreach (var c in f.Children) { Console.WriteLine($"{new string(' ', g * 2)}{c.Type} {c.Name} {(c.HasValue ? c.ValueType : "")}"); if (g < 5) Sablon(c, g + 1); } }
                    foreach (var y in u.Kaynaklar) { if (n >= en) break; var d = u.Ac(y); foreach (var v in d.Varliklar) foreach (var i in v.file.GetAssetsOfType(AssetsTools.NET.Extra.AssetClassID.MonoBehaviour)) { var b = u.Oku(d, v, i, false); if (b == null || u.BetikAdi(v, b) is not { } ad || !(ad == a[2] || ad.EndsWith("." + a[2]))) continue; if (n++ < en) { Console.WriteLine($"  {d.Ad}/{v.name} {i.PathId} {i.ByteSize} bayt {(u.Oku(d, v, i, true) == null ? "BOZUK" : "")}"); Gez(b, ""); if (n == 1 && a.Length > 4) Sablon(b.TemplateField, 1); } } u.Kapat(d); } Console.WriteLine($"{a[2]}: {n} nesne"); return 0;
                }
            case "okunamayan":
                {
                    // okunamayan <oyun> [sınıf]: tür şablonu tutmayan betikler
                    var o = Komut.Bul(a[1]); using var u = new UnityDosya(new Baglam { Oyun = o, Yedek = new Yedek(o.Kok), G = Gunluk.Konsol() }); u.Il2CppYukle(); var say = new Dictionary<string, (int n, int tamam, string ornek)>();
                    foreach (var y in u.Kaynaklar) { var d = u.Ac(y); u.BetikleriTopla(d); u.Kapat(d); }
                    foreach (var y in u.Kaynaklar)
                    {
                        var d = u.Ac(y);
                        foreach (var v in d.Varliklar) foreach (var i in v.file.GetAssetsOfType(AssetsTools.NET.Extra.AssetClassID.MonoBehaviour))
                            {
                                AssetsTools.NET.AssetTypeValueField b = null; string hata = null; try { b = d.Am.GetBaseField(v, i); } catch (Exception e) { hata = e.GetType().Name + " " + e.Message.Split('\n')[0]; }
                                var ad = b == null || b.IsDummy ? null : u.BetikAdi(v, b); if (ad == null) { try { var kisa = d.Am.GetBaseField(v, i, AssetsTools.NET.Extra.AssetReadFlags.SkipMonoBehaviourFields); ad = u.BetikAdi(v, kisa); } catch (Exception) { } } ad ??= "?";
                                if (hata == null) { var w = b.WriteToByteArray(false); var r = v.file.Reader; r.Position = i.GetAbsoluteByteOffset(v.file); var ham = r.ReadBytes((int)i.ByteSize); int k = 0; while (k < ham.Length && k < w.Length && ham[k] == w[k]) k++; if (w.Length != ham.Length && Math.Abs(w.Length - ham.Length) > 3 || k < Math.Min(w.Length, ham.Length)) hata = $"{d.Ad} {i.PathId}: şablon {w.Length} bayt, dosya {ham.Length} bayt, ilk fark {k}; alanlar {string.Join(",", b.TemplateField.Children.Select(c => c.Type + " " + c.Name).Take(24))}"; }
                                say.TryGetValue(ad, out var s); say[ad] = hata == null ? (s.n, s.tamam + 1, s.ornek) : (s.n + 1, s.tamam, s.ornek ?? hata);
                            }
                        u.Kapat(d);
                    }
                    foreach (var (ad, s) in say.Where(x => x.Value.n > 0 && (a.Length < 3 || x.Key.Contains(a[2]))).OrderByDescending(x => x.Value.n).Take(60)) Console.WriteLine($"{ad}: {s.n} bozuk, {s.tamam} tamam  {s.ornek}"); Console.WriteLine($"tür {say.Count}, sorunlu tür {say.Count(x => x.Value.n > 0)}, bozuk nesne {say.Sum(x => x.Value.n)}, tamam {say.Sum(x => x.Value.tamam)}"); return 0;
                }
            case "dllyukle":
                {
                    // dllyukle <yamalı dll> <oyun klasörü>: Windows yamalı dosyayı yüklüyor mu
                    Environment.CurrentDirectory = a[2]; Environment.SetEnvironmentVariable("PATH", a[2] + ";" + Environment.GetEnvironmentVariable("PATH")); var h = System.Runtime.InteropServices.NativeLibrary.Load(a[1]); Console.WriteLine($"yüklendi {h:X}; il2cpp_init {System.Runtime.InteropServices.NativeLibrary.TryGetExport(h, "il2cpp_init", out var p)} {p - h:X}"); return 0;
                }
            case "ta":
                {
                    // ta <oyun> <ad parçası> [harf]: Unity metin varlıklarının başını gösterir
                    var o = Oyunlar.Hepsi().First(x => x.Ad.Contains(a[1], StringComparison.OrdinalIgnoreCase)); using var u = new UnityDosya(new Baglam { Oyun = o, Yedek = new Yedek(o.Kok), G = Gunluk.Konsol() });
                    foreach (var y in u.Kaynaklar)
                    {
                        var d = u.Ac(y);
                        foreach (var v in d.Varliklar) foreach (var i in v.file.GetAssetsOfType(AssetsTools.NET.Extra.AssetClassID.TextAsset)) { var b = u.Oku(d, v, i, false); if (b == null || !b["m_Name"].AsString.Contains(a[2], StringComparison.OrdinalIgnoreCase)) continue; var s = Encoding.UTF8.GetString(b["m_Script"].AsByteArray); Console.WriteLine($"=== {d.Ad} {b["m_Name"].AsString} {s.Length}\n{s[..Math.Min(s.Length, a.Length > 3 ? int.Parse(a[3]) : 400)]}"); }
                        u.Kapat(d);
                    }
                    return 0;
                }
            case "nitelik":
                {
                    // aynı zor yığını verilen Gemini modellerine çevirtir
                    var k = Kaynaklar.Yukle().Anahtar("gemini");
                    var c = new (string en, string tur, string kim, string an)[]
                    {
                        ("Forces 1 card to always be selected", "description", null, "Blind/bl_final_bell/text"), ("Balance <1>Chips</1> and | <2>Mult</2> when calculating | score for played hand | <3>X#1#</3> base Blind size", "description", null, "Back/b_plasma/text"),
                        ("Green Deck", "name", null, "Back/b_green/name"), ("All Club cards | are debuffed", "description", null, "Blind/bl_club/text"), ("Whatever floats your boat, pal.", "dialogue", "Larry", null), ("You're full of it.", "dialogue", "Mira", null),
                        ("Reload", "ui", null, "controls/reload"), ("Uh... you okay? You look like you've seen a ghost.", "dialogue", "Mira", null), ("Earn <1>$#1#</1> for each <2>9</2> in your <2>full deck</2> at end of round", "description", null, "Joker/j_cloud_9/text"),
                        ("I'm not mad, I'm just disappointed.", "dialogue", "Dad", null), ("Hold {key} to pick the lock", "tutorial", null, "tut_lockpick"), ("That's what she said!", "dialogue", "Larry", null), ("Back", "ui", null, "menu/back"), ("Killed by {0}", "system", null, "death_msg"), ("The Goad", "name", null, "Blind/bl_goad/name"), ("Retrigger all played cards in final hand of round", "description", null, "Joker/j_dusk/text"),
                    };
                    var istem = JsonSerializer.Serialize(new { items = c.Select((x, i) => new { i = i + 1, en = x.en, type = x.tur, who = x.kim, key = x.an }) }, Kunye.Duz); var sis = Yonerge.Sistem("Card & Zombie Test", null, Ayarlar.Simdiki, false);
                    await Task.WhenAll(a[1..].Select(async m =>
                    {
                        var z = Stopwatch.StartNew(); var b = new StringBuilder(); using var ip = new CancellationTokenSource(55000);
                        try { Saglayici sg = m.StartsWith("groq:") ? new OpenAiUyumlu("groq", "Groq", "https://api.groq.com/openai/v1/chat/completions", Kaynaklar.Yukle().Anahtar("groq"), m[5..], 80) : m.StartsWith("or:") ? new OpenAiUyumlu("openrouter", "OpenRouter", "https://openrouter.ai/api/v1/chat/completions", Kaynaklar.Yukle().Anahtar("openrouter"), m[3..], 84) : new Gemini(k, m.Split('@')[0]) { Dusunme = m.Contains('@') ? m.Split('@')[1] == "-" ? null : m.Split('@')[1] : "low" }; var y = Cevirmen.CevapOku(await sg.Sor(sis, istem, ip.Token), c.Length); for (int i = 0; i < c.Length; i++) b.AppendLine($"   {c[i].en}\n      → {y?[i]}"); }
                        catch (Exception e) { b.AppendLine("   HATA " + e.GetType().Name + " " + e.Message); }
                        lock (c) Console.WriteLine($"=== {m} [{z.Elapsed.TotalSeconds:0.0} sn]\n{b}");
                    })); return 0;
                }
            case "gemini":
                {
                    var k = Kaynaklar.Yukle().Anahtar("gemini"); using var h = new HttpClient { Timeout = TimeSpan.FromSeconds(45) }; h.DefaultRequestHeaders.Add("x-goog-api-key", k);
                    if (a.Length < 2)
                    {
                        using var d = JsonDocument.Parse(await h.GetStringAsync("https://generativelanguage.googleapis.com/v1beta/models?pageSize=200"));
                        foreach (var m in d.RootElement.GetProperty("models").EnumerateArray()) if (m.GetProperty("supportedGenerationMethods").EnumerateArray().Any(x => x.GetString() == "generateContent")) Console.WriteLine($"{m.GetProperty("name").GetString()}  giriş {m.GetProperty("inputTokenLimit")} çıkış {m.GetProperty("outputTokenLimit")}");
                        return 0;
                    }
                    await Task.WhenAll(a[1..].Select(async m =>
                    {
                        var z = Stopwatch.StartNew(); string r;
                        try
                        {
                            using var y = await h.PostAsync($"https://generativelanguage.googleapis.com/v1beta/models/{m}:generateContent", new StringContent("{\"contents\":[{\"role\":\"user\",\"parts\":[{\"text\":\"Translate this card game effect into natural Turkish, one line: Forces 1 card to always be selected\"}]}]}", Encoding.UTF8, "application/json"));
                            r = (int)y.StatusCode + " " + System.Text.RegularExpressions.Regex.Replace(await y.Content.ReadAsStringAsync(), @"\s+", " "); r = r.Length > 420 ? r[..420] : r;
                        }
                        catch (Exception e) { r = e.GetType().Name; }
                        Console.WriteLine($"{m} [{z.Elapsed.TotalSeconds:0.0} sn] {r}");
                    })); return 0;
                }
        }
        return 1;
    }
}
