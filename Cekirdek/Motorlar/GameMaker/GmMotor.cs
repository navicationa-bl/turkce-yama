using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;
using TurkceYama.Motorlar.Kod;
using TurkceYama.YaziTipi;
using UndertaleModLib;
using UndertaleModLib.Models;

namespace TurkceYama.Motorlar.GameMaker;

/// <summary>
/// GameMaker oyunları (data.win). VM derlemesinde kod okunur, her metnin nereye gittiği izlenir ve yalnız ekranda görünenler çevrilir. YYC derlemesinde
/// kod makine dilindedir: metinler oyunun yanındaki dosyalardan alınır.
/// </summary>
public sealed class GmMotor : Motor
{
    public override string Ad => "GameMaker"; static readonly CultureInfo Tr = new("tr-TR");
    static readonly string[] VeriAdi = { "data.win", "game.unx", "game.ios", "game.win" };
    internal static List<string> Veriler(Oyun o)
    {
        try { return Directory.EnumerateFiles(o.Kok, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 2, IgnoreInaccessible = true }).Where(f => VeriAdi.Contains(Path.GetFileName(f).ToLowerInvariant()) && !f.Contains(Yedek.KlasorAdi) && GmDosya.FormMu(f)).Order(StringComparer.OrdinalIgnoreCase).ToList(); } catch (IOException) { return new(); }
    }
    public override int Tani(Oyun o) => VeriAdi.Any(a => o.Var(a)) || Veriler(o).Count > 0 ? 95 : 0;

    public override string ResmiTurkce(Oyun o)
    {
        foreach (var v in Veriler(o))
        {
            var l = GmDosya.Metinler(new Yedek(o.Kok).Asil(v) ?? v).ToList(); int n = l.Count(s => s.Length is > 8 and < 2000 && s.Contains(' ') && s.Count("ğışİĞŞ".Contains) >= 1 && Suzgec.Turkce(s + " " + s + " " + s)); if (n >= 60) return $"{Path.GetFileName(v)} içinde {n} Türkçe metin";
            if (Dil.Kardesler(l.Where(s => s.StartsWith("gml_"))).Where(x => x.Value == "tr").Select(x => x.Key).FirstOrDefault() is { } k) return k;
        }
        foreach (var f in MetinDosyalari(o.Kok))
        {
            var g = Path.GetRelativePath(o.Kok, f); if (Dil.Dosyadan(g) == "tr") return g; if (new FileInfo(f).Length is < 64 or > 20 << 20) continue;
            try { var v = File.ReadAllBytes(new Yedek(o.Kok).Asil(f) ?? f); var s = GmSifre.Tani(f, v, o); var md = new MetinDosyasi { Dosya = g.Replace('\\', '/'), Al = _ => null }; md.Gez(s?.Coz(v) ?? v); if (md.Resmi != null) return g + " içinde Türkçe"; } catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException) { }
        }
        return null;
    }

    // ================= gezinti =================
    Baglam _b; readonly Dictionary<string, string> _yazilan = new(StringComparer.Ordinal); HashSet<string> _adlar; IReadOnlyCollection<Kisit> _dosyaKisit = Array.Empty<Kisit>(); IReadOnlySet<char> _satirHarf = new HashSet<char>(); readonly List<(string yol, string gecici, string tur)> _hazir = new(); bool _dilliKod;
    static string Gecici(string ad) => Path.Combine(Yollar.Gecici, "gm_" + Guid.NewGuid().ToString("N") + "_" + ad);

    public override void Gez(Baglam b)
    {
        _b = b; _adlar = new(StringComparer.OrdinalIgnoreCase); _hazir.Clear(); _dilliKod = false; if (!b.Yamali) _yazilan.Clear();
        try
        {
            var l = Veriler(b.Oyun); foreach (var yol in l) { b.Iptal.ThrowIfCancellationRequested(); VeriGez(yol, l.Count > 1 ? Path.GetRelativePath(b.Oyun.Kok, Path.GetDirectoryName(yol)).Replace('\\', '/') + "|" : ""); GC.Collect(); }
            Dosyalar(); foreach (var (yol, g, tur) in _hazir) b.Koy(yol, g, tur); if (_dilliKod) b.Notlar.Add("Oyunun dili İngilizce seçili olmalı; Türkçe onun yerinde görünür.");
        }
        finally { foreach (var (_, g, _) in _hazir) if (File.Exists(g)) File.Delete(g); _hazir.Clear(); _b = null; }
    }

    internal static UndertaleData VeriOku(string yol, Action<string> uyari = null) { using var f = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20); return UndertaleIO.Read(f, (m, _) => uyari?.Invoke(m)); }

    void VeriGez(string yol, string onek)
    {
        _b.G?.Ilerle("Oyun verisi okunuyor", double.NaN); var d = VeriOku(_b.Asil(yol), m => _b.G?.Ayrinti("data.win: " + m)); foreach (var s in d.Strings) if (s?.Content is { Length: > 2 and < 200 } t && (t.Contains('.') || t.Contains('/') || t.Contains('\\'))) _adlar.Add(t);
        if (_b.Yamali) { Denetle(d); return; } if (d.UnsupportedBytecodeVersion) _b.G?.Uyar($"Bytecode sürümü {d.GeneralInfo.BytecodeVersion} tanınmıyor; oyunun koduna dokunulmadı.");
        using var doku = new GmDoku(d, _b, yol); var font = new GmFont(d, _b, doku); if (_b.YalnizYaziTipi) { font.Goster(); return; } var yazar = _b.Yaz ? new GmYazar(d) : null; GmlAnaliz a = null; int once = _b.Sayac.Values.Sum();
        if (d.Code is { Count: > 0 } && !d.UnsupportedBytecodeVersion)
        {
            a = new GmlAnaliz(d); a.Calis(_b.Iptal, p => _b.G?.Ilerle("Oyun kodu çözümleniyor", p)); if (a.Cozulemeyen > 0) { _b.G?.Ayrinti($"{a.Cozulemeyen}/{a.KodSayisi} kod parçası çözülemedi"); foreach (var h in a.Hatalar.Take(3)) _b.G?.Ayrinti(h); } var tablolar = font.Tablolar(); var profil = HarfDiyalog.Bul(d, tablolar);
            if (_b.Yaz && _b.YaziTipleri) KodFontlari(d, a, font, yazar, tablolar, profil); Kod(d, a, yazar, profil, onek);
        }
        else if (d.IsYYC()) _b.G?.Ayrinti("Oyun YYC ile derlenmiş: kod makine dilinde, metinler oyunun yanındaki dosyalardan alınıyor.");
        Kaynaklar(d, yazar, onek); if (_b.YaziTipleri && _b.Yaz) font.Fontlar(); Resimler(d, doku, onek); if (!_b.Yaz) return;
        yazar.Uygula(); doku.Bitir(); if (_b.Sayac.Values.Sum() == once) return; _b.G?.Ilerle("Oyun verisi yazılıyor", double.NaN); var g = Gecici("data.win"); using (var f = new FileStream(g, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 20)) UndertaleIO.Write(f, d); _hazir.Add((yol, g, "metin"));
        foreach (var (dy, v) in doku.DisDosyalar) { var dg = Gecici("doku"); File.WriteAllBytes(dg, v); _hazir.Add((dy, dg, "görsel")); }
    }

    // ================= koddaki metinler =================
    enum Karar { Dokunma, Cevir, Kanca }
    static string Kisa(string ad) => ad.StartsWith("gml_") ? ad[(ad.IndexOf('_', 4) + 1)..] : ad; static string IslevAdi(GmlAnaliz.Sabit s) => s.Islev ?? Kisa(s.Kod.Name.Content);
    static readonly HashSet<string> Gunluk_ = new(StringComparer.Ordinal) { "show_debug_message", "show_debug_message_ext", "show_error" };

    void Kod(UndertaleData d, GmlAnaliz a, GmYazar yazar, HarfDiyalog profil, string onek)
    {
        // aynı işlevin dil kodlu kardeşleri (dialog_ENUS, dialog_FRFR): yalnız İngilizcesi çevrilir; alan adlarında da öyle (text_en, text_fr)
        var dil = Dil.Kardesler(a.Sabitler.Select(IslevAdi).Concat(d.Code.Where(c => c?.Name != null).Select(c => Kisa(c.Name.Content)))); var dilAlan = Dil.Kardesler(a.Sabitler.Where(s => s.Alan != null).Select(s => s.Alan.Replace('?', '_'))); if (dil.ContainsValue("x") || dilAlan.ContainsValue("x")) _dilliKod = true;
        bool Baska(GmlAnaliz.Sabit s) => dil.TryGetValue(IslevAdi(s), out var k) && k != "en" || s.Alan != null && dilAlan.TryGetValue(s.Alan.Replace('?', '_'), out var k2) && k2 != "en"; var aday = a.Sabitler.Where(s => s.Metin.Length > 1 && !Baska(s)).ToList();
        _satirHarf = GmBicim.SatirHarfleri(aday.Where(s => s.Kullanim.HasFlag(Kullanim.Gorunur)).Select(s => (s.Metin, s.Kisitlar))); (_, _dosyaKisit) = a.DosyaMetni(); var bicim = new Dictionary<GmlAnaliz.Sabit, GmBicim>(); GmBicim Bicim(GmlAnaliz.Sabit s) => bicim.TryGetValue(s, out var x) ? x : bicim[s] = GmBicim.Kur(s.Kisitlar, _satirHarf, s.Metin);
        string Kaynak(GmlAnaliz.Sabit s) => Bicim(s).Ac(profil != null ? HarfDiyalog.Ac(s.Metin) : s.Metin); int korunan = 0;
        // alan oylaması: aynı yere giden değerlerin çoğu insan metniyse o alan metin alanıdır (oyunun yazı kodları ayıklanmış hâline bakılır)
        var evet = new HashSet<string>(StringComparer.Ordinal); foreach (var g in aday.Where(s => s.Alan != null).GroupBy(s => s.Alan))
        {
            var f = g.Select(Kaynak).Distinct().ToList(); int kod = f.Count(s => !Suzgec.Metin(s)), cumle = f.Count(s => Suzgec.Cumle(s, 3)), kelime = f.Count(s => Suzgec.Metin(s) && Suzgec.Ingilizce(s)); bool guclu = Alan.Guclu(Regex.Replace(g.Key, @"[#\[?].*$", "").Split(':')[^1]); if (guclu ? kod * 3 <= f.Count && kelime * 10 >= f.Count * 4 : kod * 12 <= f.Count && kelime * 10 >= f.Count * 6 && cumle > 0 || cumle * 10 >= f.Count * 7) evet.Add(g.Key);
        }
        Karar Ver(GmlAnaliz.Sabit s)
        {
            if (s.Hedef != null && Gunluk_.Contains(s.Hedef) && !s.Kullanim.HasFlag(Kullanim.Gorunur)) return Karar.Dokunma; var m = Kaynak(s); bool gor = s.Kullanim.HasFlag(Kullanim.Gorunur), an = s.Kullanim.HasFlag(Kullanim.Anahtar); if (!Suzgec.Metin(m, gor && !an) || !m.Any(char.IsLetter) || Dil.Yabanci(m)) return Karar.Dokunma;
            if (s.Karanlik) return Suzgec.Cumle(m, 3) ? Karar.Cevir : Karar.Dokunma; bool kisitli = MetinAkisi.Engelli(s.Metin, s.Kisitlar, out _), alan = s.Alan != null && evet.Contains(s.Alan);
            if (!gor) { if (an) { if (Suzgec.Cumle(m, 3)) korunan++; return Karar.Dokunma; } return !kisitli && (alan || Suzgec.Cumle(m, 3)) ? Karar.Cevir : Karar.Dokunma; }
            if (an || kisitli) return a.CizimeUlasir(s) && Suzgec.Ingilizce(m) ? Karar.Kanca : Say(); if (!s.Kullanim.HasFlag(Kullanim.Belki) || alan || Suzgec.Cumle(m, 2)) return Karar.Cevir; return a.CizimeUlasir(s) ? Karar.Kanca : Suzgec.Ingilizce(m) ? Karar.Cevir : Karar.Dokunma; Karar Say() { korunan++; return Karar.Dokunma; }
        }
        // elle bölünmüş satırların genişliği: aynı alandaki en uzun satır
        var olcu = new Dictionary<string, (int en, int satir)>(StringComparer.Ordinal); foreach (var g in aday.Where(s => s.Alan != null && s.Metin.Length > 24).GroupBy(s => s.Alan)) { var l = g.Select(Kaynak).ToList(); var bol = l.Where(x => x.Contains('\n')).ToList(); if (l.Count < 5 || bol.Count * 10 < l.Count * 3) continue; var en = bol.SelectMany(x => x.Split('\n')).Select(x => Regex.Replace(x, "<[^<>]*>", "").Length).Order().ToList(); olcu[g.Key] = (en[(int)(en.Count * 0.97)], bol.Max(x => x.Split('\n').Length)); }

        var yapilan = new HashSet<GmlAnaliz.Birlesik>(); var duz = new List<(GmlAnaliz.Sabit s, string ham)>(); var zincir = new List<(GmlAnaliz.Birlesik b, string kalip)>(); var kanca = new SortedDictionary<string, string>(StringComparer.Ordinal); var kancaGorulen = new HashSet<string>(StringComparer.Ordinal); int guvensiz = 0;
        Metin Yeni(GmlAnaliz.Sabit s, string kimlik, string kaynak)
        {
            var ad = IslevAdi(s); var hedef = s.Hedef ?? s.Alan?.Split(':')[^1]; var m = new Metin { Kimlik = onek + kimlik, Kaynak = kaynak, Konusan = s.Konusan, Anahtar = hedef == null ? ad : hedef, Yer = "kod:" + ad, Not = s.Ekli && s.Parcasi == null ? "the code joins this piece with other text; keep leading/trailing spaces" : null };
            m.Tur = Regex.IsMatch(ad, @"menu|setting|option|button|hud|title_?screen", RegexOptions.IgnoreCase) && kaynak.Length < 60 ? MetinTuru.Arayuz : Alan.Tur(ad + "/" + hedef, kaynak); if (s.Alan != null && olcu.TryGetValue(s.Alan, out var o)) { m.SatirGenisligi = o.en; m.SatirSayisi = o.satir; } MetinAkisi.Engelli(s.Metin, s.Kisitlar, out m.Koru); return m;
        }
        foreach (var s in aday)
        {
            _b.Iptal.ThrowIfCancellationRequested(); if (s.Parcasi is { } zc)
            {
                if (!yapilan.Add(zc)) continue; var sab = zc.Parcalar.Where(p => p.sabit != null).Select(p => p.sabit).ToList(); if (zc.Kullanim.HasFlag(Kullanim.Anahtar) || sab.Any(x => x.Karanlik || x.Metin.Any(char.IsLetter) && (x.Kullanim.HasFlag(Kullanim.Anahtar) || MetinAkisi.Engelli(x.Metin, x.Kisitlar, out _)))) continue; if (sab.All(x => x.Hedef != null && Gunluk_.Contains(x.Hedef))) continue;
                var ks = GmBicim.Kur(sab.SelectMany(x => x.Kisitlar).Distinct().ToList(), _satirHarf, string.Concat(sab.Select(x => x.Metin))); var (kaynak, adlar) = ZincirMetni(zc, ks); var soz = Regex.Replace(kaynak, @"\{\w+\}|<[kh]=""[^""]*""/>", " "); if (!Suzgec.Metin(soz) || Dil.Yabanci(soz) || !Regex.IsMatch(soz, "[A-Za-z]{2,}") || !zc.Kullanim.HasFlag(Kullanim.Gorunur) && !Suzgec.Cumle(soz, 3)) continue;
                var mz = Yeni(sab[0], $"kod|{zc.Kod.Name.Content}|{sab[0].Sira}+", kaynak); mz.Birlesik = true; mz.Koru = null; mz.Not = null; if (_b.Al(mz) is not string tz || !_b.Yaz) continue; if (sab.All(x => x.Buyuk)) tz = Buyut(tz); var ham = ks.Kapat(Sade(tz, kaynak), string.Concat(sab.Select(x => x.Metin))); if (profil != null) ham = HarfUyar(ham, profil); for (int i = 0; i < adlar.Count; i++) ham = ham.Replace("{" + adlar[i] + "}", ((char)(0xE001 + i)).ToString()); zincir.Add((zc, ham)); _yazilan[tz] = ham; continue;
            }
            var k = Ver(s); if (k == Karar.Dokunma) continue; var kn = Kaynak(s);
            if (k == Karar.Kanca) { if (!kancaGorulen.Add(s.Metin)) continue; var mk = Yeni(s, "ekran|" + s.Metin, kn); mk.Not = null; if (_b.Al(mk) is string tk && _b.Yaz) { var ham = Bicim(s).Kapat(Sade(tk, kn), s.Metin); kanca[s.Metin] = ham; _yazilan[tk] = ham; } continue; }
            var m = Yeni(s, $"kod|{s.Kod.Name.Content}|{s.Sira}", kn); int kutu = 0; if (profil != null && s.Kisitlar.Any(x => x.Tur == KisitTur.Harf)) { var (kim, en, sat) = profil.Bilgi(s); m.Konusan ??= kim; m.SatirGenisligi = kutu = en; m.SatirSayisi = sat; }
            if (_b.Al(m) is not string t || !_b.Yaz) continue; if (s.Buyuk) t = Buyut(t); var y = Bicim(s).Kapat(Sade(t, kn), s.Metin); if (kutu > 0) { var h = profil.Duzelt(s.Metin, y, kutu, out var neden); if (h == null) { guvensiz++; _b.G?.Ayrinti($"Oyunu çökertebilecek çeviri atlandı ({neden}): {s.Metin}"); continue; } y = h; } duz.Add((s, y)); _yazilan[t] = y;
        }
        if (korunan > 0) _b.Say("oyunun işleyişinde kullanıldığı için dokunulmayan", korunan); if (guvensiz > 0) _b.Say("güvenli olmadığı için yazılmayan", guvensiz); if (!_b.Yaz) return;
        // ekran sözlüğü: oyun metni büyük/küçük harfe çevirip çizebilir
        var sozluk = new SortedDictionary<string, string>(StringComparer.Ordinal); foreach (var (e, t) in kanca) sozluk[e] = t; foreach (var (e, t) in kanca) { sozluk.TryAdd(e.ToUpperInvariant(), t.ToUpper(Tr)); sozluk.TryAdd(e.ToLowerInvariant(), t.ToLower(Tr)); if (e.Trim() != e) sozluk.TryAdd(e.Trim(), t.Trim()); }
        var site = kanca.Count == 0 ? new() : a.Cizimler.Where(c => a.CizerkenCevrilir(c.No)).ToList(); if (zincir.Count + kanca.Count > 0 && !yazar.IslevleriKur(sozluk, site.Select(c => (c.Islev, c.Arg, c.Sayi)))) { _b.G?.Uyar("Oyuna yardımcı işlev eklenemedi; parçalı cümlelerin yalnız sırası değişmeyenleri yazılıyor."); _b.G?.Ayrinti(yazar.Hata); }
        foreach (var (s, ham) in duz) yazar.Degistir(s.Komut, ham); int zn = 0; foreach (var (z, kalip) in zincir) if (GmYazar.AraEklenir(z.Kod) && yazar.Birlestir(z, kalip) || SiraylaYaz(yazar, z, kalip)) zn++; int sn = site.Count(c => yazar.Sarmala(c.Komut, c.Islev, c.Sayi)); if (sn > 0) _b.G?.Ayrinti($"Ekrana giderken çevrilen {kanca.Count} değer, {sn} çizim yerinde.");
        if (duz.Count > 0) _b.Say("koddaki metin", duz.Count); if (zn > 0) _b.Say("parçalı cümle", zn); if (sn > 0) _b.Say("ekranda çevrilen değer", kanca.Count);
    }

    /// <summary>Zincirin tek cümle hâli: "Press {key} to jump". Aralarında sabit olmayan değerler tek yer tutucudur.</summary>
    static (string kaynak, List<string> adlar) ZincirMetni(GmlAnaliz.Birlesik b, GmBicim bc)
    {
        var adlar = new List<string>(); var sb = new StringBuilder(); var hep = string.Concat(b.Parcalar.Where(p => p.sabit != null).Select(p => p.sabit.Metin)); bool once = false;
        foreach (var (sabit, ad, _) in b.Parcalar)
        {
            if (sabit != null) { sb.Append(bc.Ac(sabit.Metin)); once = false; continue; } if (once) continue; once = true; var a = ad ?? "value"; a = char.ToLowerInvariant(a[0]) + a[1..]; var t = a; for (int i = 2; adlar.Contains(t) || hep.Contains("{" + t + "}"); i++) t = a + i; adlar.Add(t); sb.Append('{').Append(t).Append('}');
        }
        return (sb.ToString(), adlar);
    }
    /// <summary>Oyuna işlev eklenemediğinde: değerlerin sırası İngilizcedekiyle aynıysa Türkçe parçalar sabitlerin yerine konur.</summary>
    static bool SiraylaYaz(GmYazar y, GmlAnaliz.Birlesik b, string kalip)
    {
        var parca = Regex.Split(kalip, "[\uE001-\uE0FF]"); var sira = Regex.Matches(kalip, "[\uE001-\uE0FF]").Select(m => m.Value[0] - 0xE001).ToList(); if (!sira.SequenceEqual(Enumerable.Range(0, sira.Count))) return false; var yer = new GmlAnaliz.Sabit[sira.Count + 1]; int n = 0; bool deger = false; var bos = new List<GmlAnaliz.Sabit>();
        foreach (var (s, _, _) in b.Parcalar) { if (s == null) { if (!deger) n++; deger = true; continue; } deger = false; if (n > sira.Count) return false; if (yer[n] == null) yer[n] = s; else bos.Add(s); } for (int i = 0; i < parca.Length; i++) if (yer[i] == null && parca[i].Trim().Length > 0) return false;
        for (int i = 0; i < parca.Length; i++) if (yer[i] != null) y.Degistir(yer[i].Komut, parca[i]); foreach (var s in bos) y.Degistir(s.Komut, ""); return true;
    }
    static string Buyut(string s) => Regex.Replace(s, @"(<[^<>]*>|\{\w+\})|[^<{]+", m => m.Groups[1].Success ? m.Value : m.Value.ToUpper(Tr));
    static readonly Dictionary<char, string> Tipografik = new() { ['’'] = "'", ['‘'] = "'", ['“'] = "\"", ['”'] = "\"", ['„'] = "\"", ['«'] = "\"", ['»'] = "\"", ['…'] = "...", ['—'] = "-", ['–'] = "-", ['\u00A0'] = " ", ['\u200B'] = "" };
    /// <summary>Oyunun fontlarında bulunmayabilecek süslü noktalama, kaynakta yoksa sadeleştirilir.</summary>
    internal static string Sade(string s, string kaynak) => s.Any(c => c > 127 && Tipografik.ContainsKey(c) && !kaynak.Contains(c)) ? string.Concat(s.Select(c => Tipografik.TryGetValue(c, out var y) && !kaynak.Contains(c) ? y : c.ToString())) : s;
    static string HarfUyar(string s, HarfDiyalog p) => string.Concat(s.Where(c => c is '#' or '{' or '}' || p.Harf.Contains(c) || "*&~$^%_@".Contains(c)));

    // ================= yazı tipi kuran kod =================
    void KodFontlari(UndertaleData d, GmlAnaliz a, GmFont font, GmYazar yazar, List<GmFont.Tablo> tablolar, HarfDiyalog profil)
    {
        foreach (var t in tablolar) { if (profil != null && t.Ad == "glyph_map") continue; try { var h = font.TabloyaEkle(t, yazar); if (profil != null && t.Ad == "letter_map") profil.Harf.UnionWith(h); } catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException or InvalidOperationException) { _b.G?.Ayrinti($"{t.Ad} harf tablosuna eklenemedi: {e.Message}"); } }
        foreach (var c in a.YaziTipiKuran)
        {
            if (c.Islev is not ("font_add_sprite_ext" or "font_replace_sprite_ext")) continue; int si = c.Islev.StartsWith("font_replace") ? c.S1 ?? -1 : c.S0 ?? -1; if (si < 0 || si >= d.Sprites.Count || d.Sprites[si] == null) continue;
            foreach (var h in a.KaynakSabitler(c.No).Where(s => s.Metin.Length >= 20 && s.Metin.Distinct().Count() * 10 >= s.Metin.Length * 8)) { var y = font.HaritaUzat(d.Sprites[si], h.Metin); if (y != h.Metin) yazar.Degistir(h.Komut, y); }
        }
    }

    // ================= kod dışındaki metinler =================
    void Kaynaklar(UndertaleData d, GmYazar yazar, string onek)
    {
        void Yaz(string kimlik, string yer, string anahtar, UndertaleString s, Action<UndertaleString> koy, MetinTuru tur = MetinTuru.Arayuz) { if (s?.Content is not { } k || !Suzgec.Metin(k, true) || Dil.Yabanci(k)) return; if (_b.Al(new Metin { Kimlik = onek + kimlik, Kaynak = k, Yer = yer, Anahtar = anahtar, Tur = tur }) is string t && _b.Yaz) { t = Sade(t, k); var u = new UndertaleString(t); d.Strings.Add(u); koy(u); _yazilan[t] = t; _b.Say("oda yazısı"); } }
        if (d.Rooms != null) foreach (var r in d.Rooms) if (r?.Layers != null) foreach (var l in r.Layers) if (l?.AssetsData?.TextItems is { } ti) foreach (var x in ti) Yaz($"oda|{r.Name.Content}|{l.LayerName?.Content}|{x.Name?.Content}", "oda:" + r.Name.Content, x.Name?.Content, x.Text, u => x.Text = u);
        if (d.Sequences != null) foreach (var q in d.Sequences) if (q != null) Izler(q.Tracks, q.Name.Content);
        void Izler(IEnumerable<UndertaleSequence.Track> l, string ad) { if (l == null) return; foreach (var t in l) { if (t?.Keyframes is UndertaleSequence.TextKeyframes tk) { int i = 0; foreach (var kf in tk.List) foreach (var c in kf.Channels) if (c?.Value != null) { var v = c.Value; Yaz($"dizi|{ad}|{t.Name?.Content}|{i++}", "dizi:" + ad, t.Name?.Content, v.Text, u => v.Text = u); } } if (t != null) Izler(t.Tracks, ad); } }
        if (d.FORM.ChunksTypeDict.TryGetValue(typeof(UndertaleChunkLANG), out var lc) && ((UndertaleChunkLANG)lc).Object is { } dl && dl.Languages.Count > 0) { var en = dl.Languages.FirstOrDefault(x => Dil.Ingilizce(x.Name?.Content) || Dil.Ingilizce(x.Region?.Content)) ?? dl.Languages[0]; for (int i = 0; i < en.Entries.Count; i++) { int n = i; Yaz($"dil|{(i < dl.EntryIDs.Count ? dl.EntryIDs[i]?.Content : i.ToString())}", "dil", i < dl.EntryIDs.Count ? dl.EntryIDs[i]?.Content : null, en.Entries[i], u => en.Entries[n] = u, MetinTuru.Bilinmiyor); } }
        if (d.FORM.ChunksTypeDict.TryGetValue(typeof(UndertaleChunkUILR), out var uc)) foreach (var k in ((UndertaleChunkUILR)uc).List) Dugum(k, k?.Name?.Content);
        void Dugum(UndertaleUINode n, string ad) { if (n == null) return; if (n.Node is UndertaleUITextItemInstance x) Yaz($"arayüz|{ad}|{x.Name?.Content}", "arayüz:" + ad, x.Name?.Content, x.Text, u => x.Text = u); if (n is not null && AltDugumler(n) is { } l) foreach (var c in l) Dugum(c, ad); }
    }
    static IEnumerable<UndertaleUINode> AltDugumler(UndertaleUINode n) => (n.GetType().GetProperty("Children")?.GetValue(n) ?? n.Node?.GetType().GetProperty("Children")?.GetValue(n.Node)) as IEnumerable<UndertaleUINode>;

    // ================= resimler =================
    void Resimler(UndertaleData d, GmDoku doku, string onek)
    {
        if (_b.Resimler == null) return; var gorulen = new HashSet<UndertaleTexturePageItem>(ReferenceEqualityComparer.Instance); var l = new List<(string ad, UndertaleTexturePageItem i)>();
        foreach (var s in d.Sprites) if (s != null && (!s.IsSpecialType || s.SSpriteType == UndertaleSprite.SpriteType.Normal)) for (int k = 0; k < s.Textures.Count; k++) if (s.Textures[k]?.Texture is { TexturePage: not null } t && gorulen.Add(t)) l.Add((s.Name.Content + (s.Textures.Count > 1 ? "#" + k : ""), t)); foreach (var g in d.Backgrounds) if (g?.Texture is { TexturePage: not null } t && gorulen.Add(t)) l.Add((g.Name.Content, t));
        foreach (var (ad, i) in l.Where(x => _b.Resimler.Ilgili(x.ad, x.i.SourceWidth, x.i.SourceHeight)).OrderBy(x => d.EmbeddedTextures.IndexOf(x.i.TexturePage))) { _b.Iptal.ThrowIfCancellationRequested(); var y = _b.Resimler.Al(new Resim { Kimlik = onek + "doku|" + ad, Ad = ad, En = i.SourceWidth, Boy = i.SourceHeight, Piksel = () => doku.Oku(i) }); if (y != null && _b.Yaz && doku.Yaz(i, y)) _b.Say("görsel"); }
    }

    // ================= oyunun yanındaki dosyalar =================
    static readonly Regex Disarida = new(@"licen[sc]e|readme|changelog|third.?party|credits?\.txt|^options\.ini$|steam_|eossdk|\.log$|^gamecontrollerdb|^achievements?\.|^config\.", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static IEnumerable<string> MetinDosyalari(string kok) => Directory.EnumerateFiles(kok, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true }).Where(f => !f.Contains(Yedek.KlasorAdi) && MetinDosyasi.Uzantilar.IsMatch(f) && !Disarida.IsMatch(Path.GetFileName(f))).Order(StringComparer.OrdinalIgnoreCase);
    void Dosyalar()
    {
        var kok = _b.Oyun.Kok; if (_b.YalnizYaziTipi) { YaziTipiDosyalari(kok); return; } var hep = MetinDosyalari(kok).Where(f => _b.Yamali || !_b.BizimEk(f)).ToList(); var kardes = Dil.Kardesler(hep.Select(Path.GetFileName)); var uzanti = _adlar.Select(a => Path.GetExtension(a).ToLowerInvariant()).ToHashSet();
        foreach (var f in hep)
        {
            _b.Iptal.ThrowIfCancellationRequested(); var ad = Path.GetFileName(f); if (new FileInfo(f).Length is < 8 or > 40 << 20) continue; var g = Path.GetRelativePath(kok, f).Replace('\\', '/');
            // oyun bu dosyanın adını ya da türünü anıyorsa okur; anmıyorsa dokunulmaz
            if (_adlar.Count > 0 && !_adlar.Any(a => a.Contains(Path.GetFileNameWithoutExtension(ad), StringComparison.OrdinalIgnoreCase)) && !uzanti.Contains(Path.GetExtension(ad).ToLowerInvariant())) continue; byte[] v; try { v = _b.Oku(f); } catch (IOException) { continue; }
            var sifre = GmSifre.Tani(f, v, _b.Oyun); var icerik = sifre?.Coz(v) ?? v;
            var md = new MetinDosyasi { Dosya = g, Kardes = kardes, Al = m => { if (m.Yer.Length == 0) m.Yer = g; if (_b.Yamali) return _b.Al(m); var ham = m.Kaynak; var bc = GmBicim.Kur(_dosyaKisit, _satirHarf, ham); m.Kaynak = bc.Ac(ham); var t = _b.Al(m); return t == null ? null : bc.Kapat(Sade(t, ham), ham); } }; var y = md.Gez(icerik);
            if (y != null && _b.Yaz) { var yeni = Gecici(ad); File.WriteAllBytes(yeni, sifre?.Kapat(y) ?? y); _hazir.Add((f, yeni, "metin")); }
        }
        YaziTipiDosyalari(kok);
    }
    void YaziTipiDosyalari(string kok)
    {
        if (!_b.YaziTipleri || !_b.Yaz && !_b.YalnizYaziTipi) return;
        foreach (var f in Directory.EnumerateFiles(kok, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 6, IgnoreInaccessible = true }).Where(f => Regex.IsMatch(f, @"\.(?:ttf|otf)$", RegexOptions.IgnoreCase) && !f.Contains(Yedek.KlasorAdi)).ToList()) try { if (Ttf.Turkcelestir(_b.Oku(f), out var rapor) is { } y && _b.Yaz) { var g = Gecici("font"); File.WriteAllBytes(g, y); _hazir.Add((f, g, "yazıtipi")); _b.Say("yazı tipi"); _b.G?.Ayrinti($"{Path.GetFileName(f)}: {rapor}"); } } catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException) { _b.G?.Ayrinti($"{Path.GetFileName(f)}: yazı tipi okunamadı ({e.Message})"); }
    }

    // ================= denetim =================
    /// <summary>Yamalı oyunda yazılan her metin yerinde mi: kod çözülmeden, metin tablosundaki kullanılan metinlere bakılır.</summary>
    void Denetle(UndertaleData d)
    {
        var var_ = new HashSet<string>(StringComparer.Ordinal); if (d.Code != null) foreach (var c in d.Code) if (c != null && c.ParentEntry == null) foreach (var k in c.Instructions) if (k.Type1 == UndertaleInstruction.DataType.String && k.ValueString?.Resource?.Content is { } s) var_.Add(s); foreach (var s in d.Strings) if (s?.Content is { Length: > 1 } t && t.Any(c => c > 127)) var_.Add(t);
        if (_b.Ham == null) return; foreach (var s in var_) _b.Ham.Add(s); foreach (var (h, ham) in _yazilan) if (var_.Contains(ham)) _b.Ham.Add(h);
    }
}

/// <summary>data.win dosyasının tamamını açmadan yapılan hızlı bakışlar.</summary>
static class GmDosya
{
    public static bool FormMu(string f) { try { using var s = File.OpenRead(f); var b = new byte[12]; return s.ReadAtLeast(b, 12, false) == 12 && Encoding.ASCII.GetString(b, 0, 4) == "FORM"; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } }
    /// <summary>STRG bölümündeki bütün metinler.</summary>
    public static IEnumerable<string> Metinler(string f)
    {
        using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16); using var r = new BinaryReader(s); if (s.Length < 16) yield break; s.Position = 8;
        while (s.Position + 8 <= s.Length)
        {
            var ad = Encoding.ASCII.GetString(r.ReadBytes(4)); uint boy = r.ReadUInt32(); long bas = s.Position; if (ad != "STRG") { s.Position = bas + boy; continue; } var v = r.ReadBytes((int)Math.Min(boy, s.Length - bas)); int n = BitConverter.ToInt32(v, 0);
            for (int i = 0; i < n && 4 + i * 4 + 4 <= v.Length; i++) { long p = BitConverter.ToUInt32(v, 4 + i * 4) - bas; if (p < 0 || p + 4 > v.Length) continue; int u = BitConverter.ToInt32(v, (int)p); if (u < 0 || p + 4 + u > v.Length) continue; yield return Encoding.UTF8.GetString(v, (int)p + 4, u); } yield break;
        }
    }
}
