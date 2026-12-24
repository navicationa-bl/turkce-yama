using System.Text;
using SkiaSharp;
using TurkceYama;
using TurkceYama.Gorsel;
using TurkceYama.Motorlar;
using TurkceYama.Motorlar.GameMaker;
using TurkceYama.Motorlar.Kod;
using UndertaleModLib;
using UndertaleModLib.Compiler;
using UndertaleModLib.Models;

namespace TyTest;

static partial class Program
{
    static void T_GmSifre()
    {
        var metin = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 900).Select(i => $"{i};Merhaba dünya, bu satır {i * 7};Hello world\r\n"))); foreach (var z in new[] { false, true }) foreach (var k in new[] { false, true }) { var s = new GmSifre("gizli_Anahtar_42", z, k); var kapali = s.Kapat(metin); Dogru(!kapali.AsSpan(0, 40).SequenceEqual(metin.AsSpan(0, 40)), "şifreli"); Dogru(s.Coz(kapali).AsSpan().SequenceEqual(metin), $"şifre gidiş dönüş {z} {k}"); }
    }

    static void T_GmBicim()
    {
        List<Kisit> K(string harfler) => harfler.Select(c => new Kisit(KisitTur.Harf, c.ToString())).ToList(); void Gd(string ozel, string satir, string ham, params string[] gorunmez) { var b = GmBicim.Kur(K(ozel), satir.ToHashSet(), ham); var a = b.Ac(ham); foreach (var g in gorunmez) Dogru(!System.Text.RegularExpressions.Regex.Replace(a, "<[^<>]*>", "").Contains(g), $"gizli {g}: {a}"); Esit(ham, b.Kapat(a, ham), "biçim gidiş dönüş"); }
        Gd("^&/%\\*", "&", "* The ruins^1 are quiet.&  You feel \\Rdetermined\\X./%", "^1", "/%", "\\R"); Gd("*&~$^%_@#", "#", "%6_Nah.$40_ $1_#Couldn't be.", "%6_", "$40_"); Gd("", "", "Plain text with 50% off & more", Array.Empty<string>());
        var u = GmBicim.Kur(K("^&/%"), "&".ToHashSet(), "Hello&there/"); Esit("Hello\nthere", System.Text.RegularExpressions.Regex.Replace(u.Ac("Hello&there/"), "<[^<>]*>", ""), "satır sonu görünür"); Esit("Selam&sana/", u.Kapat(u.Ac("Hello&there/").Replace("Hello", "Selam").Replace("there", "sana"), "Hello&there/"), "çeviri geri");
    }

    static void T_HarfDiyalog()
    {
        var harf = " abcçdefgğhıijklmnoöprsştuüvyzqwxABCÇDEFGĞHIİJKLMNOÖPRSŞTUÜVYZQWX0123456789.,!?':;-+/%<>[]".ToHashSet(); var glif = " abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ".ToHashSet(); var p = new HarfDiyalog(harf, glif); string D(string ham, string tr, int en = 32) { var r = p.Duzelt(ham, tr, en, out var n); if (r == null) Dogru(false, $"reddedildi: {n}: {tr}"); return r ?? ""; }
        Esit("%6_Yok.$40_ $1_#Olamaz.", D("%6_Nah.$40_ $1_#Couldn't be.", "%6_Yok.$40_ $1_\nOlamaz."), "kodlar korunur");
        // yanıp sönen seçenekler: parçaların içine giren satır sonu atılır, iki yarı eşit uzunlukta olur, orijinaldeki satır düzeni kalır
        var s = D("~6_Hurt them?#  @You stopped yourself before.@Yes                         @#  @You can do it again.@Yes                 @", "~6_Canlarını yak?\n@Daha önce kendini\ndurdurdun.@Evet@ @Yine\nyapabilirsin.@Evet@"); Esit(3, s.Split('#').Length, "üç satır"); foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(s, "@([^@]*)@([^@]*)@")) Esit(m.Groups[1].Length, m.Groups[2].Length, "eş uzunluk"); Dogru(s.Contains("@Daha önce kendini durdurdun.@Evet"), "yarı bütün: " + s);
        // uydurma alfabede Türkçe harf çizilemez, en yakını konur; tabloda olmayan harf oyunu çökertir
        Dogru(!D("*4_h e l l o", "*4_ş ı ğ ü").Any(c => "şığü".Contains(c)), "alfabe 4"); Esit("Tamam...", D("Okay...", "Tamam…"), "üç nokta"); Dogru(D("Hello there my old friend, how are you today?", "Merhaba benim eski dostum, bugün nasılsın bakalım söyle?").Split('#').All(x => x.Length <= 32), "kutuya bölünür"); Dogru(!D("Hi", "Se{lam}").Contains('{'), "bilinmeyen im"); Dogru(p.Duzelt("Hi", "%99_Selam", 32, out _) is not { } y || !y.Contains("%99_"), "yabancı duygu kodu girmez");
    }

    sealed class SahteAlici(Func<Metin, string> f) : IMetinAlici { public readonly List<Metin> L = new(); public string Al(Metin m) { L.Add(m); return f(m); } }
    /// <summary>Sıfırdan üretilen küçük bir GameMaker oyunu: çıkarma, yazma ve yeniden okuma.</summary>
    static void T_GmYazar()
    {
        var kok = Path.Combine(Yollar.Gecici, "tst_gm_" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(kok); try
        {
            var d = UndertaleData.CreateNew(); d.GeneralInfo.BytecodeVersion = 17; var g = new CodeImportGroup(d);
            g.QueueReplace("gml_Script_scr_menu", """
                var _s = "easy"; if (global.mode == "easy") { _s = "Easy mode is on"; }
                draw_text(10, 10, "Start a new game"); draw_text(10, 30, "Press " + string(global.key) + " to continue your adventure");
                draw_text(10, 50, _s); show_debug_message("Loading the level data"); ini_open("settings.ini"); global.key = ini_read_string("controls", "jump button", "Space"); ini_close();
                if (global.key == "Space") { draw_text(10, 70, "You are using the default key"); } audio_play_sound(asset_get_index("snd_click"), 1, false);
                """); var r = g.Import(false); if (!r.Successful) throw new Exception(r.PrintAllErrors(true)); using (var f = File.Create(Path.Combine(kok, "data.win"))) UndertaleIO.Write(f, d); File.WriteAllBytes(Path.Combine(kok, "Oyun.exe"), Encoding.ASCII.GetBytes("MZ" + new string('\0', 200) + "GameMaker YoYo Games"));
            var o = Oyunlar.Klasorden(kok); Esit("GameMaker", o.Motor?.Ad, "tanıma"); var tr = new Dictionary<string, string> { ["Start a new game"] = "Yeni oyuna başla", ["Easy mode is on"] = "Kolay kip açık", ["You are using the default key"] = "Varsayılan tuşu kullanıyorsun" }; var al = new SahteAlici(m => tr.TryGetValue(m.Kaynak, out var t) ? t : System.Text.RegularExpressions.Regex.Match(m.Kaynak, @"^Press (\{\w+\}) to continue your adventure$") is { Success: true } x ? $"Serüvene devam etmek için {x.Groups[1].Value} tuşuna bas" : null);
            Baglam B(IMetinAlici a, bool yaz, bool yamali) => new() { Oyun = o, Yedek = new Yedek(kok), Metinler = a, G = new Gunluk(), Yaz = yaz, Yamali = yamali }; var cik = new SahteAlici(_ => null); o.Motor.Gez(B(cik, false, false)); var l = cik.L.Select(m => m.Kaynak).ToList(); foreach (var x in tr.Keys) Dogru(l.Contains(x), "bulundu: " + x); foreach (var x in new[] { "settings.ini", "jump button", "controls", "Loading the level data", "snd_click" }) Dogru(!l.Contains(x), "dokunulmaz: " + x);
            var b = B(al, true, false); o.Motor.Gez(b); b.Yedek.K.Tamam = true; b.Yedek.Kaydet(); UndertaleData y; using (var f = File.OpenRead(Path.Combine(kok, "data.win"))) y = UndertaleIO.Read(f); var kod = new Underanalyzer.Decompiler.DecompileContext(new UndertaleModLib.Decompiler.GlobalDecompileContext(y), y.Code.ByName("gml_Script_scr_menu"), y.ToolInfo.DecompilerSettings).DecompileToString();
            foreach (var x in tr.Values.Append("Serüvene devam etmek için")) Dogru(kod.Contains(x), "yazıldı: " + x + "\n" + kod); foreach (var x in new[] { "== \"easy\"", "\"settings.ini\"", "\"jump button\"", "\"Space\"", "\"Loading the level data\"" }) Dogru(kod.Contains(x), "aynı kaldı: " + x); new Yedek(kok).GeriAl(); using (var f = File.OpenRead(Path.Combine(kok, "data.win"))) y = UndertaleIO.Read(f); Dogru(y.Strings.Any(x => x.Content == "Start a new game") && !y.Strings.Any(x => x.Content == "Yeni oyuna başla"), "geri alındı");
        }
        finally { try { Directory.Delete(kok, true); } catch (IOException) { } }
    }

    /// <summary>Resimdeki yazı: düz, geçişli, saydam, eğik ve dokulu zeminde değişir; yazının dışındaki pikseller aynı kalır.</summary>
    static void T_ResimYazi()
    {
        var k = Path.Combine(Yollar.Gecici, "tst_resim_" + Guid.NewGuid().ToString("N")); ResimDeneme.Ornekler(k); try
        {
            using var o = new Ocr(); using var f = new YaziTipleri(null); using var y = new YaziDegistirici(f, o, null); foreach (var (ad, tr) in new[] { ("saydam", "OYUN BİTTİ"), ("dugme", "Yeni Oyun"), ("tabela", "GİRMEK YASAK\nTEHLİKELİ BÖLGE"), ("ahsap", "İksir Dükkânı"), ("piksel", "BAŞLA") })
            {
                var v = File.ReadAllBytes(Path.Combine(k, ad + ".png")); var (en, boy) = ResimDosyasi.Olcu(v).Value; var p = ResimDosyasi.Coz(v); var asil = (byte[])p.Clone(); var bl = YaziBlogu.Grupla(o.Oku(p, en, boy)); Dogru(bl.Count == 1, $"{ad}: {bl.Count} blok"); if (bl.Count == 0) continue; var s = y.Degistir(p, en, boy, bl[0], tr); Dogru(s.Oldu, $"{ad}: {s.Neden}"); if (!s.Oldu) continue; var kt = bl[0].Kutu; kt.Inflate(bl[0].Boy * 6, bl[0].Boy * 1.2f); int dis = 0; for (int yy = 0; yy < boy; yy++) for (int x = 0; x < en; x++) if (!kt.Contains(x, yy)) for (int q = 0; q < 4; q++) if (p[(yy * en + x) * 4 + q] != asil[(yy * en + x) * 4 + q]) { dis++; break; } Esit(0, dis, ad + ": dışarısı aynı"); Dogru(!p.AsSpan().SequenceEqual(asil), ad + " değişti");
            }
        }
        finally { Directory.Delete(k, true); }
    }
}
