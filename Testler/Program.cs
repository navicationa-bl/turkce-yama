using System.Text;
using TurkceYama;
using TurkceYama.Ceviri;

namespace TyTest;

/// <summary>Küçük, bağımsız test koşucusu: "TyTest [ad parçası]". Hata varsa çıkış kodu 1.</summary>
static partial class Program
{
    static int _gecen, _kalan; static string _test = "";
    static void Esit<T>(T beklenen, T gelen, string ne = "")
    {
        if (EqualityComparer<T>.Default.Equals(beklenen, gelen)) { _gecen++; return; }
        _kalan++; Console.WriteLine($"  KALDI [{_test}] {ne}\n     beklenen: {Goster(beklenen)}\n     gelen:    {Goster(gelen)}");
    }
    static void Dogru(bool k, string ne) { if (k) _gecen++; else { _kalan++; Console.WriteLine($"  KALDI [{_test}] {ne}"); } }
    static string Goster(object o) => o == null ? "null" : o.ToString().Replace("\n", "\\n").Replace("\r", "\\r");

    static int Main(string[] a)
    {
        Console.OutputEncoding = Encoding.UTF8; if (a.Length > 1 && a[0] == "dene") return Deneme.Calistir(a[1..]).GetAwaiter().GetResult(); if (a.Length > 0 && a[0] == "is") return TurkceYama.Isler.Komut.Calistir(a[1..]).GetAwaiter().GetResult();
        var testler = typeof(Program).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Where(m => m.Name.StartsWith("T_")).OrderBy(m => m.Name).ToList();
        foreach (var t in testler)
        {
            if (a.Length > 0 && !a.Any(x => t.Name.Contains(x, StringComparison.OrdinalIgnoreCase))) continue;
            _test = t.Name[2..]; int k = _kalan; var z = System.Diagnostics.Stopwatch.StartNew();
            try { if (t.Invoke(null, null) is Task g) g.GetAwaiter().GetResult(); }
            catch (Exception e) { _kalan++; Console.WriteLine($"  PATLADI [{_test}] {(e.InnerException ?? e)}"); }
            Console.WriteLine($"{(_kalan == k ? "tamam " : "HATALI")} {_test} ({z.ElapsedMilliseconds} ms)");
        }
        Console.WriteLine($"\n{_gecen} denetim geçti, {_kalan} kaldı."); return _kalan == 0 ? 0 : 1;
    }

    // ---------------- Etiket ----------------
    static string Cevir(string kaynak, string temizBeklenen, string ceviri, int gen = 0, int sat = 0)
    {
        var e = Etiket.Coz(kaynak, gen, sat); Esit(temizBeklenen, e.Temiz, "temiz: " + kaynak);
        var r = e.Geri(ceviri, out var sorun); return r ?? "!" + sorun;
    }
    static void T_Etiket_Bicim()
    {
        Esit("<color=#ff0>Oyna</color>", Cevir("<color=#ff0>Play</color>", "Play", "Oyna"));
        Esit("Kapıyı <b>aç</b>!", Cevir("Open <b>the</b> door!", "Open <1>the</1> door!", "Kapıyı <1>aç</1>!"));
        Esit("  Merhaba\n", Cevir("  Hello\n", "Hello", "Merhaba"));
        Esit("{C:attention}+4{} Çarpan", Cevir("{C:attention}+4{} Mult", "<1>+4</1> Mult", "<1>+4</1> Çarpan"));
        Esit("{C:mult}+#1#{} Çarpan", Cevir("{C:mult}+#1#{} Mult", "<1>+#1#</1> Mult", "<1>+#1#</1> Çarpan"));
        Esit("[color=red]Dikkat[/color] et", Cevir("[color=red]Watch[/color] out", "<1>Watch</1> out", "<1>Dikkat</1> et"));
        Esit("Satır<br>iki", Cevir("Line<br>two", "Line<1/>two", "Satır<1/>iki"));
        Dogru(Cevir("Open <b>the</b> door", "Open <1>the</1> door", "Kapıyı aç").StartsWith("!etiket eksik"), "eksik etiket yakalanmalı");
        Dogru(Cevir("Open <b>the</b> door", "Open <1>the</1> door", "</1>Kapıyı<1> aç").StartsWith("!etiket ters"), "ters etiket yakalanmalı");
        Esit("<sprite=3> Sol tık ile <b>ateş et</b>", Cevir("<sprite=3> Left click to <b>shoot</b>", "Left click to <1>shoot</1>", "Sol tık ile <1>ateş et</1>"));
        Esit("<i><b>Dur!</b></i>", Cevir("<i><b>Stop!</b></i>", "Stop!", "Dur!"));
        Esit("<size=80%>Kaydedildi</size>: <b>{0}</b>", Cevir("<size=80%>Saved</size>: <b>{0}</b>", "<1>Saved</1>: <2>{0}</2>", "<1>Kaydedildi</1>: <2>{0}</2>"));
    }
    static void T_YolGibi()
    {
        foreach (var x in new[] { "resources/textures/{scale}x/Jokers.png", "sprites/{name}.png", "{ad}.ogg", "res://ui/menu.tscn", "http://a.b/c", "save_{n}.dat", "assets/{x}", "../data/{x}", "data/levels/{n}", "Sounds\\Music\\{t}.wav", "My Folder/file name.png", "maps/", "config.json" }) Dogru(Suzgec.YolGibi(x), "yol: " + x);
        foreach (var x in new[] { "On/Off", "Win/Loss", "and/or", "W/A/S/D", "Press {key} to jump", "Edit settings.ini", "HP: {hp}/{max}", "Level 1.5", "Are you sure? Yes/No.", "Hello.", "It is 5 km/h.", "Mr. Smith/Mrs. Smith are here.", "Open config.json to change it.", "Wait...", "{name}/{title}", "Attack/Defend/Run" }) Dogru(!Suzgec.YolGibi(x), "yazı: " + x);
    }
    static void T_Etiket_Degisken()
    {
        Esit("Kalan: {0}", Cevir("{0} left", "{0} left", "Kalan: {0}"));
        Dogru(Cevir("{0} left", "{0} left", "Kaldı").StartsWith("!değişken eksik"), "eksik değişken");
        Dogru(Cevir("%d of %s", "%d of %s", "%s içinden %d").StartsWith("!değişkenlerin sırası"), "%s sırası");
        Esit("{1} içinden {0}", Cevir("{0} of {1}", "{0} of {1}", "{1} içinden {0}"));
        Esit("Zıplamak için '⟪1⟫' tuşuna bas", Cevir("Press '⟪1⟫' to jump", "Press '⟪1⟫' to jump", "Zıplamak için '⟪1⟫' tuşuna bas"));
        Esit("%50 daha hızlı", Cevir("50% faster", "50% faster", "%50 daha hızlı"));
        Esit("Selam [player_name]!", Cevir("Hi [player_name]!", "Hi [player_name]!", "Selam [player_name]!"));
        Esit(@"\C[2]Kılıç\C[0] aldın", Cevir(@"\C[2]Sword\C[0] get", @"Sword<1/> get", @"Kılıç<1/> aldın"));
    }
    static void T_Etiket_Buyuk()
    {
        Esit("GÜÇ KESİLDİ. KAÇ!", Cevir("POWER LOST. RUN!", "Power lost. Run!", "Güç kesildi. Kaç!"));
        Esit("IŞIK", Cevir("LIGHT", "Light", "Işık"));
        Esit("ANİ", Cevir("SUDDEN", "Sudden", "Ani"));
        Esit("DISCORD'A KATIL", Cevir("JOIN DISCORD", "Join discord", "Discord'a katıl"));
        Esit("Yeni Oyun", Cevir("New Game", "New Game", "Yeni Oyun"));
        Esit("HP: {0}", Cevir("HP: {0}", "HP: {0}", "HP: {0}"));
    }
    static void T_Etiket_Satir()
    {
        var e = Etiket.Coz("This is a long line that was\nwrapped to fit in the box\nof the dialogue window.");
        Esit("This is a long line that was wrapped to fit in the box of the dialogue window.", e.Temiz);
        var g = e.Geri("Bu, diyalog penceresinin kutusuna sığsın diye bölünmüş uzun bir satır.", out _);
        Dogru(g.Split('\n').All(x => x.Length <= 28), "satırlar 28 harfi geçmemeli: " + g); Dogru(e.Sigar(g), "üç satıra sığmalı");
        Esit("Can\nMana\nGüç", Cevir("Health\nMana\nPower", "Health\nMana\nPower", "Can\nMana\nGüç"));
        Esit("İlk cümle.\r\nİkinci cümle.", Cevir("First sentence.\r\nSecond sentence.", "First sentence.\nSecond sentence.", "İlk cümle.\nİkinci cümle."));
    }

    // ---------------- Suzgec ----------------
    static void T_Suzgec()
    {
        foreach (var s in new[] { "Play", "New Game", "Are you sure?", "Press E to open", "NO", "Yes/No", "I'm fine.", "Health Potion", "<b>Quit</b>", "Off", "Loading...", "On/Off", "Mr. Smith" }) Dogru(Suzgec.Metin(s), "metin sayılmalı: " + s);
        foreach (var s in new[] { "", "  ", "123", "player_name", "playerName", "Textures/UI/button", "sound.ogg", "#ff8800", "https://x.com/a", "v1.2.3", "HP", "x", "if (a == b) return;", "a.b.c()", "SELECT * FROM users", "deadbeefcafe" }) Dogru(!Suzgec.Metin(s), "metin sayılmamalı: " + s);
        Dogru(Suzgec.Metin("PlayerOne", true), "ekran alanında kod görünümlü ad alınmalı"); Dogru(!Suzgec.Metin("MENU_BACK", true), "alt çizgili anahtar alınmamalı");
        Dogru(Suzgec.Cumle("You found the secret room"), "cümle"); Dogru(!Suzgec.Cumle("Idle Walk Run"[..4]), "tek kelime cümle değil");
        Dogru(Suzgec.IngilizceKalmis("Press the button", "Press the düğme"), "İngilizce kalıntı"); Dogru(!Suzgec.IngilizceKalmis("Press the button", "Düğmeye bas"), "temiz Türkçe");
        Dogru(Suzgec.OzelAd("Zyphrax", null), "özel ad"); Dogru(!Suzgec.OzelAd("Continue", null), "sıradan kelime özel ad değil");
    }

    // ---------------- Cevap okuma ----------------
    static void T_Cevap()
    {
        Esit("a|b", string.Join("|", Cevirmen.CevapOku("{\"t\":[{\"i\":1,\"tr\":\"a\"},{\"i\":2,\"tr\":\"b\"}]}", 2)));
        Esit("a|", string.Join("|", Cevirmen.CevapOku("```json\n{\"t\":[{\"i\":1,\"tr\":\"a\"},{\"i\":2,\"tr\":", 2)), "yarım cevap kurtarılmalı");
        Esit("b|a", string.Join("|", Cevirmen.CevapOku("{\"t\":[{\"i\":\"2\",\"tr\":\"a\"},{\"i\":1,\"tr\":\"b\"}]}", 2)), "sıra karışık");
        Dogru(Cevirmen.CevapOku("üzgünüm", 2) == null, "JSON yoksa null");
    }

    // ---------------- Yedek ----------------
    static string Gecici(string ad) { var k = Path.Combine(Yollar.Gecici, "test_" + ad); if (Directory.Exists(k)) Directory.Delete(k, true); Directory.CreateDirectory(k); return k; }
    static void T_Yedek()
    {
        var k = Gecici("yedek"); var a = Path.Combine(k, "veri", "a.txt"); Directory.CreateDirectory(Path.GetDirectoryName(a)); File.WriteAllText(a, "asıl");
        var y = new Yedek(k); y.Koy(a, Encoding.UTF8.GetBytes("türkçe")); y.Koy(Path.Combine(k, "yeni", "b.txt"), Encoding.UTF8.GetBytes("ek"));
        Esit("türkçe", File.ReadAllText(a)); Esit("asıl", File.ReadAllText(y.Asil(a))); Dogru(y.Asil(Path.Combine(k, "yeni", "b.txt")) == null, "eklenen dosyanın aslı yok");
        y = new Yedek(k); y.Koy(a, Encoding.UTF8.GetBytes("türkçe 2")); Esit("asıl", File.ReadAllText(y.Asil(a)), "ikinci yazış aslı bozmamalı");
        var (geri, _) = y.GeriAl(); Esit(2, geri); Esit("asıl", File.ReadAllText(a)); Dogru(!Directory.Exists(Path.Combine(k, "yeni")) && !Directory.Exists(y.Klasor), "iz kalmamalı");
        // oyun güncellemesi: yamalı dosyanın üstüne yeni sürüm gelmiş
        y = new Yedek(k); y.Koy(a, Encoding.UTF8.GetBytes("türkçe")); File.WriteAllText(a, "yeni sürüm"); y = new Yedek(k);
        Esit(1, y.Ezilen()); Esit("yeni sürüm", File.ReadAllText(y.Asil(a))); y.Koy(a, Encoding.UTF8.GetBytes("yeni türkçe")); y.GeriAl(); Esit("yeni sürüm", File.ReadAllText(a), "güncel orijinal geri gelmeli");
        // yarıda kesilme: defter yazılmış, dosya değişmemiş
        y = new Yedek(k); y.Koy(a, Encoding.UTF8.GetBytes("t1")); var yed = Path.Combine(y.Klasor, "veri", "a.txt"); File.Move(a, a + ".ty_yeni"); File.Move(yed, a); y = new Yedek(k);
        Esit("t1", File.ReadAllText(a), "yarım işlem tamamlanmalı"); y.GeriAl(); Esit("yeni sürüm", File.ReadAllText(a));
        try { y.Koy(@"C:\Windows\x.txt", new byte[1]); Dogru(false, "oyun dışına yazılmamalı"); } catch (InvalidOperationException) { Dogru(true, ""); }
        Directory.Delete(k, true);
    }

    // ---------------- Proje ----------------
    static void T_Proje()
    {
        var ad = "test_proje"; if (Directory.Exists(Proje.KlasorYolu(ad))) Directory.Delete(Proje.KlasorYolu(ad), true);
        using (var p = new Proje(ad))
        {
            p.MetinleriYaz(new[] { new Metin { Kimlik = "1", Kaynak = "Play", Tur = MetinTuru.Arayuz }, new Metin { Kimlik = "2", Kaynak = "Hello there", Tur = MetinTuru.Diyalog, Konusan = "Bob" } });
            Esit(2, p.Metinler().Count); Esit("Bob", p.Metinler()[1].Konusan);
            p.CeviriYaz(new[] { ("Play", 0, new CeviriKaydi { Hedef = "Oyna", Kaynakci = "groq", Kalite = 80 }) });
            p.CeviriYaz(new[] { ("Play", 0, new CeviriKaydi { Hedef = "Çal", Kaynakci = "yerel", Kalite = 60 }) }); Esit("Oyna", p.Ceviriler()[("Play", 0)].Hedef, "düşük kalite iyiyi ezmemeli");
            p.ElleYaz("Play", 0, "Başla"); p.CeviriYaz(new[] { ("Play", 0, new CeviriKaydi { Hedef = "Oyna", Kaynakci = "claude", Kalite = 95 }) }); Esit("Başla", p.Ceviriler()[("Play", 0)].Hedef, "elle yazılan korunmalı");
            p.MetinleriYaz(new[] { new Metin { Kimlik = "1", Kaynak = "Play", Tur = MetinTuru.Arayuz } }); Esit(1, p.Metinler().Count, "oyundan kalkan metin listeden düşmeli");
        }
        Directory.Delete(Proje.KlasorYolu(ad), true);
    }
}
