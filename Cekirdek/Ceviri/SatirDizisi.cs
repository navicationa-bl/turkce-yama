using System.Text;
using System.Text.RegularExpressions;

namespace TurkceYama.Ceviri;

/// <summary>
/// Bir cümlenin ayrı satırlar hâlinde (dizi öğeleri, ardışık komutlar) saklandığı metinler: Balatro, RPG Maker, birçok Lua/JSON oyunu.
/// Satır satır çevrilirse anlam dağılır; burada tek metinde birleştirilir, Türkçesi yeniden satırlara bölünür.
/// </summary>
public static class SatirDizisi
{
    static readonly Regex Kod = new(@"<[^<>]{1,200}>|\{[^{}]*\}|\[/?[a-z_]+(?:[= ][^\[\]]*)?\]|\\[A-Za-z]{1,12}(?:\[[^\]]*\]|<[^<>]*>)|\\[.|!><^]", RegexOptions.Compiled);
    static string Gorunen(string s) => Kod.Replace(s, "").Trim();

    /// <summary>Satırlar tek bir akan metin mi (false: ayrı maddeler).</summary>
    public static bool Akan(IReadOnlyList<string> l)
    {
        if (l.Count < 2) return false; int bol = 0, kesin = 0;
        for (int i = 1; i < l.Count; i++)
        {
            var a = Gorunen(l[i - 1]); var b = Gorunen(l[i]); if (a.Length == 0 || b.Length == 0) continue; bol++;
            bool bitti = ".!?:;…\"”»)*".Contains(a[^1]);
            if (!bitti && (char.IsLower(b[0]) || a.Contains(' ') && Regex.IsMatch(a, @"\b(?:a|an|the|of|to|and|or|in|on|with|for|your|by|is|are|from|that|if|when|each|every|this|at|as|has|have|will|be|than|its?|all|up|per|gain|gains|get|after|before)$", RegexOptions.IgnoreCase) || char.IsDigit(b[0]) || b[0] is '+' or '-' or '#' && a.Contains(' '))) kesin++;
        }
        return bol > 0 && (kesin * 2 >= bol || kesin > 0 && l.Any(x => Gorunen(x).Split(' ').Length >= 3));
    }

    // Balatro biçimi: {C:renk}…{} etiketi satır sonunda kendiliğinden kapanır, yeni etiket eskisini kapatır
    static readonly Regex Susl = new(@"\{(?<ac>[A-Za-z_]+:[^{}]*)\}|\{\}", RegexOptions.Compiled);
    /// <summary>Kendiliğinden kapanan etiketleri açıkça kapatır.</summary>
    public static string SuslKapat(string s)
    {
        var sb = new StringBuilder(); int son = 0; bool acik = false;
        foreach (Match m in Susl.Matches(s)) { sb.Append(s, son, m.Index - son); son = m.Index + m.Length; if (m.Value == "{}") { if (acik) sb.Append("{}"); acik = false; } else { if (acik) sb.Append("{}"); sb.Append(m.Value); acik = true; } }
        sb.Append(s, son, s.Length - son); if (acik) sb.Append("{}"); return sb.ToString();
    }

    /// <summary>Satırları tek metinde birleştirir. Boş satırlar paragraf sınırıdır.</summary>
    public static string Birlestir(IReadOnlyList<string> l, bool susl) => string.Join("\n", susl ? l.Select(SuslKapat) : l);

    /// <summary>Çeviriyi satırlara böler; satır sonunda açık kalan etiketi sonraki satırda yeniden açar.</summary>
    public static List<string> Bol(string s, int genislik, bool susl)
    {
        var l = Etiket.SatirlaraBol(s.Replace("\r\n", "\n"), genislik).Split('\n').ToList(); if (!susl) return l;
        string acik = null;
        for (int i = 0; i < l.Count; i++)
        {
            var t = acik != null ? acik + l[i] : l[i]; acik = null; foreach (Match m in Susl.Matches(t)) acik = m.Value == "{}" ? null : m.Value;
            l[i] = acik != null ? t + "{}" : t; l[i] = Regex.Replace(l[i], @"\{[A-Za-z_]+:[^{}]*\}\{\}", "");       // içi boş kalan etiket
        }
        return l;
    }
    public static int Genislik(IEnumerable<string> l) => l.Select(x => Gorunen(x).Length).DefaultIfEmpty(0).Max();
}
