using System.Buffers.Binary;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;

namespace TurkceYama.Motorlar;

/// <summary>Metin içinde yerleri belli değişiklikler: dokunulmayan her bayt aynı kalır.</summary>
public sealed class Ekleme(string s)
{
    readonly SortedDictionary<int, (int son, string y)> _d = new();
    public string Kaynak => s;
    public bool Var => _d.Count > 0;
    public void Degistir(int bas, int son, string y) => _d[bas] = (son, y);
    public string Sonuc()
    {
        if (_d.Count == 0) return s; var b = new StringBuilder(s.Length + 1024); int k = 0;
        foreach (var (bas, (son, y)) in _d) { if (bas < k) continue; b.Append(s, k, bas - k).Append(y); k = son; }
        return b.Append(s, k, s.Length - k).ToString();
    }
}

/// <summary>
/// Oyunların dil ve veri dosyaları: JSON, CSV/TSV, XML/RESX/XLIFF, PO/MO, anahtar=değer dosyaları, YAML, altyazılar, Yarn Spinner, Ink.
/// Yalnız metnin durduğu yer değiştirilir; dosyanın kalanı birebir korunur. Biçimi tanınmayan dosyaya dokunulmaz.
/// </summary>
public sealed class MetinDosyasi
{
    /// <summary>Kimliklerin öneki (dosyanın oyundaki yolu).</summary>
    public string Dosya = "";
    /// <summary>Dosya bütünüyle dil dosyası: her değer ekranda görünür.</summary>
    public bool DilMi;
    public Func<Metin, string> Al;
    /// <summary>Dosyada hazır Türkçe bulunduysa yeri.</summary>
    public string Resmi;
    /// <summary>Verilen metin sayısı.</summary>
    public int Sayi;
    /// <summary>Oyunda birden çok dil var (İngilizce sütunu/dalı seçildi).</summary>
    public bool CokDilli; bool _konusma;
    /// <summary>Dil.Kardesler sonucu: dosya adı → dili.</summary>
    public Dictionary<string, string> Kardes;

    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    static MetinDosyasi() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static readonly Regex Uzantilar = new(@"\.(?:json5?|jsonc|csv|tsv|txt|xml|resx|xlf|xliff|tmx|po|pot|mo|properties|lang|ini|cfg|loc|ya?ml|srt|vtt|ass|ssa|sbv|yarn|ink|strings|dat|locale|toml)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Dosyanın yeni içeriği; değişen bir şey yoksa null.</summary>
    public byte[] Gez(byte[] v)
    {
        if (v == null || v.Length < 4 || v.Length > 80 << 20) return null;
        if (v.Length > 28 && BinaryPrimitives.ReadUInt32LittleEndian(v) == 0x950412DE) return Mo(v);
        var (k, bom) = KodBul(v); if (k == null) return null; string s; try { s = k.GetString(v, bom, v.Length - bom); } catch (DecoderFallbackException) { return null; }
        var y = GezYazi(s); if (y == null || y == s) return null;
        if (k.CodePage == 1252) k = Utf8;                                     // batı kod sayfasında ğ ş ı yoktur
        var g = k.GetBytes(y); return bom == 0 ? g : v[..bom].Concat(g).ToArray();
    }
    static (Encoding, int) KodBul(byte[] v)
    {
        if (v.Length >= 3 && v[0] == 0xEF && v[1] == 0xBB && v[2] == 0xBF) return (Utf8, 3);
        if (v[0] == 0xFF && v[1] == 0xFE) return (Encoding.Unicode, 2); if (v[0] == 0xFE && v[1] == 0xFF) return (Encoding.BigEndianUnicode, 2);
        int n = Math.Min(v.Length, 4096), cift = 0, tek = 0, kontrol = 0; for (int i = 0; i < n; i++) { if (v[i] == 0) { if (i % 2 == 0) cift++; else tek++; } else if (v[i] < 9 || v[i] is > 13 and < 32 and not 27) kontrol++; }
        if (tek > n / 4 && cift < n / 50) return (Encoding.Unicode, 0); if (cift > n / 4 && tek < n / 50) return (Encoding.BigEndianUnicode, 0);
        if (cift + tek > 0 || kontrol > n / 100 + 1) return (null, 0);         // ikili dosya
        try { Utf8.GetCharCount(v); return (Utf8, 0); } catch (DecoderFallbackException) { return (Encoding.GetEncoding(1252), 0); }
    }

    /// <summary>Bilinen bir metin dosyası uzantısı; değilse boş ("Lobby.yarn_lines_En" gibi varlık adlarında nokta uzantı değildir).</summary>
    string Uzanti => Uzantilar.IsMatch(Dosya) ? Path.GetExtension(Dosya).ToLowerInvariant() : "";

    /// <summary>Metin hâlindeki içerik (Unity TextAsset gibi yerlerde dosya yoktur).</summary>
    public string GezYazi(string s)
    {
        if (string.IsNullOrWhiteSpace(s) || s.Length < 8) return null;
        int b = 0; while (b < s.Length && (char.IsWhiteSpace(s[b]) || s[b] == '\uFEFF')) b++; var u = Uzanti; var bas = s.AsSpan(b, Math.Min(400, s.Length - b)).ToString();
        var fd = Kardes?.GetValueOrDefault(Dosya[(Dosya.LastIndexOfAny(new[] { '/', '|' }) + 1)..]) ?? Dil.Dosyadan(Dosya); if (fd == "x") return null; if (fd == "tr") { Resmi ??= Dosya; return null; }
        if (Dil.Tahmin(s) is { } dil && dil != "en" && !Suzgec.Denetim && !Dil.IngilizceBolumu(s) && !(u is ".csv" or ".tsv" or ".txt" or ".dat" or "" && CokDilliTablo(s))) { if (dil == "tr") Resmi ??= Dosya; return null; }
        _konusma = Dil.Konusma(Dosya, s);
        DilMi |= fd == "en" || Dil.DilYolu(Dosya); var e = new Ekleme(s);
        if (u == ".yarn" || Regex.IsMatch(bas, @"^(?:tags:.*\n|position:.*\n|colorID:.*\n)*title:") && s.Contains("\n---")) Yarn(e);
        else if (bas.StartsWith("{\"inkVersion\"")) Ink(e);
        else if (u is ".srt" or ".vtt" or ".sbv" || Regex.IsMatch(bas, @"^(?:WEBVTT|1\r?\n\d\d:\d\d:\d\d[,.]\d)")) Altyazi(e);
        else if (u is ".ass" or ".ssa" || bas.StartsWith("[Script Info]")) Ass(e);
        else if (u is ".po" or ".pot" || Regex.IsMatch(bas, @"(?:^|\n)msgid ""[\s\S]*?\nmsgstr """)) Po(e);
        else if (bas[0] == '<') Xml(e);
        else if (bas[0] is '{' or '[' && u is not (".ini" or ".cfg" or ".toml") || u is ".json" or ".json5" or ".jsonc") Json(e);
        else if (u is ".ya?ml" or ".yml" or ".yaml") Yaml(e);
        else if (u == ".strings") Strings(e);
        else if (!Tablo(e)) AnahtarDeger(e, u);
        return e.Var ? e.Sonuc() : null;
    }

    string Ver(string kimlik, string s, string anahtar, MetinTuru tur, string yer = null, string konusan = null, string not = null)
    {
        if (_konusma && tur is MetinTuru.Arayuz or MetinTuru.Bilinmiyor or MetinTuru.Ad) tur = MetinTuru.Diyalog; Sayi++; return Al(new Metin { Kimlik = Dosya + "|" + kimlik, Kaynak = s, Tur = tur, Anahtar = anahtar, Yer = Dosya + (yer == null ? "" : ":" + yer), Konusan = konusan, Not = not });
    }

    // ===================== JSON =====================
    sealed class JDeger { public string Yol, Ad, Metin; public int Bas, Son; public JNesne Nesne; public int Sira = -1; public bool DiziIci; }
    sealed class JNesne { public JNesne Ust; public string Ad; public readonly List<JDeger> D = new(); public readonly List<string> Adlar = new(); }

    void Json(Ekleme e)
    {
        var s = e.Kaynak; var deger = new List<JDeger>(); var anahtar = new HashSet<string>(StringComparer.Ordinal); var nesneler = new List<JNesne>(); int i = 0;
        try { JOku("", null, null, false, -1); } catch (Exception x) when (x is IndexOutOfRangeException or FormatException) { return; }
        void Bosluk() { while (i < s.Length) { if (char.IsWhiteSpace(s[i]) || s[i] == '\uFEFF') i++; else if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '/') { while (i < s.Length && s[i] != '\n') i++; } else if (s[i] == '/' && i + 1 < s.Length && s[i + 1] == '*') { i = s.IndexOf("*/", i + 2, StringComparison.Ordinal) + 2; if (i < 2) throw new FormatException(); } else break; } }
        string Dizgi() { char t = s[i]; int b = ++i; while (s[i] != t) { if (s[i] == '\\') i++; i++; } var ham = s[b..i]; i++; return JCoz(ham); }
        void JOku(string yol, string ad, JNesne ust, bool dizi, int sira)
        {
            Bosluk(); char c = s[i];
            if (c == '{')
            {
                i++; var n = new JNesne { Ust = ust, Ad = ad }; nesneler.Add(n);
                while (true)
                {
                    Bosluk(); if (s[i] == '}') { i++; return; } if (s[i] == ',') { i++; continue; }
                    string k; if (s[i] is '"' or '\'') k = Dizgi(); else { int b = i; while (s[i] != ':' && !char.IsWhiteSpace(s[i])) i++; k = s[b..i]; }
                    Bosluk(); if (s[i] != ':') throw new FormatException(); i++; anahtar.Add(k); n.Adlar.Add(k); JOku(yol + "/" + k, k, n, false, -1);
                }
            }
            if (c == '[') { i++; int no = 0; while (true) { Bosluk(); if (s[i] == ']') { i++; return; } if (s[i] == ',') { i++; continue; } JOku(yol + "/" + no, ad, ust, true, no); no++; } }
            if (c is '"' or '\'') { int b = i; var m = Dizgi(); var d = new JDeger { Yol = yol, Ad = ad, Metin = m, Bas = b, Son = i, Nesne = ust, DiziIci = dizi, Sira = sira }; deger.Add(d); ust?.D.Add(d); return; }
            int o = i; while (i < s.Length && s[i] is not (',' or '}' or ']') && !char.IsWhiteSpace(s[i])) i++; if (i == o) throw new FormatException();
        }
        if (deger.Count == 0) return; bool ascii = !s.Any(c => c > 127) && s.Contains("\\u");
        // çok dilli dosya: anahtarları dil kodu olan nesnelerde yalnız İngilizce dal
        var dilNesne = new Dictionary<JNesne, string>();
        foreach (var n in nesneler) { var en = n.Adlar.FirstOrDefault(Dil.Ingilizce); if (en != null && n.Adlar.Count(x => Dil.Baska(x) || Dil.Turkce(x)) >= 1 && n.Adlar.Count(x => Dil.Baska(x) || Dil.Turkce(x) || Dil.Ingilizce(x)) * 2 >= n.Adlar.Count) dilNesne[n] = en; }
        if (dilNesne.Count > 0) CokDilli = true;
        string DilDali(JDeger d) { if (d.Nesne != null && dilNesne.ContainsKey(d.Nesne) && d.Ad != null) return d.Ad; for (var n = d.Nesne; n != null; n = n.Ust) if (n.Ust != null && dilNesne.ContainsKey(n.Ust)) return n.Ad; return null; }
        // aynı değer hem ad alanında hem başka bir alanda/anahtarda geçiyorsa kimliktir ("Iron Sword" başka yerde aranıyor)
        var baskaAlan = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal); foreach (var d in deger) { if (!baskaAlan.TryGetValue(d.Metin, out var h)) baskaAlan[d.Metin] = h = new(); h.Add(d.Ad ?? ""); }
        int insan = deger.Count(d => Suzgec.Metin(d.Metin, true) && d.Metin.Contains(' ')); bool dilli = DilMi || dilNesne.Count > 0 || Dil.Dosyadan(Dosya) == "en";
        // yalnız "anahtar": "metin" çiftlerinden oluşan düz dosya da dil dosyasıdır
        if (!dilli && nesneler.Count <= 3 && deger.Count >= 15 && deger.Count(d => !d.DiziIci && Regex.IsMatch(d.Ad ?? "", @"^[\w.\-/ ]+$")) == deger.Count && insan * 3 > deger.Count) dilli = true;
        var trSay = 0;
        for (int q = 0; q < deger.Count; q++)
        {
            var d = deger[q]; var dal = DilDali(d);
            if (dal != null && !Dil.Ingilizce(dal)) { if (Dil.Turkce(dal) && d.Metin.Trim().Length > 0 && ++trSay == 10) Resmi = Dosya; continue; }
            if (!Suzgec.Metin(d.Metin, true)) continue; var alan = Alan.Bak(d.Ad); bool tamDil = dal != null || dilli;
            if (tamDil && dal == null && d.Nesne != null && d.Nesne.Adlar.Count > 1 && alan == Alan.Durum.Ic && !d.Metin.Contains(' ') && nesneler.Count > 3) continue;     // {"id": "...", "text": "..."}
            if (!tamDil)
            {
                if (alan == Alan.Durum.Ic && !Suzgec.Cumle(d.Metin, 5)) continue; if (alan == Alan.Durum.Belirsiz && !Suzgec.Cumle(d.Metin, 4)) continue; if (alan == Alan.Durum.Gorunur && !Suzgec.Metin(d.Metin)) continue;
                if (Regex.IsMatch(d.Metin, "^[a-z][a-z0-9]*$") && !Alan.Guclu(d.Ad)) continue;                                    // tek küçük harfli sözcük: çoğu zaman kimliktir
                if (!d.Metin.Contains(' ') && (anahtar.Contains(d.Metin) || baskaAlan[d.Metin].Count > 1)) continue;
                if (Alan.AdMi(d.Ad) && (anahtar.Contains(d.Metin) || baskaAlan[d.Metin].Count > 1 || !d.Nesne.Adlar.Any(x => Alan.Bak(x) == Alan.Durum.Gorunur && !Alan.AdMi(x)))) continue;
            }
            string kon = d.Nesne?.D.FirstOrDefault(x => x != d && Alan.KonusanMi(x.Ad) && x.Metin.Length is > 0 and < 40)?.Metin; var yol = d.Yol.Split('/', StringSplitOptions.RemoveEmptyEntries); var yer = yol.Length > 1 ? yol[0] : null;
            // satır satır saklanan paragraf
            if (d.DiziIci && d.Sira == 0)
            {
                int son = q + 1; while (son < deger.Count && deger[son].DiziIci && deger[son].Sira == son - q && deger[son].Nesne == d.Nesne && deger[son].Ad == d.Ad) son++;
                var l = deger.GetRange(q, son - q).Select(x => x.Metin).ToList(); var ara = s[d.Bas..deger[son - 1].Son];
                if (l.Count >= 2 && SatirDizisi.Akan(l) && !ara.Contains('[') && !ara.Contains('{') | dilli)
                {
                    int gen = Math.Max(20, (int)Math.Ceiling(SatirDizisi.Genislik(l) * 1.12)); Sayi++;
                    var tr = Al(new Metin { Kimlik = Dosya + "|" + d.Yol, Kaynak = SatirDizisi.Birlestir(l, false), Tur = Alan.Tur(d.Yol, string.Join(" ", l)), Anahtar = Kisa(d.Yol), Yer = Dosya + (yer == null ? "" : ":" + yer), Konusan = kon, Sarili = true, SatirGenisligi = gen, SatirSayisi = l.Count });
                    if (tr != null) { var y = SatirDizisi.Bol(tr, 0, false); while (y.Count < l.Count) y.Add(""); e.Degistir(d.Bas, deger[son - 1].Son, string.Join(ara.Contains('\n') ? ",\n" : ", ", y.Select(x => JKac(x, ascii)))); }
                    q = son - 1; continue;
                }
            }
            if (Ver(d.Yol, d.Metin, Kisa(d.Yol), Alan.Tur(tamDil ? d.Yol : d.Ad, d.Metin), yer, kon) is string t && t != d.Metin) e.Degistir(d.Bas, d.Son, s[d.Bas] == '\'' ? "'" + JKac(t, ascii)[1..^1].Replace("\\\"", "\"").Replace("'", "\\'") + "'" : JKac(t, ascii));
        }
    }
    static string Kisa(string yol) { var p = yol.Split('/', StringSplitOptions.RemoveEmptyEntries); return string.Join("/", p.Skip(Math.Max(0, p.Length - 3))); }
    internal static string JCoz(string s)
    {
        if (!s.Contains('\\')) return s; var b = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++) { if (s[i] != '\\' || i + 1 >= s.Length) { b.Append(s[i]); continue; } char c = s[++i]; switch (c) { case 'n': b.Append('\n'); break; case 'r': b.Append('\r'); break; case 't': b.Append('\t'); break; case 'b': b.Append('\b'); break; case 'f': b.Append('\f'); break; case 'u' when i + 4 < s.Length + 0 && int.TryParse(s.AsSpan(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out var u): b.Append((char)u); i += 4; break; default: b.Append(c); break; } }
        return b.ToString();
    }
    internal static string JKac(string s, bool ascii = false)
    {
        var b = new StringBuilder(s.Length + 8).Append('"');
        foreach (var c in s) switch (c) { case '"': b.Append("\\\""); break; case '\\': b.Append("\\\\"); break; case '\n': b.Append("\\n"); break; case '\r': b.Append("\\r"); break; case '\t': b.Append("\\t"); break; default: if (c < 32 || ascii && c > 126) b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c); break; }
        return b.Append('"').ToString();
    }

    // ===================== CSV / TSV =====================
    sealed class Hucre { public int Bas, Son; public string Deger; public bool Tirnak; }
    bool Tablo(Ekleme e)
    {
        var s = e.Kaynak; int ss = s.IndexOf('\n'); if (ss < 3) return false; var ilk = s[..ss]; if (ilk.StartsWith("sep=")) { int s2 = s.IndexOf('\n', ss + 1); if (s2 < 0) return false; ilk = s[(ss + 1)..s2]; }
        char ay = new[] { '\t', ';', ',', '|' }.OrderByDescending(c => ilk.Count(x => x == c)).First(); if (!ilk.Contains(ay)) return false;
        var sat = TabloOku(s, ay); if (sat.Count > 0 && sat[0].Count == 1 && sat[0][0].Deger.StartsWith("sep=")) sat.RemoveAt(0); if (sat.Count < 3) return false;
        // başlık ilk satırlardan birindedir (üstünde açıklama satırları olabilir)
        int bs = -1, en = -1; for (int i = 0; i < Math.Min(4, sat.Count); i++) { en = sat[i].Count(h => Dil.Ingilizce(h.Deger)) == 1 ? sat[i].FindIndex(Math.Min(1, sat[i].Count - 1), h => Dil.Ingilizce(h.Deger)) : -1; if (en >= 0) { bs = i; break; } }
        var uz = Uzanti; int gen = sat.GroupBy(r => r.Count).OrderByDescending(g => g.Count()).First().Key; if (gen < 2) return false;
        if (en < 0 && SutunDilleri(sat, gen) is { } sd)
        {
            // başlıksız çok dilli tablo: anahtar, "Привет", "Hello", "Hallo" ... sütunların dili içeriklerinden anlaşılır
            CokDilli = true; if (Array.IndexOf(sd, "tr") >= 0) Resmi = Dosya; TabloSutun(e, sat, 0, Array.IndexOf(sd, "en"), 0, ay, null, true); return true;
        }
        if (en < 0)
        {
            // dil sütunu yok: tablo gibi duruyorsa ve sütun çoğunlukla insan metniyse o sütun(lar)
            if (sat.Count(r => r.Count == gen) * 10 < sat.Count * 8 || uz is not (".csv" or ".tsv" or ".txt" or "") || !DilMi && uz is not (".csv" or ".tsv")) return false;
            var baslik = sat[0]; bool basVar = baslik.All(h => !h.Deger.Contains("  ") && h.Deger.Length < 40) && baslik.Any(h => Alan.Bak(h.Deger) != Alan.Durum.Belirsiz); int bulunan = 0;
            for (int k = 0; k < gen; k++)
            {
                var ad = basVar && k < baslik.Count ? baslik[k].Deger.Trim() : null; var dol = sat.Skip(basVar ? 1 : 0).Where(r => r.Count > k && r[k].Deger.Trim().Length > 0).Select(r => r[k].Deger).ToList(); if (dol.Count < 2) continue;
                double oran = dol.Count(x => Suzgec.Metin(x) && x.Contains(' ')) / (double)dol.Count; var d = Alan.Bak(ad); if (d == Alan.Durum.Ic || ad != null && (Dil.Baska(ad) || Dil.Turkce(ad)) || (d == Alan.Durum.Gorunur ? oran < 0.15 : oran < 0.6)) continue;
                bulunan++; TabloSutun(e, sat, basVar ? 1 : 0, k, 0, ay, ad ?? "sütun" + k, d == Alan.Durum.Gorunur);
            }
            return bulunan > 0;
        }
        var bas = sat[bs]; int tr = bas.FindIndex(h => Dil.Turkce(h.Deger)); if (tr > 0 && sat.Skip(bs + 1).Count(r => r.Count > tr && r[tr].Deger.Trim().Length > 0) > sat.Count / 2) Resmi = Dosya;
        int diger = bas.Count(h => Dil.Baska(h.Deger)); if (diger > 0) CokDilli = true; if (diger == 0 && !DilMi && !Regex.IsMatch(bas[0].Deger.Trim(), @"^\W*(?:id|key|keys|name|term|string.?id|tag|label|identifier|code)?\W*$", RegexOptions.IgnoreCase)) return false;
        TabloSutun(e, sat, bs + 1, en, 0, ay, null, true); return true;
    }
    /// <summary>Sütunların dilleri; İngilizceden başka en az bir dil yoksa null.</summary>
    static string[] SutunDilleri(List<List<Hucre>> sat, int gen)
    {
        if (gen < 3) return null; var r = new string[gen]; for (int k = 0; k < gen; k++) { var sb = new StringBuilder(); foreach (var l in sat) if (l.Count == gen && sb.Length < 200_000) sb.Append(l[k].Deger).Append('\n'); var t = sb.ToString(); r[k] = t.Count(c => c is >= '\u0400' and < '\u0530' or >= '\u3040' and < '\uD7A4') * 3 > t.Length ? "x" : Dil.Tahmin(t); }
        return r.Count(x => x == "en") == 1 && r.Any(x => x != null && x != "en") ? r : null;
    }
    static bool CokDilliTablo(string s)
    {
        int ss = s.IndexOf('\n'); if (ss < 3) return false; var ilk = s[..ss]; var ay = new[] { '\t', ';', ',', '|' }.OrderByDescending(c => ilk.Count(x => x == c)).First(); if (ilk.Count(x => x == ay) < 2) return false; var sat = TabloOku(s, ay); return sat.Count >= 3 && SutunDilleri(sat, sat.GroupBy(r => r.Count).OrderByDescending(g => g.Count()).First().Key) != null;
    }
    void TabloSutun(Ekleme e, List<List<Hucre>> sat, int ilk, int k, int anahtar, char ay, string ad, bool ekranda)
    {
        int kon = ilk > 0 ? sat[ilk - 1].FindIndex(h => Alan.KonusanMi(h.Deger.Trim())) : -1;
        for (int r = ilk; r < sat.Count; r++)
        {
            if (sat[r].Count <= k) continue; var h = sat[r][k]; if (!Suzgec.Metin(h.Deger, ekranda)) continue; var a = k != anahtar ? sat[r][anahtar].Deger.Trim() : null; if (a is { Length: > 80 }) a = null;
            var t = Ver((string.IsNullOrEmpty(a) ? r.ToString() : a) + (ad == null ? "" : "/" + ad), h.Deger.Replace("\r\n", "\n"), a ?? ad, Alan.Tur(string.IsNullOrEmpty(a) ? ad : a, h.Deger), Bolum(a), kon >= 0 && kon != k && kon < sat[r].Count ? sat[r][kon].Deger.Trim() : null); if (t == null || t == h.Deger) continue;
            if (h.Deger.Contains("\r\n")) t = t.Replace("\n", "\r\n"); e.Degistir(h.Bas, h.Son, h.Tirnak || t.Contains(ay) || t.Contains('"') || t.Contains('\n') ? "\"" + t.Replace("\"", "\"\"") + "\"" : t);
        }
    }
    /// <summary>"menu.main.play" → "menu": aynı bölümdeki metinler birbirine bağlam olur.</summary>
    static string Bolum(string a) { if (string.IsNullOrEmpty(a)) return null; int i = a.IndexOfAny(new[] { '.', '/', '_', ':' }); return i is > 1 and < 40 ? a[..i] : null; }
    static List<List<Hucre>> TabloOku(string s, char ay)
    {
        var l = new List<List<Hucre>>(); int i = 0;
        while (i < s.Length)
        {
            var r = new List<Hucre>();
            while (true)
            {
                var h = new Hucre { Bas = i };
                if (i < s.Length && s[i] == '"')
                {
                    h.Tirnak = true; var sb = new StringBuilder(); i++; while (i < s.Length) { if (s[i] == '"') { if (i + 1 < s.Length && s[i + 1] == '"') { sb.Append('"'); i += 2; continue; } i++; break; } sb.Append(s[i++]); }
                    while (i < s.Length && s[i] != ay && s[i] != '\n' && s[i] != '\r') i++; h.Deger = sb.ToString();
                }
                else { while (i < s.Length && s[i] != ay && s[i] != '\n' && s[i] != '\r') i++; h.Deger = s[h.Bas..i]; }
                h.Son = i; r.Add(h); if (i < s.Length && s[i] == ay) { i++; continue; } break;
            }
            if (i < s.Length && s[i] == '\r') i++; if (i < s.Length && s[i] == '\n') i++; l.Add(r);
        }
        return l;
    }

    // ===================== XML =====================
    static readonly Regex XmlDugum = new(@"<!--[\s\S]*?-->|<!\[CDATA\[(?<cd>[\s\S]*?)\]\]>|<\?[\s\S]*?\?>|<!DOCTYPE[^>]*>|<(?<kapa>/)?(?<ad>[A-Za-z_][\w.:\-]*)(?<oz>(?:\s+[\w.:\-]+\s*=\s*(?:""[^""]*""|'[^']*'))*)\s*(?<tek>/)?>", RegexOptions.Compiled);
    static readonly Regex XmlOz = new(@"([\w.:\-]+)\s*=\s*(""[^""]*""|'[^']*')", RegexOptions.Compiled);
    static readonly Regex Bicem = new(@"^(?:b|i|u|br|color|font|size|strong|em|p|span|a|sprite|img|link|nobr|sub|sup|mark|s|c|style|align|wave|shake|w|r|t|speed|pause|h\d|li|ul|html)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    sealed class XOge { public string Ad; public Dictionary<string, (string d, int b, int s)> Oz; public int Icerik; public bool Alt; public string Dil, Anahtar; public int No; }
    void Xml(Ekleme e)
    {
        var s = e.Kaynak; var yig = new Stack<XOge>(); int no = 0; var aday = new List<(XOge o, int b, int s, bool cd, string yol, string dil)>(); var ozAday = new List<(XOge o, string ad, string d, int b, int s, string yol)>();
        foreach (Match m in XmlDugum.Matches(s))
        {
            if (m.Groups["cd"].Success) { if (yig.Count > 0 && Suzgec.Metin(m.Groups["cd"].Value, true)) aday.Add((yig.Peek(), m.Groups["cd"].Index, m.Groups["cd"].Index + m.Groups["cd"].Length, true, Yol(), Dl())); if (yig.Count > 0) yig.Peek().Alt = true; continue; }
            if (!m.Groups["ad"].Success) continue; var ad = m.Groups["ad"].Value;
            if (m.Groups["kapa"].Success)
            {
                if (yig.Count == 0) continue; if (yig.Peek().Ad != ad) { if (Bicem.IsMatch(ad) || !yig.Any(x => x.Ad == ad)) continue; while (yig.Peek().Ad != ad) yig.Pop(); }
                var o = yig.Peek(); if (!o.Alt && m.Index > o.Icerik) aday.Add((o, o.Icerik, m.Index, false, Yol(), Dl())); yig.Pop(); continue;
            }
            if (yig.Count > 0 && Bicem.IsMatch(ad) && !m.Groups["oz"].Value.Contains("key")) { var ust = yig.Peek(); if (s[ust.Icerik..m.Index].Any(char.IsLetterOrDigit) || s.AsSpan(m.Index + m.Length).TrimStart() is { Length: > 0 } dv && dv[0] != '<') continue; }     // metnin içindeki biçim etiketi
            if (yig.Count > 0) yig.Peek().Alt = true; var y = new XOge { Ad = ad, Icerik = m.Index + m.Length, No = no++, Oz = new() };
            foreach (Match a in XmlOz.Matches(s, m.Index).TakeWhile(a => a.Index < m.Index + m.Length)) { var v = a.Groups[2]; y.Oz[a.Groups[1].Value] = (WebUtility.HtmlDecode(v.Value[1..^1]), v.Index + 1, v.Index + v.Length - 1); }
            y.Anahtar = new[] { "key", "id", "name", "Key", "Id", "ID", "Name", "token", "tag", "resname" }.Select(k => y.Oz.TryGetValue(k, out var q) ? q.d : null).FirstOrDefault(x => x != null); y.Dil = new[] { "lang", "xml:lang", "language", "culture", "locale", "code" }.Select(k => y.Oz.TryGetValue(k, out var q) ? q.d : null).FirstOrDefault(x => x != null);
            if (Dil.Ingilizce(ad) || Dil.Baska(ad) && ad.Length > 2 || Dil.Turkce(ad)) y.Dil ??= ad; yig.Push(y); foreach (var (k, q) in y.Oz) if (Suzgec.Metin(q.d, true)) ozAday.Add((y, k, q.d, q.b, q.s, Yol()));
            if (m.Groups["tek"].Success) yig.Pop();
        }
        string Yol() => string.Join("/", yig.Reverse().Skip(1).Select(o => o.Anahtar ?? o.Ad)); string Dl() => yig.Select(o => o.Dil).FirstOrDefault(x => x != null && (Dil.Ingilizce(x) || Dil.Baska(x) || Dil.Turkce(x)));
        if (aday.Any(a => a.dil != null && Dil.Baska(a.dil))) CokDilli = true; if (aday.Count(a => a.dil != null && Dil.Turkce(a.dil)) >= 10) Resmi = Dosya;
        // aynı etiketli kardeşlerin değerleri çoğunlukla insan metniyse o etiket metin taşır
        foreach (var g in aday.Where(a => a.dil == null || Dil.Ingilizce(a.dil)).GroupBy(a => a.o.Ad))
        {
            var l = g.Select(a => (a, m: a.cd ? s[a.b..a.s] : WebUtility.HtmlDecode(s[a.b..a.s]))).ToList(); var d = Alan.Bak(g.Key); int insan = l.Count(x => Suzgec.Metin(x.m, true)), bosluklu = l.Count(x => x.m.Trim().Contains(' ') && Suzgec.Metin(x.m, true));
            bool kabul = g.Any(a => a.dil != null) || DilMi && d != Alan.Durum.Ic || l.Any(x => x.a.o.Anahtar != null) && insan * 2 > l.Count && bosluklu * 5 > l.Count || d == Alan.Durum.Gorunur && insan * 3 > l.Count; 
            foreach (var (a, m) in l)
            {
                if (!Suzgec.Metin(m, true) || !kabul && !Suzgec.Cumle(m, 5)) continue; if (a.o.Ad is "source" && s.Contains("<target")) continue;             // XLIFF: target çevrilir
                int bb = a.b, sn = a.s; while (bb < sn && char.IsWhiteSpace(s[bb])) bb++; while (sn > bb && char.IsWhiteSpace(s[sn - 1])) sn--; var ham = s[bb..sn]; bool etiketli = !a.cd && ham.Contains('<'); var kay = a.cd ? ham : etiketli ? ham : WebUtility.HtmlDecode(ham);
                var t = Ver(a.yol + (a.o.Anahtar == null ? "#" + a.o.No : ""), kay, a.o.Anahtar ?? a.o.Ad, Alan.Tur((a.o.Anahtar ?? "") + " " + a.o.Ad, kay), Bolum(a.o.Anahtar)); if (t == null || t == kay) continue; e.Degistir(bb, sn, a.cd || etiketli ? t : t.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"));
            }
        }
        foreach (var g in ozAday.GroupBy(a => (a.o.Ad, a.ad)))
        {
            if (Dil.Baska(g.Key.ad) || Dil.Turkce(g.Key.ad)) { if (Dil.Turkce(g.Key.ad) && g.Count() > 10) Resmi = Dosya; continue; }
            var d = Dil.Ingilizce(g.Key.ad) ? Alan.Durum.Gorunur : Alan.Bak(g.Key.ad); if (d != Alan.Durum.Gorunur || Alan.AdMi(g.Key.ad) && !g.Any(a => a.o.Oz.Keys.Any(k => Alan.Bak(k) == Alan.Durum.Gorunur && k != g.Key.ad))) { if (!g.Any(a => Suzgec.Cumle(a.d, 5))) continue; d = Alan.Durum.Belirsiz; }
            foreach (var a in g) { if (d == Alan.Durum.Belirsiz && !Suzgec.Cumle(a.d, 5)) continue; var t = Ver(a.yol + "@" + a.ad + "#" + a.o.No, a.d, a.o.Anahtar ?? a.ad, Alan.Tur(a.ad, a.d)); if (t != null && t != a.d) e.Degistir(a.b, a.s, t.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&apos;").Replace("\n", "&#10;")); }
        }
    }

    // ===================== PO / MO =====================
    static readonly Regex PoSatir = new(@"^(msgctxt|msgid_plural|msgid|msgstr(?:\[\d\])?)\s+", RegexOptions.Compiled);
    void Po(Ekleme e)
    {
        var s = e.Kaynak; int i = 0; string ctx = null, id = null; string not = null;
        while (i < s.Length)
        {
            int ss = s.IndexOf('\n', i); if (ss < 0) ss = s.Length; var satir = s[i..ss].TrimEnd('\r'); var m = PoSatir.Match(satir);
            if (!m.Success) { if (satir.StartsWith("#.")) not = satir[2..].Trim(); if (satir.Length == 0) { ctx = id = not = null; } i = ss + 1; continue; }
            int b = i + m.Length, son = b; var v = new StringBuilder(); int k = b;
            while (k < s.Length && s[k] == '"') { int t = k + 1; while (t < s.Length && s[t] != '"') { if (s[t] == '\\') t++; t++; } v.Append(JCoz(s[(k + 1)..Math.Min(t, s.Length)])); son = Math.Min(t + 1, s.Length); k = son; while (k < s.Length && char.IsWhiteSpace(s[k])) k++; }
            var ad = m.Groups[1].Value; var d = v.ToString(); if (ad == "msgctxt") ctx = d; else if (ad == "msgid") id = d;
            else if (ad.StartsWith("msgstr") && !string.IsNullOrEmpty(id)) { var kay = Suzgec.Metin(d, true) ? d : id; if (Suzgec.Metin(kay, true) && Ver((ctx == null ? "" : ctx + "/") + id + (ad.Length > 6 ? ad[6..] : ""), kay, ctx ?? (id.Contains(' ') ? null : id), Alan.Tur(ctx, kay), Bolum(ctx), null, not) is string t) e.Degistir(b, son, JKac(t)); }
            i = Math.Max(ss + 1, son);
        }
    }
    byte[] Mo(byte[] v)
    {
        uint U(int o) => BinaryPrimitives.ReadUInt32LittleEndian(v.AsSpan(o)); int n = (int)U(8), o1 = (int)U(12), o2 = (int)U(16); if (n > 500000 || o2 + n * 8 > v.Length) return null; var l = new List<(byte[] id, byte[] str)>(); bool deg = false;
        for (int i = 0; i < n; i++)
        {
            var id = v.AsSpan((int)U(o1 + i * 8 + 4), (int)U(o1 + i * 8)).ToArray(); var st = v.AsSpan((int)U(o2 + i * 8 + 4), (int)U(o2 + i * 8)).ToArray(); var ids = Encoding.UTF8.GetString(id); var sts = Encoding.UTF8.GetString(st); int c = ids.IndexOf('\u0004'); var ctx = c >= 0 ? ids[..c] : null; var tekil = ids[(c + 1)..].Split('\0')[0];
            if (tekil.Length > 0) { var par = sts.Split('\0'); for (int p = 0; p < par.Length; p++) { var kay = Suzgec.Metin(par[p], true) ? par[p] : tekil; if (Suzgec.Metin(kay, true) && Ver((ctx == null ? "" : ctx + "/") + tekil + (p > 0 ? "[" + p + "]" : ""), kay, ctx ?? (tekil.Contains(' ') ? null : tekil), Alan.Tur(ctx, kay)) is string t) { par[p] = t; deg = true; } } st = Encoding.UTF8.GetBytes(string.Join('\0', par)); }
            l.Add((id, st));
        }
        if (!deg) return null; var m = new MemoryStream(); var w = new BinaryWriter(m); w.Write(0x950412DEu); w.Write(0); w.Write(n); w.Write(28); w.Write(28 + n * 8); w.Write(0); w.Write(28 + n * 16); int k = 28 + n * 16; foreach (var (id, _) in l) { w.Write(id.Length); w.Write(k); k += id.Length + 1; } foreach (var (_, st) in l) { w.Write(st.Length); w.Write(k); k += st.Length + 1; } foreach (var (id, _) in l) { w.Write(id); w.Write((byte)0); } foreach (var (_, st) in l) { w.Write(st); w.Write((byte)0); } return m.ToArray();
    }

    // ===================== anahtar = değer =====================
    static readonly Regex KvSatir = new(@"^(?<k>[ \t]*[""']?[\w.\-/:$@ \[\]]{1,120}?[""']?[ \t]*(?:=|:|\t)[ \t]*)(?<v>\S.*?)[ \t]*$", RegexOptions.Compiled);
    void AnahtarDeger(Ekleme e, string uz)
    {
        var s = e.Kaynak; var l = new List<(int b, string k, string v, int vb)>(); int dolu = 0;
        for (int i = 0; i < s.Length;) { int ss = s.IndexOf('\n', i); if (ss < 0) ss = s.Length; var satir = s[i..ss].TrimEnd('\r'); var t = satir.Trim(); if (t.Length > 0 && t[0] is not ('#' or ';' or '[' or '!') && !t.StartsWith("//")) { dolu++; var m = KvSatir.Match(satir); if (m.Success) l.Add((i, Regex.Replace(m.Groups["k"].Value, @"[\s=:""']+$", "").Trim(' ', '\t', '"', '\''), m.Groups["v"].Value, i + m.Groups["v"].Index)); } i = ss + 1; }
        int insan = l.Count(x => Suzgec.Metin(x.v, true)), bosluklu = l.Count(x => Suzgec.Metin(x.v, true) && x.v.Contains(' ')); bool anahtarli = l.Count >= 5 && l.Count * 10 >= dolu * 8 && (DilMi ? insan * 2 >= l.Count : insan * 10 >= l.Count * 7 && bosluklu * 10 >= l.Count * 3);
        if (anahtarli)
        {
            foreach (var (_, k, v, vb) in l)
            {
                bool tirnak = v.Length >= 2 && v[0] is '"' or '\'' && v.TrimEnd(',', ';')[^1] == v[0]; int uzun = v.Length; if (tirnak) uzun = v.TrimEnd(',', ';').Length; var ic = tirnak ? JCoz(v[1..(uzun - 1)]) : v.Contains("\\n") || v.Contains("\\u") ? JCoz(v) : v; if (!Suzgec.Metin(ic, true)) continue;
                if (Ver(k, ic, k, Alan.Tur(k, ic), Bolum(k)) is string t && t != ic) e.Degistir(vb, vb + uzun, tirnak ? v[0] + JKac(t)[1..^1] + v[0] : t.Replace("\r", "").Replace("\n", "\\n"));
            }
            return;
        }
        // düz konuşma/kitap metni: yalnız açıkça dil dosyasıysa ve satırlar gerçek cümleyse
        if (!DilMi || uz is not (".txt" or "" or ".dat" or ".loc")) return; var satirlar = new List<(int b, string s)>(); for (int i = 0; i < s.Length;) { int ss = s.IndexOf('\n', i); if (ss < 0) ss = s.Length; var t = s[i..ss].TrimEnd('\r'); if (t.Trim().Length > 0) satirlar.Add((i, t)); i = ss + 1; }
        if (satirlar.Count < 3 || satirlar.Count(x => Suzgec.Cumle(x.s, 3)) * 10 < satirlar.Count * 6) return; int no = 0;
        foreach (var (b, t) in satirlar) { no++; if (Suzgec.Metin(t, true) && Ver(no.ToString(), t, null, MetinTuru.Anlati) is string y && y != t) e.Degistir(b, b + t.Length, y.Replace("\n", " ")); }
    }
    static readonly Regex StringsR = new(@"""((?:[^""\\]|\\.)*)""\s*=\s*""((?:[^""\\]|\\.)*)""\s*;", RegexOptions.Compiled);
    void Strings(Ekleme e) { foreach (Match m in StringsR.Matches(e.Kaynak)) { var v = JCoz(m.Groups[2].Value); var k = JCoz(m.Groups[1].Value); if (Suzgec.Metin(v, true) && Ver(k, v, k, Alan.Tur(k, v), Bolum(k)) is string t && t != v) e.Degistir(m.Groups[2].Index, m.Groups[2].Index + m.Groups[2].Length, JKac(t)[1..^1]); } }

    // ===================== YAML =====================
    static readonly Regex YamlSatir = new(@"^(?<g>[ ]*)(?:- +)?(?:(?<k>[\w.\-/ ]+|""[^""]+""|'[^']+')(?<a>:\d* +|:\d*$))?(?<v>.*)$", RegexOptions.Compiled);
    void Yaml(Ekleme e)
    {
        var s = e.Kaynak; var yol = new List<(int g, string k)>(); int i = 0, no = 0; string kokDil = null;
        while (i < s.Length)
        {
            int ss = s.IndexOf('\n', i); if (ss < 0) ss = s.Length; var satir = s[i..ss].TrimEnd('\r'); int bas = i; i = ss + 1; no++; if (satir.Trim().Length == 0 || satir.TrimStart()[0] is '#' or '%' || satir.Trim() is "---" or "...") continue;
            var m = YamlSatir.Match(satir); if (!m.Success) continue; int g = m.Groups["g"].Length + (satir.TrimStart().StartsWith("- ") ? 2 : 0); while (yol.Count > 0 && yol[^1].g >= g) yol.RemoveAt(yol.Count - 1); var k = m.Groups["k"].Success ? m.Groups["k"].Value.Trim(' ', '"', '\'') : null; if (k != null) yol.Add((g, k));
            if (yol.Count > 0) { var kd = Regex.Replace(yol[0].k, "^l_", ""); kokDil = Dil.Ingilizce(kd) ? "en" : Dil.Turkce(kd) ? "tr" : Dil.Baska(kd) ? "x" : null; } if (kokDil == "x") continue; if (kokDil == "tr") { Resmi ??= Dosya; continue; }
            var v = m.Groups["v"].Value.TrimEnd(); int vb = bas + m.Groups["v"].Index; if (v.Length == 0) continue; var y = string.Join("/", yol.Select(x => x.k)); if (k == null) y += "/" + no; bool acik = DilMi || kokDil == "en" || Alan.Bak(k ?? (yol.Count > 0 ? yol[^1].k : null)) == Alan.Durum.Gorunur;
            if (v[0] is '|' or '>')
            {
                // blok metin: girintili satırlar
                int b2 = i, son = i, gi = -1; var l = new List<string>(); while (b2 < s.Length) { int s2 = s.IndexOf('\n', b2); if (s2 < 0) s2 = s.Length; var t2 = s[b2..s2].TrimEnd('\r'); int g2 = t2.Length - t2.TrimStart(' ').Length; if (t2.Trim().Length > 0) { if (gi < 0) gi = g2; if (g2 <= m.Groups["g"].Length || g2 < gi) break; } l.Add(t2.Length >= gi && gi >= 0 ? t2[gi..] : ""); b2 = s2 + 1; if (t2.Trim().Length > 0) son = s2; }
                while (l.Count > 0 && l[^1].Trim().Length == 0) l.RemoveAt(l.Count - 1); var tam = string.Join("\n", l); if (l.Count > 0 && acik && Suzgec.Metin(tam, true) && Ver(y, tam, Kisa(y), Alan.Tur(y, tam)) is string yb) e.Degistir(i, son, string.Join("\n", yb.Split('\n').Select(x => new string(' ', gi) + x))); i = Math.Min(s.Length, b2); continue;
            }
            char q = v[0]; int bit = v.Length; string ic; if (q is '"' or '\'') { bit = 1; while (bit < v.Length && v[bit] != q) { if (q == '"' && v[bit] == '\\') bit++; bit++; } if (bit >= v.Length) continue; ic = q == '"' ? JCoz(v[1..bit]) : v[1..bit].Replace("''", "'"); bit++; } else { if (q is '&' or '*' or '{' or '[' or '!') continue; int d = v.IndexOf(" #", StringComparison.Ordinal); if (d > 0) bit = v[..d].TrimEnd().Length; ic = v[..bit]; }
            if (!Suzgec.Metin(ic, acik) || !acik && !Suzgec.Cumle(ic, 4)) continue; if (Ver(y, ic, Kisa(y), Alan.Tur(y, ic), yol.Count > 1 ? yol[^2].k : null) is string t && t != ic) e.Degistir(vb, vb + bit, q == '\'' ? "'" + t.Replace("'", "''").Replace("\n", " ") + "'" : JKac(t));
        }
    }

    // ===================== altyazı =====================
    void Altyazi(Ekleme e)
    {
        var s = e.Kaynak; int i = 0, no = 0; int bas = -1, son = -1; bool ic = false;
        void Bitir() { if (bas < 0 || son <= bas) { bas = -1; return; } var t = s[bas..son].Replace("\r\n", "\n"); if (Suzgec.Metin(t, true) && Ver((++no).ToString(), t, null, MetinTuru.Diyalog) is string y && y != t) e.Degistir(bas, son, s[bas..son].Contains("\r\n") ? y.Replace("\n", "\r\n") : y); bas = -1; }
        while (i < s.Length) { int ss = s.IndexOf('\n', i); if (ss < 0) ss = s.Length; var t = s[i..ss].TrimEnd('\r'); if (t.Contains("-->") || Regex.IsMatch(t, @"^\d+:\d\d:\d\d\.\d+,\d+:\d\d")) { Bitir(); ic = true; } else if (t.Trim().Length == 0) { Bitir(); ic = false; } else if (ic) { if (bas < 0) bas = i; son = i + t.Length; } i = ss + 1; }
        Bitir();
    }
    void Ass(Ekleme e)
    {
        var s = e.Kaynak; int i = 0, no = 0; while (i < s.Length) { int ss = s.IndexOf('\n', i); if (ss < 0) ss = s.Length; var t = s[i..ss].TrimEnd('\r'); if (t.StartsWith("Dialogue:")) { int k = -1; for (int v = 0; v < 9; v++) k = t.IndexOf(',', k + 1); if (k > 0) { var m = t[(k + 1)..].Replace("\\N", "\n"); no++; if (Suzgec.Metin(Regex.Replace(m, @"\{[^}]*\}", ""), true) && Ver(no.ToString(), m, null, MetinTuru.Diyalog) is string y) e.Degistir(i + k + 1, i + t.Length, y.Replace("\n", "\\N")); } } i = ss + 1; }
    }

    // ===================== Yarn Spinner =====================
    static readonly Regex YarnSatir = new(@"^(?<on>\s*(?:->|=>)?\s*)(?:(?<kim>[^\s:<>\[\]{}#][^:<>\[\]{}#]{0,30}?):\s+)?(?<m>.*?)(?<son>\s*(?:<<.*>>\s*|#\S+\s*)*)$", RegexOptions.Compiled);
    static readonly Regex YarnSecenek = new(@"\[\[([^\[\]|]+)\|", RegexOptions.Compiled);
    static readonly Regex YarnKomut = new(@"<<\s*([A-Za-z_]\w*)\s+([A-Z][a-z]\w*)\b[^<>]*>>", RegexOptions.Compiled);
    void Yarn(Ekleme e)
    {
        var s = e.Kaynak; bool govde = false; string baslik = null, konusan = null; int no = 0;
        // konuşmacı satırda değil sahne komutunda olabilir (<<t Hank happy current 1>>): ilk değeri hep özel ad olan, en çok kullanılan komut
        var kom = YarnKomut.Matches(s).GroupBy(m => m.Groups[1].Value).Select(g => (g.Key, n: g.Count(), ad: g.Select(m => m.Groups[2].Value).Distinct().Count(), sabit: g.Select(m => m.Groups[2].Value).GroupBy(x => x).Max(x => x.Count()))).Where(x => x.n >= 8 && x.ad is >= 2 and <= 40 && x.n >= x.ad * 3).OrderByDescending(x => x.n).Select(x => x.Key).FirstOrDefault();
        for (int i = 0; i < s.Length;)
        {
            int ss = s.IndexOf('\n', i); if (ss < 0) ss = s.Length; var ham = s[i..ss].TrimEnd('\r'); int b = i; i = ss + 1; var k = ham.Trim(); no++;
            if (k == "---") { govde = true; continue; } if (k == "===") { govde = false; continue; } if (k.StartsWith("title:") && !govde) { baslik = k[6..].Trim(); no = 0; continue; } if (govde && kom != null && YarnKomut.Match(k) is { Success: true } km && km.Groups[1].Value == kom) konusan = km.Groups[2].Value; if (!govde || k.Length == 0 || k.StartsWith("<<") || k.StartsWith("//")) continue;
            if (k.StartsWith("[[")) { foreach (Match m in YarnSecenek.Matches(ham)) if (Suzgec.Metin(m.Groups[1].Value, true) && Ver($"{baslik}/{no}/{m.Index}", m.Groups[1].Value, null, MetinTuru.Secenek, baslik) is string y) e.Degistir(b + m.Groups[1].Index, b + m.Groups[1].Index + m.Groups[1].Length, y.Replace("|", "/").Replace("\n", " ")); continue; }
            var x = YarnSatir.Match(ham); var g = x.Groups["m"]; if (!x.Success || !Suzgec.Metin(g.Value, true)) continue;
            if (Ver($"{baslik}/{no}", g.Value, null, x.Groups["on"].Value.Contains("->") ? MetinTuru.Secenek : MetinTuru.Diyalog, baslik, x.Groups["kim"].Success ? x.Groups["kim"].Value : x.Groups["on"].Value.Contains("->") ? null : konusan) is string t) e.Degistir(b + g.Index, b + g.Index + g.Length, t.Replace("\n", " "));
        }
    }

    // ===================== Ink (derlenmiş) =====================
    static readonly Regex InkMetin = new(@"""\^((?:[^""\\]|\\.)*)""", RegexOptions.Compiled);
    void Ink(Ekleme e)
    {
        // "^Merhaba " , … , "^dünya" gibi aynı satırın parçaları ayrı durur; "str" içindekiler seçenek ya da karşılaştırılan değişkendir
        var s = e.Kaynak; int no = 0; var kars = Regex.Matches(s, @"""str"",""\^((?:[^""\\]|\\.)*)"",""/str"",(?:""==""|""!=""|\{""VAR\?"":""\w+""\},""(?:==|!=)"")").Select(m => m.Groups[1].Value).ToHashSet();
        foreach (Match m in InkMetin.Matches(s))
        {
            no++; if (kars.Contains(m.Groups[1].Value)) continue; var v = JCoz(m.Groups[1].Value); var t = v.Trim(); if (t.Length < 2 || t[0] is '#' or '@' || t.StartsWith(">>>") || !Suzgec.Metin(t, true) || !t.Contains(' ') && !char.IsUpper(t[0]) && !char.IsPunctuation(t[^1])) continue;
            bool str = m.Index >= 6 && s.AsSpan(m.Index - 6, 6).SequenceEqual("\"str\","); string kim = null; int kb = 0; var km = Regex.Match(v, @"^\s*([A-Z][\w .'’-]{1,24}):\s+"); if (km.Success) { kim = km.Groups[1].Value; kb = km.Length; }
            if (Ver(no.ToString(), v[kb..], null, str ? MetinTuru.Secenek : MetinTuru.Diyalog, null, kim) is string y) e.Degistir(m.Index, m.Index + m.Length, "\"^" + JKac(v[..kb] + y)[1..^1] + "\"");
        }
    }
}
