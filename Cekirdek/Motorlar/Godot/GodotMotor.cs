using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;
using TurkceYama.YaziTipi;

namespace TurkceYama.Motorlar.Godot;

/// <summary>
/// Godot 3 ve 4 oyunları. Paketin içindeki çeviri tabloları, sahneler, kaynaklar, betikler (.gd/.gdc), metin dosyaları ve yazı tipleri yamalanır.
/// Godot, etiket ve düğme yazılarını ekrana çizerken çeviri tablosundan geçirir: anahtar ya da karşılaştırılan metinler olduğu yerde İngilizce kalır,
/// pakete eklenen tablo yalnız ekrandaki görüntüsünü Türkçeleştirir. Paket kopyalanmaz, yerinde değişir.
/// </summary>
public sealed class GodotMotor : Motor
{
    public override string Ad => "Godot"; const string TabloYolu = "res://ty_turkce";
    static List<string> Paketler(Oyun o)
    {
        var l = new List<string>(); try { l.AddRange(Directory.GetFiles(o.Kok, "*.pck").Where(GodotPck.Var).OrderByDescending(f => new FileInfo(f).Length)); l.AddRange(o.Exeler.Where(f => GodotPck.Var(f))); foreach (var d in Directory.GetDirectories(o.Kok)) if (l.Count == 0) l.AddRange(Directory.GetFiles(d, "*.pck").Where(GodotPck.Var)); } catch (IOException) { } return l;
    }
    static string Paket(Oyun o) => Paketler(o).FirstOrDefault();
    public override int Tani(Oyun o) => Paket(o) != null ? 95 : 0;

    public override string ResmiTurkce(Oyun o)
    {
        if (Paket(o) is not { } y) return null; using var p = new GodotPck(new Yedek(o.Kok).AsilAc(y)); if (p.DizinSifreli) return null;
        foreach (var g in p.Dosyalar) { var k = GodotPck.Kisa(g.Yol); if (Regex.IsMatch(k, @"\.(?:translation|po|mo)$") && (Dil.Dosyadan(k[..k.LastIndexOf('.')]) == "tr" || Regex.IsMatch(k, @"(?:^|[/._-])tr(?:_TR)?\.(?:translation|po|mo)$", RegexOptions.IgnoreCase))) return k; }
        return null;
    }

    // ================= gezinti =================
    Baglam _b; GodotPck _p; bool _g4; readonly Dictionary<string, string> _tablo = new(StringComparer.Ordinal), _yazilan = new(StringComparer.Ordinal); HashSet<string> _anahtar, _cevrili; string _paketYolu;
    /// <summary>Dönüştürülmüş dosyaların projedeki asıl adları: ".godot/exported/…-Menu.scn" → "scenes/Menu.tscn".</summary>
    readonly Dictionary<string, string> _asil = new(StringComparer.Ordinal); string Asil(GodotPck.Girdi g) { var k = GodotPck.Kisa(g.Yol); return _asil.GetValueOrDefault(k, k); }
    void AsilAdlar() { _asil.Clear(); foreach (var g in _p.Dosyalar) { var k = GodotPck.Kisa(g.Yol); if (g.Sifreli || g.Boy > 1 << 16 || !(k.EndsWith(".remap") || k.EndsWith(".import"))) continue; var ad = k[..k.LastIndexOf('.')]; foreach (Match m in Regex.Matches(Encoding.UTF8.GetString(Oku(g)), @"^path(?:\.\w+)?=""res://([^""]+)""", RegexOptions.Multiline)) _asil[m.Groups[1].Value] = ad; } }
    static readonly Regex Atla = new(@"^addons/(?:gut|gdUnit\w*|godot-git\w*|WAT|AsepriteWizard|.*?/(?:editor|test|tests|examples?|demo|l10n|i18n|locales?|translations?|docs?)/)|^\.godot/(?:editor|imported/.*\.md5)|(?:^|/)tests?/", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public override void Gez(Baglam b)
    {
        _b = b; _tablo.Clear(); if (!b.Yamali) _yazilan.Clear(); _anahtar = new(StringComparer.Ordinal); _cevrili = new(StringComparer.Ordinal); _paketYolu = Paket(b.Oyun) ?? throw new FileNotFoundException("Godot paketi bulunamadı"); using var p = _p = new GodotPck(b.AsilAc(_paketYolu)); _g4 = p.Godot4;
        if (p.DizinSifreli) throw new NotSupportedException("Oyunun paketi şifreli; içindeki metinler okunamıyor."); b.G?.Ayrinti($"Godot {p.Ana}.{p.Alt}.{p.YamaNo}, {p.Dosyalar.Count:N0} dosya{(p.Gomulu ? " (exe'ye gömülü)" : "")}"); AsilAdlar(); var l = p.Dosyalar.Where(g => !g.Sifreli && g.Boy > 0 && !Atla.IsMatch(GodotPck.Kisa(g.Yol)) && !Atla.IsMatch(Asil(g))).ToList(); int sifreli = p.Dosyalar.Count(g => g.Sifreli); if (sifreli > 0) b.G?.Uyar($"{sifreli} dosya şifreli, okunamadı.");
        if (b.Yamali) { Denetle(l); return; } Ceviriler(l); Betikler(l); Kaynaklar(l); Yaz(); Dosyalar(l); if (b.YaziTipleri) Fontlar(l); if (b.Resimler != null) new GodotDoku(b, p).Gez(l); if (!b.Yaz) return;
        if (_tablo.Count > 0) TabloEkle(); if (p.Degisen == 0) return; var (parca, ek) = p.Hazirla(); p.Dispose(); b.KoyYerinde(_paketYolu, parca, ek, "metin");
    }
    byte[] Oku(GodotPck.Girdi g) => _p.Oku(g);

    // ================= çeviri tabloları =================
    void Ceviriler(List<GodotPck.Girdi> l)
    {
        int once = _cevrili.Count; foreach (var g in l)
        {
            var k = GodotPck.Kisa(g.Yol); if (!k.EndsWith(".translation")) continue; _b.Iptal.ThrowIfCancellationRequested(); GodotKaynak r; try { r = new GodotKaynak(Oku(g)); } catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException) { _b.G?.Ayrinti($"{k}: {e.Message}"); continue; }
            var tk = r.Ic.LastOrDefault(); if (tk == null) continue; var dil = (tk.Al("locale") as GodotKaynak.Deger)?.Yazi ?? "en"; if (!Dil.Ingilizce(dil.Replace('_', '-'))) continue; var yer = Path.GetFileName(k).Split('.')[0];
            if (r.Ceviriler() is { } t)
            {
                foreach (var (no, s) in t.Ileti) { if (!Suzgec.Metin(s, true)) continue; var m = new Metin { Kimlik = $"{k}|{no}", Kaynak = s, Yer = "dil:" + yer, Tur = s.Length > 60 ? MetinTuru.Bilinmiyor : MetinTuru.Arayuz }; _ozetli.Add((t, no, m)); } _tablolar.Add((g, r, t));
            }
            else if (tk.Al("messages") is List<(object, object)> sz) { foreach (var (a, d) in sz) if (a is GodotKaynak.Deger ad && d is GodotKaynak.Deger dg) Ileti(ad.Yazi, dg); _duz.Add((g, r)); }
            else if (tk.Al("messages") is List<object> dz) { for (int i = 0; i + 1 < dz.Count; i += 2) if (dz[i] is GodotKaynak.Deger ad && dz[i + 1] is GodotKaynak.Deger dg) Ileti(ad.Yazi, dg); _duz.Add((g, r)); }
            void Ileti(string anahtar, GodotKaynak.Deger d) { if (d.Yazi.Length > 0) _cevrili.Add(anahtar); if (!Suzgec.Metin(d.Yazi, true)) return; if (_b.Al(new Metin { Kimlik = $"{k}|{anahtar}", Kaynak = d.Yazi, Anahtar = anahtar, Yer = "dil:" + yer + ":" + Bolum(anahtar), Tur = Alan.Tur(anahtar, d.Yazi) }) is string y && _b.Yaz) { r.Yaz(d, y); _yazilan[y] = y; } }
        }
        foreach (var g in l.Where(g => Regex.IsMatch(g.Yol, @"\.(?:po|mo)$") && Dil.Ingilizce(PoDili(g)))) { var v = Oku(g); var md = new MetinDosyasi { Dosya = GodotPck.Kisa(g.Yol), DilMi = true, Al = m => { if (m.Anahtar != null) _cevrili.Add(m.Anahtar); return _b.Al(m); } }; foreach (Match m in Regex.Matches(Encoding.UTF8.GetString(v), "(?:^|\n)msgid ((?:\"(?:[^\"\\\\]|\\\\.)*\"\\s*)+)")) _cevrili.Add(PoAc(m.Groups[1].Value)); var y = md.Gez(v); if (y != null && _b.Yaz) _p.Koy(g.Yol, y); _enPo = true; }
        if (_cevrili.Count > once || _tablolar.Count > 0 || _enPo) _b.Notlar.Add("Oyunun dili İngilizce seçili olmalı; Türkçe onun yerinde görünür.");
    }
    bool _enPo; readonly List<(GodotPck.Girdi g, GodotKaynak r, GodotKaynak.CeviriTablosu t)> _tablolar = new(); readonly List<(GodotPck.Girdi g, GodotKaynak r)> _duz = new(); readonly List<(GodotKaynak.CeviriTablosu t, int no, Metin m)> _ozetli = new();
    string PoDili(GodotPck.Girdi g) { var s = Encoding.UTF8.GetString(_p.OkuBas(g, 4096)); var m = Regex.Match(s, @"""Language:\s*([A-Za-z_\-]+)"); return m.Success ? m.Groups[1].Value.Replace('_', '-') : Path.GetFileNameWithoutExtension(g.Yol); }
    static string PoAc(string s) => string.Concat(Regex.Matches(s, "\"((?:[^\"\\\\]|\\\\.)*)\"").Select(m => Regex.Unescape(m.Groups[1].Value.Replace("\\'", "'"))));
    static string Bolum(string a) { int i = a.IndexOfAny(new[] { '.', '/', '_', ':' }); return i is > 1 and < 30 ? a[..i] : ""; }
    /// <summary>Özetli tablolarda anahtarlar yazılmaz; oyunun sahne ve betiklerinde geçen adlar denenerek bulunur, çeviriciye bağlam olur.</summary>
    void OzetliTablolar()
    {
        if (_tablolar.Count == 0) return; var ad = new Dictionary<(GodotKaynak.CeviriTablosu, int), string>(); foreach (var (_, _, t) in _tablolar) foreach (var a in _anahtarAday) { int no = t.Ara(a); if (no >= 0) { ad.TryAdd((t, no), a); _cevrili.Add(a); } }
        foreach (var (t, no, m) in _ozetli) { if (ad.TryGetValue((t, no), out var a)) { m.Anahtar = a; m.Yer += ":" + Bolum(a); if (m.Tur == MetinTuru.Bilinmiyor || m.Tur == MetinTuru.Arayuz) m.Tur = Alan.Tur(a, m.Kaynak); } if (_b.Al(m) is string y && _b.Yaz) { t.Degistir(no, y); _yazilan[y] = y; } }
        if (_b.Yaz) foreach (var (g, r, t) in _tablolar) { t.Uygula(); if (r.Degisti) _p.Koy(g.Yol, r.Sonuc()); }
    }
    readonly HashSet<string> _anahtarAday = new(StringComparer.Ordinal);

    // ================= betikler =================
    readonly List<(GodotPck.Girdi g, GodotBetik b)> _betik = new();
    void Betikler(List<GodotPck.Girdi> l)
    {
        _betik.Clear(); int kotu = 0, atl = 0; var lb = l.Where(g => Regex.IsMatch(g.Yol, @"\.(?:gd|gdc)$")).ToList(); string neden = null;
        foreach (var g in lb) { _b.Iptal.ThrowIfCancellationRequested(); try { var b = new GodotBetik(Oku(g)); atl += b.Atlanan; _anahtar.UnionWith(b.Anahtarlar); foreach (var j in b.L) if (j.T == GodotBetik.J.Metin) _anahtarAday.Add(j.S); if (b.Yazilar.Count + b.Zincirler.Count > 0) _betik.Add((g, b)); } catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException or ZstdSharp.ZstdException) { kotu++; neden ??= $"{g.Yol}: {e.Message}"; } }
        if (lb.Count > 0) _b.G?.Ayrinti($"{lb.Count} betik okundu{(kotu > 0 ? $", {kotu} okunamadı ({neden})" : "")}{(atl > 0 ? $", {atl} satır çözülemedi" : "")}");
    }

    // ================= sahneler ve kaynaklar =================
    /// <summary>Sahnedeki ya da kaynaktaki bir metin özelliği.</summary>
    sealed class Ozellik { public string Dosya, Kimlik, Alan, Ad, Dugum, Yer, Konusan, Metin; public bool Kesin, Tablo; public Action<string> Yaz; public object Sahip; }
    readonly List<Ozellik> _oz = new(); static readonly HashSet<string> Gorunen = new("text bbcode_text hint_tooltip tooltip_text placeholder_text window_title dialog_text ok_button_text cancel_button_text".Split(' '), StringComparer.Ordinal), Yerlesik = new("name script resource_name resource_path unique_name_in_owner editor_description _editor_description_ _import_path animation autoplay current_animation default_animation action shortcut_context theme_type_variation bus groups locale font_name method signal track_name library __meta__ metadata animations tracks states transitions".Split(' '), StringComparer.Ordinal);
    static readonly Regex KontrolTuru = new(@"^(?:Label|Button|LinkButton|CheckBox|CheckButton|OptionButton|MenuButton|RichTextLabel|LineEdit|TextEdit|.*Dialog|Popup\w*|Window|TabContainer|TabBar|Tabs|ItemList|Tree|Label3D|FoldableContainer|ToolButton|ColorPickerButton|GraphNode)$", RegexOptions.Compiled);

    void Kaynaklar(List<GodotPck.Girdi> l)
    {
        _oz.Clear(); foreach (var g in l)
        {
            var k = GodotPck.Kisa(g.Yol); if (!Regex.IsMatch(k, @"\.(?:tscn|tres|scn|res|theme)$") || g.Boy > 64 << 20) continue; _b.Iptal.ThrowIfCancellationRequested(); int once = _oz.Count; var v = Oku(g); var ad = Asil(g);
            try { if (GodotKaynak.Mi(v)) Ikili(g, ad, new GodotKaynak(v)); else Yazili(g, ad, Encoding.UTF8.GetString(v)); } catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException or ZstdSharp.ZstdException or InvalidCastException) { _oz.RemoveRange(once, _oz.Count - once); _b.G?.Ayrinti($"{k}: okunamadı ({e.Message})"); }
        }
    }
    void Ekle(GodotPck.Girdi g, string dosya, string tur, string dugum, string ozellik, string anahtar, string metin, Action<string> yaz, object sahip, string kimlik, string konusan = null)
    {
        if (metin.Length < 2) return; _anahtarAday.Add(metin); var ad = anahtar ?? ozellik; bool kontrol = tur == null || KontrolTuru.IsMatch(tur), gorunen = anahtar == null && (Gorunen.Contains(ozellik) || ozellik == "title" && kontrol || Regex.IsMatch(ozellik, @"^(?:popup/)?item_\d+/text$|^tab_\d+/title$|/title$")) || ozellik.StartsWith("items[") && tur is "OptionButton" or "MenuButton" or "ItemList" or "PopupMenu";
        if (!gorunen && (Yerlesik.Contains(ozellik.Split('.', '[', '/')[0]) || anahtar == null && Yerlesik.Contains(ad.Split('/')[^1]))) return; if (!Suzgec.Metin(metin, gorunen)) return;
        // Godot 3'te zengin metin kutusu tablodan geçmez; Label3D ve oyunun kendi alanları da öyle
        bool tablo = gorunen && !(ozellik == "bbcode_text" || !_g4 && tur == "RichTextLabel"); _oz.Add(new Ozellik { Dosya = dosya, Kimlik = kimlik, Alan = (tur ?? "") + "." + Regex.Replace(ozellik, @"\[\d+\]|\d+", "") + (anahtar != null ? "?" + anahtar : ""), Ad = ad, Dugum = dugum, Metin = metin, Kesin = gorunen, Tablo = tablo, Yaz = yaz, Sahip = sahip, Yer = dosya, Konusan = konusan });
    }
    readonly Dictionary<object, (GodotPck.Girdi g, Func<byte[]> sonuc)> _sahip = new(ReferenceEqualityComparer.Instance);

    void Ikili(GodotPck.Girdi g, string k, GodotKaynak r)
    {
        _sahip[r] = (g, r.Sonuc); var kullanilan = new HashSet<GodotKaynak.Deger>(ReferenceEqualityComparer.Instance); foreach (var ic in r.Ic) if (ic.Tur == "PackedScene") foreach (var d in r.Sahne(ic))
                {
                    if (d.Ust >= 0 && d.Tur != null) _tur[(k, d.Yol)] = d.Tur; if (d.Yol.Contains('/') && _tur.GetValueOrDefault((k, d.Yol[..d.Yol.LastIndexOf('/')])) == "TabContainer") SekmeAdi(k, d.Ad); foreach (var (ad, dg) in d.Oz) Gezin(dg, d.Tur, d.Yol, ad, null);
                }
            else { var betik = (ic.Al("script") as GodotKaynak.Basvuru)?.Yol; foreach (var o in ic.Oz) Gezin(o.D, betik != null ? Path.GetFileNameWithoutExtension(betik) : ic.Tur, ic.Yol, o.Ad, null); }
        void Gezin(object d, string tur, string dugum, string oz, string anahtar)
        {
            switch (d)
            {
                case GodotKaynak.Deger { T: GodotKaynak.Tur.Metin } m: { if (!r.Degerler.Contains(m, ReferenceEqualityComparer.Instance as IEqualityComparer<GodotKaynak.Deger>) && false || !kullanilan.Add(m)) return; Ekle(g, k, tur, dugum, oz, anahtar, m.Yazi, s => r.Yaz(m, s), r, $"{k}|{dugum}|{oz}{(anahtar == null ? "" : "?" + anahtar)}|{m.Bas}"); return; }
                case List<(object, object)> s: { var sz = s.Where(x => x.Item1 is GodotKaynak.Deger && x.Item2 is GodotKaynak.Deger { T: GodotKaynak.Tur.Metin }).Select(x => (a: ((GodotKaynak.Deger)x.Item1).Yazi, m: ((GodotKaynak.Deger)x.Item2).Yazi)).ToList(); int once = _oz.Count; bool kod = KodSozlugu(sz); foreach (var (a, x) in s) { if (a is GodotKaynak.Deger ad) _anahtar.Add(ad.Yazi); if (kod && x is GodotKaynak.Deger) continue; Gezin(x, tur, dugum, oz, (a as GodotKaynak.Deger)?.Yazi ?? anahtar); } if (Kim(sz) is { } kim) for (int q = once; q < _oz.Count; q++) if (_oz[q].Metin != kim) _oz[q].Konusan ??= kim; return; } case List<object> l: for (int i = 0; i < l.Count; i++) Gezin(l[i], tur, dugum, oz + "[" + i + "]", anahtar); return;
            }
        }
    }
    /// <summary>{"type": "variable", "value": "Global"}: diyalog eklentilerinin çözümlenmiş kodu, metin değil.</summary>
    static bool KodSozlugu(List<(string a, string m)> s) => s.Any(x => x.a is "type" or "kind" && Regex.IsMatch(x.m, @"^(?:variable|function|operator|token|number|bool|boolean|comparison|assignment|array|dictionary|and_or|dot|comma|parens?_\w+|bracket\w*|brace\w*|string|identifier|expression|method|property|null_coalesce)$")) && s.Any(x => x.a is "value" or "function" or "name");
    static string Kim(List<(string a, string m)> s) => s.FirstOrDefault(x => Alan.KonusanMi(x.a) && x.m.Length is > 1 and < 40).m;
    readonly Dictionary<(string, string), string> _tur = new(); void SekmeAdi(string dosya, string ad) { ad = ad.Trim(); if (Suzgec.Metin(ad) || Suzgec.Ingilizce(ad)) _oz.Add(new Ozellik { Dosya = dosya, Kimlik = "sekme|" + ad, Alan = "TabContainer.sekme", Ad = "tab", Dugum = ad, Metin = ad, Kesin = true, Tablo = true, Yer = dosya }); }

    static readonly Regex Baslik = new(@"^\[(\w+)((?:[^\]""]|""(?:[^""\\]|\\.)*"")*)\]\s*$", RegexOptions.Compiled), Oz_ = new(@"([\w/]+)\s*=\s*""((?:[^""\\]|\\.)*)""", RegexOptions.Compiled);
    void Yazili(GodotPck.Girdi g, string k, string s)
    {
        if (!s.StartsWith("[gd_") && !s.Contains("\n[")) return; var y = new YaziliKaynak(s); _sahip[y] = (g, () => Encoding.UTF8.GetBytes(y.E.Sonuc())); string bolum = "", tur = null, dugum = "", betik = null; int i = 0; var dis = new Dictionary<string, string>(); var tipler = new Dictionary<string, string>();
        while (i < s.Length)
        {
            int n = s.IndexOf('\n', i); if (n < 0) n = s.Length; if (s[i] == '[') { int son = i; bool t = false; for (; son < s.Length; son++) { if (s[son] == '"' && s[son - 1] != '\\') t = !t; if (s[son] == ']' && !t) break; } var bas = s[i..Math.Min(son + 1, s.Length)]; var oz = Oz_.Matches(bas).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.Ordinal); bolum = Regex.Match(bas, @"^\[(\w+)").Groups[1].Value;
                if (bolum == "ext_resource") { var id = Regex.Match(bas, @"\bid=""?([^""\s\]]+)").Groups[1].Value; dis[id] = oz.GetValueOrDefault("path"); } else if (bolum == "node") { tur = oz.GetValueOrDefault("type"); var ust = oz.GetValueOrDefault("parent"); dugum = (ust is null or "." ? "" : ust + "/") + oz.GetValueOrDefault("name"); if (tur != null) tipler[dugum] = tur; if (ust != null && tipler.GetValueOrDefault(ust == "." ? "" : ust) == "TabContainer") SekmeAdi(k, oz.GetValueOrDefault("name") ?? ""); if (ust == null) tipler[""] = tur; } else if (bolum is "sub_resource" or "gd_resource" or "resource") { if (bolum != "resource") tur = oz.GetValueOrDefault("type"); dugum = bolum; } betik = null; i = Math.Min(son + 1, s.Length); continue; }
            int e = s.IndexOf('=', i); if (e < 0 || e > n) { i = n + 1; continue; } var ad = s[i..e].Trim().Trim('"'); int p = e + 1; var gez = y.Deger(ref p); if (ad == "script" && Regex.Match(s[(e + 1)..Math.Min(p, s.Length)], @"ExtResource\(\s*""?([^""\s)]+)") is { Success: true } sm && dis.TryGetValue(sm.Groups[1].Value, out var bp) && bp != null) betik = Path.GetFileNameWithoutExtension(bp);
            if (bolum != "connection" && bolum != "ext_resource") foreach (var gr in gez.GroupBy(x => x.sozluk)) { var sz = gr.Key == 0 ? new() : gr.Where(x => x.anahtar != null).Select(x => (x.anahtar, x.metin)).ToList(); if (KodSozlugu(sz)) continue; var kim = Kim(sz); foreach (var (b, so, metin, an, sira, _) in gr) Ekle(g, k, betik ?? tur, dugum, ad + (sira >= 0 ? "[" + sira + "]" : ""), an, metin, t => y.E.Degistir(b, so, YaziliKaynak.Kac(t)), y, $"{k}|{dugum}|{ad}|{an}|{sira}", metin == kim ? null : kim); } foreach (var a in y.AnahtarlarAl()) _anahtar.Add(a); i = p; while (i < s.Length && s[i] is '\r' or '\n' or ' ' or '\t') i++;
        }
    }
    sealed class YaziliKaynak(string s)
    {
        public readonly Ekleme E = new(s); readonly List<string> _an = new(); public List<string> AnahtarlarAl() { var l = _an.ToList(); _an.Clear(); return l; } public static string Kac(string t) => "\"" + t.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        /// <summary>Değerin içindeki metinler: yeri, içeriği, sözlükteki anahtarı, dizideki sırası.</summary>
        public List<(int bas, int son, string metin, string anahtar, int sira, int sozluk)> Deger(ref int i)
        {
            var r = new List<(int, int, string, string, int, int)>(); int d = 0, sno = 0, say = 0; var sozluk = new Stack<int>(); string an = null; int sira = -1; var yigin = new Stack<(string an, int sira)>(); bool basladi = false; while (i < s.Length)
            {
                char c = s[i]; if (c == '\n' && d == 0 && basladi) break; if (!char.IsWhiteSpace(c)) basladi = true;
                if (c == '"') { int b = i++; var sb = new StringBuilder(); while (i < s.Length && s[i] != '"') { if (s[i] == '\\' && i + 1 < s.Length) { char x = s[i + 1]; i += 2; switch (x) { case 'n': sb.Append('\n'); break; case 't': sb.Append('\t'); break; case 'r': break; case 'u': if (i + 4 <= s.Length && int.TryParse(s.AsSpan(i, 4), System.Globalization.NumberStyles.HexNumber, null, out var u)) { sb.Append((char)u); i += 4; } break; default: sb.Append(x); break; } } else sb.Append(s[i++]); } i++; int k = i; while (k < s.Length && s[k] is ' ' or '\t') k++; var on = s[Math.Max(0, b - 24)..b]; bool ozel = b > 0 && s[b - 1] is '&' or '^' || Regex.IsMatch(on, @"(?:ExtResource|SubResource|NodePath|Resource|RID|Object)\(\s*$"); if (d > 0 && k < s.Length && s[k] == ':') { an = sb.ToString(); _an.Add(an); } else if (!ozel) r.Add((b, i, sb.ToString(), an, sira, sno)); else _an.Add(sb.ToString()); continue; }
                if (c is '(' or '[' or '{') { d++; yigin.Push((an, sira)); sozluk.Push(sno); if (c == '{') sno = ++say; sira = c == '{' ? -1 : 0; } else if (c is ')' or ']' or '}') { d--; if (yigin.Count > 0) { (an, sira) = yigin.Pop(); sno = sozluk.Pop(); } } else if (c == ',') { if (sira >= 0) sira++; } i++;
            }
            return r;
        }
    }

    // ================= karar ve yazma =================
    static bool InsanMi(string s) => Suzgec.Metin(s) && Suzgec.Ingilizce(s) && Regex.IsMatch(s, "[aeiouyAEIOUY]") && !Dil.Yabanci(s);
    void Yaz()
    {
        OzetliTablolar(); if (_b.Yaz) foreach (var (g, r) in _duz) if (r.Degisti) _p.Koy(g.Yol, r.Sonuc());
        // belirsiz alanlar: aynı alandaki değerlerin çoğu insan metniyse alan metin alanıdır
        var evet = new HashSet<string>(StringComparer.Ordinal); foreach (var gr in _oz.Where(o => !o.Kesin).GroupBy(o => o.Alan)) { var f = gr.Select(o => o.Metin).Distinct().ToList(); int cumle = f.Count(s => Suzgec.Cumle(s, 3)), insan = f.Count(InsanMi), anahtar = f.Count(_anahtar.Contains); var d = Alan.Bak(gr.First().Ad); bool zayif = GodotBetik.ZayifAd.IsMatch(gr.First().Ad); if (zayif ? cumle * 10 >= f.Count * 7 : d == Alan.Durum.Gorunur ? insan * 10 >= f.Count * 5 : d == Alan.Durum.Ic ? cumle * 10 >= f.Count * 7 : (cumle * 10 >= f.Count * 5 || insan * 10 >= f.Count * 9 && cumle > 0) && anahtar * 5 <= f.Count) evet.Add(gr.Key); }
        foreach (var o in _oz)
        {
            _b.Iptal.ThrowIfCancellationRequested(); var s = o.Metin; if (_cevrili.Contains(s) || !o.Kesin && !(evet.Contains(o.Alan) && InsanMi(s) || Suzgec.Cumle(s, 4) && !Dil.Yabanci(s)) || Dil.Yabanci(s)) continue; bool tablo = o.Tablo || _anahtar.Contains(s); if (tablo && !o.Tablo && !o.Kesin && !Suzgec.Cumle(s, 3)) continue;
            if (tablo) { TabloMetni(s, o.Ad, o.Yer, o.Dugum, o.Konusan); continue; } var m = new Metin { Kimlik = o.Kimlik, Kaynak = s, Anahtar = (o.Dugum?.Split('/')[^1] + "." + o.Ad).Trim('.'), Yer = o.Yer, Konusan = o.Konusan, Tur = Alan.Tur(o.Yer + "/" + o.Alan, s) }; if (_b.Al(m) is string y && _b.Yaz) { o.Yaz(y); _yazilan[y] = y; }
        }
        foreach (var (g, bt) in _betik)
        {
            var dosya = GodotPck.Kisa(g.Yol); var yer = Path.GetFileNameWithoutExtension(dosya); foreach (var q in bt.Yazilar.Cast<object>().Concat(bt.Zincirler).OrderBy(x => x is GodotBetik.Yazi a ? a.No : ((GodotBetik.Zincir)x).No))
            {
                if (q is GodotBetik.Zincir z) { ZincirYaz(bt, z, dosya, yer); continue; } var w = (GodotBetik.Yazi)q; var s = w.Metin; if (_cevrili.Contains(s) || s.Length < 2) continue; bool gor = w.K == GodotBetik.Karar.Gorunur; if (!(gor ? Suzgec.Metin(s, w.Ad is "text" or "tr") && InsanMi(s) : Suzgec.Cumle(s, 3)) || Dil.Yabanci(s)) continue;
                if ((w.Tr || _anahtar.Contains(s)) && !w.Bicim) { TabloMetni(s, w.Ad, dosya, w.Islev, w.Konusan); continue; } if (_anahtar.Contains(s)) continue;
                var m = new Metin { Kimlik = $"{dosya}|{w.No}", Kaynak = s, Anahtar = w.Ad ?? w.Islev, Yer = "betik:" + yer, Konusan = w.Konusan, Tur = Alan.Tur(yer + "/" + (w.Ad ?? w.Islev), s) }; if (_b.Al(m) is string y && _b.Yaz) { bt.Degistir(w.J, y); _yazilan[y] = y; }
            }
        }
        if (!_b.Yaz) return; foreach (var (g, bt) in _betik) if (bt.Degisti) _p.Koy(g.Yol, bt.Sonuc()); foreach (var (sahip, (g, sonuc)) in _sahip) if (sahip is GodotKaynak { Degisti: true } or YaziliKaynak { E.Var: true }) _p.Koy(g.Yol, sonuc()); _sahip.Clear();
    }
    void TabloMetni(string s, string ad, string yer, string dugum, string konusan) { if (_tablo.ContainsKey(s)) return; _tablo[s] = null; var m = new Metin { Kimlik = "tablo|" + s, Kaynak = s, Anahtar = (dugum?.Split('/')[^1] + "." + ad).Trim('.'), Yer = yer, Konusan = konusan, Tur = Alan.Tur(yer + "/" + ad, s) }; if (_b.Al(m) is string y) { _tablo[s] = y; _yazilan[y] = y; } }
    void ZincirYaz(GodotBetik bt, GodotBetik.Zincir z, string dosya, string yer)
    {
        var sab = z.Parca.Where(p => p.sabit != null).Select(p => p.sabit.S).ToList(); var hep = string.Concat(sab);
        if (z.Sabit)
        {
            if (_cevrili.Contains(hep) || Dil.Yabanci(hep) || !(z.K == GodotBetik.Karar.Gorunur ? Suzgec.Metin(hep) && InsanMi(hep) : Suzgec.Cumle(hep, 3))) return; if (z.Tr) { TabloMetni(hep, z.Ad, dosya, z.Islev, null); return; }
            if (_b.Al(new Metin { Kimlik = $"{dosya}|{z.No}", Kaynak = hep, Anahtar = z.Ad ?? z.Islev, Yer = "betik:" + yer, Tur = Alan.Tur(yer + "/" + (z.Ad ?? z.Islev), hep) }) is string yt && _b.Yaz) { bt.TekYap(z, yt); _yazilan[yt] = yt; } return;
        } if (hep.Contains('{') || hep.Contains('}') || sab.Any(s => s.Trim().Length > 2 && _anahtar.Contains(s))) return; var sb = new StringBuilder(); var ad = new List<string>(); foreach (var p in z.Parca) { if (p.sabit != null) { sb.Append(p.sabit.S); continue; } var a = p.ad is { Length: > 0 } q && Regex.IsMatch(q, @"^[A-Za-z]\w*$") ? q : "value"; var t = a; for (int i = 2; ad.Contains(t); i++) t = a + i; ad.Add(t); sb.Append('{').Append(t).Append('}'); }
        var kaynak = sb.ToString(); var soz = Regex.Replace(kaynak, @"\{\w+\}", " "); if (!Suzgec.Metin(soz) || !Suzgec.Ingilizce(soz) || Dil.Yabanci(soz) || z.K != GodotBetik.Karar.Gorunur && !Suzgec.Cumle(soz, 3)) return;
        if (_b.Al(new Metin { Kimlik = $"{dosya}|{z.No}+", Kaynak = kaynak, Anahtar = z.Ad ?? z.Islev, Yer = "betik:" + yer, Birlesik = true, Tur = Alan.Tur(yer + "/" + z.Ad, kaynak) }) is not string y || !_b.Yaz) return; var kalip = Regex.Replace(y, @"\{(\w+)\}", m => ad.IndexOf(m.Groups[1].Value) is int i and >= 0 ? "{" + i + "}" : m.Value); bt.Birlestir(z, kalip); _yazilan[y] = kalip;
    }

    // ================= diğer metin dosyaları =================
    void Dosyalar(List<GodotPck.Girdi> l)
    {
        var kardes = Dil.Kardesler(l.Select(g => Path.GetFileName(g.Yol))); foreach (var g in l)
        {
            var k = GodotPck.Kisa(g.Yol); if (!(MetinDosyasi.Uzantilar.IsMatch(k) || Regex.IsMatch(k, @"\.(?:chat|dialogue|dlg|dialog|story|scene|level|quest|tsv|md|dtl|clyde)$")) || Regex.IsMatch(k, @"\.(?:po|mo|cfg|import|remap|csproj)$|(?:^|/)(?:LICENSE|OFL|README|COPYING|\w*licen[sc]e\w*)[^/]*$|export_presets", RegexOptions.IgnoreCase) || g.Boy > 40 << 20) continue; _b.Iptal.ThrowIfCancellationRequested();
            var v = Oku(g); var md = new MetinDosyasi { Dosya = k, Kardes = kardes, Al = m => { if (_cevrili.Contains(m.Kaynak)) return null; if (m.Yer.Length == 0) m.Yer = k; return _b.Al(m); } }; var y = md.Gez(v); if (y != null && _b.Yaz) _p.Koy(g.Yol, y);
        }
    }

    // ================= yazı tipleri =================
    void Fontlar(List<GodotPck.Girdi> l)
    {
        foreach (var g in l)
        {
            var k = GodotPck.Kisa(g.Yol); bool ham = Regex.IsMatch(k, @"\.(?:ttf|otf)$", RegexOptions.IgnoreCase), kay = k.EndsWith(".fontdata") || k.EndsWith(".res") && k.Contains("font", StringComparison.OrdinalIgnoreCase); if (!ham && !kay || g.Boy > 80 << 20) continue; _b.Iptal.ThrowIfCancellationRequested();
            try
            {
                if (ham) { if (Ttf.Turkcelestir(Oku(g), out var rapor) is { } y) { _b.Say("yazı tipi"); _b.G?.Ayrinti($"{Path.GetFileName(k)}: {rapor}"); if (_b.Yaz) _p.Koy(g.Yol, y); } continue; }
                var r = new GodotKaynak(Oku(g)); bool deg = false; foreach (var ic in r.Ic) if (ic.Tur is "FontFile" or "FontData" or "DynamicFontData" && ic.Al("data") is GodotKaynak.Deger { T: GodotKaynak.Tur.Bayt } d) { var f = r.Baytlar(d); if (f.Length > 1000 && Ttf.Turkcelestir(f, out var rapor) is { } y) { r.Yaz(d, y); deg = true; _b.Say("yazı tipi"); _b.G?.Ayrinti($"{Path.GetFileName(k)}: {rapor}"); } } if (deg && _b.Yaz) _p.Koy(g.Yol, r.Sonuc());
            }
            catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException or OverflowException) { _b.G?.Ayrinti($"{Path.GetFileName(k)}: yazı tipi okunamadı ({e.Message})"); }
        }
    }

    // ================= pakete eklenen çeviri tablosu =================
    static string Po(string s) => "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";
    void TabloEkle()
    {
        var dolu = _tablo.Where(x => x.Value != null).ToList(); if (dolu.Count == 0) return; var pg = _p.Al("project.binary"); if (pg == null) { _b.G?.Uyar("project.binary bulunamadı; çeviri tablosu eklenemedi."); return; } var yollar = new List<string>();
        // oyunun dili ne seçilirse seçilsin: "en" hem İngilizce seçiliyken hem yedek dil olarak, "tr" sistem dili Türkçeyken bulunur
        foreach (var dil in new[] { "en", "tr" }) { var sb = new StringBuilder($"msgid \"\"\nmsgstr \"\"\n\"Language: {dil}\\n\"\n\"MIME-Version: 1.0\\n\"\n\"Content-Type: text/plain; charset=UTF-8\\n\"\n\"Content-Transfer-Encoding: 8bit\\n\"\n\"Plural-Forms: nplurals=2; plural=(n != 1);\\n\"\n\n"); foreach (var (e, t) in dolu) sb.Append("msgid ").Append(Po(e)).Append("\nmsgstr ").Append(Po(t)).Append("\n\n"); var y = $"{TabloYolu}.{dil}.po"; _p.Koy(y, Encoding.UTF8.GetBytes(sb.ToString())); yollar.Add(y); }
        _p.Koy(pg.Yol, ProjeyeEkle(Oku(pg), yollar)); _b.Say("tabloya giren metin", dolu.Count);
    }
    /// <summary>project.binary içindeki çeviri listesine yolları ekler (liste yoksa kurar).</summary>
    byte[] ProjeyeEkle(byte[] v, List<string> yollar)
    {
        if (v.Length < 8 || Encoding.ASCII.GetString(v, 0, 4) != "ECFG") throw new InvalidDataException("project.binary tanınmadı"); var ad = _g4 ? "internationalization/locale/translations" : "locale/translations"; int n = BitConverter.ToInt32(v, 4), k = 8; using var m = new MemoryStream(); using var w = new BinaryWriter(m); w.Write("ECFG"u8); long say = m.Position; w.Write(n); bool bulundu = false;
        for (int i = 0; i < n; i++) { int u = BitConverter.ToInt32(v, k); var a = Encoding.UTF8.GetString(v, k + 4, u).TrimEnd('\0'); int b = k + 4 + u, d = BitConverter.ToInt32(v, b); if (a == ad) { bulundu = true; w.Write(v, k, 4 + u); var y = Dizi(DiziOku(v, b + 4).Concat(yollar).Distinct().ToList()); w.Write(y.Length); w.Write(y); } else w.Write(v, k, 4 + u + 4 + d); k = b + 4 + d; }
        if (!bulundu) { var a = Encoding.UTF8.GetBytes(ad); w.Write(a.Length); w.Write(a); var y = Dizi(yollar); w.Write(y.Length); w.Write(y); m.Position = say; w.Write(n + 1); } return m.ToArray();
    }
    byte[] Dizi(List<string> l) { using var m = new MemoryStream(); using var w = new BinaryWriter(m); w.Write(_g4 ? 34 : 23); w.Write(l.Count); foreach (var s in l) { var b = Encoding.UTF8.GetBytes(s + "\0"); w.Write(b.Length); w.Write(b); while (m.Position % 4 != 0) w.Write((byte)0); } return m.ToArray(); }
    static List<string> DiziOku(byte[] v, int k) { var l = new List<string>(); int t = BitConverter.ToInt32(v, k) & 0xFFFF; if (t is not (34 or 23)) return l; int n = BitConverter.ToInt32(v, k + 4); k += 8; for (int i = 0; i < n; i++) { int u = BitConverter.ToInt32(v, k); l.Add(Encoding.UTF8.GetString(v, k + 4, u).TrimEnd('\0')); k += 4 + (u + 3) / 4 * 4; } return l; }

    // ================= denetim =================
    void Denetle(List<GodotPck.Girdi> l)
    {
        if (_b.Ham == null) return; var hep = new HashSet<string>(StringComparer.Ordinal); foreach (var g in l)
        {
            var k = GodotPck.Kisa(g.Yol); try
            {
                if (Regex.IsMatch(k, @"\.(?:gd|gdc)$")) foreach (var j in new GodotBetik(Oku(g)).L) { if (j.T == GodotBetik.J.Metin) hep.Add(j.S); } else if (Regex.IsMatch(k, @"\.(?:scn|res|translation)$") && g.Boy < 64 << 20) { var v = Oku(g); if (!GodotKaynak.Mi(v)) continue; var r = new GodotKaynak(v); foreach (var d in r.Degerler) if (d.T == GodotKaynak.Tur.Metin) hep.Add(d.Yazi); if (r.Ceviriler() is { } t) foreach (var (_, s) in t.Ileti) hep.Add(s); }
                else if (Regex.IsMatch(k, @"\.(?:tscn|tres)$")) foreach (Match m in Regex.Matches(Encoding.UTF8.GetString(Oku(g)), "\"((?:[^\"\\\\]|\\\\.)*)\"")) hep.Add(m.Groups[1].Value.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\")); else if (k.EndsWith(".po")) foreach (Match m in Regex.Matches(Encoding.UTF8.GetString(Oku(g)), "\nmsgstr ((?:\"(?:[^\"\\\\]|\\\\.)*\"\\s*)+)")) hep.Add(PoAc(m.Groups[1].Value)); else if (MetinDosyasi.Uzantilar.IsMatch(k) || k.EndsWith(".chat")) new MetinDosyasi { Dosya = k, Al = m => { hep.Add(m.Kaynak); return null; } }.Gez(Oku(g));
            }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or IndexOutOfRangeException or OverflowException) { }
        }
        foreach (var s in hep) _b.Ham.Add(s); foreach (var (h, ham) in _yazilan) if (hep.Contains(ham)) _b.Ham.Add(h);
    }
}
