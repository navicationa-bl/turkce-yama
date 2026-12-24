using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;
using TurkceYama.YaziTipi;

namespace TurkceYama.Motorlar.RenPy;

/// <summary>
/// Ren'Py görsel romanları. Oyunun hiçbir dosyası değişmez: game klasörüne bir sözlük ve onu Ren'Py'nin kendi çeviri kancalarına bağlayan küçük bir betik
/// konur. Diyalog, seçenek ve ekran yazıları gösterilirken Türkçeleşir; değişken adları, kayıtlar ve oyun akışı etkilenmez.
/// </summary>
public sealed class RenPyMotor : Motor
{
    public override string Ad => "Ren'Py"; const string Betik = "ty_turkce.rpy", Soz = "ty_turkce.json";
    static string Oyun_(Oyun o) => new[] { Path.Combine(o.Kok, "game"), Path.Combine(o.Kok, "autorun", "game") }.FirstOrDefault(d => Directory.Exists(d) && (Directory.Exists(Path.Combine(Path.GetDirectoryName(d), "renpy")) || Directory.EnumerateFiles(d, "*.rp*", SearchOption.AllDirectories).Any(f => Regex.IsMatch(f, @"\.(?:rpa|rpyc?|rpyb)$"))));
    public override int Tani(Oyun o) { try { return Oyun_(o) != null ? 96 : 0; } catch (IOException) { return 0; } }

    /// <summary>game klasöründeki ve arşivlerdeki dosyalar; klasördeki, arşivdekinin önüne geçer (Ren'Py de böyle okur).</summary>
    sealed class Kaynak : IDisposable
    {
        public readonly Dictionary<string, Func<byte[]>> D = new(StringComparer.OrdinalIgnoreCase); readonly List<RpaArsiv> _a = new(); public string Hata; public Kaynak(string game, Func<string, bool> bizim)
        {
            foreach (var f in Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".rpa", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)) try { var a = new RpaArsiv(f); _a.Add(a); foreach (var ad in a.Dosya.Keys) { var x = ad; D[x] = () => a.Oku(x); } } catch (Exception e) when (e is InvalidDataException or IOException or FormatException or OverflowException) { Hata = $"{Path.GetFileName(f)}: {e.Message}"; }
            foreach (var f in Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories)) if (!f.EndsWith(".rpa", StringComparison.OrdinalIgnoreCase) && !bizim(f)) { var y = f; D[Path.GetRelativePath(game, f).Replace('\\', '/')] = () => File.ReadAllBytes(y); }
        }
        public void Dispose() { foreach (var a in _a) a.Dispose(); }
    }
    public override string ResmiTurkce(Oyun o) { using var k = new Kaynak(Oyun_(o), f => Path.GetFileName(f).StartsWith("ty_turkce")); return k.D.Keys.FirstOrDefault(x => Regex.IsMatch(x, @"(?:^|/)tl/(?:turkish|tr|turkce|türkçe)/", RegexOptions.IgnoreCase) && Regex.IsMatch(x, @"\.rpyc?$")); }

    // ================= betiklerin içi =================
    sealed record Satir(string Metin, string Konusan, string Yer, MetinTuru Tur, string Anahtar);
    readonly List<Satir> _l = new(); readonly HashSet<string> _gor = new(StringComparer.Ordinal); readonly Dictionary<string, string> _kisi = new(StringComparer.Ordinal); readonly Dictionary<string, string> _ing = new(StringComparer.Ordinal); string _dosya, _etiket = "";
    static string Y(object o) => o switch { string s => s, PyNesne { Arg.Count: > 0 } n when n.Arg[0] is string s => s, byte[] b => Encoding.UTF8.GetString(b), _ => null };
    void Ekle(string s, string kim, MetinTuru tur, string anahtar) { if (s == null || !Suzgec.Metin(s, true) || Dil.Yabanci(s) || !_gor.Add(s)) return; _l.Add(new(s, kim, _dosya + (_etiket.Length > 0 ? ":" + _etiket : ""), tur, anahtar)); }

    static byte[] Rpyc(byte[] v)
    {
        if (v.Length < 32 || Encoding.ASCII.GetString(v, 0, 10) != "RENPY RPC2") return PyTurseme.ZlibAc(v); for (int k = 10; k + 12 <= v.Length; k += 12) { uint no = BitConverter.ToUInt32(v, k); if (no == 0) break; if (no == 1) return PyTurseme.ZlibAc(v.AsSpan((int)BitConverter.ToUInt32(v, k + 4), (int)BitConverter.ToUInt32(v, k + 8))); } throw new InvalidDataException("rpyc bölümü yok");
    }
    static object Derlenmis(byte[] v) => PyTurseme.Oku(Rpyc(v)) is List<object> { Count: >= 2 } l ? l[1] : throw new InvalidDataException("rpyc içeriği");
    /// <summary>Önce karakter tanımları: e → Eileen.</summary>
    void Tani(object o, HashSet<object> g) { if (o is List<object> l) { if (g.Add(l)) foreach (var x in l) Tani(x, g); return; } if (o is not PyNesne n || !g.Add(n)) return; if (n.Kisa is "Define" or "Default") { var ad = Y(n.Al("varname")); if (ad != null && Kod(n.Al("code")) is { } k && Regex.Match(k, @"Character\(\s*(?:name\s*=\s*)?_?\(?\s*u?(['""])((?:(?!\1)[^\\]|\\.)+)\1") is { Success: true } m) _kisi[ad] = m.Groups[2].Value; } foreach (var a in new[] { "block", "entries", "items" }) if (n.Al(a) is { } x) Tani(x, g); }
    static string Kod(object o) => o is PyNesne n ? n.Durum is List<object> l && l.Count > 1 ? Y(l[1]) : Y(n.Al("source")) : Y(o);

    void Gezin(object o, HashSet<object> g)
    {
        switch (o) { case List<object> l: if (g.Add(l)) foreach (var x in l) Gezin(x, g); return; case Dictionary<object, object> d: if (g.Add(d)) foreach (var x in d.Values) Gezin(x, g); return; case PyNesne n when g.Add(n): Dugum(n, g); return; }
    }
    void Dugum(PyNesne n, HashSet<object> g)
    {
        switch (n.Kisa)
        {
            case "Say": case "TranslateSay": { if (n.Kisa == "TranslateSay" && n.Al("language") is { } dl && !Dil.Ingilizce(Y(dl))) return; var kim = Y(n.Al("who")); Ekle(Y(n.Al("what")), kim == null ? null : _kisi.GetValueOrDefault(kim.Split(' ')[0], Regex.IsMatch(kim, @"^['""]") ? kim.Trim('"', '\'') : kim), MetinTuru.Diyalog, null); return; }
            case "Label": _etiket = Y(n.Al("name")) ?? Y(n.Al("_name")) ?? ""; Gezin(n.Al("block"), g); return; case "Menu": if (n.Al("items") is List<object> it) foreach (var x in it) if (x is List<object> { Count: >= 3 } p) { Ekle(Y(p[0]), null, MetinTuru.Secenek, "menu"); Gezin(p[2], g); } return;
            case "Translate": { var dil = Y(n.Al("language")); if (dil != null && !Dil.Ingilizce(dil)) return; Gezin(n.Al("block"), g); return; } case "TranslateString": { var dil = Y(n.Al("language")); var es = Y(n.Al("old")); var ye = Y(n.Al("new")); if (dil != null && Dil.Ingilizce(dil)) { if (es != null && ye != null) _ing[es] = ye; Ekle(ye, null, MetinTuru.Arayuz, es); } else if (dil == null) Ekle(ye, null, MetinTuru.Arayuz, es); return; } case "TranslateBlock": case "TranslateEarlyBlock": case "TranslatePython": return;
            case "Define": case "Default": case "Python": case "EarlyPython": Python(Kod(n.Al("code")), Y(n.Al("varname"))); Gezin(n.Al("block"), g); return; case "SLDisplayable": Ekran(n); break; case "PyCode": return;
        }
        foreach (var a in new[] { "block", "children", "entries", "items", "screen", "atl", "code_block" }) if (n.Al(a) is { } x) Gezin(x, g);
    }
    static readonly HashSet<string> EkranOz = new("text label title tooltip alt caption message prompt hint description placeholder default suffix prefix what who".Split(' '));
    void Ekran(PyNesne n)
    {
        var ad = Y(n.Al("name")) ?? ""; bool yazi = ad is "" or "text" or "textbutton" or "label" || ad.Contains("text") || ad.Contains("button") || ad.Contains("label"); if (n.Al("positional") is List<object> p) foreach (var x in p) if (Y(x) is { } e) foreach (var (s, isaretli) in Dizgiler(e)) if (isaretli || yazi && TekDizgi(e)) Ekle(s, null, s.Length > 60 ? MetinTuru.Aciklama : MetinTuru.Arayuz, ad); else if (Suzgec.Cumle(s, 3)) Ekle(s, null, MetinTuru.Arayuz, ad);
        if (n.Al("keyword") is List<object> k) foreach (var x in k) if (x is List<object> { Count: >= 2 } q && Y(q[1]) is { } e) foreach (var (s, isaretli) in Dizgiler(e)) if (isaretli || EkranOz.Contains(Y(q[0]) ?? "") && TekDizgi(e) || Suzgec.Cumle(s, 4)) Ekle(s, null, MetinTuru.Arayuz, ad + "." + Y(q[0]));
    }
    static readonly Regex DizgiR = new(@"(?<k>[A-Za-z_][\w.]*\s*\(\s*(?:[\w.]+\s*,\s*)?|\b\w+\s*=\s*)?(?:u|b|r|f)?(?:""""""(?<u>[\s\S]*?)""""""|'''(?<u>[\s\S]*?)'''|""(?<t>(?:[^""\\\n]|\\.)*)""|'(?<t>(?:[^'\\\n]|\\.)*)')", RegexOptions.Compiled);
    static bool TekDizgi(string e) => Regex.IsMatch(e.Trim(), @"^(?:_{1,3}\(\s*)?u?(?:""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*')\s*\)?$"); static string Coz(string s) => Regex.Replace(s, @"\\(n|t|.)", m => m.Groups[1].Value switch { "n" => "\n", "t" => "\t", var x => x });
    static IEnumerable<(string s, bool isaretli)> Dizgiler(string e) { foreach (Match m in DizgiR.Matches(e)) yield return (Coz(m.Groups["t"].Success ? m.Groups["t"].Value : m.Groups["u"].Value), Regex.IsMatch(m.Groups["k"].Value, @"^_{1,3}\s*\($")); }
    void Python(string kod, string ad)
    {
        if (kod == null) return; foreach (Match m in DizgiR.Matches(Regex.Replace(kod, @"(?m)^\s*#.*$", ""))) { var s = Coz(m.Groups["t"].Success ? m.Groups["t"].Value : m.Groups["u"].Value); var c = m.Groups["k"].Value.Trim(); if (Regex.IsMatch(c, @"^_{1,3}\s*\($|(?:^|\.)(?:notify|Text|input|say|confirm|alert|Character|DynamicCharacter|narrator|Tooltip|Notify|Confirm|textbutton|label|centered)\s*\(")) Ekle(s, null, c.Contains("Character") ? MetinTuru.Ad : MetinTuru.Bilinmiyor, ad); else if (Suzgec.Cumle(s, 4) || ad != null && Alan.Guclu(ad) && Suzgec.Metin(s) && Suzgec.Ingilizce(s)) Ekle(s, null, MetinTuru.Bilinmiyor, ad); }
    }

    static readonly Regex SoyleR = new(@"^\s*(?:(?<k>[A-Za-z_]\w*)(?:\s+[\w@\-]+)*\s+|(?<ks>""(?:[^""\\]|\\.)*"")\s+)?""(?<m>(?:[^""\\]|\\.)*)""(?:\s+(?:with|nointeract|id|\().*)?\s*$", RegexOptions.Compiled), SecenekR = new(@"^\s*""(?<m>(?:[^""\\]|\\.)*)""\s*(?:\(.*\)\s*)?(?:if\s.*)?:\s*$", RegexOptions.Compiled);
    /// <summary>Yalnız kaynağı (.rpy) bulunan betik: satır satır okunur.</summary>
    void KisiTani(string s) { foreach (Match m in Regex.Matches(s, @"(?m)^\s*(?:define|default)\s+(\w+)\s*=\s*(?:Dynamic)?Character\(\s*(?:name\s*=\s*)?_?\(?\s*(['""])((?:(?!\2)[^\\]|\\.)+)\2")) _kisi[m.Groups[1].Value] = m.Groups[3].Value; }
    void Kaynakli(string s)
    {
        bool diger = false; int gir = 0;
        foreach (var h in s.Replace("\r", "").Split('\n')) { var t = h.TrimStart(); int g = h.Length - t.Length; if (t.Length == 0 || t[0] == '#') continue; if (diger && g > gir) continue; diger = false; if (Regex.Match(t, @"^translate\s+(\w+)\s") is { Success: true } tm) { if (tm.Groups[1].Value != "None" && !Dil.Ingilizce(tm.Groups[1].Value)) { diger = true; gir = g; } continue; } if (Regex.Match(t, @"^label\s+([\w.]+)") is { Success: true } lm) { _etiket = lm.Groups[1].Value; continue; } if (SecenekR.Match(h) is { Success: true } sm) { Ekle(Coz(sm.Groups["m"].Value), null, MetinTuru.Secenek, "menu"); continue; } if (SoyleR.Match(h) is { Success: true } dm && dm.Groups["k"].Value is not ("text" or "textbutton" or "label" or "old" or "new" or "add" or "image" or "play" or "queue" or "style" or "use" or "font" or "background" or "scene" or "show" or "hide" or "call" or "jump" or "screen" or "key" or "voice" or "define")) { var k = dm.Groups["k"].Value; Ekle(Coz(dm.Groups["m"].Value), k.Length > 0 ? _kisi.GetValueOrDefault(k, k) : dm.Groups["ks"].Success ? dm.Groups["ks"].Value.Trim('"') : null, MetinTuru.Diyalog, null); continue; } if (Regex.IsMatch(t, @"^(?:text|textbutton|label)\s+")) { foreach (var (x, _) in Dizgiler(t).Take(1)) Ekle(x, null, MetinTuru.Arayuz, t.Split(' ')[0]); continue; } Python(h, null); }
    }

    // ================= gezinti =================
    public override void Gez(Baglam b)
    {
        var game = Oyun_(b.Oyun) ?? throw new DirectoryNotFoundException("game klasörü bulunamadı"); var soz = Path.Combine(game, Soz); if (b.Yamali) { if (b.Ham != null && File.Exists(soz)) foreach (var x in JsonDocument.Parse(File.ReadAllBytes(soz)).RootElement.GetProperty("soz").EnumerateObject()) b.Ham.Add(x.Value.GetString()); return; }
        _l.Clear(); _gor.Clear(); _kisi.Clear(); _ing.Clear(); using var k = new Kaynak(game, f => Path.GetFileName(f).StartsWith("ty_turkce") || b.BizimEk(f)); if (k.Hata != null) b.G?.Uyar("Arşiv okunamadı: " + k.Hata); int kotu = 0, n = 0; string neden = null; var agac = new List<(string dosya, object ag, string kaynak)>();
        foreach (var ad in k.D.Keys.Where(x => Regex.IsMatch(x, @"\.rpy(?:c|mc)?$", RegexOptions.IgnoreCase)).OrderBy(x => x.EndsWith("c") ? x : x + "c", StringComparer.OrdinalIgnoreCase).ToList())
        {
            b.Iptal.ThrowIfCancellationRequested(); if (Regex.IsMatch(ad, @"(?:^|/)tl/(?!en(?:glish)?/|None/)", RegexOptions.IgnoreCase)) continue; bool derli = ad.EndsWith("c", StringComparison.OrdinalIgnoreCase); if (!derli && k.D.ContainsKey(ad + "c")) continue; var kisa = Path.ChangeExtension(ad, null); try { if (derli) { var o = Derlenmis(k.D[ad]()); Tani(o, new(ReferenceEqualityComparer.Instance)); agac.Add((kisa, o, null)); } else agac.Add((kisa, null, Encoding.UTF8.GetString(k.D[ad]()))); n++; }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or KeyNotFoundException or FormatException or OverflowException or IndexOutOfRangeException or InvalidCastException) { if (derli && k.D.TryGetValue(ad[..^1], out var rp)) { agac.Add((kisa, null, Encoding.UTF8.GetString(rp()))); n++; } else { kotu++; neden ??= $"{ad}: {e.Message}"; } }
        }
        foreach (var (_, _, s) in agac) if (s != null) KisiTani(s); foreach (var (dosya, ag, s) in agac) { _dosya = dosya; _etiket = ""; if (s != null) Kaynakli(s); else Gezin(ag, new(ReferenceEqualityComparer.Instance)); }
        if (n == 0) throw new NotSupportedException("Oyunun betikleri okunamadı. " + (neden ?? k.Hata)); b.G?.Ayrinti($"{n} betik okundu{(kotu > 0 ? $", {kotu} okunamadı ({neden})" : "")}; {_kisi.Count} karakter"); var sonuc = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var x in _l) if (b.Al(new Metin { Kimlik = "rp|" + x.Metin, Kaynak = x.Metin, Konusan = x.Konusan, Yer = x.Yer, Tur = x.Tur, Anahtar = x.Anahtar }) is string t) sonuc[x.Metin] = t;
        foreach (var (e, i) in _ing) if (sonuc.TryGetValue(i, out var t)) sonuc.TryAdd(e, t);                                    // aslı başka dilde olan oyunun İngilizce tablosu
        if (b.YaziTipleri) foreach (var ad in k.D.Keys.Where(x => Regex.IsMatch(x, @"\.(?:ttf|otf|ttc)$", RegexOptions.IgnoreCase)).ToList()) try { if (Ttf.Turkcelestir(k.D[ad](), out var rapor) is { } y) { b.Say("yazı tipi"); b.G?.Ayrinti($"{ad}: {rapor}"); if (b.Yaz) b.Koy(Path.Combine(game, ad.Replace('/', Path.DirectorySeparatorChar)), y, "yazıtipi"); } } catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException) { b.G?.Ayrinti($"{ad}: yazı tipi okunamadı ({e.Message})"); }
        if (b.Resimler != null) foreach (var ad in k.D.Keys.Where(x => Regex.IsMatch(x, @"\.(?:png|jpe?g|webp)$", RegexOptions.IgnoreCase)).ToList()) { b.Iptal.ThrowIfCancellationRequested(); var v = k.D[ad](); if (Gorsel.ResimDosyasi.Olcu(v) is not (int en, int boy) || !b.Resimler.Ilgili(ad, en, boy)) continue; if (b.Resimler.Al(new Resim { Kimlik = ad, Ad = Path.GetFileNameWithoutExtension(ad), En = en, Boy = boy, Piksel = () => Gorsel.ResimDosyasi.Coz(v) }) is { } y && b.Yaz) { b.Koy(Path.Combine(game, ad.Replace('/', Path.DirectorySeparatorChar)), Gorsel.ResimDosyasi.Kodla(y, en, boy, Path.GetExtension(ad)), "görsel"); b.Say("görsel"); } }
        if (!b.Yaz || sonuc.Count == 0) return; b.Koy(soz, JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object> { ["soz"] = sonuc }, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), "metin"); b.Koy(Path.Combine(game, Betik), Encoding.UTF8.GetBytes(BetikMetni), "metin"); b.Yedek.Turet(Path.Combine(game, Betik + "c")); b.Say("sözlüğe giren metin", sonuc.Count);
    }

    /// <summary>Ren'Py 6, 7 ve 8'de çalışır (Python 2 ve 3). Sözlük bulunamazsa hiçbir şey yapmaz.</summary>
    const string BetikMetni = """
        # Türkçe Yama: bu dosya ve ty_turkce.json silinince oyun özgün hâline döner.
        init 1500 python:
            def _ty_kur():
                import json
                try:
                    f = renpy.file("ty_turkce.json")
                    d = json.loads(f.read().decode("utf-8"))
                    f.close()
                except Exception:
                    return
                soz = d["soz"]
                eski = config.say_menu_text_filter
                def suz(s):
                    if eski is not None:
                        s = eski(s)
                    r = soz.get(s)
                    return s if r is None else r
                config.say_menu_text_filter = suz
                try:
                    tablo = renpy.game.script.translator.strings
                    for dil in set(list(tablo.keys()) + [None]):
                        if dil is not None and dil.lower() not in ("en", "eng", "english", "en_us", "en_gb"):
                            continue
                        t = tablo[dil].translations
                        for k in list(t.keys()):
                            if t[k] in soz:
                                t[k] = soz[t[k]]
                        for k in soz:
                            if k not in t:
                                t[k] = soz[k]
                except Exception:
                    pass
            _ty_kur()

        """;
}
