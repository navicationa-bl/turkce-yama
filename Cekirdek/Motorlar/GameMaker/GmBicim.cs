using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Motorlar.Kod;

namespace TurkceYama.Motorlar.GameMaker;

/// <summary>
/// Oyunun ham metni ile çevirmene giden metin arasındaki dönüşüm. GameMaker oyunlarının çoğu diyalogu kendi okuyucusuyla harf harf çizer ve bazı
/// harflere özel anlam verir ("^1" bekle, "\R" kırmızı, "/%" kapat, "#" ya da "&amp;" satır sonu). Hangi harflerin özel olduğu oyunun kodundan bulunur
/// (MetinAkisi kısıtları); bu parçalar çevirmene numaralı etiket olarak gider ve yerine aynen konur.
/// </summary>
public sealed class GmBicim
{
    /// <summary>Satır sonu olarak çizilen harf; yoksa '\n'.</summary>
    public char Satir = '\n'; readonly Regex _kod; readonly string _ozel;
    const string Olagan = ".,!?;:'\"()-–—…’‘“”«» \t\r\n";
    GmBicim(string ozel, char satir) { _ozel = ozel; Satir = satir; _kod = Desen(ozel, satir); }

    static Regex Desen(string ozel, char satir)
    {
        var p = new List<string>(); if (satir != '\n') p.Add(@"\\" + Regex.Escape(satir.ToString())); bool V(char c) => ozel.Contains(c);
        if (V('[') && V(']')) p.Add(@"\[[^\[\]\r\n]{0,60}\]"); if (V('{') && V('}')) p.Add(@"\{[^{}\r\n]{0,60}\}"); if (V('<') && V('>')) p.Add(@"<[^<>\r\n]{0,60}>"); if (V('\\')) p.Add(@"\\[A-Za-z](?:\d{1,3}|\[[^\[\]\r\n]{0,20}\])?|\\");
        var tek = string.Concat(ozel.Where(c => c is not ('[' or ']' or '{' or '}' or '<' or '>' or '\\') && c != satir).Select(c => Regex.Escape(c.ToString()).Replace("]", "\\]").Replace("-", "\\-").Replace("^", "\\^"))); if (tek.Length > 0) p.Add($@"[{tek}](?:\d+_?)?");
        return p.Count == 0 ? null : new Regex(string.Join("|", p), RegexOptions.Compiled | RegexOptions.CultureInvariant);
    }

    readonly static Dictionary<string, GmBicim> _hazir = new(StringComparer.Ordinal);
    /// <summary>Metnin kısıtlarından biçimi. satirlar: oyunda satır sonu gibi kullanıldığı anlaşılan özel harfler.</summary>
    public static GmBicim Kur(IReadOnlyCollection<Kisit> kisitlar, IReadOnlySet<char> satirlar, string metin)
    {
        var ozel = Ozel(kisitlar); char satir = '\n'; foreach (var k in kisitlar) if (k.Tur == KisitTur.Satir && k.Deger.Length == 1) satir = k.Deger[0]; if (satir == '\n' || !metin.Contains(satir)) foreach (var c in satirlar) if (ozel.Contains(c) && metin.Contains(c)) { satir = c; break; }
        var a = ozel + "|" + satir; lock (_hazir) return _hazir.TryGetValue(a, out var b) ? b : _hazir[a] = new GmBicim(ozel, satir);
    }
    static string Ozel(IReadOnlyCollection<Kisit> kisitlar) => string.Concat(kisitlar.Where(k => k.Tur == KisitTur.Harf && k.Deger.Length > 0).Select(k => k.Deger[0]).Distinct().Where(c => !char.IsLetterOrDigit(c) && !Olagan.Contains(c)).Order());

    /// <summary>
    /// Özel harflerden hangileri satır sonu: iki sözün arasında boşluksuz duruyor ("the ruins&amp;  looms above"). Bekleme ya da renk kodları böyle durmaz.
    /// </summary>
    public static HashSet<char> SatirHarfleri(IEnumerable<(string metin, IReadOnlyCollection<Kisit> kisit)> metinler)
    {
        var say = new Dictionary<char, (int n, int ara)>(); foreach (var (m, ks) in metinler)
        {
            var o = Ozel(ks); if (o.Length == 0) continue; for (int i = 0; i < m.Length; i++) if (o.Contains(m[i])) { var (n, a) = say.GetValueOrDefault(m[i]); bool on = i > 0 && !char.IsWhiteSpace(m[i - 1]) && !o.Contains(m[i - 1]), art = i + 1 < m.Length && (char.IsLetter(m[i + 1]) || m[i + 1] is '"' or '\'' or ' ' or '*'); say[m[i]] = (n + 1, a + (on && art ? 1 : 0)); }
        }
        return say.Where(x => x.Value.n >= 8 && x.Value.ara * 10 >= x.Value.n * 6 && x.Key is '#' or '&' or '|' or '@' or '/' or '\\' or '~' or '`' or '_' or '^' or '*' or '$').Select(x => x.Key).ToHashSet();
    }

    static string Etiketle(string p) => p.All(c => c is not ('<' or '>' or '"') && !char.IsWhiteSpace(c)) ? $"<k=\"{p}\"/>" : $"<h=\"{Convert.ToHexString(Encoding.UTF8.GetBytes(p))}\"/>";       // etiketin içinde boşluk olmaz: satır bölücü boşluklardan böler
    static readonly Regex Geri = new(@"<(?<t>[kh])=""(?<d>[^""]*)""/>", RegexOptions.Compiled);

    /// <summary>Oyundaki ham metin → çevirmenin göreceği metin.</summary>
    public string Ac(string ham) { var s = ham; if (_kod != null) s = _kod.Replace(s, m => Etiketle(m.Value)); return Satir == '\n' ? s : Regex.Replace(s, $@"<[kh]=""[^""]*""/>|{Regex.Escape(Satir.ToString())}", m => m.Length > 1 ? m.Value : "\n"); }
    /// <summary>Çeviri → oyuna yazılacak ham metin.</summary>
    public string Kapat(string tr, string ham)
    {
        var s = Satir == '\n' || ham.Contains('\n') ? tr : tr.Replace("\r\n", "\n").Replace('\n', Satir); return Geri.Replace(s, m => m.Groups["t"].Value == "k" ? m.Groups["d"].Value : Encoding.UTF8.GetString(Convert.FromHexString(m.Groups["d"].Value)));
    }
    /// <summary>Çeviride oyunun özel saydığı bir harf kaynaktan fazla mı (yanlışlıkla kod başlatır).</summary>
    public bool Tasiyor(string ham, string yeni) => _ozel.Any(c => yeni.Count(x => x == c) > ham.Count(x => x == c));
}
