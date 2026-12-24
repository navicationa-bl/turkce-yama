using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UndertaleModLib;
using UndertaleModLib.Decompiler;
using UndertaleModLib.Models;

namespace TurkceYama.Motorlar.GameMaker;

/// <summary>
/// "Harf harf" diyalog okuyucusu (Heartbound ve aynı kodu kullanan oyunlar). Metni kendi ayrıştırıcısıyla okur, her harfi tablodan sprite karesi olarak çizer:
///   *N_ alfabe   &amp;N_ dönme   ~N_ uçma   $N_ hız   ^N_ renk   %N_ duygu   @metin@alternatif@   # satır sonu
/// Bu sınıf ayrıştırıcıyı birebir taklit ederek her çeviriyi oyuna girmeden önce denetler. Oyunu çökerten durumlar: tabloda olmayan karakter, "_" ile
/// bitmeyen ya da sayı olmayan kod, kapanmayan @, uzunluğu farklı @A@B@ parçaları, orijinalde olmayan duygu numarası.
/// Kutu ölçüsü koddan: yazı kutusu 480 piksel, harf 11 piksel; portreli kutuda 32, portresizde 42 harf, 3 satır.
/// </summary>
sealed class HarfDiyalog
{
    /// <summary>Oyunun çizebildiği karakterler: alfabe 1 ve uydurma alfabeler (2-4).</summary>
    public readonly HashSet<char> Harf, Glif; readonly Dictionary<int, (string ad, bool portresiz)> _konusan = new(); public const int Portreli = 32, Portresiz = 42, Satir = 3; const string Kodlar = "*&~$^%";
    static readonly Regex Kod = new(@"[*&~$^%]\d+_", RegexOptions.Compiled), Uclu = new("@([^@]*)@([^@]*)@", RegexOptions.Compiled); static readonly CultureInfo Sabit = CultureInfo.InvariantCulture;
    internal HarfDiyalog(HashSet<char> harf, HashSet<char> glif) { Harf = harf; Glif = glif; }

    public static HarfDiyalog Bul(UndertaleData d, List<GmFont.Tablo> tablolar)
    {
        var ayr = d.Code?.FirstOrDefault(c => c != null && c.ParentEntry == null && c.Name.Content.EndsWith("activate_dialog")); if (ayr == null || !ayr.Instructions.Any(i => i.ValueVariable?.Name?.Content == "altmessage_text")) return null;
        var harf = tablolar.FirstOrDefault(t => t.Ad == "letter_map"); if (harf == null) return null; var glif = tablolar.FirstOrDefault(t => t.Ad == "glyph_map"); var p = new HarfDiyalog(harf.Harf.Keys.ToHashSet(), glif?.Harf.Keys.ToHashSet() ?? " abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".ToHashSet());
        // konuşan numarası → portre resminin adı: "spr_lore_talky_neutral_" → Lore; spr_blank_talky: portresiz kutu
        if (d.Code.FirstOrDefault(c => c != null && c.ParentEntry == null && c.Name.Content.EndsWith("dialog_talky_init")) is { } talky)
            try
            {
                var gml = new Underanalyzer.Decompiler.DecompileContext(new GlobalDecompileContext(d), talky, d.ToolInfo.DecompilerSettings).DecompileToString(); foreach (Match m in Regex.Matches(gml, @"talky_list\[(?:UnknownEnum\.Value_)?(\d+)\]\[1\] = (?:asset_get_index\("")?(\w+)")) { var ad = Regex.Match(m.Groups[2].Value, @"^spr_(\w+?)_talky"); bool bos = m.Groups[2].Value.StartsWith("spr_blank"); p._konusan[int.Parse(m.Groups[1].Value)] = (bos || !ad.Success ? null : Sabit.TextInfo.ToTitleCase(ad.Groups[1].Value.Replace('_', ' ')), bos); }
            }
            catch (Exception e) when (e is not OutOfMemoryException) { }
        return p;
    }

    static int Gorunen(string s) => Kod.Replace(s, "").Length;
    /// <summary>Metnin kimin ağzından olduğu ve kutusunun ölçüsü.</summary>
    public (string konusan, int en, int satir) Bilgi(GmlAnaliz.Sabit s)
    {
        (string ad, bool portresiz) k = s.Satir != null && s.Satir.TryGetValue(2, out var n) && _konusan.TryGetValue(n, out var v) ? v : (null, false); var l = Uclu.Replace(s.Metin, m => m.Groups[1].Value).Split('#'); return (k.ad, Math.Max(k.portresiz ? Portresiz : Portreli, l.Max(Gorunen)), Math.Max(Satir, l.Length));
    }

    /// <summary>Çevirmene giderken @A   @B   @ parçalarının uzunluk eşitlemek için konmuş boşlukları atılır.</summary>
    public static string Ac(string s) => s.Contains('@') ? Uclu.Replace(s, m => m.Groups[1].Value.Trim().Length == 0 || m.Groups[2].Value.Trim().Length == 0 || m.Value.Contains('#') ? m.Value : $"@{m.Groups[1].Value.TrimEnd()}@{m.Groups[2].Value.TrimEnd()}@") : s;

    static readonly Dictionary<char, string> Yakin = new()
    {
        ['’'] = "'", ['‘'] = "'", ['´'] = "'", ['`'] = "'", ['“'] = "'", ['”'] = "'", ['"'] = "'", ['„'] = "'", ['«'] = "'", ['»'] = "'", ['…'] = "...", ['—'] = "-", ['–'] = "-", ['−'] = "-", ['·'] = ".", ['•'] = ".", ['\u00A0'] = " ", ['\t'] = " ", ['('] = "", [')'] = "", ['='] = "-", ['_'] = "",
        ['&'] = "ve", ['~'] = "-", ['ş'] = "s", ['Ş'] = "S", ['ğ'] = "g", ['Ğ'] = "G", ['ı'] = "i", ['İ'] = "I", ['ö'] = "o", ['Ö'] = "O", ['ü'] = "u", ['Ü'] = "U", ['ç'] = "c", ['Ç'] = "C", ['â'] = "a", ['Â'] = "A", ['î'] = "i", ['Î'] = "I", ['û'] = "u", ['Û'] = "U", ['é'] = "e", ['è'] = "e", ['à'] = "a", ['ä'] = "a", ['ß'] = "ss",
    };

    /// <summary>Çeviriyi oyunun çizebileceği hâle getirir, kutuya böler ve ayrıştırıcıyı taklit ederek denetler. Güvenli yapılamıyorsa null ve nedeni.</summary>
    public string Duzelt(string ham, string tr, int en, out string neden)
    {
        tr = SecenekKur(ham, tr, en); neden = null; var kodlar = Kod.Matches(ham).Select(m => m.Value).ToHashSet(); var asil = new HashSet<char>(ham); var sb = new StringBuilder(tr.Length); int alfabe = 1;
        for (int i = 0; i < tr.Length;)
        {
            var m = Kod.Match(tr, i); if (m.Success && m.Index == i) { if (kodlar.Contains(m.Value)) { sb.Append(m.Value); if (tr[i] == '*') alfabe = int.Parse(m.Value.AsSpan(1, m.Length - 2)); } i += m.Length; continue; }
            char c = tr[i++]; if (c == '\r') continue; if (c is '\n' or '#') { sb.Append('#'); continue; } if (c == '@') { sb.Append(c); continue; } var izinli = alfabe == 1 ? Harf : Glif; if (!Kodlar.Contains(c) && (izinli.Contains(c) || asil.Contains(c))) { sb.Append(c); continue; }
            if (Yakin.TryGetValue(c, out var y)) foreach (var h in y) if (izinli.Contains(h)) sb.Append(h);
        }
        var s = sb.ToString(); if (!ham.Contains("  ")) s = Regex.Replace(s, " {2,}", " "); s = Esitle(ham, s); s = Bol(s, en); neden = Dogrula(s, ham); return neden == null ? s : null;
    }
    /// <summary>
    /// Yanıp sönen parçalı metinde ("Yardım et?#  @Evet@Yapma@#  @Hayır@Yap@") satır düzeni ve boşluklar orijinalden alınır: çeviri satırlara bölünürken parçaların içine
    /// ya da arasına satır sonu girmiş olabilir. Yalnız yazıların kendisi çeviriden gelir.
    /// </summary>
    static string SecenekKur(string ham, string tr, int en)
    {
        var h = Uclu.Matches(ham); if (h.Count == 0 || h.Any(m => m.Groups[1].Value.Contains('#') || m.Groups[2].Value.Contains('#'))) return tr; tr = tr.Replace("\r", "").Replace('\n', '#'); var t = Uclu.Matches(tr); if (t.Count != h.Count) return tr; var sb = new StringBuilder(); int ih = 0, it = 0;
        static string Yari(string a, string b) => a.Trim().Length == 0 ? a : new string(' ', a.Length - a.TrimStart().Length) + Regex.Replace(b.Replace('#', ' '), " {2,}", " ").Trim();
        string Ara(string a, string b) { if (Kod.Replace(a, "").Trim(' ', '#').Length == 0) return a; int bas = a.Length - a.TrimStart(' ', '#').Length, son = a.Length - a.TrimEnd(' ', '#').Length; return a[..bas] + Bol(b.Trim(' ', '#'), en) + a[(a.Length - son)..]; }
        for (int i = 0; i <= h.Count; i++) { bool var_ = i < h.Count; sb.Append(Ara(ham[ih..(var_ ? h[i].Index : ham.Length)], tr[it..(var_ ? t[i].Index : tr.Length)])); if (!var_) break; sb.Append('@').Append(Yari(h[i].Groups[1].Value, t[i].Groups[1].Value)).Append('@').Append(Yari(h[i].Groups[2].Value, t[i].Groups[2].Value)).Append('@'); ih = h[i].Index + h[i].Length; it = t[i].Index + t[i].Length; } return sb.ToString();
    }
    /// <summary>@A@B@ parçalarının kısası boşlukla uzatılır: oyun iki metni harf harf üst üste gösterir.</summary>
    static string Esitle(string ham, string s) => Uclu.Replace(s, m => { var a = m.Groups[1].Value; var b = m.Groups[2].Value; if (a.Length == b.Length) return m.Value; int n = Math.Max(a.Length, b.Length); return a.Contains('#') || b.Contains('#') ? m.Value : $"@{a.PadRight(n)}@{b.PadRight(n)}@"; });
    static string Bol(string s, int en)
    {
        if (s.Contains('@') || s.Split('#').All(x => Gorunen(x) <= en)) return s; var r = new List<string>(); foreach (var satir in s.Split('#'))
        {
            if (Gorunen(satir) <= en) { r.Add(satir); continue; } int bosluk = satir.Length - satir.TrimStart(' ').Length; var sb = new StringBuilder(new string(' ', bosluk)); int n = bosluk; foreach (var k in satir[bosluk..].Split(' ')) { int g = Gorunen(k); if (n > bosluk && n + 1 + g > en) { r.Add(sb.ToString()); sb.Clear(); n = 0; bosluk = 0; } if (n > bosluk) { sb.Append(' '); n++; } sb.Append(k); n += g; } r.Add(sb.ToString());
        }
        return string.Join("#", r);
    }
    /// <summary>Oyunun ayrıştırıcısını taklit eder; güvenliyse null, değilse neden.</summary>
    string Dogrula(string s, string ham)
    {
        var asilKod = Kod.Matches(ham).Select(m => m.Value).ToHashSet(); var asil = new HashSet<char>(ham); int dil = 1, i = 0; bool Var(char c) => (dil == 1 ? Harf : Glif).Contains(c) || asil.Contains(c);
        while (i < s.Length)
        {
            char c = s[i]; if (Kodlar.Contains(c))
            {
                int j = s.IndexOf('_', i + 1); if (j < 0) return $"'{c}' kodu bitmiyor"; var sayi = s[(i + 1)..j]; if (!double.TryParse(sayi, NumberStyles.Float, Sabit, out var v)) return $"'{c}{sayi}_' sayı değil"; if (c == '%' && !asilKod.Contains(s[i..(j + 1)])) return "yabancı duygu kodu"; if (c == '*' && (dil = (int)v) is < 1 or > 4) return "geçersiz alfabe"; i = j + 1; continue;
            }
            if (c == '@')
            {
                int j = s.IndexOf('@', i + 1), k = j < 0 ? -1 : s.IndexOf('@', j + 1); if (k < 0) return ham.Count(x => x == '@') % 3 != 0 && s.Count(x => x == '@') == ham.Count(x => x == '@') ? null : "kapanmayan @"; var a = s[(i + 1)..j]; var b = s[(j + 1)..k]; if (a.Length != b.Length && !ham.Contains(s[i..(k + 1)])) return "@A@B@ uzunlukları farklı";
                foreach (var h in a) if (h != '#' && !Var(h)) return $"tabloda olmayan '{h}'"; foreach (var h in b) if (h is not ('_' or '#') && !Var(h)) return $"tabloda olmayan '{h}'"; i = k + 1; continue;
            }
            if (c != '#' && !Var(c)) return $"tabloda olmayan '{c}'"; i++;
        }
        return null;
    }
}
