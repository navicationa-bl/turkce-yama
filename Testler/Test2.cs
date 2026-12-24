using System.Text;
using SkiaSharp;
using TurkceYama;
using TurkceYama.Ceviri;
using TurkceYama.Motorlar;
using TurkceYama.YaziTipi;

namespace TyTest;

static partial class Program
{
    static void T_Lua()
    {
        var l = new Lua("""
            -- "yorum" değil
            local t = { name = "Joker", text = {"a", 'b'}, ["key"] = "deger", [[uzun
            metin]] }
            love.graphics.print("Score: " .. player.score .. " points", 10, 10)
            if mode == "easy" then x.title = "Easy" .. "" end
            require "utils"
            local z = cond and "Yes" or "No"
            show(("Hi"):upper(), fn("a" .. b))
            s = "tab\tand \"quote\" \65"
            """);
        var ifade = l.Ifadeler().ToList();
        string Metni((int, int, List<(int, int, string metin)> p) x) => string.Join("+", x.p.Select(q => q.metin ?? "?"));
        Dogru(ifade.Any(x => Metni(x) == "Score: +?+ points"), "birleştirme zinciri: " + string.Join(" | ", ifade.Select(Metni)));
        var sk = ifade.First(x => Metni(x) == "Score: +?+ points"); var y = l.YerBul(sk.bas, sk.son); Esit("love.graphics.print", y.Islev); Esit(0, y.Arguman);
        Lua.Yer Y(string m) { int i = l.L.FindIndex(j => j.Tur == Lua.J.Metin && j.Deger == m); return l.YerBul(i, i + 1); }
        Esit("name", Y("Joker").Alan); Esit("text", Y("a").UstAlan); Esit(1, Y("b").Sira); Esit("key", Y("deger").Alan); Dogru(Y("key").Anahtar, "tablo anahtarı"); Dogru(Y("easy").Anahtar, "karşılaştırma"); Esit("require", Y("utils").Islev); Esit("z", Y("Yes").Atama); Esit("z", Y("No").Atama);
        Dogru(l.L.Any(j => j.Deger == "tab\tand \"quote\" A"), "kaçış kodları"); Dogru(!l.L.Any(j => j.Deger == "yorum"), "yorum atlanmalı"); Dogru(l.L.Any(j => j.Deger == "uzun\nmetin"), "uzun metin");
        l.Degistir(sk.bas, sk.son, "\"Puan: \" .. player.score"); Dogru(l.Sonuc().Contains("love.graphics.print(\"Puan: \" .. player.score, 10, 10)"), "değiştirme");
        Esit("\"a\\\"b\\n\\\\\"", Lua.Yazi("a\"b\n\\"));
    }
    static void T_SatirDizisi()
    {
        Dogru(SatirDizisi.Akan(new[] { "Start run with", "no {C:attention}Face Cards", "in your deck" }), "akan cümle"); Dogru(!SatirDizisi.Akan(new[] { "Easy", "Normal", "Hard" }), "liste"); Dogru(SatirDizisi.Akan(new[] { "{C:blue}+#1#{} hand", "every round" }), "akan 2");
        Esit("no {C:attention}Face Cards{}", SatirDizisi.SuslKapat("no {C:attention}Face Cards")); Esit("{C:attention}26{}{C:spades} Spades{} and", SatirDizisi.SuslKapat("{C:attention}26{C:spades} Spades{} and"));
        var k = SatirDizisi.Birlestir(new[] { "Start run with", "no {C:attention}Face Cards", "in your deck" }, true); var e = Etiket.Coz(k, 22, 4, true); Esit("Start run with | no <1>Face Cards</1> | in your deck", e.Temiz);
        var g = e.Geri("Tura destende hiç <1>Resimli Kart</1> olmadan başla", out _); var l = SatirDizisi.Bol(g, 0, true); Dogru(l.Count is 2 or 3 && l.All(x => System.Text.RegularExpressions.Regex.Matches(x, @"\{C:").Count == System.Text.RegularExpressions.Regex.Matches(x, @"\{\}").Count), "etiketler satır içinde kapanmalı: " + string.Join(" / ", l));
        var e2 = Etiket.Coz("Balance Chips and\nMult when calculating\nscore for played hand\nX2 base Blind size", 24, 5, true); Esit("Oynanan elin puanında Fiş\nve Çarpanı dengeler\nX2 temel Kör boyutu", e2.Geri("Oynanan elin puanında Fiş | ve Çarpanı dengeler | X2 temel Kör boyutu", out _).Replace("Oynanan elin puanında\nFiş ve Çarpanı dengeler", "Oynanan elin puanında Fiş\nve Çarpanı dengeler"));
        Esit("{C:red}çok uzun{} / {C:red}bir söz{}", string.Join(" / ", SatirDizisi.Bol("{C:red}çok uzun\nbir söz{}", 0, true)));
    }
    static void T_Zip()
    {
        var k = Gecici("zip"); var ham = new MemoryStream(); using (var z = new System.IO.Compression.ZipArchive(ham, System.IO.Compression.ZipArchiveMode.Create, true)) { foreach (var (ad, v) in new[] { ("main.lua", "print('merhaba')"), ("a/b.txt", new string('x', 5000)), ("c.bin", "sabit") }) { using var s = z.CreateEntry(ad).Open(); s.Write(Encoding.UTF8.GetBytes(v)); } }
        var on = new byte[1000]; new Random(5).NextBytes(on); var yol = Path.Combine(k, "oyun.exe"); File.WriteAllBytes(yol, on.Concat(ham.ToArray()).ToArray());
        var b = new Baglam { Oyun = new Oyun { Kok = k, Ad = "t" }, Yedek = new Yedek(k), Yaz = true };
        using (var p = new ZipPaket(yol, b.Asil(yol))) { Esit(3, p.Adlar.Count); Esit(1000L, p.Onek); Esit("sabit", Encoding.UTF8.GetString(p.Oku("c.bin"))); p.Koy("main.lua", Encoding.UTF8.GetBytes("print('selam') -- " + new string('y', 300)), "metin"); p.Koy("yeni.lua", Encoding.UTF8.GetBytes("ek"), "metin"); p.Kaydet(b); }
        Dogru(File.ReadAllBytes(yol).AsSpan(0, 1000).SequenceEqual(on), "exe önü değişmemeli"); using (var p = new ZipPaket(yol, yol)) { Esit("ek", Encoding.UTF8.GetString(p.Oku("yeni.lua"))); Esit(5000, p.Oku("a/b.txt").Length); Dogru(Encoding.UTF8.GetString(p.Oku("main.lua")).StartsWith("print('selam')"), "değişen dosya"); }
        using (var z = new System.IO.Compression.ZipArchive(new MemoryStream(File.ReadAllBytes(yol)[1000..]))) Esit(4, z.Entries.Count, "başka zip okuyucu da açmalı");
        b.Yedek.GeriAl(); using (var p = new ZipPaket(yol, yol)) Esit(3, p.Adlar.Count); Directory.Delete(k, true);
    }
    static void T_YaziTipi()
    {
        var k = Path.Combine(Yollar.Gecici, "test_font"); Directory.CreateDirectory(k); const string sil = "ğĞşŞıİçÇöÖüÜâ¨˘¸˙ăŭĕŏţäëïйўˆ"; var liste = new List<(string ad, byte[] v)>();
        void Ekle(string ad, byte[] v, bool sok) { if (sok && !ad.EndsWith(".otf")) v = Ttf.Cikar(v, sil); var y = Ttf.Turkcelestir(v, out var rapor, sok ? sil : null); Dogru(y != null, ad + ": harf eklenmeli"); if (y == null) return; var c = Ttf.Karakterler(y); Dogru(Ttf.Harfler.All(h => c.Contains(h)), $"{ad}: bütün harfler olmalı ({rapor})"); liste.Add((ad, y)); }
        foreach (var a in new[] { "arial.ttf", "georgiab.ttf", "comic.ttf" }) Ekle(a, File.ReadAllBytes(@"C:\Windows\Fonts\" + a), true);
        var balatro = Environment.GetEnvironmentVariable("TY_TEST_FONT"); if (balatro != null) foreach (var x in balatro.Split(';')) Ekle(Path.GetFileName(x), File.ReadAllBytes(x), true);
        Dogru(Ttf.Turkcelestir(File.ReadAllBytes(@"C:\Windows\Fonts\arial.ttf"), out _) == null, "tam yazı tipine dokunulmamalı");
        using var b = new SKBitmap(1100, 20 + liste.Count * 110); using var t = new SKCanvas(b); t.Clear(SKColors.White); int yy = 70; using var r = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        foreach (var (ad, v) in liste) { using var d = SKData.CreateCopy(v); using var f = SKTypeface.FromData(d); Dogru(f != null, ad + ": yazı tipi açılmalı"); if (f == null) continue; using var font = new SKFont(f, 44) { Edging = SKFontEdging.Antialias }; t.DrawText("ğĞ şŞ ıİ çÇ öÖ üÜ Işığı söndür, ÇÖĞÜŞ İki", 10, yy, font, r); yy += 110; }
        using var s = File.Create(Path.Combine(k, "harfler.png")); b.Encode(s, SKEncodedImageFormat.Png, 100);
    }
}
