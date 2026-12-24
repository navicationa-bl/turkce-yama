using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;
using TurkceYama.YaziTipi;

namespace TurkceYama.Motorlar;

/// <summary>
/// LÖVE (Lua) oyunları: Balatro ve benzerleri. Oyun kodu exe'ye gömülü zip'te, .love dosyasında ya da açık klasörde durur.
/// Dil dosyası varsa İngilizcesi baştan sona çevrilir; koddaki metinler kullanıldıkları yere bakılarak seçilir.
/// </summary>
public sealed class Love : Motor
{
    public override string Ad => "LÖVE";
    public override int Tani(Oyun o)
    {
        if (o.Var("main.lua") && (o.Var("conf.lua") || o.Var("love.dll"))) return 90;
        if (Arsiv(o) != null) return 95;
        return 0;
    }
    static string Arsiv(Oyun o)
    {
        try
        {
            var l = Directory.GetFiles(o.Kok, "*.love").FirstOrDefault(); if (l != null) return l;
            if (!o.Var("love.dll") && !o.Var("lua51.dll")) return null;
            foreach (var e in o.Exeler) if (ZipPaket.ZipMi(e)) { using var z = new ZipPaket(e, e); if (z.Var("main.lua")) return e; }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException) { }
        return null;
    }

    static Paket Ac(Baglam b)
    {
        var a = Arsiv(b.Oyun); return a == null ? new KlasorPaket(b, b.Oyun.Kok) : new ZipPaket(a, b.Asil(a));
    }

    static readonly Regex DilKlasoru = new(@"(?:^|/)(?:locali[sz]ations?|locales?|langs?|languages?|i18n|l10n|translations?|strings|text)/", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex IngilizceAd = new(@"(?:^|[/_.\-])(?:en|eng|english|en[-_](?:us|gb|uk))(?:[/_.\-]|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex BaskaDil = new(@"(?:^|[/_.\-])(?:de|fr|es|it|pt|ru|ja|jp|ko|kr|zh|cn|tw|pl|nl|id|tr|uk|cs|sv|german|french|spanish|italian|portuguese|russian|japanese|korean|chinese|polish|dutch|turkish)(?:[-_][a-z0-9]{2,4})?(?:[/_.\-]|$)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public override string ResmiTurkce(Oyun o)
    {
        var a = Arsiv(o); IEnumerable<string> l; ZipPaket z = null; if (a != null) { z = new ZipPaket(a, a); l = z.Adlar; } else l = Directory.EnumerateFiles(o.Kok, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(o.Kok, f).Replace('\\', '/'));
        using (z) return l.FirstOrDefault(x => DilKlasoru.IsMatch(x) && Regex.IsMatch(Path.GetFileNameWithoutExtension(x), @"^(?:tr|tur|turkish|tr[-_]tr)$", RegexOptions.IgnoreCase));
    }

    public override void Gez(Baglam b)
    {
        using var p = Ac(b);
        var lua = p.Adlar.Where(x => x.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)).ToList();
        var dil = lua.Where(x => DilKlasoru.IsMatch(x) && IngilizceAd.IsMatch(x)).ToList();
        var digerDil = lua.Where(x => DilKlasoru.IsMatch(x) && !dil.Contains(x) && BaskaDil.IsMatch(Path.GetFileName(x))).ToHashSet();
        var kaynak = new Dictionary<string, Lua>(); var anahtar = new HashSet<string>(StringComparer.Ordinal);
        foreach (var ad in lua)
        {
            b.Iptal.ThrowIfCancellationRequested(); if (digerDil.Contains(ad)) continue;
            var ham = p.Oku(ad); if (ham.Length > 4 && ham[0] == 0x1B) { b.Say("derlenmiş lua"); continue; }     // bayt kodu: metin düzeyinde değiştirilemez
            Lua l; try { l = new Lua(Encoding.UTF8.GetString(ham)); } catch (Exception e) when (e is ArgumentException or FormatException or IndexOutOfRangeException) { b.G?.Ayrinti($"{ad} okunamadı: {e.Message}"); continue; }
            kaynak[ad] = l;
            // karşılaştırılan ve anahtar olan metinler: başka yerde ekrana yazılsa bile değiştirilirse oyun mantığı bozulur
            for (int i = 0; i < l.L.Count; i++) if (l.L[i].Tur == Lua.J.Metin && l.L[i].Deger.Length > 0 && !dil.Contains(ad) && l.YerBul(i, i + 1).Anahtar) anahtar.Add(l.L[i].Deger);
        }
        foreach (var ad in dil.Where(kaynak.ContainsKey)) DilDosyasi(b, ad, kaynak[ad]);
        foreach (var (ad, l) in kaynak) if (!dil.Contains(ad) && ad != "conf.lua") Kod(b, ad, l, anahtar, dil.Count > 0);
        if (b.Yaz) foreach (var (ad, l) in kaynak) if (l.Degisti) p.Koy(ad, new UTF8Encoding(false).GetBytes(l.Sonuc()), "metin");
        YaziTipleri(b, p); Resimleri(b, p, x => !DilKlasoru.IsMatch(x) || !BaskaDil.IsMatch(x));
        if (b.Yaz) p.Kaydet(b);
        if (dil.Count > 0) b.Notlar.Add("Oyunun dili İngilizce seçili olmalı; Türkçe onun yerinde görünür.");
    }

    // ---------------- dil dosyası ----------------
    static void DilDosyasi(Baglam b, string dosya, Lua l)
    {
        for (int i = 0; i < l.L.Count; i++) if (l.TabloMu(i)) { Tablo(b, dosya, l, i, "", l.Kaynak.Contains("{C:") || l.Kaynak.Contains("{V:")); return; }
    }
    static void Tablo(Baglam b, string dosya, Lua l, int t, string yol, bool susl)
    {
        var o = l.Ogeler(t).ToList(); var satir = o.Where(x => x.ad == null && x.son == x.bas + 1 && l.L[x.bas].Tur == Lua.J.Metin).ToList();
        // satır dizisi: {"Start run with", "no Face Cards", "in your deck"}
        if (satir.Count >= 2 && satir.Count == o.Count)
        {
            var s = satir.Select(x => l.L[x.bas].Deger).ToList();
            if (SatirDizisi.Akan(s))
            {
                int gen = Math.Max(20, (int)Math.Ceiling(SatirDizisi.Genislik(s) * 1.12));
                var m = new Metin { Kimlik = $"{dosya}|{yol}", Kaynak = SatirDizisi.Birlestir(s, susl), Tur = Tur(yol), Anahtar = Kisa(yol), Yer = dosya + ":" + Bas(yol), Not = Onek(s[0]), Sarili = true, SatirGenisligi = gen, SatirSayisi = s.Count + 1 };
                if (Suzgec.Metin(string.Join(" ", s), true) && b.Al(m) is string tr) l.Degistir(satir[0].bas, satir[^1].son, string.Join(", ", SatirDizisi.Bol(tr, 0, susl).Select(Lua.Yazi)));
                return;
            }
        }
        if (b.Yamali && b.Ham != null && satir.Count >= 2) b.Ham.Add(string.Join(" ", satir.Select(x => l.L[x.bas].Deger)));       // denetim: yeniden bölünen satırlar bütün hâlinde aranır
        int n = 0;
        foreach (var (bas, son, ad) in o)
        {
            var y = yol + "/" + (ad ?? (++n).ToString());
            if (son == bas + 1 && l.L[bas].Tur == Lua.J.Metin)
            {
                var s = l.L[bas].Deger; if (!Suzgec.Metin(s, true)) continue;
                var ham = susl ? SatirDizisi.SuslKapat(s) : s;
                if (b.Al(new Metin { Kimlik = $"{dosya}|{y}", Kaynak = ham, Tur = Tur(y), Anahtar = Kisa(y), Yer = dosya + ":" + Bas(y), Not = Onek(s) }) is string tr) l.Degistir(bas, son, Lua.Yazi(tr));
            }
            else if (l.TabloMu(bas)) Tablo(b, dosya, l, bas, y, susl);
        }
    }
    /// <summary>Boşluk ve küçük harfle başlayan metnin önüne oyun bir sayı ya da ad koyar; çevirmen bunu bilmeli.</summary>
    static string Onek(string s) => s.Length > 2 && s[0] == ' ' && char.IsLower(s[1]) ? Yonerge.OnekNotu : null;
    static string Bas(string yol) { var p = yol.Split('/', StringSplitOptions.RemoveEmptyEntries); return string.Join("/", p.Take(Math.Min(2, Math.Max(1, p.Length - 1)))); }
    static string Kisa(string yol) { var p = yol.Split('/', StringSplitOptions.RemoveEmptyEntries); return string.Join("/", p.Skip(Math.Max(0, p.Length - 3))); }
    static MetinTuru Tur(string yol)
    {
        var s = yol.ToLowerInvariant();
        if (Regex.IsMatch(s, "tutorial|hint|tip")) return MetinTuru.Egitim;
        if (Regex.IsMatch(s, "quip|dialog|speech|conversation|say|talk")) return MetinTuru.Diyalog;
        if (Regex.IsMatch(s, @"/name(?:/\d+)?$")) return MetinTuru.Ad;
        if (Regex.IsMatch(s, @"/(?:text|desc|description|info)(?:/\d+)?$")) return MetinTuru.Aciklama;
        return MetinTuru.Arayuz;
    }

    // ---------------- kod ----------------
    static readonly Regex EkranAlani = new(@"^(?:text|txt|title|label|labels|caption|header|heading|subtitle|subtext|description|desc|tooltip|hint|message|msg|button|button_?text|dialog(?:ue)?|lines?|speech|quote|question|answers?|options|choices|prompt|info|help(?:_?text)?|tutorial|display_?name|full_?name|info_?text|warning|notification|quips?|string|content|credits?)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex EkranIslevi = new(@"(?:^|[.:])(?:print|printf|newText|setf?|addf?|DynaText|say|speak|talk|write|(?:show|draw|add|set|create|new|display|queue|push)\w*(?:Text|Message|Dialog(?:ue)?|Label|Button|Tooltip|Title|Notification|Toast|Popup|Hint|Prompt|Toggle|Slider|Option|Alert)\w*|\w*_?(?:message|dialog(?:ue)?|alert|toast|notify|notification))$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex IcIslev = new(@"^(?:require|print|error|assert|dofile|loadstring|load|type|tostring|tonumber|setmetatable|rawget|rawset|os\..*|io\..*|debug\..*|ffi\..*)$|(?:^|[.:])(?:newImage|newImageData|newSource|newFont|newImageFont|newShader|newQuad|newSpriteBatch|newCanvas|newVideo|getInfo|read|write|append|lines|load|getDirectoryItems|setIdentity|createDirectory|remove|isDown|find|match|gmatch|gsub|sub|format|rep|byte|char|play|play_sound|send|connect|setRequirePath|getOS|setFilter|setBlendMode|log|trace|warn|info|debug|setCursor|getSystemCursor|boot_timer)$", RegexOptions.Compiled);

    static void Kod(Baglam b, string dosya, Lua l, HashSet<string> anahtar, bool dilVar)
    {
        foreach (var (bas, son, parca) in l.Ifadeler())
        {
            var metin = parca.Where(x => x.metin != null).Select(x => x.metin).ToList(); var hep = string.Join(" ", metin); if (!Suzgec.Metin(hep) || Regex.IsMatch(hep, @"^\s*[\w.:]+\([^()]*\)\s*$")) continue;
            var y = l.YerBul(bas, son); if (y.Anahtar) continue; if (y.Alan is "button" or "func" or "id" or "key" or "type" or "ref_value" or "object" && !hep.Any(c => char.IsUpper(c) || c == ' ')) continue;       // button = "options": düğmenin çağırdığı işlevin adı
            bool alan = y.Alan != null && EkranAlani.IsMatch(y.Alan) || y.Alan == null && y.Tablo >= 0 && y.UstAlan != null && EkranAlani.IsMatch(y.UstAlan) || y.Atama != null && EkranAlani.IsMatch(y.Atama);
            bool ic = y.Islev != null && IcIslev.IsMatch(y.Islev) && !Regex.IsMatch(y.Islev, @"graphics\.printf?$"); bool islev = !ic && y.Islev != null && EkranIslevi.IsMatch(y.Islev);
            if (y.Islev == "string.format" || y.Islev?.EndsWith(":format") == true) ic = false;
            if (ic) continue;
            if (!alan && !islev && !Suzgec.Cumle(hep, dilVar ? 4 : 3)) continue;                       // yeri bilinmiyor: yalnız gerçek cümleler
            if (metin.Any(anahtar.Contains)) { b.Say("anahtar olduğu için dokunulmayan"); continue; }  // aynı söz başka yerde karşılaştırılıyor: değişirse oyun mantığı bozulur
            if (parca.Count == 1)
            {
                if (b.Al(new Metin { Kimlik = $"{dosya}|{l.L[bas].Bas}", Kaynak = metin[0], Tur = metin[0].Length > 40 ? MetinTuru.Bilinmiyor : MetinTuru.Arayuz, Yer = dosya, Anahtar = y.Alan ?? y.Atama }) is string tr) l.Degistir(bas, son, Lua.Yazi(tr));
                continue;
            }
            // "Press " .. key .. " to jump" → tek cümle: Press {key} to jump
            var ad = new Dictionary<string, (int b, int s)>(); var sb = new StringBuilder();
            foreach (var (pb, ps, m) in parca) { if (m != null) { sb.Append(m); continue; } var a = Regex.Matches(l.Kod(pb, ps), @"[A-Za-z_]\w*").Select(x => x.Value).LastOrDefault(x => x is not ("tostring" or "localize" or "math" or "floor" or "text" or "string" or "or" or "and" or "nil")) ?? "deger"; var tek = a; for (int k = 2; ad.ContainsKey(tek); k++) tek = a + k; ad[tek] = (pb, ps); sb.Append('{').Append(tek).Append('}'); }
            if (b.Al(new Metin { Kimlik = $"{dosya}|{l.L[bas].Bas}", Kaynak = sb.ToString(), Tur = MetinTuru.Bilinmiyor, Yer = dosya, Anahtar = y.Alan ?? y.Atama, Birlesik = true }) is not string c) continue;
            var yeni = new List<string>(); int sn = 0;
            foreach (Match m in Regex.Matches(c, @"\{([A-Za-z_]\w*)\}")) { if (!ad.TryGetValue(m.Groups[1].Value, out var v)) continue; if (m.Index > sn) yeni.Add(Lua.Yazi(c[sn..m.Index])); yeni.Add(l.Kod(v.b, v.s)); sn = m.Index + m.Length; }
            if (sn < c.Length) yeni.Add(Lua.Yazi(c[sn..])); if (yeni.Count > 0) l.Degistir(bas, son, string.Join(" .. ", yeni));
        }
    }

    // ---------------- ortak: yazı tipi ve resimler ----------------
    internal static void YaziTipleri(Baglam b, Paket p)
    {
        if (!b.YaziTipleri) return;
        foreach (var ad in p.Adlar.Where(x => Regex.IsMatch(x, @"\.(?:ttf|otf)$", RegexOptions.IgnoreCase)).ToList())
        {
            b.Iptal.ThrowIfCancellationRequested();
            try { var v = p.Oku(ad); var y = Ttf.Turkcelestir(v, out var rapor); if (y != null) { b.Say("yazı tipi"); b.G?.Ayrinti($"{ad}: {rapor}"); if (b.Yaz) p.Koy(ad, y, "yazıtipi"); } }
            catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException) { b.G?.Ayrinti($"{ad}: yazı tipi okunamadı ({e.Message})"); }
        }
    }
    internal static void Resimleri(Baglam b, Paket p, Func<string, bool> suzgec = null)
    {
        if (b.Resimler == null) return;
        foreach (var ad in p.Adlar.Where(x => Regex.IsMatch(x, @"\.(?:png|jpe?g|webp|bmp)$", RegexOptions.IgnoreCase) && (suzgec == null || suzgec(x))).ToList())
        {
            b.Iptal.ThrowIfCancellationRequested(); var v = p.Oku(ad); if (Gorsel.ResimDosyasi.Olcu(v) is not (int en, int boy) || !b.Resimler.Ilgili(ad, en, boy)) continue;
            var y = b.Resimler.Al(new Resim { Kimlik = ad, Ad = Path.GetFileNameWithoutExtension(ad), En = en, Boy = boy, Piksel = () => Gorsel.ResimDosyasi.Coz(v) });
            if (y != null && b.Yaz) p.Koy(ad, Gorsel.ResimDosyasi.Kodla(y, en, boy, Path.GetExtension(ad)), "görsel");
        }
    }
}
