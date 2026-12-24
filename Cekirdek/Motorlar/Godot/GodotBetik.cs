using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;

namespace TurkceYama.Motorlar.Godot;

/// <summary>
/// GDScript betiği: düz metin (.gd) ya da derlenmiş (.gdc; Godot 3, 4.3+). Betik jetonlara ayrılır, ifadeler çözülür ve her metin sabitinin nerede
/// kullanıldığı bulunur: ekrana yazan işlev/alan, iç işleyiş (düğüm yolu, sinyal, sözlük anahtarı, karşılaştırma) ya da belirsiz.
/// Değişiklik yalnız ilgili jetona yapılır; aynı metnin betikteki öteki kullanımları etkilenmez.
/// </summary>
sealed class GodotBetik
{
    public enum J { Ad, Metin, Deger, Isaret, Kelime, Satir }
    public sealed class Jeton { public J T; public string S; public int Bas, Son, Ham; /** düğüm yolu, StringName: hiç çevrilmez */ public bool Ozel; public string Onek; internal string Yeni; public override string ToString() => T + ":" + S; }
    public enum Karar { Belirsiz, Gorunur, Ic }
    /// <summary>Betikteki bir metin sabiti. Ad: aktığı alan ya da işlev. Tr: tr("...") içinde.</summary>
    public sealed class Yazi { public Jeton J; public Karar K; public string Ad, Islev, Konusan; public bool Bicim, Tr; public int No; public string Metin => J.S; }
    /// <summary>"Press " + tuş + " to jump".</summary>
    public sealed class Zincir { public bool Tr; /** bütün parçaları sabit: tek metin */ public bool Sabit => Parca.All(p => p.sabit != null); public int Bas, Son, No; public Karar K; public string Ad, Islev; public readonly List<(Jeton sabit, int bas, int son, string ad)> Parca = new(); }

    public readonly List<Jeton> L = new(); public readonly List<Yazi> Yazilar = new(); public readonly List<Zincir> Zincirler = new(); /** karşılaştırılan, anahtar ya da yol olarak kullanılan metinler */ public readonly HashSet<string> Anahtarlar = new(StringComparer.Ordinal); readonly string _kaynak; string _islev = ""; public int Atlanan;

    // ================= derlenmiş betik =================
    const string T3 = "#EMPTY #IDENTIFIER #LITERAL self #BUILT_IN_TYPE #BUILT_IN_FUNC in == != < <= > >= and or not + - * / % << >> = += -= *= /= %= <<= >>= &= |= ^= & | ^ ~ if elif else for while break continue pass return match func class class_name extends is onready tool static export setget const var as void enum preload assert yield signal breakpoint remote sync master slave puppet remotesync mastersync puppetsync [ ] { } ( ) , ; . ? : $ -> \n PI TAU _ INF NAN #ERROR #EOF #CURSOR #MAX";
    const string T43 = "#EMPTY #ANNOTATION #IDENTIFIER #LITERAL < <= > >= == != and or not and or not & | ~ ^ << >> + - * ** / % = += -= *= **= /= %= <<= >>= &= |= ^= if elif else for while break continue pass return match when as assert await breakpoint class class_name const enum extends func in is namespace preload self signal static super trait var void yield [ ] { } ( ) , ; . .. : $ -> _ \n #INDENT #DEDENT PI TAU INF NAN #VCS #BACKTICK #QUESTION #ERROR #EOF #MAX";
    static readonly string[] _t3 = T3.Split(' '), _t43 = T43.Split(' '), _t45 = T43.Replace(" .. ", " .. ... ").Split(' '); static readonly string[] Islev3 = "sin cos tan sinh cosh tanh asin acos atan atan2 sqrt fmod fposmod posmod floor ceil round abs sign pow log exp is_nan is_inf is_equal_approx is_zero_approx ease decimals step_decimals stepify lerp lerp_angle inverse_lerp range_lerp smoothstep move_toward dectime randomize randi randf rand_range seed rand_seed deg2rad rad2deg linear2db db2linear polar2cartesian cartesian2polar wrapi wrapf max min clamp nearest_po2 weakref funcref convert typeof type_exists char ord str print printt prints printerr printraw print_debug push_error push_warning var2str str2var var2bytes bytes2var range load inst2dict dict2inst validate_json parse_json to_json hash Color8 ColorN print_stack get_stack instance_from_id len is_instance_valid deep_equal".Split(' ');
    static readonly HashSet<string> Isaretler = new("== != < <= > >= + - * ** / % << >> = := += -= *= **= /= %= <<= >>= &= |= ^= & | ^ ~ [ ] { } ( ) , ; . .. ... ? : $ ->".Split(' '));
    readonly byte[] _bin; readonly int _surum; readonly bool _g4; readonly List<byte[]> _adHam = new(), _sabitHam = new(); readonly List<string> _ad = new(); readonly List<(uint a, uint b)> _satir = new(), _sutun = new(); readonly List<(uint t, uint satir)> _jet = new();

    public static bool Derlenmis(byte[] v) => v.Length > 12 && v[0] == 'G' && v[1] == 'D' && v[2] == 'S' && v[3] == 'C';
    public GodotBetik(byte[] v)
    {
        if (!Derlenmis(v)) { var s = Encoding.UTF8.GetString(v); if (s.Length > 0 && s[0] == '\uFEFF') s = s[1..]; _kaynak = s; Ayir(s); }
        else
        {
            _bin = v; _surum = BitConverter.ToInt32(v, 4); _g4 = _surum >= 100; int k; uint na, ns, nl, nt; string[] tab; if (_g4) { int boy = BitConverter.ToInt32(v, 8); if (boy > 0) { using var z = new ZstdSharp.Decompressor(); v = z.Unwrap(v.AsSpan(12)).ToArray(); } else v = v[12..]; na = U(v, 0); ns = U(v, 4); nl = U(v, 8); nt = U(v, _surum == 100 ? 16 : 12); k = _surum == 100 ? 20 : 16; tab = _surum == 100 ? _t43 : _t45; }
            else { if (_surum != 13) throw new InvalidDataException("GDScript bayt kodu sürümü " + _surum); na = U(v, 8); ns = U(v, 12); nl = U(v, 16); nt = U(v, 20); k = 24; tab = _t3; }
            for (int i = 0; i < na; i++) { int n = (int)U(v, k) * (_g4 ? 4 : 1); var h = v.AsSpan(k, 4 + n).ToArray(); _adHam.Add(h); var c = h.AsSpan(4).ToArray(); for (int j = 0; j < c.Length; j++) c[j] ^= 0xB6; _ad.Add((_g4 ? Encoding.UTF32 : Encoding.UTF8).GetString(c).TrimEnd('\0')); k += 4 + n; }
            var sm = new List<(string s, bool ozel, bool metin)>(); for (int i = 0; i < ns; i++) { int b = k; sm.Add(Sabit(v, ref k)); _sabitHam.Add(v.AsSpan(b, k - b).ToArray()); }
            for (int i = 0; i < nl; i++, k += 8) _satir.Add((U(v, k), U(v, k + 4))); if (_g4) for (int i = 0; i < nl; i++, k += 8) _sutun.Add((U(v, k), U(v, k + 4)));
            for (int i = 0; i < nt; i++) { uint t; if ((v[k] & 0x80) != 0) { t = U(v, k) & ~0x80u; k += 4; } else t = v[k++]; uint st = 0; if (_g4) { st = U(v, k); k += 4; } _jet.Add((t, st)); }
            for (int i = 0; i < _jet.Count; i++)
            {
                uint t = _jet[i].t; int tip = (int)(t & (_g4 ? 0x7Fu : 0xFFu)), no = (int)(t >> 8); if (tip >= tab.Length) throw new InvalidDataException("bilinmeyen jeton"); var a = tab[tip]; var j = new Jeton { Ham = i, Bas = i, Son = i + 1 };
                switch (a) { case "#IDENTIFIER": j.T = J.Ad; j.S = _ad[no]; break; case "#LITERAL": var s = sm[no]; j.T = s.metin ? J.Metin : J.Deger; j.S = s.s; j.Ozel = s.ozel; break; case "#BUILT_IN_FUNC": j.T = J.Ad; j.S = no < Islev3.Length ? Islev3[no] : "?"; break; case "#BUILT_IN_TYPE": j.T = J.Ad; j.S = "Tip"; break; case "#ANNOTATION": j.T = J.Kelime; j.S = "@"; break; case "\n": j.T = J.Satir; break; case "#INDENT" or "#DEDENT" or "#EMPTY": continue; case "#EOF": j.T = J.Satir; break; case "PI" or "TAU" or "INF" or "NAN": j.T = J.Deger; j.S = a; break; default: if (a[0] == '#') throw new InvalidDataException("jeton " + a); j.T = Isaretler.Contains(a) ? J.Isaret : J.Kelime; j.S = a; break; }
                L.Add(j);
            }
        }
        Cozumle();
    }
    static uint U(byte[] v, int k) => BinaryPrimitives.ReadUInt32LittleEndian(v.AsSpan(k));
    (string, bool, bool) Sabit(byte[] v, ref int k)
    {
        uint h = U(v, k); int t = (int)(h & 0xFFFF); bool b64 = (h & 0x10000) != 0; k += 4; string Y(ref int q) { int n = (int)U(v, q); var s = Encoding.UTF8.GetString(v, q + 4, n); q += 4 + (n + 3) / 4 * 4; return s; }
        switch (t) { case 0: return ("null", false, false); case 1: case 2: case 3: { var s = t == 1 ? U(v, k) != 0 ? "true" : "false" : t == 2 ? (b64 ? BitConverter.ToInt64(v, k) : BitConverter.ToInt32(v, k)).ToString() : "0.0"; k += t != 1 && b64 ? 8 : 4; return (s, false, false); } case 4: return (Y(ref k), false, true); }
        if (_g4 ? t == 21 : false) return (Y(ref k), true, true); if (t == (_g4 ? 22 : 15)) { uint n = U(v, k); if ((n & 0x80000000) == 0) return (Encoding.UTF8.GetString(v, k, (k += 4) - k + 4), true, true); n &= 0x7FFFFFFF; uint a = U(v, k + 4); k += 12; var sb = new StringBuilder(); for (uint i = 0; i < n + a; i++) sb.Append(i > 0 ? "/" : "").Append(Y(ref k)); return (sb.ToString(), true, true); } throw new InvalidDataException("sabit türü " + t);
    }

    // ================= düz metin =================
    static readonly HashSet<string> KelimeSet = new("if elif else for while break continue pass return match func class class_name extends is onready tool static export setget const var as void enum preload assert yield await signal breakpoint remote sync master slave puppet remotesync mastersync puppetsync self in and or not super when namespace trait".Split(' '));
    static readonly string[] Cok = { "<<=", ">>=", "**=", "...", "==", "!=", "<=", ">=", ":=", "->", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "&&", "||", "<<", ">>", "**", ".." };
    void Ayir(string s)
    {
        int i = 0; while (i < s.Length)
        {
            char c = s[i]; if (c is ' ' or '\t' or '\r') { i++; continue; } if (c == '\\' && i + 1 < s.Length && s[i + 1] is '\n' or '\r') { while (i < s.Length && s[i] != '\n') i++; i++; continue; } if (c == '\n') { L.Add(new Jeton { T = J.Satir, Bas = i, Son = i + 1 }); i++; continue; } if (c == '#') { while (i < s.Length && s[i] != '\n') i++; continue; }
            bool ham = c == 'r' && i + 1 < s.Length && s[i + 1] is '"' or '\''; bool onek = c is '&' or '^' or '@' or '$' or '%' && i + 1 < s.Length && s[i + 1] is '"' or '\''; if (onek && c == '%' && L.Count > 0 && L[^1] is { } o && (o.T is J.Ad or J.Metin or J.Deger || o.S is ")" or "]" or "}")) onek = false;
            if (c is '"' or '\'' || ham || onek) { int b = i; if (ham || onek) i++; int k = i; var y = Metin(s, ref i, ham); L.Add(new Jeton { T = J.Metin, S = y, Bas = b, Son = i, Ozel = onek, Onek = s[b..k] + (i - k >= 6 && s[k + 1] == s[k] && s[k + 2] == s[k] ? new string(s[k], 3) : s[k].ToString()) }); continue; }
            if (char.IsLetter(c) || c == '_') { int b = i; while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++; var a = s[b..i]; L.Add(new Jeton { T = a is "true" or "false" or "null" or "PI" or "TAU" or "INF" or "NAN" ? J.Deger : KelimeSet.Contains(a) ? J.Kelime : J.Ad, S = a, Bas = b, Son = i }); continue; }
            if (char.IsDigit(c) || c == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1])) { int b = i; while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] is '_' or '.' || s[i] is '+' or '-' && s[i - 1] is 'e' or 'E' && !s[b..i].StartsWith("0x"))) i++; L.Add(new Jeton { T = J.Deger, S = s[b..i], Bas = b, Son = i }); continue; }
            var m = Cok.FirstOrDefault(x => string.CompareOrdinal(s, i, x, 0, x.Length) == 0) ?? c.ToString(); var ad = m switch { "&&" => "and", "||" => "or", "!" => "not", _ => m }; L.Add(new Jeton { T = Isaretler.Contains(ad) ? J.Isaret : J.Kelime, S = ad, Bas = i, Son = i += m.Length });
        }
        L.Add(new Jeton { T = J.Satir, Bas = s.Length, Son = s.Length });
    }
    static string Metin(string s, ref int i, bool ham)
    {
        char q = s[i]; bool uc = i + 2 < s.Length && s[i + 1] == q && s[i + 2] == q; i += uc ? 3 : 1; var sb = new StringBuilder(); while (i < s.Length)
        {
            if (s[i] == q && (!uc || i + 2 < s.Length && s[i + 1] == q && s[i + 2] == q)) { i += uc ? 3 : 1; return sb.ToString(); } if (s[i] != '\\' || i + 1 >= s.Length) { sb.Append(s[i++]); continue; } char e = s[i + 1]; if (ham) { sb.Append('\\').Append(e); i += 2; continue; } i += 2;
            switch (e) { case 'n': sb.Append('\n'); break; case 't': sb.Append('\t'); break; case 'r': sb.Append('\r'); break; case 'a': sb.Append('\a'); break; case 'b': sb.Append('\b'); break; case 'f': sb.Append('\f'); break; case 'v': sb.Append('\v'); break; case '\r': if (i < s.Length && s[i] == '\n') i++; break; case '\n': break; case 'u': case 'U': { int n = e == 'u' ? 4 : 6; if (i + n <= s.Length && int.TryParse(s.AsSpan(i, n), NumberStyles.HexNumber, null, out var u)) { sb.Append(char.ConvertFromUtf32(u is >= 0xD800 and < 0xE000 or > 0x10FFFF ? 0xFFFD : u)); i += n; } break; } default: sb.Append(e); break; }
        }
        return sb.ToString();
    }

    // ================= ifade çözümleyici =================
    sealed class D { public char T; public string S; public Jeton J; public List<D> K = new(); public int Bas, Son; }
    int _i; Jeton Su => _i < L.Count ? L[_i] : Son_; static readonly Jeton Son_ = new() { T = J.Satir }; int _ic;
    sealed class Hatali : Exception { }
    void BosGec() { if (_ic > 0) while (_i < L.Count && L[_i].T == J.Satir) _i++; }
    bool Bu(string s) { BosGec(); return Su.T is J.Isaret or J.Kelime && Su.S == s; } bool Al(string s) { if (!Bu(s)) return false; _i++; return true; } void Iste(string s) { if (!Al(s)) throw new Hatali(); }
    static int Oncelik(string s) => s switch { "or" => 1, "and" => 2, "in" or "==" or "!=" or "<" or "<=" or ">" or ">=" => 4, "|" => 5, "^" => 6, "&" => 7, "<<" or ">>" => 8, "+" or "-" => 9, "*" or "/" or "%" => 10, "is" or "as" => 12, "**" => 13, _ => 0 };
    D Ifade() { int b = _i; var d = Iki(1); if (Bu("if")) { _i++; var k = Iki(1); Iste("else"); var y = Ifade(); return new D { T = 'Q', K = { d, k, y }, Bas = b, Son = _i }; } return d; }
    D Iki(int en)
    {
        int b = _i; BosGec(); D s = Bu("not") ? Tek("not", 3) : Birli(); while (true)
        {
            BosGec(); var j = Su; bool degil = j.T == J.Kelime && j.S == "not" && _i + 1 < L.Count && L[_i + 1].S == "in"; var op = degil ? "in" : j.T is J.Isaret or J.Kelime ? j.S : null; int o = op == null ? 0 : Oncelik(op); if (o < en || o == 0) return s; _i += degil ? 2 : 1; if (op == "is" && Bu("not")) _i++; var r = Iki(o + 1); s = new D { T = 'B', S = op, K = { s, r }, Bas = b, Son = _i };
        }
    }
    D Tek(string op, int o) { int b = _i; _i++; var k = o == 3 ? Iki(4) : Birli(); return new D { T = 'U', S = op, K = { k }, Bas = b, Son = _i }; }
    D Birli() { BosGec(); if (Su.T is J.Isaret or J.Kelime && Su.S is "-" or "+" or "~" or "not" or "await") return Tek(Su.S, 0); return Sonek(Asal()); }
    D Sonek(D d)
    {
        while (true)
        {
            if (_ic > 0) { int k = _i; while (k < L.Count && L[k].T == J.Satir) k++; if (k < L.Count && L[k].T == J.Isaret && L[k].S is "." or "(" or "[") _i = k; } if (Su.T != J.Isaret) return d; if (Su.S == ".") { _i++; BosGec(); var a = Su; if (a.T is not (J.Ad or J.Kelime or J.Deger)) throw new Hatali(); _i++; d = new D { T = 'A', S = a.S, K = { d }, Bas = d.Bas, Son = _i }; }
            else if (Su.S == "(") { var l = Liste("(", ")"); d = new D { T = 'C', S = d.T is 'A' or 'I' ? d.S : null, K = l, Bas = d.Bas, Son = _i, J = null }; d.K.Insert(0, new D { T = '0' }); } else if (Su.S == "[") { var l = Liste("[", "]"); d = new D { T = 'X', S = d.S, K = { d }, Bas = d.Bas, Son = _i }; d.K.AddRange(l); } else return d;
        }
    }
    List<D> Liste(string ac, string kapa) { Iste(ac); _ic++; try { var l = new List<D>(); while (!Al(kapa)) { l.Add(Ifade()); if (!Al(",")) { Iste(kapa); break; } } return l; } finally { _ic--; } }
    D Asal()
    {
        BosGec(); int b = _i; var j = Su; if (j.T == J.Metin) { _i++; if (j.Ozel) return new D { T = 'P', S = j.S, J = j, Bas = b, Son = _i }; var d = new D { T = 'S', J = j, S = j.S, Bas = b, Son = _i }; return d; } if (j.T == J.Deger) { _i++; return new D { T = 'N', S = j.S, Bas = b, Son = _i }; } if (j.T == J.Ad) { _i++; return new D { T = 'I', S = j.S, Bas = b, Son = _i }; }
        if (j.T == J.Isaret) switch (j.S)
            {
                case "(": { _i++; _ic++; try { var d = Ifade(); Iste(")"); return new D { T = 'G', K = { d }, Bas = b, Son = _i }; } finally { _ic--; } }
                case "[": return new D { T = 'L', K = Liste("[", "]"), Bas = b, Son = _i }; case "{": { _i++; _ic++; try { var d = new D { T = 'M', Bas = b }; while (!Al("}")) { var a = Iki(1); if (Al("=")) a.T = a.T == 'I' ? 'k' : a.T; else Iste(":"); d.K.Add(a); d.K.Add(Ifade()); if (!Al(",")) { Iste("}"); break; } } d.Son = _i; return d; } finally { _ic--; } }
                case "$": case "%": { _i++; while (_i < L.Count && (L[_i].T is J.Ad or J.Kelime or J.Metin or J.Deger || L[_i].S is "/" or "%" or "..")) { bool ayir = L[_i].S is "/" or "%" or ".."; if (L[_i].T == J.Metin) { L[_i].Ozel = true; Anahtarlar.Add(L[_i].S); } _i++; if (!ayir && !(Su.T == J.Isaret && Su.S == "/")) break; } return new D { T = 'P', Bas = b, Son = _i }; }
                case ".": _i++; { var a = Su; _i++; return new D { T = 'I', S = a.S, Bas = b, Son = _i }; }
            }
        if (j.T == J.Kelime) switch (j.S)
            {
                case "self": case "super": _i++; return new D { T = 'I', S = j.S, Bas = b, Son = _i }; case "preload": case "assert": case "yield": case "load": case "range": _i++; return new D { T = 'I', S = j.S, Bas = b, Son = _i };
                case "func": { _i++; if (Su.T == J.Ad) _i++; Param(); if (Al("->")) { _i++; while (Su.S is "." or "[" or "]" || Su.T == J.Ad && L[_i - 1].S is "." or "[") _i++; } Iste(":"); int eski = _ic; _ic = 0; int dd = 0; while (_i < L.Count) { if (dd == 0 && Su.T == J.Isaret && Su.S is ")" or "]" or "}" or ",") break; if (Su.T == J.Satir) { _i++; continue; } int once = _i; Deyim(true); if (_i == once) { if (Su.T == J.Isaret && Su.S is ")" or "]" or "}" or ",") break; _i++; } } _ic = eski; return new D { T = 'F', Bas = b, Son = _i }; }
                case "_": _i++; return new D { T = 'I', S = "_", Bas = b, Son = _i };
            }
        throw new Hatali();
    }
    void Param() { Iste("("); _ic++; try { while (!Al(")")) { BosGec(); if (Su.S is "..." or "var") _i++; var ad = Su.S; _i++; if (Al(":") && !Bu("=")) TipGec(); if (Al("=") || Al(":=")) Bak(Ifade(), Karar.Belirsiz, ad); if (!Al(",")) { Iste(")"); break; } } } finally { _ic--; } }
    void TipGec() { int d = 0; while (_i < L.Count) { var j = Su; if (j.T == J.Satir) return; if (j.T == J.Isaret) { if (j.S == "[") d++; else if (j.S == "]") { if (d == 0) return; d--; } else if (j.S == "." || j.S == "," && d > 0) { } else return; } else if (j.T is not (J.Ad or J.Kelime) || j.S is "setget" or "if") return; _i++; } }

    // ================= deyimler =================
    void Cozumle() { while (_i < L.Count) { if (Su.T == J.Satir || Su.T == J.Isaret && Su.S == ";") { _i++; continue; } int b = _i; try { _ic = 0; Deyim(false); } catch (Hatali) { Atlanan++; int d = 0; _i = Math.Max(_i, b); while (_i < L.Count && !(L[_i].T == J.Satir && d <= 0)) { if (L[_i].T == J.Isaret) { if (L[_i].S is "(" or "[" or "{") d++; else if (L[_i].S is ")" or "]" or "}") d--; } _i++; } Cozulemeyen.Add(string.Join(" ", L.Skip(b).Take(Math.Min(_i - b, 60)).Select(x => x.T == J.Metin ? "\"" + x.S + "\"" : x.S))); for (int k = b; k < _i; k++) if (L[k].T == J.Metin && !L[k].Ozel && !_gorulen.Contains(L[k])) Yaz(L[k], Karar.Belirsiz, null, false, false); } if (_i == b) _i++; } }
    /// <summary>Çözülemeyen satırların jetonları (geliştirme için).</summary>
    public readonly List<string> Cozulemeyen = new();
    readonly HashSet<Jeton> _gorulen = new(ReferenceEqualityComparer.Instance);
    void SatirGec() { while (_i < L.Count && L[_i].T != J.Satir) { if (L[_i].T == J.Metin) Anahtarlar.Add(L[_i].S); _i++; } }
    void Deyim(bool lambda)
    {
        var j = Su; if (j.T == J.Kelime) switch (j.S)
            {
                case "@": case "export": { _i++; if (Su.T is J.Ad or J.Kelime && j.S == "@" && _kaynak != null) _i++; if (Bu("(")) foreach (var x in Liste("(", ")")) Bak(x, Karar.Ic, null); return; } case "onready": case "tool": case "static": case "remote": case "sync": case "master": case "slave": case "puppet": case "remotesync": case "mastersync": case "puppetsync": _i++; return;
                case "var": case "const": { _i++; var ad = Su.S; _i++; if (Al(":") && !Bu("=")) TipGec(); if (Al("=") || Al(":=")) Bak(Ifade(), Karar.Belirsiz, ad); if (Bu("setget")) SatirGec(); return; }
                case "func": { _i++; if (Su.T is J.Ad or J.Kelime) { if (!lambda) _islev = Su.S; _i++; } Param(); if (Al(".")) foreach (var x in Liste("(", ")")) Bak(x, Karar.Belirsiz, null); if (Al("->")) TipGec(); Al(":"); return; } case "signal": case "extends": case "class_name": SatirGec(); return; case "class": _i++; if (Su.T == J.Ad) _i++; if (Al("extends")) while (_i < L.Count && !Bu(":") && Su.T != J.Satir) _i++; Al(":"); return; case "enum": while (_i < L.Count && !Bu("}")) _i++; _i++; return;
                case "return": _i++; if (Su.T != J.Satir && Su.S != ";" && !(lambda && Su.T == J.Isaret && Su.S is ")" or ",")) Bak(Ifade(), Karar.Belirsiz, Temiz(_islev)); return; case "if": case "elif": case "while": _i++; Bak(Ifade(), Karar.Ic, null); Al(":"); return; case "match": _i++; Bak(Ifade(), Karar.Ic, null); Al(":"); return; case "for": _i++; _i++; if (Al(":")) TipGec(); Iste("in"); Bak(Ifade(), Karar.Belirsiz, null); Al(":"); return;
                case "else": _i++; Al(":"); return; case "pass": case "break": case "continue": case "breakpoint": _i++; return; case "when": _i++; Bak(Ifade(), Karar.Ic, null); Al(":"); return;
            }
        var d = Ifade(); if (Su.T == J.Isaret && Su.S is "=" or "+=") { _i++; var v = Ifade(); Bak(d, Karar.Ic, null); Bak(v, HedefKarari(d, out var ad), ad); return; } if (Su.T == J.Isaret && Su.S.EndsWith('=') && Su.S.Length > 1 && Su.S is not ("==" or "!=" or "<=" or ">=")) { _i++; Ifade(); return; }
        if (Su.T == J.Isaret && Su.S is ":" or ",") { Bak(d, Karar.Ic, null); while (Al(",")) Bak(Ifade(), Karar.Ic, null); Al(":"); return; } Bak(d, Karar.Belirsiz, null);          // match kalıbı ya da tek başına ifade
    }
    static string Temiz(string islev) => Regex.Replace(islev ?? "", @"^_*(?:get|fetch|make|build|create|format)_|_(?:text|string)$", m => m.Value.StartsWith("_t") || m.Value.StartsWith("_s") ? "_text" : "");

    // ================= anlam =================
    static readonly HashSet<string> EkranAlani = new("text bbcode_text hint_tooltip tooltip_text placeholder_text window_title title dialog_text ok_button_text cancel_button_text placeholder caption prefix suffix".Split(' '), StringComparer.Ordinal);
    static readonly Regex EkranIslevi = new(@"^(?:set_text|set_bbcode|append_bbcode|append_text|add_text|parse_bbcode|set_hint_tooltip|set_tooltip(?:_text)?|set_placeholder|set_title|set_window_title|set_dialog_text|add_item|add_check_item|add_radio_check_item|add_icon_item|add_icon_check_item|add_separator|add_tab|set_tab_title|set_item_text|set_item_tooltip|add_button|add_cancel(?:_button)?|draw_string|draw_multiline_string|alert|window_set_title|(?:show|say|display|speak|print|type|write|push|queue|add|set|open|popup|start)_?\w*(?:text|message|msg|dialog|dialogue|title|tooltip|label|notification|toast|hint|subtitle|caption|line|prompt|description|popup|announcement)s?|say|speak|narrate|toast|notify|notification)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex IcIslev = new(@"^(?:get_node(?:_or_null)?|has_node|find_node|find_child|find_children|load|preload|connect|disconnect|emit_signal|is_connected|has_signal|add_user_signal|call|call_deferred|callv|callable|Callable|has_method|set|set_deferred|get|get_indexed|set_indexed|set_meta|get_meta|has_meta|remove_meta|is_in_group|add_to_group|remove_from_group|get_nodes_in_group|get_first_node_in_group|call_group|call_group_flags|play|play_backwards|queue|travel|start|has_animation|get_animation|is_action\w*|get_action\w*|action_\w+|get_axis|get_vector|change_scene\w*|open|open_encrypted\w*|file_exists|dir_exists|get_setting|set_setting|has_setting|set_shader_\w+|get_shader_\w+|set_instance_shader_\w+|interpolate_\w+|tween_\w+|print\w*|push_error|push_warning|printerr|assert|begins_with|ends_with|split|find|rfind|findn|match|matchn|has|has_all|erase|add_theme_\w+|get_theme_\w+|add_\w+_override|get_\w+_override|set_value|get_value|has_section\w*|request|rpc\w*|rset\w*|new|instance|instantiate|compile|get_icon|get_font|get_stylebox|get_color|get_constant|set_locale|get_environment|has_feature|shell_open|execute|get_singleton|class_exists|is_class|get_class|OS|NodePath|Color|yield|to_signal|seek|store_\w+|create_\w+|get_bus_\w+|set_bus_\w+|has_property|get_property\w*|JavaScript|eval|http\w*|log|debug|warn|error|info|trace|register\w*|unlock_\w+|set_achievement|get_stat\w*|set_stat\w*)$", RegexOptions.Compiled);
    /// <summary>Betikte ekranla ilgisi olmayan işlerde de sık kullanılan adlar.</summary>
    internal static readonly Regex ZayifAd = new(@"(?:^|_)(?:values?|strings?|names?|lines?|contents?|notes?|info|options?|buttons?|menus?|letters?|en|comments?|details?|split|body|help|quest|credits?)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static Karar AdKarari(string ad) => ad == null || ZayifAd.IsMatch(ad) ? Karar.Belirsiz : EkranAlani.Contains(ad) ? Karar.Gorunur : Alan.Bak(ad) switch { Alan.Durum.Gorunur => Karar.Gorunur, Alan.Durum.Ic => Karar.Ic, _ => Karar.Belirsiz };
    static Karar HedefKarari(D d, out string ad) { while (d.T == 'G' && d.K.Count > 0) d = d.K[0]; ad = d.T == 'X' ? d.K.Count > 1 && d.K[1].T == 'S' ? d.K[1].S : d.S : d.S; if (d.T == 'A' && EkranAlani.Contains(ad)) return Karar.Gorunur; return Karar.Belirsiz; }

    void Yaz(Jeton j, Karar k, string ad, bool bicim, bool tr) { if (!_gorulen.Add(j)) return; if (k == Karar.Ic) { Anahtarlar.Add(j.S); return; } Yazilar.Add(new Yazi { J = j, K = k, Ad = ad, Islev = _islev, Bicim = bicim, Tr = tr, No = Yazilar.Count + Zincirler.Count }); }
    static void Topla(D d, List<D> l) { if (d.T == 'B' && d.S == "+") { Topla(d.K[0], l); Topla(d.K[1], l); } else l.Add(d); }
    static string OperandAd(D d) { while (d.T is 'G' or 'U' && d.K.Count > 0) d = d.K[0]; if (d.T == 'C' && d.S is "str" or "String" or "tr" or "to_upper" or "capitalize" && d.K.Count > 1) return OperandAd(d.K[1]); if (d.T == 'B' && d.K.Count > 1 && d.S == "%") return OperandAd(d.K[1]); if (d.T == 'L' && d.K.Count == 1) return OperandAd(d.K[0]); return d.T is 'I' or 'A' or 'C' or 'X' && d.S != null ? Regex.Replace(d.S, "^_+|^get_", "") : null; }

    /// <summary>İfadedeki metinlerin nereye gittiğini yukarıdan aşağıya taşır.</summary>
    void Bak(D d, Karar k, string ad, bool tr = false)
    {
        switch (d.T)
        {
            case 'S': Yaz(d.J, k == Karar.Belirsiz ? AdKarari(ad) : k, ad, false, tr); return; case 'P': if (d.J != null) Anahtarlar.Add(d.S); return; case 'G': case 'U': foreach (var x in d.K) Bak(x, k, ad, tr); return; case 'Q': Bak(d.K[0], k, ad, tr); Bak(d.K[1], Karar.Ic, null); Bak(d.K[2], k, ad, tr); return;
            case 'L': foreach (var x in d.K) Bak(x, k, ad); return; case 'M': { string kim = null; for (int i = 0; i + 1 < d.K.Count; i += 2) if (Alan.KonusanMi(d.K[i].S) && d.K[i + 1].T == 'S') kim = d.K[i + 1].S; for (int i = 0; i + 1 < d.K.Count; i += 2) { var a = d.K[i]; if (a.T == 'S') { Anahtarlar.Add(a.S); _gorulen.Add(a.J); } else if (a.T != 'k') Bak(a, Karar.Ic, null); int once = Yazilar.Count; Bak(d.K[i + 1], k == Karar.Ic ? k : Karar.Belirsiz, a.T is 'S' or 'k' && a.S.Length < 40 && !a.S.Contains(' ') ? a.S : ad); if (kim != null) for (int q = once; q < Yazilar.Count; q++) if (Yazilar[q].Metin != kim) Yazilar[q].Konusan ??= kim; } return; }
            case 'A': Bak(d.K[0], Karar.Ic, null); return; case 'X': Bak(d.K[0], Karar.Ic, null); foreach (var x in d.K.Skip(1)) Bak(x, Karar.Ic, null); return;
            case 'C':
                {
                    var f = d.S; if (f is "tr" or "tr_n" or "atr") { foreach (var x in d.K) Bak(x, Karar.Gorunur, ad ?? "tr", true); return; } if (f is "str" or "String" or "to_upper" or "to_lower" or "capitalize" or "replace" or "strip_edges" or "format" or "join" or "PoolStringArray" or "PackedStringArray" or "append" or "push_back" or "append_array" or "insert") { bool f1 = f is "replace"; for (int i = 1; i < d.K.Count; i++) Bak(d.K[i], f1 && i == 1 ? Karar.Ic : f is "format" ? Karar.Belirsiz : k, ad); return; }
                    var ck = f == null ? Karar.Belirsiz : IcIslev.IsMatch(f) ? Karar.Ic : EkranIslevi.IsMatch(f) ? Karar.Gorunur : Karar.Belirsiz; int metinSay = d.K.Count(x => x.T == 'S'); for (int i = 1; i < d.K.Count; i++) Bak(d.K[i], ck, f); if (ck != Karar.Ic && metinSay >= 2) KonusanBul(d.K); return;
                }
            case 'B':
                if (d.S is "==" or "!=" or "in" or "<" or ">" or "is" or "as") { foreach (var x in d.K) Bak(x, Karar.Ic, null); return; } if (d.S == "%") { var s = d.K[0]; while (s.T == 'G' && s.K.Count == 1) s = s.K[0]; if (s.T == 'S') Yaz(s.J, k == Karar.Belirsiz ? AdKarari(ad) : k, ad, true, false); else Bak(s, k, ad, tr); Bak(d.K[1], Karar.Belirsiz, null); return; }
                if (d.S == "+")
                {
                    var l = new List<D>(); Topla(d, l); bool metin = l.Any(x => x.T == 'S'); if (!metin || k == Karar.Ic) { foreach (var x in l) Bak(x, k, ad); return; } var z = new Zincir { Bas = d.Bas, Son = d.Son, K = k == Karar.Belirsiz ? AdKarari(ad) : k, Ad = ad, Islev = _islev, Tr = tr, No = Yazilar.Count + Zincirler.Count };
                    foreach (var x in l) if (x.T == 'S') { z.Parca.Add((x.J, x.Bas, x.Son, null)); _gorulen.Add(x.J); } else { z.Parca.Add((null, x.Bas, x.Son, OperandAd(x))); Bak(x, k, ad); } if (z.K == Karar.Ic) foreach (var p in z.Parca) { if (p.sabit != null) Anahtarlar.Add(p.sabit.S); } else Zincirler.Add(z); return;
                }
                foreach (var x in d.K) Bak(x, Karar.Belirsiz, null); return;
        }
    }
    void KonusanBul(List<D> k) { D ad = null, cumle = null; foreach (var x in k) if (x.T == 'S') { if (x.S.Length is > 1 and < 28 && Regex.IsMatch(x.S, @"^\p{Lu}[\p{L}'.]*(?: \p{Lu}[\p{L}'.]*){0,2}$")) ad ??= x; else if (x.S.Length > 12 && x.S.Contains(' ')) cumle ??= x; } if (ad == null || cumle == null) return; var y = Yazilar.LastOrDefault(q => q.J == cumle.J); if (y != null) y.Konusan ??= ad.S; }

    // ================= yazma =================
    readonly List<(int bas, int son, string yeni)> _metinDeg = new(); readonly List<(int bas, int son, List<uint> yeni)> _jetDeg = new(); public bool Degisti => _metinDeg.Count + _jetDeg.Count > 0;
    static string Kac(string s, char q = '"') => q + s.Replace("\\", "\\\\").Replace(q.ToString(), "\\" + q).Replace("\r", "").Replace("\n", "\\n").Replace("\t", "\\t") + q;
    uint SabitEkle(string s) { var b = Encoding.UTF8.GetBytes(s); var y = new byte[8 + (b.Length + 3) / 4 * 4]; y[0] = 4; BinaryPrimitives.WriteInt32LittleEndian(y.AsSpan(4), b.Length); b.CopyTo(y, 8); _sabitHam.Add(y); return (uint)(_sabitHam.Count - 1); }
    uint Tip(string a) => (uint)Array.IndexOf(_g4 ? _surum == 100 ? _t43 : _t45 : _t3, a);
    uint AdNo(string a) { int i = _ad.IndexOf(a); if (i < 0) { i = _ad.Count; _ad.Add(a); byte[] c; if (_g4) { c = Encoding.UTF32.GetBytes(a); } else { var u = Encoding.UTF8.GetBytes(a + "\0"); c = new byte[(u.Length + 3) / 4 * 4]; u.CopyTo(c, 0); } var h = new byte[4 + c.Length]; BinaryPrimitives.WriteInt32LittleEndian(h, _g4 ? a.Length : c.Length); for (int k = 0; k < c.Length; k++) h[4 + k] = (byte)(c[k] ^ 0xB6); _adHam.Add(h); } return (uint)i; }
    public void Degistir(Jeton j, string s) { if (_bin == null) _metinDeg.Add((j.Bas, j.Son, Kac(s))); else _jetDeg.Add((j.Ham, j.Ham + 1, new() { Tip("#LITERAL") | SabitEkle(s) << 8 })); }
    /// <summary>"Uzun bir " + "cümle" biçiminde bölünmüş sabiti tek sabit yapar.</summary>
    public void TekYap(Zincir z, string s) { if (_bin == null) _metinDeg.Add((L[z.Bas].Bas, L[z.Son - 1].Son, Kac(s))); else _jetDeg.Add((L[z.Bas].Ham, L[z.Son - 1].Ham + 1, new() { Tip("#LITERAL") | SabitEkle(s) << 8 })); }
    /// <summary>Zinciri "kalıp".format([değer1, değer2]) biçimine çevirir; kalıpta {0}, {1} … yer tutucuları.</summary>
    public void Birlestir(Zincir z, string kalip)
    {
        var deg = z.Parca.Where(p => p.sabit == null).ToList(); if (_bin == null) { _metinDeg.Add((L[z.Bas].Bas, L[z.Son - 1].Son, Kac(kalip) + ".format([" + string.Join(", ", deg.Select(p => _kaynak[L[p.bas].Bas..L[p.son - 1].Son])) + "])")); return; }
        var l = new List<uint> { Tip("#LITERAL") | SabitEkle(kalip) << 8, Tip("."), Tip("#IDENTIFIER") | AdNo("format") << 8, Tip("("), Tip("[") }; for (int i = 0; i < deg.Count; i++) { if (i > 0) l.Add(Tip(",")); for (int q = L[deg[i].bas].Ham; q <= L[deg[i].son - 1].Ham; q++) l.Add(_jet[q].t); } l.Add(Tip("]")); l.Add(Tip(")")); _jetDeg.Add((L[z.Bas].Ham, L[z.Son - 1].Ham + 1, l));
    }
    public byte[] Sonuc()
    {
        if (_bin == null) { var sb = new StringBuilder(); int k = 0; foreach (var (b, s, y) in _metinDeg.OrderBy(x => x.bas)) { if (b < k) continue; sb.Append(_kaynak, k, b - k).Append(y); k = s; } return Encoding.UTF8.GetBytes(sb.Append(_kaynak, k, _kaynak.Length - k).ToString()); }
        var jet = new List<(uint t, uint satir)>(); var yer = new int[_jet.Count + 1]; int i = 0; foreach (var (b, s, y) in _jetDeg.OrderBy(x => x.bas)) { if (b < i) continue; for (; i < b; i++) { yer[i] = jet.Count; jet.Add(_jet[i]); } for (int q = b; q < s; q++) yer[q] = jet.Count; foreach (var t in y) jet.Add((t, _jet[b].satir)); i = s; } for (; i < _jet.Count; i++) { yer[i] = jet.Count; jet.Add(_jet[i]); } yer[^1] = jet.Count;
        using var m = new MemoryStream(); using var w = new BinaryWriter(m); if (_g4) { w.Write(_ad.Count); w.Write(_sabitHam.Count); w.Write(_satir.Count); if (_surum == 100) w.Write(0); w.Write(jet.Count); } else { w.Write("GDSC"u8); w.Write(_surum); w.Write(_ad.Count); w.Write(_sabitHam.Count); w.Write(_satir.Count); w.Write(jet.Count); } foreach (var h in _adHam) w.Write(h); foreach (var h in _sabitHam) w.Write(h); foreach (var (a, b) in _satir) { w.Write((uint)yer[Math.Min(a, (uint)_jet.Count)]); w.Write(b); } foreach (var (a, b) in _sutun) { w.Write((uint)yer[Math.Min(a, (uint)_jet.Count)]); w.Write(b); }
        foreach (var (t, st) in jet) { if (_g4 ? (t & ~0x7Fu) != 0 || true : (t & ~0xFFu) != 0) w.Write(t | 0x80); else w.Write((byte)t); if (_g4) w.Write(st); } var ic = m.ToArray(); if (!_g4) return ic; using var z = new ZstdSharp.Compressor(3); var c = z.Wrap(ic).ToArray(); var r = new byte[12 + c.Length]; "GDSC"u8.CopyTo(r); BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(4), _surum); BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(8), ic.Length); c.CopyTo(r, 12); return r;
    }
}
