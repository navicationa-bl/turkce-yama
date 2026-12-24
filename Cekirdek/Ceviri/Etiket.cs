using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TurkceYama.Ceviri;

/// <summary>
/// Oyun metnini çeviriciye hazırlar ve dönen çeviriyi oyunun biçimine geri çevirir.
///  1. Baştaki/sondaki boşluk, etiket ve kodlar "kabuk" olarak ayrılır; çevirici onları hiç görmez, bozamaz.
///  2. İçerideki biçim etiketleri kısa numaralı etiketlere dönüşür: &lt;color=#ff8800&gt;…&lt;/color&gt; → &lt;1&gt;…&lt;/1&gt;
///  3. Oyunun doldurduğu değişkenler ({0}, %s, [name], ⟪1⟫) olduğu gibi kalır ama sayılır; eksilirse çeviri geri çevrilir.
///  4. TAMAMI BÜYÜK HARFLİ metin normal yazıya çevrilip gönderilir (çeviri kalitesi artar), dönüşte Türkçe kuralla (i→İ, ı→I) büyütülür.
///  5. Kutuya sığsın diye bölünmüş satırlar birleştirilir, Türkçesi aynı genişlikte yeniden bölünür.
/// </summary>
public sealed class Etiket
{
    static readonly CultureInfo Tr = new("tr-TR");
    const RegexOptions O = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    // Biçim etiketleri: Unity/Unreal/HTML <...>, Godot [b] [/color], Ren'Py {i} {/color}, Balatro {C:attention}
    const string BicimDesen =
        @"</?[A-Za-z][\w.:-]*(?:\s*=\s*[^<>]*|\s+[^<>]*)?/?>|<#[0-9A-Fa-f]{3,8}>|</>|<sprite[^<>]*>" +
        @"|\[/?(?:b|i|u|s|code|center|left|right|fill|indent|url|img|font|font_size|opentype_features|color|bgcolor|fgcolor|outline_size|outline_color|table|cell|ul|ol|wave|tornado|shake|fade|rainbow|pulse|hint|p|br|lb|rb|dropcap)(?:[ =][^\[\]]*)?\]" +
        @"|\{/?(?:b|i|u|s|a|alpha|alt|art|atl|color|cps|font|image|k|lenticular|noalt|outlinecolor|plain|rb|rt|shader|size|space|vspace|w|p|nw|fast|done|clear)(?:=[^{}]*)?\}|\{(?:[CXVEBST]|s|f|u):[^{}]*\}|\{\}";
    // Oyunun yerine değer koyduğu parçalar
    const string DegiskenDesen =
        @"⟪\d+⟫|\{\{[^{}]{1,80}\}\}|\{\[[^\[\]]{1,60}\]\}|\{[A-Za-z0-9_][^{}\r\n]{0,120}\}|\$\{[^{}]{1,80}\}|#[A-Za-z_]+#(?![A-Za-z])|#\d{1,2}#" +
        @"|%(?:\d+\$)?[-+0#]*\d*(?:\.\d+)?(?:hh|h|ll|l|z)?[sdiufxXeEgGc](?![A-Za-z])|%%|\[(?!\s)[A-Za-z_][\w.!:']*\]|<<[^<>]{1,80}>>|%[A-Za-z_]{2,40}%";
    // Kaçış kodları: RPG Maker \C[1] \V[2] \. \| , yıldızlı GameMaker kodları $40_ %2_
    const string KodDesen = @"\\[A-Za-z]{1,12}(?:\[[^\[\]]*\]|<[^<>]*>)|\\[.|!><^{}$\\]|\\(?:G|g|C|c|V|v)(?![A-Za-z])|[*%$^~&]\d+_";
    const string AdresDesen = @"https?://[^\s<>""']+|(?<![\w.])[\w.-]+\.(?:com|net|org|gg|io|tv|games)(?:/[^\s<>""']*)?(?!\w)|(?<!\w)[\w.-]+@[\w-]+\.[a-z]{2,}";

    static readonly Regex Hepsi = new($"(?<a>{AdresDesen})|(?<b>{BicimDesen})|(?<k>{KodDesen})|(?<d>{DegiskenDesen})", O);
    static readonly Regex DegiskenSayan = new($"{AdresDesen}|{KodDesen}|{DegiskenDesen}", O);
    static readonly Regex Numarali = new(@"<(?<kap>/)?(?<n>\d{1,2})(?<tek>/)?>", O);

    public string Kaynak { get; private set; }
    /// <summary>Çeviriciye giden sade metin.</summary>
    public string Temiz { get; private set; }
    public bool BuyukHarf { get; private set; }
    /// <summary>Çevrilecek bir şey var mı (yalnız kod/sayı/simge değilse).</summary>
    public bool Bos => string.IsNullOrWhiteSpace(Temiz);

    string _on = "", _son = "";
    readonly List<(string ac, string kapa)> _etiketler = new();      // kapa null: tek başına etiket
    List<string> _degiskenler;
    bool _yumusak, _isaretli; int _genislik, _satir; string _satirSonu = "\n";
    HashSet<string> _kaynakKelime;

    /// <summary>Metni çözer. genislik/satir: kutunun bilinen ölçüsü (0: metnin kendi satırlarından çıkarılır).</summary>
    /// <param name="sarili">Satırlar tek bir akan metnin parçalarıdır (dizi hâlinde saklanan cümle): boş satır dışında hepsi birleşir.</param>
    /// <param name="satirKoru">Oyun kodu metni satırlarından bölüyor: satır sayısı değişemez.</param>
    public static Etiket Coz(string kaynak, int genislik = 0, int satir = 0, bool sarili = false, bool satirKoru = false)
    {
        var e = new Etiket { Kaynak = kaynak ?? "" };
        var s = e.Kaynak;
        if (s.Contains("\r\n")) { e._satirSonu = "\r\n"; s = s.Replace("\r\n", "\n"); }
        s = e.KabukSoy(s);
        if (!satirKoru) s = e.SatirBirlestir(s, genislik, satir, sarili);
        s = e.EtiketleriNumarala(s);
        e.BuyukHarf = BuyukMu(s);
        if (e.BuyukHarf) { e._kaynakKelime = Kelimeler(s).Select(k => k.ToUpperInvariant()).ToHashSet(); s = CumleYap(s); }
        e.Temiz = s; e._degiskenler = Degiskenler(s);
        return e;
    }

    // ---------------- 1. kabuk ----------------
    static readonly Regex BasKabuk = new($@"^(?:\s+|{BicimDesen}|{KodDesen})", O), SonKabuk = new($@"(?:\s+|{BicimDesen}|{KodDesen})$", O | RegexOptions.RightToLeft);
    string KabukSoy(string s)
    {
        // Yalnız dıştaki etiketler: içeride eşi kalan etiket kabuğa alınmaz (cümle ortasında açık kalırdı)
        int bas = 0, son = s.Length;
        for (Match m; bas < son && (m = BasKabuk.Match(s[bas..son])).Success && m.Length > 0;) bas += m.Length;
        for (Match m; son > bas && (m = SonKabuk.Match(s[bas..son])).Success && m.Length > 0;) son -= m.Length;
        while (true)
        {
            var ic = s[bas..son]; int acik = Denge(ic);
            if (acik == 0) break;
            // içeride kapanışı/açılışı eksik etiket var: kabuğu en yakın etikete kadar içeri al
            if (acik < 0 && bas > 0) { int y = SonEtiketBasi(s[..bas]); if (y < 0) break; bas = y; }
            else if (acik > 0 && son < s.Length) { int y = IlkEtiketSonu(s[son..]); if (y < 0) break; son += y; }
            else break;
        }
        _on = s[..bas]; _son = s[son..];
        return s[bas..son];
    }
    static int Denge(string s)
    {
        int d = 0;
        foreach (Match m in Regex.Matches(s, BicimDesen)) { if (TekBasina(m.Value)) continue; d += Kapanis(m.Value) ? -1 : 1; if (d < 0) return -1; }
        return d;
    }
    static int SonEtiketBasi(string s) { var l = Regex.Matches(s, BicimDesen); return l.Count == 0 ? -1 : l[^1].Index; }
    static int IlkEtiketSonu(string s) { var m = Regex.Match(s, BicimDesen); return m.Success ? m.Index + m.Length : -1; }
    static bool Kapanis(string t) => t.StartsWith("</") || t.StartsWith("[/") || t.StartsWith("{/") || t == "{}";
    static readonly Regex TekEtiket = new(@"^(?:<(?:br|sprite|space|page|img|hr|pos|voffset|indent|line-indent|p)\b|\[(?:br|lb|rb|img|hint)\b|\{(?:image|space|vspace|w|p|nw|fast|done|clear|k)\b|\{(?:w|p)=)", O | RegexOptions.IgnoreCase);
    static bool TekBasina(string t) => t.EndsWith("/>") && t != "</>" || TekEtiket.IsMatch(t);

    // ---------------- 2. etiketler ----------------
    string EtiketleriNumarala(string s)
    {
        var yigin = new Stack<int>(); var sb = new StringBuilder(); int son = 0;
        foreach (Match m in Hepsi.Matches(s))
        {
            sb.Append(s, son, m.Index - son); son = m.Index + m.Length;
            if (m.Groups["d"].Success || m.Groups["a"].Success) { sb.Append(m.Value); continue; }
            var t = m.Value;
            if (m.Groups["b"].Success && !TekBasina(t))
            {
                // etiketin iç kenarındaki boşluk ("{C:red} X2 {}") etikete katılır; kelimeyi komşusundan ayıran tek boşluksa dışarı taşınır
                if (!Kapanis(t))
                {
                    int bosluk = 0; while (son + bosluk < s.Length && s[son + bosluk] == ' ') bosluk++;
                    if (bosluk > 0 && son + bosluk < s.Length) { if (sb.Length == 0 || sb[^1] is ' ' or '\n' or '>') t += new string(' ', bosluk); else sb.Append(' '); son += bosluk; }
                    _etiketler.Add((t, "")); yigin.Push(_etiketler.Count - 1); sb.Append('<').Append(_etiketler.Count).Append('>'); continue;
                }
                if (yigin.Count > 0)
                {
                    int i = yigin.Pop(), bosluk = 0; while (bosluk < sb.Length && sb[sb.Length - 1 - bosluk] == ' ') bosluk++; bool disari = false;
                    if (bosluk > 0 && bosluk < sb.Length && sb[sb.Length - 1 - bosluk] != '>') { sb.Length -= bosluk; if (son >= s.Length || !char.IsLetterOrDigit(s[son])) t = new string(' ', bosluk) + t; else disari = true; }
                    _etiketler[i] = (_etiketler[i].ac, t); sb.Append("</").Append(i + 1).Append('>'); if (disari) sb.Append(' '); continue;
                }
            }
            _etiketler.Add((t, null)); sb.Append('<').Append(_etiketler.Count).Append("/>");
        }
        sb.Append(s, son, s.Length - son);
        var r = sb.ToString();
        // kapanışı olmayan açılış: tek başına etiket olarak göster
        foreach (var i in yigin) { _etiketler[i] = (_etiketler[i].ac, null); r = r.Replace($"<{i + 1}>", $"<{i + 1}/>"); }
        return r;
    }

    static List<string> Degiskenler(string s) => DegiskenSayan.Matches(s).Select(m => m.Value).ToList();

    // ---------------- 4. büyük harf ----------------
    static readonly Regex KelimeR = new(@"[\p{L}][\p{L}'’]*", O);
    static IEnumerable<string> Kelimeler(string s) => KelimeR.Matches(Hepsi.Replace(Numarali.Replace(s, " "), " ")).Select(m => m.Value);
    static bool BuyukMu(string s)
    {
        int harf = 0, uzun = 0;
        foreach (var k in Kelimeler(s)) { if (k.Any(char.IsLower)) return false; harf += k.Count(char.IsLetter); if (k.Length >= 4) uzun++; }
        return uzun > 0 && harf >= 4;
    }
    /// <summary>"POWER LOST. RUN!" → "Power lost. Run!" (değişken ve etiketlere dokunmaz).</summary>
    static string CumleYap(string s)
    {
        var sb = new StringBuilder(); int son = 0; bool bas = true;
        void Parca(string p) { foreach (var c in p) { if (char.IsLetter(c)) { sb.Append(bas ? c : char.ToLowerInvariant(c)); bas = false; } else { sb.Append(c); if (c is '.' or '!' or '?' or '\n' or ':') bas = true; } } }
        foreach (Match m in Regex.Matches(s, $@"</?\d+/?>|{AdresDesen}|{KodDesen}|{DegiskenDesen}")) { Parca(s[son..m.Index]); sb.Append(m.Value); son = m.Index + m.Length; }
        Parca(s[son..]);
        return Regex.Replace(sb.ToString(), @"(?<![\p{L}'’])i(?![\p{L}])", "I");
    }
    string Buyut(string s)
    {
        // İngilizcede de aynen geçen kelimeler (özel ad) İngilizce kuralla büyür: DISCORD, "DİSCORD" değil
        return Regex.Replace(s, $@"(?<k></?\d+/?>|{AdresDesen}|{KodDesen}|{DegiskenDesen})|(?<w>\p{{L}}+)", m =>
        {
            if (m.Groups["k"].Success) return m.Value;
            var inv = m.Value.ToUpperInvariant();
            return m.Value.Length > 2 && _kaynakKelime.Contains(inv) && m.Value.All(c => c < 128) ? inv : m.Value.ToUpper(Tr);
        });
    }

    // ---------------- 5. satırlar ----------------
    static readonly Regex MaddeR = new(@"^(?:[-•*>+]|\d+[.)])\s", O);
    static int Gorunen(string s) => Regex.Replace(s, $"{BicimDesen}|{KodDesen}", "").Length;
    static string GorunenYazi(string s) => Regex.Replace(s, $"{BicimDesen}|{KodDesen}", "").Trim();
    string SatirBirlestir(string s, int genislik, int satir, bool akan)
    {
        _genislik = genislik; _satir = satir;
        if (!s.Contains('\n')) return s;
        var l = s.Split('\n'); int en = l.Max(x => Gorunen(x));
        if (en < 14 && !akan) return s;                              // alt alta kısa satırlar liste/başlıktır
        // 0: gerçek satır sonu, 1: olabilir (cümle bitmiş ama satır dolu), 2: kesin bölünmüş
        var tur = new int[l.Length];
        for (int i = 1; i < l.Length; i++)
        {
            var a = GorunenYazi(l[i - 1]); var b = GorunenYazi(l[i]); if (a.Length == 0 || b.Length == 0) continue;
            if (akan) { tur[i] = b[0] is '(' or '[' && !char.IsLower(b[1 % b.Length]) || MaddeR.IsMatch(b) || a[^1] is '.' or '!' or '?' or ':' && char.IsUpper(b[0]) ? 0 : 2; continue; }
            if (MaddeR.IsMatch(b)) continue;
            int ga = a.Length, ilk = b.Split(' ')[0].Length;
            bool cumleSonu = ".!?:;…\"”»)*".Contains(a[^1]), dolu = ga >= en * 0.6 && ga + 1 + ilk > en * 0.86;
            tur[i] = !cumleSonu && (char.IsLower(b[0]) || dolu) ? 2 : cumleSonu && dolu && ga + 1 + ilk > en ? 1 : 0;
        }
        // akan metinde kutunun kendi satır sonları "|" ile gösterilir: noktalama olmayan metinde cümlenin nerede bittiğini model böyle anlar
        _isaretli = akan && !s.Contains('|'); bool sarili = tur.Contains(2);                               // metnin başka yerinde kesin bölünme varsa kararsızlar da bölünmedir
        var sb = new StringBuilder(l[0]); bool birlesti = false;
        for (int i = 1; i < l.Length; i++)
            if (tur[i] == 2 || tur[i] == 1 && sarili) { while (sb.Length > 0 && sb[^1] == ' ') sb.Length--; sb.Append(_isaretli ? " | " : " ").Append(l[i].TrimStart()); birlesti = true; } else sb.Append('\n').Append(l[i]);
        if (birlesti) { _yumusak = true; if (_genislik == 0) _genislik = en; if (_satir == 0) _satir = l.Length; }
        return sb.ToString();
    }

    /// <summary>Metni verilen genişlikte kelime sınırlarından böler (etiketler uzunluğa sayılmaz).</summary>
    public static string SatirlaraBol(string s, int genislik, string satirSonu = "\n")
    {
        if (genislik <= 0) return s;
        var cikis = new List<string>();
        foreach (var par in s.Split('\n'))
        {
            var sb = new StringBuilder(); int n = 0;
            foreach (var k in par.Split(' '))
            {
                int g = Gorunen(k);
                if (n > 0 && n + 1 + g > genislik) { cikis.Add(sb.ToString()); sb.Clear(); n = 0; }
                if (n > 0) { sb.Append(' '); n++; }
                sb.Append(k); n += g;
            }
            cikis.Add(sb.ToString());
        }
        return string.Join(satirSonu, cikis);
    }

    // ---------------- geri çevirme ----------------
    /// <summary>
    /// Çevirinin etiketlerini yerine koyar. Eksik/fazla etiket ya da değişken varsa null döner ve nedenini yazar.
    /// </summary>
    public string Geri(string ceviri, out string sorun)
    {
        sorun = null; if (string.IsNullOrWhiteSpace(ceviri)) { sorun = "boş"; return null; }
        var t = ceviri.Replace("\r\n", "\n").Trim();
        if (!Temiz.Contains('\n')) t = Regex.Replace(t, @"\s*\n\s*", " ");
        t = TirnakDuzelt(t);
        t = Regex.Replace(t, @"<\s*(/?)\s*(\d{1,2})\s*(/?)\s*>", "<$1$2$3>");       // "< 1 >" gibi bozulmalar
        // değişkenler: aynı sayıda ve aynı biçimde
        var yeni = Degiskenler(t); var eski = _degiskenler.ToList(); var fazla = new List<string>();
        foreach (var d in yeni) if (!eski.Remove(d)) fazla.Add(d);
        if (eski.Count > 0) { sorun = "değişken eksik: " + string.Join(" ", eski.Take(4)); return null; }
        if (fazla.Count > 0) { sorun = "fazladan değişken: " + string.Join(" ", fazla.Take(4)); return null; }
        // sırası anlam taşıyanlar: ⟪n⟫ parçaları ve numarasız %s %d
        static bool Sirali(string x) => x[0] == '⟪' || x[0] == '%' && !x.Contains('$') && x != "%%";
        if (!_degiskenler.Where(Sirali).SequenceEqual(yeni.Where(Sirali))) { sorun = "değişkenlerin sırası değişmiş"; return null; }
        // etiketler
        var gorulen = new Dictionary<int, int>();
        foreach (Match m in Numarali.Matches(t))
        {
            int n = int.Parse(m.Groups["n"].Value); if (n < 1 || n > _etiketler.Count) { sorun = "olmayan etiket <" + n + ">"; return null; }
            bool cift = _etiketler[n - 1].kapa is { Length: > 0 };
            int bit = m.Groups["kap"].Success ? 2 : 1; if (!cift) bit = 1;
            if ((gorulen.GetValueOrDefault(n) & bit) != 0) { sorun = "yinelenen etiket <" + n + ">"; return null; }
            if (cift && bit == 2 && (gorulen.GetValueOrDefault(n) & 1) == 0) { sorun = "etiket ters kapanmış <" + n + ">"; return null; }
            gorulen[n] = gorulen.GetValueOrDefault(n) | bit;
        }
        for (int n = 1; n <= _etiketler.Count; n++)
        {
            int beklenen = _etiketler[n - 1].kapa is { Length: > 0 } ? 3 : 1;
            if (gorulen.GetValueOrDefault(n) != beklenen) { sorun = "etiket eksik <" + n + ">"; return null; }
        }
        if (BuyukHarf) t = Buyut(t);
        t = Numarali.Replace(t, m => { var e = _etiketler[int.Parse(m.Groups["n"].Value) - 1]; return m.Groups["kap"].Success ? e.kapa : e.ac; });
        if (_isaretli) t = IsaretleriCoz(t);
        if (_yumusak || _genislik > 0 && Kaynak.Contains('\n')) t = SatirlaraBol(t, _genislik);
        t = _on + t + _son;
        return _satirSonu == "\n" ? t : t.Replace("\n", _satirSonu);
    }

    /// <summary>
    /// Bitmiş çeviriyi yeniden numaralı etiketli sade hâline döndürür (aynı metnin eşine uygulamak için). Etiketler kaynaktakilerle aynı olmalıdır; değilse null.
    /// </summary>
    public string Coz2(string hedef)
    {
        var t = hedef.Replace("\r\n", "\n"); if (!t.StartsWith(_on) || !t.EndsWith(_son) || t.Length < _on.Length + _son.Length) return null; t = t[_on.Length..^_son.Length];
        for (int i = 0; i < _etiketler.Count; i++) { var (ac, kapa) = _etiketler[i]; int a = t.IndexOf(ac, StringComparison.Ordinal); if (a < 0) return null; bool cift = kapa is { Length: > 0 }; t = t[..a] + (cift ? $"<{i + 1}>" : $"<{i + 1}/>") + t[(a + ac.Length)..]; if (!cift) continue; int b = t.IndexOf(kapa, a, StringComparison.Ordinal); if (b < 0) return null; t = t[..b] + $"</{i + 1}>" + t[(b + kapa.Length)..]; }
        return _yumusak ? t.Replace('\n', ' ') : t;
    }

    /// <summary>Çeviride kalan "|": yeni bir söz başlıyorsa satır sonu, cümlenin ortasındaysa boşluk olur. Kutuya sığmıyorsa hepsi birleşir.</summary>
    string IsaretleriCoz(string t)
    {
        t = Regex.Replace(t, @"\s*\|\s*", "|").Trim('|'); if (!t.Contains('|')) return t; var p = t.Split('|'); var sb = new StringBuilder(p[0]);
        for (int i = 1; i < p.Length; i++) sb.Append(YeniSoz(p[i - 1], p[i]) ? '\n' : ' ').Append(p[i]);
        var y = sb.ToString(); if (_satir > 0 && _genislik > 0 && SatirlaraBol(y, _genislik).Split('\n').Length > _satir) y = Regex.Replace(t, @"\|", " "); return y;
    }

    static readonly Regex YeniSozR = new(@"^(?:\p{Lu}|[+\-−×•*(]|X\d)", O);
    /// <summary>Satır yeni bir söze mi başlıyor (büyük harf, +4 gibi değer) yoksa cümlenin süren parçası mı (küçük harf, sayı, değişken).</summary>
    static bool YeniSoz(string once, string sonra) { var a = GorunenYazi(once); var b = GorunenYazi(sonra); return b.Length > 0 && (YeniSozR.IsMatch(b) || a.Length > 0 && ".!?:".Contains(a[^1])); }
    /// <summary>Akan metnin (Sarili) çevirisinde cümle ortasında kalmış gereksiz satır sonlarını toplar ve kutunun genişliğine göre yeniden böler.</summary>
    public string YenidenSar(string hedef)
    {
        if (!_isaretli || _genislik <= 0 || string.IsNullOrEmpty(hedef)) return hedef; var l = hedef.Replace("\r\n", "\n").Split('\n'); var sb = new StringBuilder(l[0]); for (int i = 1; i < l.Length; i++) sb.Append(l[i].Trim().Length == 0 || l[i - 1].Trim().Length == 0 || YeniSoz(l[i - 1], l[i]) ? "\n" : " ").Append(l[i]);
        var y = SatirlaraBol(sb.ToString(), _genislik); return y.Split('\n').Length > l.Length ? hedef : _satirSonu == "\n" ? y : y.Replace("\n", _satirSonu);
    }

    /// <summary>Çeviri kaynakta olmayan dış tırnaklarla döndüyse tırnakları at.</summary>
    string TirnakDuzelt(string t)
    {
        if (t.Length > 2 && (t[0] == '"' && t[^1] == '"' || t[0] == '“' && t[^1] == '”') && !(Temiz.Length > 1 && "\"“".Contains(Temiz[0]))) return t[1..^1].Trim();
        return t;
    }

    /// <summary>Oyun kodunun aradığı parçalar çeviride aynen ve aynı sayıda duruyor mu.</summary>
    public static bool Korunmus(string kaynak, string hedef, IEnumerable<string> koru) { static int Say(string s, string p) { int n = 0; for (int i = s.IndexOf(p, StringComparison.Ordinal); i >= 0; i = s.IndexOf(p, i + p.Length, StringComparison.Ordinal)) n++; return n; } return koru == null || koru.All(p => p.Length == 0 || Say(kaynak, p) == Say(hedef, p)); }

    /// <summary>Türkçesi kutuya sığıyor mu: satır sayısı kaynağınkini ya da kutunun bilinen ölçüsünü aşmamalı.</summary>
    public bool Sigar(string sonuc)
    {
        if (_satir <= 0 || _genislik <= 0) return true;
        return sonuc.Replace("\r\n", "\n").Split('\n').Length <= Math.Max(_satir, Kaynak.Split('\n').Length);
    }
    public int EnFazlaHarf => _satir > 0 && _genislik > 0 ? (int)(_satir * _genislik * 0.92) : 0;
}
