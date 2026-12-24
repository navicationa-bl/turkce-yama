using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;

namespace TurkceYama.Motorlar;

/// <summary>
/// Lua kaynak kodu: metinleri kullanıldıkları yere göre ayırır (ekrana yazılan / karşılaştırılan / dosya adı) ve yalnız metnin
/// kendisini değiştirir; kodun geri kalanına dokunulmaz.
/// </summary>
public sealed class Lua
{
    public enum J { Ad, Metin, Sayi, Simge }
    public readonly record struct Jeton(J Tur, string Deger, int Bas, int Son);

    public readonly string Kaynak; public readonly List<Jeton> L = new();
    readonly SortedList<int, (int son, string yeni)> _degis = new();

    public Lua(string kaynak) { Kaynak = kaynak; Ayir(); Esle(); }

    // ---------------- jetonlar ----------------
    void Ayir()
    {
        var s = Kaynak; int i = 0, n = s.Length; if (s.StartsWith('#')) while (i < n && s[i] != '\n') i++;
        while (i < n)
        {
            char c = s[i];
            if (char.IsWhiteSpace(c) || c == '\uFEFF') { i++; continue; }
            if (c == '-' && i + 1 < n && s[i + 1] == '-')
            {
                i += 2; int d = UzunMu(i); if (d >= 0) i = UzunSon(i, d); else while (i < n && s[i] != '\n') i++;
                continue;
            }
            int b = i;
            if (c is '"' or '\'') { var v = Coz(ref i, c); L.Add(new(J.Metin, v, b, i)); continue; }
            if (c == '[') { int d = UzunMu(i); if (d >= 0) { i = UzunSon(i, d); int g = b + d + 2; if (g < n && s[g] == '\r') g++; if (g < n && s[g] == '\n') g++; L.Add(new(J.Metin, g <= i - d - 2 ? s[g..(i - d - 2)] : "", b, i)); continue; } }
            if (char.IsLetter(c) || c == '_') { while (i < n && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++; L.Add(new(J.Ad, s[b..i], b, i)); continue; }
            if (char.IsDigit(c) || c == '.' && i + 1 < n && char.IsDigit(s[i + 1])) { while (i < n && (char.IsLetterOrDigit(s[i]) || s[i] == '.' && !(i + 1 < n && s[i + 1] == '.') || s[i] is '+' or '-' && s[i - 1] is 'e' or 'E' or 'p' or 'P')) i++; L.Add(new(J.Sayi, s[b..i], b, i)); continue; }
            string u = i + 2 < n ? s.Substring(i, 3) : "", iki = i + 1 < n ? s.Substring(i, 2) : "";
            int k = u == "..." ? 3 : iki is ".." or "==" or "~=" or "<=" or ">=" or "::" or "//" or "<<" or ">>" ? 2 : 1; i += k; L.Add(new(J.Simge, s[b..i], b, i));
        }
    }
    int UzunMu(int i) { if (i >= Kaynak.Length || Kaynak[i] != '[') return -1; int d = 0; while (i + 1 + d < Kaynak.Length && Kaynak[i + 1 + d] == '=') d++; return i + 1 + d < Kaynak.Length && Kaynak[i + 1 + d] == '[' ? d : -1; }
    int UzunSon(int i, int d) { int k = Kaynak.IndexOf("]" + new string('=', d) + "]", i, StringComparison.Ordinal); return k < 0 ? Kaynak.Length : k + d + 2; }
    string Coz(ref int i, char q)
    {
        var s = Kaynak; var b = new List<byte>(); i++; var t = new char[1]; Span<byte> u = stackalloc byte[4];
        while (i < s.Length && s[i] != q && s[i] != '\n')
        {
            if (s[i] != '\\') { int uz = char.IsHighSurrogate(s[i]) && i + 1 < s.Length ? 2 : 1; int y = Encoding.UTF8.GetBytes(s.AsSpan(i, uz), u); for (int x = 0; x < y; x++) b.Add(u[x]); i += uz; continue; }
            i++; if (i >= s.Length) break; char c = s[i++];
            switch (c)
            {
                case 'n': b.Add(10); break; case 't': b.Add(9); break; case 'r': b.Add(13); break; case 'a': b.Add(7); break; case 'b': b.Add(8); break; case 'f': b.Add(12); break; case 'v': b.Add(11); break;
                case 'x': if (i + 1 < s.Length) { b.Add(Convert.ToByte(s.Substring(i, 2), 16)); i += 2; } break;
                case 'z': while (i < s.Length && char.IsWhiteSpace(s[i])) i++; break;
                case '\r': if (i < s.Length && s[i] == '\n') i++; b.Add(10); break; case '\n': b.Add(10); break;
                case 'u': { int e = s.IndexOf('}', i); if (e > 0 && s[i] == '{') { b.AddRange(Encoding.UTF8.GetBytes(char.ConvertFromUtf32(Convert.ToInt32(s[(i + 1)..e], 16)))); i = e + 1; } break; }
                default: if (char.IsDigit(c)) { int v = c - '0'; for (int k = 0; k < 2 && i < s.Length && char.IsDigit(s[i]); k++) v = v * 10 + (s[i++] - '0'); b.Add((byte)v); } else b.AddRange(Encoding.UTF8.GetBytes(new[] { c })); break;
            }
        }
        if (i < s.Length) i++; return Encoding.UTF8.GetString(b.ToArray());
    }
    public static string Yazi(string v)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in v) sb.Append(c switch { '\\' => "\\\\", '"' => "\\\"", '\n' => "\\n", '\r' => "\\r", '\t' => "\\t", < ' ' => "\\" + ((int)c).ToString("000"), _ => c.ToString() });
        return sb.Append('"').ToString();
    }

    // ---------------- parantez eşleri ve bağlam ----------------
    int[] _es, _ust;           // eş parantez, içinde bulunulan açılışın yeri
    void Esle()
    {
        _es = new int[L.Count]; _ust = new int[L.Count]; Array.Fill(_es, -1); var y = new Stack<int>();
        for (int i = 0; i < L.Count; i++)
        {
            var d = L[i].Tur == J.Simge ? L[i].Deger : "";
            if (d is ")" or "]" or "}" && y.Count > 0) { int a = y.Pop(); _es[a] = i; _es[i] = a; }
            _ust[i] = y.Count > 0 ? y.Peek() : -1; if (d is "(" or "[" or "{") y.Push(i);
        }
    }
    bool S(int i, string d) => i >= 0 && i < L.Count && L[i].Tur == J.Simge && L[i].Deger == d;
    static readonly HashSet<string> AnahtarSoz = new() { "and", "break", "do", "else", "elseif", "end", "for", "function", "goto", "if", "in", "local", "not", "or", "repeat", "return", "then", "until", "while" };
    bool Isim(int i) => i >= 0 && i < L.Count && L[i].Tur == J.Ad && !AnahtarSoz.Contains(L[i].Deger);

    /// <summary>i konumunda biten "a.b:c" zincirinin adı.</summary>
    string Zincir(int i)
    {
        var p = new List<string>();
        while (i >= 0)
        {
            if (Isim(i)) { p.Insert(0, L[i].Deger); i--; } else if ((S(i, "]") || S(i, ")")) && _es[i] >= 0) { i = _es[i] - 1; if (p.Count == 0 || p[0] != "?") p.Insert(0, "?"); if (Isim(i)) continue; } else break;
            if (S(i, ".") || S(i, ":")) { p.Insert(0, L[i].Deger); i--; } else break;
        }
        return string.Concat(p);
    }

    /// <summary>Bir metnin (ya da birleştirme zincirinin) kod içindeki yeri.</summary>
    public sealed class Yer
    {
        /// <summary>Tablo alanı adı ("text = …"), yoksa null.</summary>
        public string Alan;
        /// <summary>Tabloda kaçıncı sıradaki öğe (adsızsa), değilse -1.</summary>
        public int Sira = -1;
        /// <summary>Doğrudan argümanı olduğu işlev ("love.graphics.print") ve kaçıncı argüman.</summary>
        public string Islev; public int Arguman;
        /// <summary>İçinde bulunduğu tablonun açılışı ve o tablonun kendi alan adı/işlevi.</summary>
        public int Tablo = -1; public string UstAlan, UstIslev;
        /// <summary>Karşılaştırılıyor ya da anahtar olarak kullanılıyor.</summary>
        public bool Anahtar;
        /// <summary>"x.y = …" atamasında hedefin son adı.</summary>
        public string Atama;
    }

    public Yer YerBul(int bas, int son)
    {
        var y = new Yer(); int o = bas - 1, s = son; int u = _ust[bas];
        while (S(o, "(") && S(s, ")") && !(Isim(o - 1) || S(o - 1, "]") || S(o - 1, ")"))) { o--; s++; u = o >= 0 ? _ust[o + 1] : -1; }
        if (S(o, "==") || S(o, "~=") || S(s, "==") || S(s, "~=")) { y.Anahtar = true; return y; }
        if (S(o, "[") && S(s, "]")) { y.Anahtar = true; return y; }
        // "a and b or c": değer olarak kullanım; bağlamı ifadenin başında
        int b = IfadeBasi(bas); o = b - 1;
        if (S(o, "=")) { if (u >= 0 && S(u, "{") && _ust[o] == u) { y.Alan = S(o - 1, "]") ? (L[_es[o - 1] + 1].Tur == J.Metin ? L[_es[o - 1] + 1].Deger : null) : Isim(o - 1) ? L[o - 1].Deger : null; y.Tablo = u; } else y.Atama = Zincir(o - 1).Split('.', ':')[^1]; }
        else if (u >= 0 && S(u, "{")) { y.Tablo = u; int k = 0; for (int i = u + 1; i < b; i++) if (_ust[i] == u && (S(i, ",") || S(i, ";"))) k++; y.Sira = k; }
        else if (u >= 0 && S(u, "(")) { y.Islev = Zincir(u - 1); for (int i = u + 1; i < b; i++) if (_ust[i] == u && S(i, ",")) y.Arguman++; }
        else if (Isim(o)) y.Islev = Zincir(o);                                                        // print "x"
        if (y.Tablo >= 0)
        {
            var t = YerBulTablo(y.Tablo); y.UstAlan = t.Alan ?? t.Atama; y.UstIslev = t.Islev;
            if (y.UstAlan == null && t.Tablo >= 0) { var t2 = YerBulTablo(t.Tablo); y.UstAlan = t2.Alan ?? t2.Atama; y.UstIslev ??= t2.Islev; }
        }
        return y;
    }
    Yer YerBulTablo(int t)
    {
        var y = new Yer(); int o = t - 1, u = _ust[t];
        if (S(o, "=")) { if (u >= 0 && S(u, "{") && _ust[o] == u) y.Alan = S(o - 1, "]") && L[_es[o - 1] + 1].Tur == J.Metin ? L[_es[o - 1] + 1].Deger : Isim(o - 1) ? L[o - 1].Deger : null; else y.Atama = Zincir(o - 1).Split('.', ':')[^1]; }
        if (u >= 0 && S(u, "{")) y.Tablo = u; else if (u >= 0 && S(u, "(")) y.Islev = Zincir(u - 1); else if (Isim(o)) y.Islev = Zincir(o);
        return y;
    }
    int IfadeBasi(int i)
    {
        int u = _ust[i];
        while (i > 0) { int o = i - 1; if (_ust[o] != u && !(L[o].Tur == J.Simge && L[o].Deger is ")" or "]" or "}")) break; if (S(o, ",") || S(o, ";") || S(o, "=") || L[o].Tur == J.Simge && L[o].Deger is "{" or "(" or "[") break; if (L[o].Tur == J.Ad && AnahtarSoz.Contains(L[o].Deger) && L[o].Deger is not ("and" or "or" or "not")) break; if (L[o].Deger is "and" or "or" or "not" || S(o, "..") || S(i, "..") || L[i].Deger is "and" or "or" or "not" || L[o].Tur == J.Simge || L[i].Tur == J.Simge) i = L[o].Tur == J.Simge && L[o].Deger is ")" or "]" or "}" && _es[o] >= 0 ? _es[o] : o; else break; }
        return i;
    }

    // ---------------- birleştirme zinciri ----------------
    int IslenenSonu(int i)
    {
        while (S(i, "-") || S(i, "#") || i < L.Count && L[i].Tur == J.Ad && L[i].Deger == "not") i++;
        if (i >= L.Count) return -1;
        if (L[i].Tur is J.Metin or J.Sayi) i++;
        else if (S(i, "(") || S(i, "{")) { if (_es[i] < 0) return -1; i = _es[i] + 1; }
        else if (Isim(i)) i++; else return -1;
        while (i < L.Count)
        {
            if ((S(i, ".") || S(i, ":")) && Isim(i + 1)) i += 2;
            else if ((S(i, "(") || S(i, "[")) && _es[i] > 0) i = _es[i] + 1;
            else if ((i < L.Count && L[i].Tur == J.Metin || S(i, "{")) && L[i - 1].Tur == J.Ad && Kaynak[L[i - 1].Son..L[i].Bas].Trim().Length == 0 && _es[i] is var e && (L[i].Tur == J.Metin || e > 0)) i = L[i].Tur == J.Metin ? i + 1 : e + 1;
            else break;
        }
        if (S(i, "+") || S(i, "-") || S(i, "*") || S(i, "/") || S(i, "%") || S(i, "^")) return IslenenSonu(i + 1);
        return i;
    }
    int IslenenBasi(int i)      // i: işlenenin son jetonu
    {
        while (true)
        {
            if ((S(i, ")") || S(i, "]") || S(i, "}")) && _es[i] >= 0) { i = _es[i]; if (Isim(i - 1) || S(i - 1, ")") || S(i - 1, "]")) { i--; continue; } }
            if (L[i].Tur == J.Metin && Isim(i - 1)) { i--; continue; }
            if (S(i - 1, ".") || S(i - 1, ":")) { i -= 2; continue; }
            if (i - 1 >= 0 && L[i - 1].Tur == J.Simge && L[i - 1].Deger is "+" or "*" or "/" or "%" or "-" && i - 2 >= 0 && (L[i - 2].Tur is J.Sayi or J.Metin || Isim(i - 2) || S(i - 2, ")") || S(i - 2, "]"))) { i -= 2; continue; }
            if (S(i - 1, "#") || S(i - 1, "-")) { i--; continue; }
            return i;
        }
    }

    /// <summary>Metinleri tek tek ya da birleştirme zinciriyle (a .. b .. c) verir: [bas, son) jeton aralığı ve parçaları.</summary>
    public IEnumerable<(int bas, int son, List<(int b, int s, string metin)> parca)> Ifadeler()
    {
        int son = 0;
        for (int i = 0; i < L.Count; i++)
        {
            if (L[i].Tur != J.Metin || i < son) continue;
            int b = i; while (S(b - 1, "..") && b - 2 >= son) { int y = IslenenBasi(b - 2); if (y < son || y >= b) break; b = y; }
            var p = new List<(int, int, string)>(); int k = b;
            while (true) { int e = IslenenSonu(k); if (e <= k) { p = null; break; } p.Add((k, e, e == k + 1 && L[k].Tur == J.Metin ? L[k].Deger : null)); k = e; if (!S(k, "..")) break; k++; }
            if (p == null || k <= i) { yield return (i, i + 1, new() { (i, i + 1, L[i].Deger) }); continue; }
            // parçanın içinde ayrıca metin olabilir (işlev argümanı): onlar kendi başına ele alınır
            yield return (b, k, p);
            foreach (var (pb, ps, m) in p) if (m == null) for (int x = pb; x < ps; x++) if (L[x].Tur == J.Metin) yield return (x, x + 1, new() { (x, x + 1, L[x].Deger) });
            son = k;
        }
    }
    public string Kod(int b, int s) => Kaynak[L[b].Bas..L[s - 1].Son];

    /// <summary>Jeton aralığını yeni kodla değiştirir.</summary>
    public void Degistir(int bas, int son, string kod) => _degis[L[bas].Bas] = (L[son - 1].Son, kod);
    public bool Degisti => _degis.Count > 0;
    public string Sonuc()
    {
        var sb = new StringBuilder(Kaynak.Length + 1024); int son = 0;
        foreach (var (b, (s, y)) in _degis) { if (b < son) continue; sb.Append(Kaynak, son, b - son); sb.Append(y); son = s; }
        return sb.Append(Kaynak, son, Kaynak.Length - son).ToString();
    }

    /// <summary>Tablodaki öğeler: (jeton aralığı, adı ya da null).</summary>
    public IEnumerable<(int bas, int son, string ad)> Ogeler(int tablo)
    {
        int son = _es[tablo], b = tablo + 1;
        for (int i = b; i <= son; i++)
        {
            if (i < son && !(_ust[i] == tablo && (S(i, ",") || S(i, ";")))) continue;
            if (i > b)
            {
                string ad = null; int d = b;
                if (Isim(b) && S(b + 1, "=")) { ad = L[b].Deger; d = b + 2; } else if (S(b, "[") && _es[b] > 0 && S(_es[b] + 1, "=")) { ad = _es[b] == b + 2 ? L[b + 1].Deger : ""; d = _es[b] + 2; }
                if (d < i) yield return (d, i, ad);
            }
            b = i + 1;
        }
    }
    public bool TabloMu(int i) => S(i, "{") && _es[i] > 0;
    public int Es(int i) => _es[i];
}
