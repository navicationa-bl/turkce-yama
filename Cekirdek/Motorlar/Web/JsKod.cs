using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;

namespace TurkceYama.Motorlar.Web;

/// <summary>
/// JavaScript kaynağı: jetonlara ayrılır, her metin sabitinin nerede kullanıldığı (işlev parametresi, nesne alanı, atama, karşılaştırma, anahtar) bulunur.
/// "You have " + n + " coins" ve `You have ${n} coins` tek cümle olarak verilir, Türkçe söz dizimiyle yeniden kurulur.
/// </summary>
sealed class JsKod
{
    public enum Karar { Belirsiz, Gorunur, Ic }
    sealed class Jeton { public char T; /* a ad, s metin, t kalıp, n sayı, r desen, i işaret */ public string S; public int B, E; public char Q; public List<(string metin, int b, int e)> Parca; }
    public sealed class Yazi { public string Metin, Ad; public Karar K; public int No; internal int B, E; internal char Q; public bool Birlesik; public List<string> Adlar; internal List<(string sabit, int b, int e)> Parca; internal bool Kalip; }

    readonly string _s; readonly List<Jeton> _l = new(); int[] _es; readonly Dictionary<int, int> _uclu = new(); public readonly List<Yazi> Yazilar = new(); public readonly HashSet<string> Anahtarlar = new(StringComparer.Ordinal); readonly Ekleme _e; readonly bool _ascii; public bool Degisti => _e.Var; public string Sonuc() => _e.Sonuc();
    public JsKod(string s) { _s = s; _e = new Ekleme(s); _ascii = !s.Any(c => c > 127); Ayir(0, s.Length, _l); Esle(); Bul(); }

    // ================= jetonlar =================
    static readonly HashSet<string> Kelime = new("return typeof case in of instanceof new delete void throw else do yield await var let const default extends".Split(' ')); static readonly string[] Isaret = { ">>>=", "...", "===", "!==", "**=", "<<=", ">>=", ">>>", "&&=", "||=", "??=", "=>", "==", "!=", "<=", ">=", "&&", "||", "??", "?.", "++", "--", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<", ">>", "**" };
    void Ayir(int i, int son, List<Jeton> l)
    {
        var s = _s; while (i < son)
        {
            char c = s[i]; if (char.IsWhiteSpace(c) || c == '\uFEFF') { i++; continue; } if (c == '/' && i + 1 < son && s[i + 1] == '/' || c == '<' && string.CompareOrdinal(s, i, "<!--", 0, 4) == 0) { while (i < son && s[i] != '\n') i++; continue; } if (c == '/' && i + 1 < son && s[i + 1] == '*') { int k = s.IndexOf("*/", i + 2, StringComparison.Ordinal); i = k < 0 ? son : k + 2; continue; }
            if (c is '"' or '\'') { int b = i; var y = Dizgi(ref i, son, c); l.Add(new Jeton { T = 's', S = y, B = b, E = i, Q = c }); continue; } if (c == '`') { int b = i; var p = Kalip(ref i, son); l.Add(new Jeton { T = 't', B = b, E = i, Parca = p, S = string.Concat(p.Select(x => x.metin)) }); continue; }
            if (char.IsLetter(c) || c is '_' or '$' or '#' || c == '\\') { int b = i++; while (i < son && (char.IsLetterOrDigit(s[i]) || s[i] is '_' or '$' || s[i] > 127)) i++; l.Add(new Jeton { T = 'a', S = s[b..i], B = b, E = i }); continue; }
            if (char.IsDigit(c) || c == '.' && i + 1 < son && char.IsDigit(s[i + 1])) { int b = i++; while (i < son && (char.IsLetterOrDigit(s[i]) || s[i] is '.' or '_' || s[i] is '+' or '-' && s[i - 1] is 'e' or 'E' && !s.AsSpan(b, 2).StartsWith("0x"))) i++; l.Add(new Jeton { T = 'n', S = s[b..i], B = b, E = i }); continue; }
            if (c == '/' && DesenOlur(l)) { int k = i + 1; bool sinif = false; while (k < son && s[k] != '\n' && (s[k] != '/' || sinif)) { if (s[k] == '\\') k++; else if (s[k] == '[') sinif = true; else if (s[k] == ']') sinif = false; k++; } if (k < son && s[k] == '/') { int b = i; i = k + 1; while (i < son && char.IsLetter(s[i])) i++; l.Add(new Jeton { T = 'r', B = b, E = i }); continue; } }
            var m = Isaret.FirstOrDefault(x => string.CompareOrdinal(s, i, x, 0, x.Length) == 0) ?? c.ToString(); if (m == "?." && i + 2 < son && char.IsDigit(s[i + 2])) m = "?"; l.Add(new Jeton { T = 'i', S = m, B = i, E = i += m.Length });
        }
    }
    static bool DesenOlur(List<Jeton> l) { if (l.Count == 0) return true; var p = l[^1]; return p.T == 'i' ? p.S is not (")" or "]" or "++" or "--") : p.T == 'a' && Kelime.Contains(p.S); }
    string Dizgi(ref int i, int son, char q) { int b = ++i; bool kac = false; while (i < son && _s[i] != q) { if (_s[i] == '\\') { kac = true; i++; } else if (_s[i] == '\n') break; i++; } var h = _s[b..Math.Min(i, son)]; i = Math.Min(i + 1, son); return kac ? Coz(h) : h; }
    static string Coz(string h)
    {
        var sb = new StringBuilder(h.Length); for (int i = 0; i < h.Length; i++) { if (h[i] != '\\' || i + 1 >= h.Length) { sb.Append(h[i]); continue; } char c = h[++i]; switch (c) { case 'n': sb.Append('\n'); break; case 't': sb.Append('\t'); break; case 'r': sb.Append('\r'); break; case 'b': sb.Append('\b'); break; case 'f': sb.Append('\f'); break; case 'v': sb.Append('\v'); break; case '0': sb.Append('\0'); break; case '\r': if (i + 1 < h.Length && h[i + 1] == '\n') i++; break; case '\n': break; case 'x' when i + 2 < h.Length && int.TryParse(h.AsSpan(i + 1, 2), NumberStyles.HexNumber, null, out var x): sb.Append((char)x); i += 2; break; case 'u' when i + 1 < h.Length && h[i + 1] == '{': { int k = h.IndexOf('}', i); if (k > 0 && int.TryParse(h.AsSpan(i + 2, k - i - 2), NumberStyles.HexNumber, null, out var u) && u is >= 0 and <= 0x10FFFF and not (>= 0xD800 and < 0xE000)) { sb.Append(char.ConvertFromUtf32(u)); i = k; } break; } case 'u' when i + 4 < h.Length + 0 && int.TryParse(h.AsSpan(i + 1, 4), NumberStyles.HexNumber, null, out var u4): sb.Append((char)u4); i += 4; break; default: sb.Append(c); break; } } return sb.ToString();
    }
    /// <summary>`metin ${ifade} metin`: ifadelerin yerleri; iç içe kalıplar atlanır.</summary>
    List<(string metin, int b, int e)> Kalip(ref int i, int son)
    {
        var r = new List<(string, int, int)>(); int b = ++i; while (i < son && _s[i] != '`') { if (_s[i] == '\\') { i += 2; continue; } if (_s[i] == '$' && i + 1 < son && _s[i + 1] == '{') { var m = Coz(_s[b..i]); int ib = i + 2; i = ib; int d = 1; while (i < son && d > 0) { char c = _s[i]; if (c is '"' or '\'') { Dizgi(ref i, son, c); continue; } if (c == '`') { Kalip(ref i, son); continue; } if (c == '{') d++; else if (c == '}') d--; i++; } r.Add((m, ib, i - 1)); b = i; continue; } i++; } r.Add((Coz(_s[b..Math.Min(i, son)]), -1, -1)); i = Math.Min(i + 1, son); return r;
    }
    bool I(int k, string s) => k >= 0 && k < _l.Count && _l[k].T == 'i' && _l[k].S == s; bool A(int k, string s) => k >= 0 && k < _l.Count && _l[k].T == 'a' && _l[k].S == s;
    void Esle()
    {
        _es = new int[_l.Count]; Array.Fill(_es, -1); var y = new Stack<int>(); var soru = new Stack<int>(); for (int i = 0; i < _l.Count; i++) { var j = _l[i]; if (j.T != 'i') continue; switch (j.S) { case "(": case "[": case "{": y.Push(i); soru.Push(-1 - i); break; case ")": case "]": case "}": while (soru.Count > 0 && soru.Peek() >= 0) soru.Pop(); if (soru.Count > 0) soru.Pop(); if (y.Count > 0) { int a = y.Pop(); _es[a] = i; _es[i] = a; } break; case "?": soru.Push(i); break; case ":": if (soru.Count > 0 && soru.Peek() >= 0) _uclu[i] = soru.Pop(); break; case ";": while (soru.Count > 0 && soru.Peek() >= 0) soru.Pop(); break; } }
    }

    // ================= ifadeler =================
    static readonly HashSet<string> Sinir = new() { "(", "[", "{", ",", ";", ":", "?", "=", "+=", "-=", "*=", "/=", "%=", "=>", "&&", "||", "??", "===", "==", "!=", "!==", "<", ">", "<=", ">=", "}", "...", "&&=", "||=", "??=", "&", "|", "^" }; static bool Islenen(Jeton j) => j.T is 's' or 't' or 'n' or 'r' || j.T == 'a' && !Kelime.Contains(j.S) || j.T == 'i' && j.S is ")" or "]" or "}";
    /// <summary>Toplama ifadesinin ilk jetonu.</summary>
    int Bas(int i) { int k = i; while (k > 0) { var p = _l[k - 1]; if (p.T == 'i' && p.S is ")" or "]" && _es[k - 1] >= 0) { if (Islenen(_l[k]) && !(_l[k].T == 'i')) break; k = _es[k - 1]; continue; } if (p.T == 'i' && Sinir.Contains(p.S)) break; if (p.T == 'a' && Kelime.Contains(p.S) && p.S is not ("typeof" or "new" or "void" or "await")) break; if (Islenen(p) && Islenen(_l[k])) { if (!(_l[k].T == 'i')) break; } k--; } return k; }
    /// <summary>Bir işleneni (çarpma, bölme dahil) ileri doğru geçer.</summary>
    int Islenen(int k)
    {
        while (true)
        {
            while (k < _l.Count && (_l[k].T == 'i' && _l[k].S is "!" or "-" or "+" or "~" or "++" or "--" || _l[k].T == 'a' && _l[k].S is "typeof" or "new" or "void" or "await")) k++; if (k >= _l.Count) return -1; var j = _l[k]; if (j.T == 'a' && j.S == "function") return -1; if (j.T == 'i') { if (j.S is not ("(" or "[" or "{") || _es[k] < 0) return -1; k = _es[k] + 1; } else k++;
            while (k < _l.Count) { if (I(k, ".") || I(k, "?.")) { k++; if (k < _l.Count && _l[k].T == 'a') k++; continue; } if ((I(k, "(") || I(k, "[")) && _es[k] >= 0) { k = _es[k] + 1; continue; } if (I(k, "++") || I(k, "--")) { k++; continue; } break; }
            if (I(k, "*") || I(k, "/") || I(k, "%") || I(k, "**")) { k++; continue; } return k;
        }
    }
    string OperandAd(int b, int e) { string ad = null; for (int k = b; k < e; k++) { if (_l[k].T == 'a' && !Kelime.Contains(_l[k].S) && _l[k].S is not ("this" or "self" or "window" or "Math" or "String" or "Number" or "toString" or "toFixed" or "toLocaleString" or "round" or "floor" or "ceil" or "parseInt" or "toUpperCase" or "toLowerCase" or "length")) ad = _l[k].S; } ad = ad == null ? null : Regex.Replace(ad, @"[$#]|^_+|^get(?=[A-Z])", ""); return ad is { Length: > 1 } ? char.ToLowerInvariant(ad[0]) + ad[1..] : null; }

    // ================= bağlam =================
    static readonly Regex IcIslev = new(@"^(?:getElement\w*|querySelector\w*|createElement\w*|addEventListener|removeEventListener|dispatchEvent|on|off|once|one|emit|trigger|fire|bind|unbind|listen|subscribe|publish|getAttribute|removeAttribute|hasAttribute|getItem|setItem|removeItem|require|import|define|fetch|open|load\w*|play\w*|stop\w*|pause\w*|preload\w*|log|warn|error|debug|info|trace|assert|table|time|timeEnd|Error|TypeError|RangeError|SyntaxError|ReferenceError|RegExp|Function|eval|test|match|split|indexOf|lastIndexOf|includes|startsWith|endsWith|search|charAt|charCodeAt|addClass|removeClass|toggleClass|hasClass|css|attr|prop|data|animate|find|closest|filter|is|add|remove|toggle|contains|getContext|getExtension|getUniformLocation|getAttribLocation|measureText|getPropertyValue|setProperty|hasOwnProperty|defineProperty|registerPlugin|register\w*|module|directive|controller|service|factory|component|sprite|image|audio|sound|atlas|spritesheet|tilemap\w*|json|xml|bitmapFont|video|state|scene|start|switch|launch|goto\w*|setState|getState|anims|createCursorKeys|addKey|addKeys|postMessage|createAttribute|createShader|shaderSource|get|has|unlock\w*|track\w*|sendEvent|gtag|ga|Symbol|Worker|URL|Blob|replace|slice|join|concat|freeze|toFixed|toLocaleString|Date|pushState|replaceState|use|exports?|insertRule|setAttributeNS|createElementNS|execCommand|getComputedStyle|matchMedia|t|i18n|\$t|__|translate|setTexture|setFrame|setFont|setStyle)$", RegexOptions.Compiled);
    static readonly Regex EkranIslev = new(@"^(?:fillText|strokeText|alert|confirm|prompt|setText|createTextNode|insertAdjacentHTML|insertAdjacentText|html|text|append|prepend|write|writeln|drawText|addText|print\w*|say|speak|narrate|(?:show|display|add|set|create|draw|push|queue|send|popup|open)\w*(?:Text|Message|Msg|Dialog|Dialogue|Title|Tooltip|Label|Notification|Toast|Hint|Subtitle|Caption|Prompt|Description|Popup|Alert|Announcement|Line|Story|News))$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    static readonly HashSet<string> EkranAlan = new("text innerHTML innerText textContent title placeholder alt label caption tooltip message description desc html subtitle hint content header heading question answer dialogue dialog flavor lore".Split(' '), StringComparer.Ordinal), IcAlan = new("id className class type src href key keys font fontFamily fillStyle strokeStyle color colour backgroundColor background style cssText event action url uri path tag tagName mode state align textAlign textBaseline ease easing cursor display position rel target method encoding charset format mimeType contentType sprite image img texture frame animation anim sound audio music file filename icon shader vertexShader fragmentShader uniform kind selector dataType responseType crossOrigin role slug code locale lang version license author homepage globalCompositeOperation transform transition overflow border margin padding width height variant theme skin layer group channel".Split(' '), StringComparer.Ordinal);

    /// <summary>[b,e) ifadesinin nereye gittiği.</summary>
    (Karar k, string ad, bool anahtar) Baglam(int b, int e, int derin = 0)
    {
        if (derin > 24) return (Karar.Belirsiz, null, false); int p = b - 1, n = e; if (p < 0) return (Karar.Belirsiz, null, false); bool Esit(int k) => k >= 0 && k < _l.Count && (_l[k].T == 'i' && _l[k].S is "===" or "==" or "!==" or "!=" || _l[k].T == 'a' && _l[k].S == "in"); if (Esit(p) || Esit(n) || A(p, "case")) return (Karar.Ic, null, true); if (A(p, "import") || A(p, "from")) return (Karar.Ic, null, false); if (A(p, "throw")) return (Karar.Ic, null, false);
        if (I(n, ":") && !_uclu.ContainsKey(n) && (I(p, "{") || I(p, ","))) return (Karar.Ic, null, true); if (I(p, "[") && I(n, "]") && p > 0 && (_l[p - 1].T == 'a' && !Kelime.Contains(_l[p - 1].S) || I(p - 1, ")") || I(p - 1, "]"))) return (Karar.Ic, null, true);
        if (I(p, "?") || I(p, ":") && _uclu.ContainsKey(p)) { int q = I(p, "?") ? p : _uclu[p], k = q; while (k > 0) { var j = _l[k - 1]; if (j.T == 'i' && j.S is ")" or "]" or "}" && _es[k - 1] >= 0) { k = _es[k - 1]; continue; } if (j.T == 'i' && (j.S is "(" or "[" or "{" or "," or ";" or "=" or "+=" or "=>" or "?" or "+" || j.S == ":") || j.T == 'a' && j.S is "return") break; k--; } int s = e; int d = 0; while (s < _l.Count) { var j = _l[s]; if (j.T == 'i') { if (j.S is "(" or "[" or "{" && _es[s] >= 0) { s = _es[s] + 1; continue; } if (j.S is ")" or "]" or "}" or "," or ";") break; if (j.S == ":" && !_uclu.ContainsKey(s)) break; if (j.S == ":" && _uclu[s] < k) break; } if (d++ > 4000) break; s++; } return Baglam(k, s, derin + 1); }
        if (I(p, "||") || I(p, "??") || I(p, "&&")) { int k = p; while (k > 0) { var j = _l[k - 1]; if (j.T == 'i' && j.S is ")" or "]" or "}" && _es[k - 1] >= 0) { k = _es[k - 1]; continue; } if (j.T == 'i' && j.S is "(" or "[" or "{" or "," or ";" or "=" or "=>" or "?" or ":" || j.T == 'a' && j.S == "return") break; k--; } return Baglam(k, e, derin + 1); }
        if (I(p, "=") || I(p, "+=")) { string ad = null; if (p > 0 && _l[p - 1].T == 'a') ad = _l[p - 1].S; else if (I(p - 1, "]") && _es[p - 1] is int a and >= 0) ad = a + 2 == p - 1 && _l[a + 1].T == 's' ? _l[a + 1].S : a > 0 && _l[a - 1].T == 'a' ? _l[a - 1].S : null; return (AdKarari(ad, I(p - 2, ".")), ad, false); }
        if (I(p, ":")) { string ad = p > 0 && _l[p - 1].T is 'a' or 's' ? _l[p - 1].S : null; var k = AdKarari(ad, true); return (k, ad, false); }
        if (A(p, "return") || I(p, "=>")) return (Karar.Belirsiz, null, false);
        int ac = I(p, "(") || I(p, "[") || I(p, "{") ? p : -1; if (ac < 0 && I(p, ",")) { int k = p; while (k >= 0) { var j = _l[k]; if (j.T == 'i') { if (j.S is ")" or "]" or "}" && _es[k] >= 0) { k = _es[k] - 1; continue; } if (j.S is "(" or "[" or "{") { ac = k; break; } if (j.S == ";") break; } k--; } } if (ac < 0) return (Karar.Belirsiz, null, false);
        if (I(ac, "(")) { var f = ac > 0 ? _l[ac - 1] : null; if (f == null || f.T != 'a' || Kelime.Contains(f.S) || f.S is "if" or "while" or "for" or "switch") return f != null && f.T == 'a' && f.S == "switch" ? (Karar.Ic, null, true) : _es[ac] >= 0 ? Baglam(ac, _es[ac] + 1, derin + 1) : (Karar.Belirsiz, null, false); int ilk = ac + 1; if (f.S == "setAttribute") return p == ac || !(_l[ilk].T == 's' && _l[ilk].S is "title" or "placeholder" or "alt" or "aria-label") ? (Karar.Ic, null, false) : (Karar.Gorunur, "title", false); bool ic = IcIslev.IsMatch(f.S) && !(f.S is "add" or "text"); if (f.S == "text" && p == ac && I(e, ",")) return (Karar.Belirsiz, "text", false); return (EkranIslev.IsMatch(f.S) ? Karar.Gorunur : ic ? Karar.Ic : Karar.Belirsiz, f.S, false); }
        if (I(ac, "[")) { if (_es[ac] < 0) return (Karar.Belirsiz, null, false); if (ac > 0 && (_l[ac - 1].T == 'a' && !Kelime.Contains(_l[ac - 1].S) || I(ac - 1, ")") || I(ac - 1, "]"))) return (Karar.Ic, null, true); var u = Baglam(ac, _es[ac] + 1, derin + 1); return (u.k, u.ad, false); } return (Karar.Belirsiz, null, false);
    }
    static Karar AdKarari(string ad, bool alan) { if (ad == null) return Karar.Belirsiz; if (alan && EkranAlan.Contains(ad)) return Karar.Gorunur; if (IcAlan.Contains(ad)) return Karar.Ic; return Alan.Bak(ad) switch { Alan.Durum.Gorunur when Alan.Guclu(ad) => Karar.Gorunur, Alan.Durum.Ic => Karar.Ic, _ => Karar.Belirsiz }; }

    void Bul()
    {
        int gec = -1; for (int i = 0; i < _l.Count; i++)
        {
            if (i < gec || _l[i].T is not ('s' or 't')) continue; int b = Bas(i), k = b; var op = new List<(int b, int e)>(); bool ok = true; while (true) { int e = Islenen(k); if (e < 0) { ok = false; break; } op.Add((k, e)); if (!I(e, "+")) { k = e; break; } k = e + 1; } if (!ok || !op.Any(o => o.b <= i && i < o.e)) { op.Clear(); op.Add((i, i + 1)); b = i; k = i + 1; }
            bool Sabit((int b, int e) o) => o.e == o.b + 1 && _l[o.b].T is 's' or 't'; if (!op.Any(o => Sabit(o) && o.b == i)) { op.Clear(); op.Add((i, i + 1)); b = i; k = i + 1; } var (kr, ad, anahtar) = Baglam(b, k);
            if (op.Count == 1) { var j = _l[i]; if (j.T == 's') { if (kr == Karar.Ic) { if (anahtar) Anahtarlar.Add(j.S); continue; } if (j.S == "use strict") continue; Yazilar.Add(new Yazi { Metin = j.S, Ad = ad, K = kr, No = Yazilar.Count, B = j.B, E = j.E, Q = j.Q }); continue; } }
            // birleşim ya da kalıp: ilk metinden önceki işlenenler sayısal toplama olabilir, tek değer sayılır
            gec = k; if (kr == Karar.Ic) continue; var pr = new List<(string sabit, int b, int e)>(); int ilk = op.FindIndex(Sabit); if (ilk > 0) pr.Add((null, _l[op[0].b].B, _l[op[ilk - 1].e - 1].E)); for (int q = ilk; q < op.Count; q++) { var o = op[q]; if (!Sabit(o)) { pr.Add((null, _l[o.b].B, _l[o.e - 1].E)); continue; } var j = _l[o.b]; if (j.T == 's') { pr.Add((j.S, 0, 0)); continue; } foreach (var (m, ib, ie) in j.Parca) { if (m.Length > 0) pr.Add((m, 0, 0)); if (ib >= 0) pr.Add((null, ib, ie)); } }
            var adlar = new List<string>(); var sb = new StringBuilder(); foreach (var (sbt, pb, pe) in pr) { if (sbt != null) { sb.Append(sbt); continue; } var a = OperandAdMetin(pb, pe); var t = a; for (int q = 2; adlar.Contains(t); q++) t = a + q; adlar.Add(t); sb.Append('{').Append(t).Append('}'); } if (pr.Any(x => x.sabit != null && (x.sabit.Contains('{') && adlar.Count > 0))) { continue; }
            Yazilar.Add(new Yazi { Metin = sb.ToString(), Ad = ad, K = kr, No = Yazilar.Count, B = _l[b].B, E = _l[k - 1].E, Q = '"', Birlesik = adlar.Count > 0, Adlar = adlar, Parca = pr, Kalip = true });
        }
    }
    string OperandAdMetin(int b, int e) { int i = _l.FindIndex(j => j.B >= b); if (i < 0 || _l[i].B >= e) { var m = Regex.Matches(_s[b..e], @"[A-Za-z_$][\w$]*"); var x = m.Count > 0 ? m[^1].Value.Trim('$', '_') : null; return x is { Length: > 1 } ? char.ToLowerInvariant(x[0]) + x[1..] : "value"; } int s = i; while (s < _l.Count && _l[s].E <= e) s++; return OperandAd(i, s) ?? "value"; }

    // ================= yazma =================
    string Kac(string s, char q) { var b = new StringBuilder(s.Length + 8).Append(q); foreach (var c in s) switch (c) { case '\\': b.Append("\\\\"); break; case '\n': b.Append("\\n"); break; case '\r': b.Append("\\r"); break; case '\t': b.Append("\\t"); break; case '\u2028': b.Append("\\u2028"); break; case '\u2029': b.Append("\\u2029"); break; case '<': b.Append('<'); break; default: if (c == q) b.Append('\\').Append(c); else if (c < 32 || _ascii && c > 126) b.Append("\\u").Append(((int)c).ToString("x4")); else b.Append(c); break; } return b.Append(q).ToString(); }
    public void Degistir(Yazi y, string tr)
    {
        if (!y.Kalip) { _e.Degistir(y.B, y.E, Kac(tr, y.Q)); return; } if (!y.Birlesik) { _e.Degistir(y.B, y.E, Kac(tr, '"')); return; } var par = Regex.Split(tr, @"\{(\w+)\}"); var deg = y.Parca.Where(p => p.sabit == null).ToList(); var sb = new StringBuilder("("); for (int i = 0; i < par.Length; i++) { if (i % 2 == 0) { if (i > 0 && par[i].Length == 0) continue; if (i > 0) sb.Append('+'); sb.Append(Kac(par[i], '"')); } else { int no = y.Adlar.IndexOf(par[i]); sb.Append('+').Append(no < 0 ? Kac("{" + par[i] + "}", '"') : "(" + _s[deg[no].b..deg[no].e] + ")"); } } _e.Degistir(y.B, y.E, sb.Append(')').ToString());
    }
}
