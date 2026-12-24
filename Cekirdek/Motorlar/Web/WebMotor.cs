using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;

using TurkceYama.YaziTipi;

namespace TurkceYama.Motorlar.Web;

/// <summary>
/// Tarayıcı teknolojisiyle yapılmış oyunlar: Electron, NW.js, Twine, TyranoBuilder, Construct, Phaser ve düz HTML5. Cümleler oyunun kodunda ve verisinde
/// değiştirilir; oyunun mantığında da kullanılan kısa sözler sayfaya eklenen küçük bir betikle yalnız ekrana çizilirken Türkçeleşir.
/// </summary>
public sealed class WebMotor : Motor
{
    public override string Ad => "HTML5 / Electron / NW.js"; enum Tur { Yok, Asar, Klasor, Zip }
    static (Tur t, string yol) Bul(Oyun o)
    {
        try
        {
            foreach (var r in new[] { "resources", "Resources" }) { var a = Path.Combine(o.Kok, r, "app.asar"); if (File.Exists(a) && AsarPaket.Mi(a)) return (Tur.Asar, a); var k = Path.Combine(o.Kok, r, "app"); if (File.Exists(Path.Combine(k, "package.json"))) return (Tur.Klasor, k); }
            foreach (var z in Directory.GetFiles(o.Kok, "package.nw").Concat(Directory.GetFiles(o.Kok, "app.nw"))) if (ZipPaket.ZipMi(z)) return (Tur.Zip, z); foreach (var k in new[] { "package.nw", "www", "app", "html", "game", "." }) { var d = Path.GetFullPath(Path.Combine(o.Kok, k)); if (Directory.Exists(d) && Directory.GetFiles(d, "*.htm*").Length > 0 && (File.Exists(Path.Combine(d, "package.json")) || File.Exists(Path.Combine(d, "index.html")) || Directory.GetFiles(d, "*.html").Length == 1)) return (Tur.Klasor, d); }
            if (o.Var("nw.dll") || o.Var("nw_elf.dll") || o.Var("nw.pak") || o.Var("icudtl.dat")) foreach (var e in o.Exeler) if (ZipPaket.ZipMi(e)) return (Tur.Zip, e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } return (Tur.Yok, null);
    }
    public override int Tani(Oyun o) => Bul(o).t switch { Tur.Yok => 0, Tur.Klasor when !o.Var("resources") && !o.Var("nw.dll") && !o.Var("icudtl.dat") => 55, _ => 80 };
    static readonly Regex Atla = new(@"(?:^|/)(?:node_modules|\.git|locales|swiftshader)/|\.(?:map|d\.ts)$|(?:^|/)(?:package(?:-lock)?|tsconfig|manifest|appmanifest|yarn|composer|bower)\.json$|licen[sc]e|(?:^|/)(?:jquery|three|pixi|phaser|howler|lodash|underscore|react|vue|angular|bootstrap|moment|gsap|tweenmax|matter|box2d|p2|babylon|socket\.io|zepto|raphael|d3|hammer|greenworks|steamworks|c2runtime|c3runtime|spine\w*|kag(?:\.\w+)?|tyrano\w*|libs?|vendors?|polyfills?)[\w.\-]*\.js$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static Paket Ac(Baglam b) { var (t, y) = Bul(b.Oyun); return t switch { Tur.Asar => new AsarPaket(b, y), Tur.Zip => new ZipPaket(y, b.Asil(y)), Tur.Klasor => new KlasorPaket(b, y, f => !Atla.IsMatch(f)), _ => throw new DirectoryNotFoundException("Oyunun sayfası bulunamadı") }; }
    public override string ResmiTurkce(Oyun o) { using var p = Ac(new Baglam { Oyun = o, Yedek = new Yedek(o.Kok) }); return p.Adlar.FirstOrDefault(x => !Atla.IsMatch(x) && MetinDosyasi.Uzantilar.IsMatch(x) && Dil.Dosyadan(x) == "tr"); }

    // ================= gezinti =================
    Baglam _b; Paket _p; readonly HashSet<string> _anahtar = new(StringComparer.Ordinal), _gor = new(StringComparer.Ordinal); readonly SortedDictionary<string, string> _soz = new(StringComparer.Ordinal); bool _oyku; readonly Dictionary<string, string> _yazilan = new(StringComparer.Ordinal);
    static bool Insan(string s) => Suzgec.Metin(s) && Suzgec.Ingilizce(s) && Regex.IsMatch(s, "[aeiouyAEIOUY]") && !Dil.Yabanci(s);
    const string Isaret = "/*ty_turkce*/";

    public override void Gez(Baglam b)
    {
        _b = b; _anahtar.Clear(); _gor.Clear(); _soz.Clear(); _oyku = false; if (!b.Yamali) _yazilan.Clear(); var (tur, yol) = Bul(b.Oyun); if (tur == Tur.Asar && b.Yaz && b.Oyun.Exeler.FirstOrDefault() is { } exe && AsarPaket.ButunlukDenetimli(exe)) throw new NotSupportedException("Oyun kendi dosyalarının değişmediğini denetliyor; yama kurulursa açılmaz.");
        using var p = _p = Ac(b); var ad = p.Adlar.Where(x => !Atla.IsMatch(x)).ToList(); var js = new List<(string ad, JsKod k)>(); var html = ad.Where(x => Regex.IsMatch(x, @"\.html?$", RegexOptions.IgnoreCase)).ToList(); if (b.Yamali) { Denetle(ad); return; }
        foreach (var x in ad.Where(x => Regex.IsMatch(x, @"\.m?js$", RegexOptions.IgnoreCase))) { b.Iptal.ThrowIfCancellationRequested(); var v = p.Oku(x); if (v.Length > 40 << 20) continue; if (v.Length > 4 && v[2] == 0x0D && v[3] == 0x0A && v[0] < 32) { b.Say("derlenmiş js"); continue; } var k = new JsKod(Encoding.UTF8.GetString(v)); _anahtar.UnionWith(k.Anahtarlar); js.Add((x, k)); }
        var sayfa = new List<(string ad, Ekleme e, List<(int b, int e, JsKod k)> betik)>(); foreach (var x in html) { b.Iptal.ThrowIfCancellationRequested(); var s = Encoding.UTF8.GetString(p.Oku(x)); var l = new List<(int, int, JsKod)>(); foreach (Match m in BetikR.Matches(s)) { var g = m.Groups["ic"]; if (g.Length < 8 || Regex.IsMatch(m.Groups["oz"].Value, @"\bsrc\s*=|type\s*=\s*[""'](?!text/javascript|module|application/javascript)", RegexOptions.IgnoreCase) || Regex.IsMatch(m.Groups["oz"].Value, @"id\s*=\s*[""']?(?:script-(?:sugarcube|harlowe|chapbook|snowman|libraries))", RegexOptions.IgnoreCase) || g.Length > 1_500_000) continue; var k = new JsKod(g.Value); _anahtar.UnionWith(k.Anahtarlar); l.Add((g.Index, g.Index + g.Length, k)); } sayfa.Add((x, new Ekleme(s), l)); }
        foreach (var (x, k) in js) { Kod(x, k); if (k.Degisti) p.Koy(x, Encoding.UTF8.GetBytes(k.Sonuc()), "metin"); } var sonHtml = new Dictionary<string, string>(); foreach (var (x, e, l) in sayfa) { foreach (var (bb, be, k) in l) { Kod(x, k); if (k.Degisti) e.Degistir(bb, be, k.Sonuc()); } Html(x, e); sonHtml[x] = e.Var ? e.Sonuc() : e.Kaynak; }
        Dosyalar(ad); if (b.YaziTipleri) Fontlar(ad); if (b.Resimler != null) Resimler(ad); if (!b.Yaz) return; Kanca(sonHtml, ad); foreach (var (x, s) in sonHtml) if (s != sayfa.First(q => q.ad == x).e.Kaynak) p.Koy(x, Encoding.UTF8.GetBytes(s), "metin"); p.Kaydet(b);
    }
    static readonly Regex BetikR = new(@"<script(?<oz>[^>]*)>(?<ic>[\s\S]*?)</script\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    void Kod(string dosya, JsKod k)
    {
        var yer = "js:" + Path.GetFileNameWithoutExtension(dosya); foreach (var y in k.Yazilar)
        {
            var s = y.Metin; if (s.Length < 2) continue; if (y.Birlesik) { var soz = Regex.Replace(s, @"\{\w+\}", " "); if (!Suzgec.Metin(soz) || !Suzgec.Ingilizce(soz) || Dil.Yabanci(soz) || y.K != JsKod.Karar.Gorunur && !Suzgec.Cumle(soz, 3) || KodMu(soz)) continue; if (_b.Al(new Metin { Kimlik = $"{dosya}|{y.No}+", Kaynak = s, Anahtar = y.Ad, Yer = yer, Birlesik = true, Tur = Alan.Tur(y.Ad, s) }) is string t && _b.Yaz) { k.Degistir(y, t); _yazilan[t] = t; } continue; }
            if (KodMu(s) || !Insan(s)) continue; bool cumle = Suzgec.Cumle(s, 3); if (_anahtar.Contains(s) || !cumle && y.K != JsKod.Karar.Gorunur) { if (cumle || y.K == JsKod.Karar.Gorunur || Alan.Guclu(y.Ad ?? "") || Regex.IsMatch(s, @"^\p{Lu}[\p{Ll}']+(?: [\p{L}'&-]+){0,3}[!?.:]?$") && y.Ad != null && Alan.Bak(y.Ad) != Alan.Durum.Ic) Sozluk(s, y.Ad, yer); continue; }
            if (_b.Al(new Metin { Kimlik = $"{dosya}|{y.No}", Kaynak = s, Anahtar = y.Ad, Yer = yer, Tur = Alan.Tur(y.Ad, s) }) is string tr && _b.Yaz) { k.Degistir(y, tr); _yazilan[tr] = tr; }
        }
    }
    static readonly Regex KodMuR = new(@"[;{}]\s*$|^\s*[.#][\w-]+\s*[{,]|\bfunction\s*\(|=>|\b(?:var|let|const|void|uniform|varying|attribute|precision)\s+\w+|(?:^|;)\s*[\w-]+\s*:\s*[^;]+;|!important|\bpx\b|^\w+\(\w*\)$|^(?:GL|WebGL|HTTP|Cannot|Invalid|Unexpected|Uncaught|Failed to|Unable to (?:load|parse|find)|Missing (?:argument|parameter)|Expected)\b", RegexOptions.Compiled); static bool KodMu(string s) => KodMuR.IsMatch(s);
    void Sozluk(string s, string ad, string yer) { if (!_gor.Add(s)) return; if (_b.Al(new Metin { Kimlik = "ekran|" + s, Kaynak = s, Anahtar = ad, Yer = yer, Tur = Alan.Tur(ad, s) }) is string t) _soz[s] = t; }

    // ================= sayfa =================
    static readonly Regex Parca = new(@"<!--[\s\S]*?-->|<(?<kapa>/)?(?<ad>[A-Za-z][\w-]*)(?<oz>(?:""[^""]*""|'[^']*'|[^>""'])*)>", RegexOptions.Compiled), Oz = new(@"(?<=\s)(?<a>title|placeholder|alt|aria-label|value|data-(?:text|title|tooltip|label|message))\s*=\s*(?:""(?<d>[^""]*)""|'(?<d>[^']*)')", RegexOptions.IgnoreCase | RegexOptions.Compiled); static readonly HashSet<string> Satirici = new("b i u em strong span font br small big sub sup a mark s code kbd wbr".Split(' '), StringComparer.OrdinalIgnoreCase);
    void Html(string dosya, Ekleme e)
    {
        var s = e.Kaynak; var pas = s.Contains("<tw-storydata"); if (pas) { Oyku(dosya, e); return; } var yer = "sayfa:" + Path.GetFileNameWithoutExtension(dosya); int b = 0, no = 0; string kap = null; bool atla = false; void Metin_(int x, int y) { while (x < y && char.IsWhiteSpace(s[x])) x++; while (y > x && char.IsWhiteSpace(s[y - 1])) y--; if (y <= x || atla) return; var ham = s[x..y]; var soz = WebUtility.HtmlDecode(Regex.Replace(ham, "<[^>]*>", " ")); if (!Suzgec.Metin(soz, true) || !Suzgec.Ingilizce(soz) || Dil.Yabanci(soz) || soz.Contains("{{")) return; bool et = ham.Contains('<'); var kay = et ? ham : WebUtility.HtmlDecode(ham); if (_b.Al(new Metin { Kimlik = $"{dosya}|#{no++}", Kaynak = kay, Anahtar = kap, Yer = yer, Tur = Alan.Tur(kap, soz) }) is string t && _b.Yaz) { e.Degistir(x, y, et ? t : t.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")); _yazilan[t] = t; } }
        foreach (Match m in Parca.Matches(s))
        {
            if (!m.Groups["ad"].Success) { Metin_(b, m.Index); b = m.Index + m.Length; continue; } var ad = m.Groups["ad"].Value.ToLowerInvariant(); if (Satirici.Contains(ad) && !m.Groups["oz"].Value.Contains("id=") && !atla) { if (s.AsSpan(b, m.Index - b).Trim().Length > 0 || m.Groups["kapa"].Success) { OzBak(m); continue; } } Metin_(b, m.Index); b = m.Index + m.Length; if (ad is "script" or "style" or "textarea" or "pre" or "code" or "svg" or "noscript") atla = !m.Groups["kapa"].Success && !m.Value.EndsWith("/>"); if (!m.Groups["kapa"].Success) { kap = Regex.Match(m.Groups["oz"].Value, @"\bid\s*=\s*[""']?([\w-]+)") is { Success: true } im ? im.Groups[1].Value : ad; OzBak(m); }
        }
        Metin_(b, s.Length); void OzBak(Match m) { if (atla) return; foreach (Match o in Oz.Matches(s, m.Index).TakeWhile(o => o.Index < m.Index + m.Length)) { if (o.Groups["a"].Value.Equals("value", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(m.Value, @"type\s*=\s*[""']?(?:button|submit|reset)", RegexOptions.IgnoreCase)) continue; var d = WebUtility.HtmlDecode(o.Groups["d"].Value); if (!Insan(d)) continue; if (_b.Al(new Metin { Kimlik = $"{dosya}|@{no++}", Kaynak = d, Anahtar = o.Groups["a"].Value, Yer = yer, Tur = MetinTuru.Arayuz }) is string t && _b.Yaz) { e.Degistir(o.Groups["d"].Index, o.Groups["d"].Index + o.Groups["d"].Length, WebUtility.HtmlEncode(t).Replace("&#39;", "'")); _yazilan[t] = t; } } }
    }

    // ================= Twine =================
    static readonly Regex Gecit = new(@"<tw-passagedata(?<oz>(?:""[^""]*""|'[^']*'|[^>""'])*)>(?<ic>[\s\S]*?)</tw-passagedata>", RegexOptions.Compiled), Bag = new(@"\[\[(?<a>[^\[\]]+?)(?<ay>\||->|<-)(?<b>[^\[\]]+?)\]\]|\[\[(?<t>[^\[\]|]+?)\]\]", RegexOptions.Compiled);
    /// <summary>Geçitlerdeki komutlar (SugarCube &lt;&lt;…&gt;&gt;, Harlowe (makro:), değişkenler, bağlantı hedefleri) etikete çevrilir; düz yazı paragraf paragraf çevrilir.</summary>
    void Oyku(string dosya, Ekleme e)
    {
        _oyku = true; var s = e.Kaynak; bool harlowe = Regex.IsMatch(s, @"<tw-storydata[^>]*format=""Harlowe""", RegexOptions.IgnoreCase); foreach (Match m in Gecit.Matches(s))
        {
            var ad = WebUtility.HtmlDecode(Regex.Match(m.Groups["oz"].Value, @"\bname=""([^""]*)""").Groups[1].Value); var etiket = Regex.Match(m.Groups["oz"].Value, @"\btags=""([^""]*)""").Groups[1].Value; if (Regex.IsMatch(etiket, @"\b(?:script|stylesheet|widget|Twine\.image|annotation)\b", RegexOptions.IgnoreCase) || Regex.IsMatch(ad, @"^(?:Story(?:Init|Settings|Data|Interface|Caption\w*)|startup|header|footer)$") && !Suzgec.Cumle(m.Groups["ic"].Value, 6)) continue; var ic = WebUtility.HtmlDecode(m.Groups["ic"].Value); var sat = ic.Split('\n'); bool d = false; for (int i = 0; i < sat.Length; i++)
            {
                var h = sat[i]; if (h.Trim().Length < 2) continue; var kod = Isaretle(h, harlowe); var duz = Regex.Replace(KodEtiketi.Duz(kod), "<[^>]*>", " "); if (!Suzgec.Metin(duz, true) || Dil.Yabanci(duz)) continue; if (_b.Al(new Metin { Kimlik = $"{dosya}|{ad}|{i}", Kaynak = kod, Anahtar = ad, Yer = "geçit:" + ad, Tur = MetinTuru.Anlati }) is not string t || !_b.Yaz) continue; var y = KodEtiketi.Ac(t); sat[i] = y; _yazilan[t] = y; d = true;
            }
            if (d) e.Degistir(m.Groups["ic"].Index, m.Groups["ic"].Index + m.Groups["ic"].Length, WebUtility.HtmlEncode(string.Join("\n", sat)));
        }
    }
    static string Isaretle(string h, bool harlowe)
    {
        string E(string x) => KodEtiketi.Sar(x); var l = new List<(int b, int e, string y)>(); foreach (Match m in Bag.Matches(h)) { if (m.Groups["t"].Success) { var t = m.Groups["t"].Value; l.Add((m.Index, m.Index + m.Length, E("[[") + t + E((harlowe ? "->" : "|") + t + "]]"))); } else { bool ters = m.Groups["ay"].Value == "<-"; var yazi = ters ? m.Groups["b"].Value : m.Groups["a"].Value; l.Add((m.Index, m.Index + m.Length, ters ? E("[[" + m.Groups["a"].Value + "<-") + yazi + E("]]") : E("[[") + yazi + E(m.Groups["ay"].Value + m.Groups["b"].Value + "]]"))); } }
        foreach (Match m in Regex.Matches(h, @"<<[\s\S]*?>>")) { var q = Regex.Match(m.Value, @"^<<(?:link|button|linkreplace|linkappend|linkprepend|click|option|choice|textbox|radiobutton|checkbox)\s+(""(?<t>[^""]*)""|'(?<t>[^']*)')"); if (q.Success && q.Groups["t"].Value.Any(char.IsLetter)) { int a = m.Index + q.Groups["t"].Index; l.Add((m.Index, m.Index + m.Length, E(h[m.Index..a]) + q.Groups["t"].Value + E(h[(a + q.Groups["t"].Length)..(m.Index + m.Length)]))); } else l.Add((m.Index, m.Index + m.Length, E(m.Value))); }
        if (harlowe) for (int i = 0; i < h.Length; i++) { var m = Regex.Match(h[i..], @"^\((?:[a-z][\w-]*):"); if (!m.Success) continue; int k = i, d = 0; bool q = false; for (; k < h.Length; k++) { if (h[k] == '"') q = !q; if (q) continue; if (h[k] == '(') d++; else if (h[k] == ')' && --d == 0) break; } if (k >= h.Length) break; var bag = Regex.Match(h[i..(k + 1)], @"^\(link(?:-goto|-reveal|-repeat|-replace)?:\s*""(?<t>[^""]*)"""); if (bag.Success) { int a = i + bag.Groups["t"].Index; l.Add((i, k + 1, E(h[i..a]) + bag.Groups["t"].Value + E(h[(a + bag.Groups["t"].Length)..(k + 1)]))); } else l.Add((i, k + 1, E(h[i..(k + 1)]))); i = k; }
        foreach (Match m in Regex.Matches(h, @"[$_][A-Za-z]\w*(?:\.\w+|\[[^\]]*\])*")) if (m.Value[0] == '$' || !(m.Index > 0 && char.IsLetterOrDigit(h[m.Index - 1])) && !harlowe && m.Value.Length > 2 && !h[..m.Index].EndsWith("_")) l.Add((m.Index, m.Index + m.Length, E(m.Value))); var sb = new StringBuilder(); int son = 0; foreach (var (b, e, y) in l.OrderBy(x => x.b).ThenByDescending(x => x.e)) { if (b < son) continue; sb.Append(h, son, b - son).Append(y); son = e; } return sb.Append(h, son, h.Length - son).ToString();
    }

    // ================= veri dosyaları =================
    void Dosyalar(List<string> ad)
    {
        var kardes = Dil.Kardesler(ad.Select(x => Path.GetFileName(x))); foreach (var x in ad)
        {
            _b.Iptal.ThrowIfCancellationRequested(); if (x.EndsWith(".ks", StringComparison.OrdinalIgnoreCase)) { Tyrano(x); continue; } if (!MetinDosyasi.Uzantilar.IsMatch(x) || Regex.IsMatch(x, @"\.(?:ini|cfg|properties|toml|dat)$", RegexOptions.IgnoreCase)) continue; byte[] v; try { v = _p.Oku(x); } catch (Exception e) when (e is IOException or NotSupportedException) { continue; } if (v.Length > 40 << 20) continue;
            var md = new MetinDosyasi { Dosya = x, Kardes = kardes, Al = m => { if (m.Yer.Length == 0) m.Yer = x; var s = m.Kaynak; if (_anahtar.Contains(s) && !Suzgec.Cumle(s, 3)) { Sozluk(s, m.Anahtar, m.Yer); return null; } var t = _b.Al(m); if (t != null && _b.Yaz) _yazilan[t] = t; return t; } }; if (md.Gez(v) is { } y && _b.Yaz) _p.Koy(x, y, "metin");
        }
    }
    /// <summary>TyranoScript senaryosu: "#ad", düz metin, [makro], *etiket.</summary>
    void Tyrano(string x)
    {
        var s = Encoding.UTF8.GetString(_p.Oku(x)); var sat = s.Split('\n'); string kim = null; bool d = false, blok = false; for (int i = 0; i < sat.Length; i++)
        {
            var h = sat[i].TrimEnd('\r'); var t = h.TrimStart(); if (Regex.IsMatch(t, @"^\[(?:iscript|html)\b|^@iscript")) blok = true; if (blok) { if (Regex.IsMatch(t, @"\[?(?:endscript|endhtml)\]?")) blok = false; continue; } if (t.Length == 0 || t[0] is ';' or '*' or '/') continue; if (t[0] == '#') { kim = t[1..].Split(':')[0].Trim(); if (kim.Length == 0) kim = null; continue; }
            var y = Regex.Replace(h, @"(?<=\btext\s*=\s*"")[^""]+(?="")|(?<=\btext\s*=\s*')[^']+(?=')", m => Insan(m.Value) && _b.Al(new Metin { Kimlik = $"{x}|{i}|{m.Index}", Kaynak = m.Value, Yer = x, Tur = MetinTuru.Secenek }) is string tt && _b.Yaz ? tt.Replace("\"", "'") : m.Value); if (t[0] != '@') { var kod = Regex.Replace(y, @"\[[^\]]*\]", m => KodEtiketi.Sar(m.Value)); var duz = KodEtiketi.Duz(kod); if (Suzgec.Metin(duz, true) && !Dil.Yabanci(duz) && _b.Al(new Metin { Kimlik = $"{x}|{i}", Kaynak = kod, Konusan = kim, Yer = x, Tur = MetinTuru.Diyalog }) is string dt && _b.Yaz) { y = KodEtiketi.Ac(dt); _yazilan[dt] = y; } } if (y != h) { sat[i] = y + (sat[i].EndsWith('\r') ? "\r" : ""); d = true; }
        }
        if (d && _b.Yaz) _p.Koy(x, Encoding.UTF8.GetBytes(string.Join("\n", sat)), "metin");
    }
    void Fontlar(List<string> ad) { foreach (var x in ad.Where(x => Regex.IsMatch(x, @"\.(?:ttf|otf|woff)$", RegexOptions.IgnoreCase))) try { if (Ttf.Turkcelestir(Ttf.WoffAc(_p.Oku(x)), out var rapor) is { } y) { _b.Say("yazı tipi"); _b.G?.Ayrinti($"{x}: {rapor}"); if (_b.Yaz) _p.Koy(x, y, "yazıtipi"); } } catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException) { _b.G?.Ayrinti($"{x}: yazı tipi okunamadı ({e.Message})"); } }
    void Resimler(List<string> ad) { foreach (var x in ad.Where(x => Regex.IsMatch(x, @"\.(?:png|jpe?g|webp)$", RegexOptions.IgnoreCase))) { _b.Iptal.ThrowIfCancellationRequested(); var v = _p.Oku(x); if (Gorsel.ResimDosyasi.Olcu(v) is not (int en, int boy) || !_b.Resimler.Ilgili(x, en, boy)) continue; if (_b.Resimler.Al(new Resim { Kimlik = x, Ad = Path.GetFileNameWithoutExtension(x), En = en, Boy = boy, Piksel = () => Gorsel.ResimDosyasi.Coz(v) }) is { } y && _b.Yaz) { _p.Koy(x, Gorsel.ResimDosyasi.Kodla(y, en, boy, Path.GetExtension(x)), "görsel"); _b.Say("görsel"); } } }

    // ================= ekran kancası =================
    /// <summary>Sözlük boş değilse her sayfanın ilk betiğinin başına, betik yoksa sayfaya eklenir.</summary>
    void Kanca(Dictionary<string, string> html, List<string> ad)
    {
        if (_soz.Count == 0) return; var js = Isaret + BetikMetni.Replace("@SOZLUK@", JsonSerializer.Serialize(_soz)); var gor = new HashSet<string>(StringComparer.OrdinalIgnoreCase); foreach (var x in html.Keys.ToList())
        {
            var s = html[x]; var ilk = BetikR.Matches(s).FirstOrDefault(m => !Regex.IsMatch(m.Groups["oz"].Value, @"type\s*=\s*[""'](?!text/javascript|module|application/javascript)", RegexOptions.IgnoreCase)); if (ilk != null && Regex.Match(ilk.Groups["oz"].Value, @"\bsrc\s*=\s*[""']?([^""'\s>]+)", RegexOptions.IgnoreCase) is { Success: true } sm && !sm.Groups[1].Value.Contains("//"))
            {
                var y = (Path.GetDirectoryName(x)?.Replace('\\', '/') is { Length: > 0 } k ? k + "/" : "") + WebUtility.UrlDecode(sm.Groups[1].Value.Split('?')[0]); while (Regex.IsMatch(y, @"[^/]+/\.\./")) y = Regex.Replace(y, @"[^/]+/\.\./", ""); y = y.Replace("./", ""); if (_p.Var(y)) { if (!gor.Add(y)) continue; var v = Encoding.UTF8.GetString(_p.Guncel(y)); var us = Regex.Match(v, @"^\uFEFF?\s*(['""])use strict\1;?"); _p.Koy(y, Encoding.UTF8.GetBytes(us.Success ? v[..us.Length] + js + "\n" + v[us.Length..] : js + "\n" + v), "metin"); continue; }
            }
            int yer = Regex.Match(s, @"<head[^>]*>", RegexOptions.IgnoreCase) is { Success: true } hm ? hm.Index + hm.Length : 0; html[x] = s[..yer] + "<script>" + js.Replace("</", "<\\/") + "</script>" + s[yer..];
        }
        _b.Say("ekranda çevrilen söz", _soz.Count);
    }
    /// <summary>Tuval yazıları ve sayfa metinleri gösterilirken sözlükten geçer. Büyük harfli ve sayı içeren hâlleri de tanır.</summary>
    const string BetikMetni = """
        ;(function(){var W=typeof window!=="undefined"?window:null;if(!W||W.__ty)return;W.__ty=1;var S=@SOZLUK@,H=Object.prototype.hasOwnProperty,U={},k;for(k in S)if(H.call(S,k)&&!H.call(S,k.toUpperCase()))U[k.toUpperCase()]=S[k].toLocaleUpperCase("tr-TR");
        function c(s){if(typeof s!=="string"||s.length<2||s.length>4000)return s;if(H.call(S,s))return S[s];if(H.call(U,s))return U[s];var t=s.trim();if(t!==s&&t){var r=c(t);if(r!==t)return s.replace(t,function(){return r})}var m=/^([^\d]*?[A-Za-z][^\d]*?)(\s*[:x]?\s*[+\-]?[\d.,:\/%]+\s*)$/.exec(s);if(m&&(H.call(S,m[1])||H.call(U,m[1])))return(H.call(S,m[1])?S[m[1]]:U[m[1]])+m[2];return s}
        W.__tyCevir=c;var P=W.CanvasRenderingContext2D&&CanvasRenderingContext2D.prototype;if(P)["fillText","strokeText","measureText"].forEach(function(f){var e=P[f];if(e)P[f]=function(){var a=Array.prototype.slice.call(arguments);if(a.length)a[0]=c(typeof a[0]==="string"?a[0]:String(a[0]));return e.apply(this,a)}});
        var D=W.document;if(!D||!W.MutationObserver)return;var Y=/^(?:SCRIPT|STYLE|TEXTAREA|CODE|PRE)$/,O=["title","placeholder","alt","aria-label"];function d(n){if(n.nodeType===3){var p=n.parentNode;if(p&&Y.test(p.nodeName))return;var v=n.nodeValue,r=c(v);if(r!==v)n.nodeValue=r;return}if(n.nodeType!==1||Y.test(n.nodeName))return;O.forEach(function(a){var v=n.getAttribute&&n.getAttribute(a);if(v){var r=c(v);if(r!==v)n.setAttribute(a,r)}});if(n.nodeName==="INPUT"&&/^(?:button|submit|reset)$/i.test(n.type)){var q=c(n.value);if(q!==n.value)n.value=q}for(var x=n.firstChild;x;x=x.nextSibling)d(x)}
        new MutationObserver(function(l){l.forEach(function(m){if(m.type==="childList")for(var i=0;i<m.addedNodes.length;i++)d(m.addedNodes[i]);else d(m.target)})}).observe(D,{childList:true,subtree:true,characterData:true,attributes:true,attributeFilter:O});if(D.documentElement)d(D.documentElement)})();
        """;

    // ================= denetim =================
    void Denetle(List<string> ad)
    {
        if (_b.Ham == null) return; var hep = new HashSet<string>(StringComparer.Ordinal); foreach (var x in ad)
        {
            if (Regex.IsMatch(x, @"\.(?:m?js|html?)$", RegexOptions.IgnoreCase)) { var s = Encoding.UTF8.GetString(_p.Oku(x)); if (Regex.Match(s, @"/\*ty_turkce\*/[\s\S]*?var S=(\{[\s\S]*?\}),H=") is { Success: true } sm) foreach (var q in JsonDocument.Parse(sm.Groups[1].Value.Replace("<\\/", "</")).RootElement.EnumerateObject()) hep.Add(q.Value.GetString()); if (x.EndsWith("js", StringComparison.OrdinalIgnoreCase)) JsTopla(s); else { foreach (Match m in BetikR.Matches(s)) if (m.Groups["ic"].Length is > 8 and < 1_500_000) JsTopla(m.Groups["ic"].Value); hep.Add(s); hep.Add(WebUtility.HtmlDecode(s)); } }
            else if (x.EndsWith(".ks", StringComparison.OrdinalIgnoreCase)) hep.Add(Encoding.UTF8.GetString(_p.Oku(x))); else if (MetinDosyasi.Uzantilar.IsMatch(x)) try { new MetinDosyasi { Dosya = x, Al = m => { hep.Add(m.Kaynak); return null; } }.Gez(_p.Oku(x)); } catch (IOException) { }
        }
        void JsTopla(string s) { foreach (var y in new JsKod(s).Yazilar) hep.Add(y.Birlesik ? Regex.Replace(y.Metin, @"\{\w+\}", "") : y.Metin); } var buyuk = hep.Where(h => h.Length > 200).ToList(); foreach (var h in hep) _b.Ham.Add(h); foreach (var (h, ham) in _yazilan) if (hep.Contains(ham) || hep.Contains(Regex.Replace(ham, @"\{\w+\}", "")) || buyuk.Any(q => q.Contains(ham))) _b.Ham.Add(h);
    }
}
