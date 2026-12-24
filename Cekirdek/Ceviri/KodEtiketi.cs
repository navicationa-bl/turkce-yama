using System.Text;
using System.Text.RegularExpressions;

namespace TurkceYama.Ceviri;

/// <summary>Metnin içindeki oyun komutları (makro, bağlantı hedefi, değişken) çevirmene boşluksuz bir etiket olarak gider, dönüşte aynen yerine konur.</summary>
public static class KodEtiketi
{
    static readonly Regex Geri = new(@"<(?<t>[kh])=""(?<d>[^""]*)""/>", RegexOptions.Compiled);
    public static string Sar(string p) => p.Length == 0 ? "" : p.All(c => c is not ('<' or '>' or '"') && !char.IsWhiteSpace(c)) ? $"<k=\"{p}\"/>" : $"<h=\"{Convert.ToHexString(Encoding.UTF8.GetBytes(p))}\"/>";
    public static string Ac(string s) => s.Contains("<k=\"") || s.Contains("<h=\"") ? Geri.Replace(s, m => m.Groups["t"].Value == "k" ? m.Groups["d"].Value : Encoding.UTF8.GetString(Convert.FromHexString(m.Groups["d"].Value))) : s;
    /// <summary>Etiketler çıkarılmış düz yazı (süzgeçten geçirmek için).</summary>
    public static string Duz(string s) => Geri.Replace(s, " ");
}
