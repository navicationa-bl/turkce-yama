using System.Text.RegularExpressions;

namespace TurkceYama.Ceviri;

/// <summary>
/// Alan, anahtar ve değişken adlarından metnin görevini çıkarır ("description" → ekranda, "sceneName" → iç işleyiş).
/// Bütün motorlar aynı ölçütü kullanır.
/// </summary>
public static class Alan
{
    public enum Durum { Belirsiz, Gorunur, Ic }
    const RegexOptions O = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    // Son sözcüğe bakılır: "itemDescription" görünür, "descriptionId" içtir
    static readonly Regex Ic = new(@"^(?:id|ids|uid|uuid|guid|key|keys|tag|tags|type|kind|class|category|scene|path|file|filename|folder|dir|url|uri|href|src|link|icon|image|img|sprite|texture|portrait|avatar|model|mesh|material|shader|prefab|asset|bundle|font|color|colour|sound|audio|music|clip|sfx|voice|anim|animation|animator|trigger|state|bone|layer|event|action|command|cmd|function|func|method|callback|script|code|hash|param|parameter|variable|var|condition|require|requires|requirement|next|target|goto|jump|node|parent|child|ref|reference|version|format|locale|lang|language|platform|device|button_id|axis|input|binding|slot|address|port|host|server|email|date|time|timestamp|author|seed|room|map|level_id|config|setting_id|align|alignment|style|size|width|height|position|direction|easing|unit|currency_code|symbol)$", O | RegexOptions.IgnoreCase);
    static readonly Regex Gorunur = new(@"^(?:text|texts|txt|title|titles|label|labels|caption|captions|header|heading|headline|subtitle|subtitles|subtext|description|descriptions|desc|descr|details?|summary|tooltip|tooltips|hint|hints|tip|tips|message|messages|msg|dialog|dialogs|dialogue|dialogues|line|lines|speech|say|quote|quotes|sentence|sentences|question|questions|answer|answers|option|options|choice|choices|response|responses|reply|replies|prompt|prompts|info|help|tutorial|tutorials|instruction|instructions|objective|objectives|warning|notification|notifications|content|contents|body|story|lore|flavou?r|flavou?rtext|note|notes|bio|biography|quest|name|names|displayname|fullname|nickname|string|strings|value|translation|localized|english|en|narration|paragraph|paragraphs|letter|credits?|comment|comments|reason|greeting|farewell|intro|outro|epilogue|prologue|synopsis|tagline|motto|menu|button|buttontext|buttonlabel|placeholder)$", O | RegexOptions.IgnoreCase);
    static readonly Regex Parca = new(@"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+", O);

    /// <summary>"m_itemDescription" → item, description.</summary>
    public static List<string> Sozcukler(string ad) => Parca.Matches(ad ?? "").Select(m => m.Value.ToLowerInvariant()).Where(x => !char.IsDigit(x[0])).ToList();

    public static Durum Bak(string ad)
    {
        if (string.IsNullOrEmpty(ad)) return Durum.Belirsiz;
        var s = Sozcukler(ad); if (s.Count == 0) return Durum.Belirsiz; var son = s[^1]; if (s.Count > 1 && (s[0] == "id" || ad.All(c => !char.IsLower(c)) && Ic.IsMatch(s[0]) || s[0] is "flag" or "anim")) return Durum.Ic;
        if (s.Count > 1 && son is "name" or "names")
            return s[^2] is "display" or "full" or "nick" or "item" or "character" or "quest" or "level" or "weapon" or "skill" or "ability" or "location" or "area" or "zone" or "chapter" or "speaker" or "enemy" or "boss" or "localized" or "friendly" or "achievement" or "perk" or "card" or "npc" or "stage" or "mission" or "world" or "region" or "place" or "ship" or "unit" or "building" ? Durum.Gorunur : Durum.Ic;
        if (Ic.IsMatch(son)) return Durum.Ic;
        if (Gorunur.IsMatch(son) || Gorunur.IsMatch(ad)) return Durum.Gorunur;
        return s.Any(x => GucluSon.Contains(x)) && !s.Any(x => x is "id" or "key" or "sound" or "color") ? Durum.Gorunur : Durum.Belirsiz;
    }
    static readonly HashSet<string> GucluSon = new() { "text", "texts", "title", "titles", "label", "labels", "caption", "captions", "header", "heading", "subtitle", "subtitles", "description", "descriptions", "desc", "tooltip", "tooltips", "hint", "hints", "message", "messages", "msg", "dialog", "dialogue", "dialogues", "sentence", "sentences", "question", "questions", "answer", "answers", "choices", "response", "responses", "prompt", "prompts", "instruction", "instructions", "objective", "objectives", "warning", "notification", "lore", "story", "flavor" };
    /// <summary>Adı ekranda gösterildiğini açıkça söyleyen alan ("confirmButtonText", "chapterTitle"); kodu okunamayan oyunlarda tek dayanak budur.</summary>
    public static bool Guclu(string ad) { var s = Sozcukler(ad); return s.Count > 0 && GucluSon.Contains(s[^1]) && !s.Any(x => x is "id" or "key" or "scene" or "tag" or "path" or "file" or "sound" or "asset" or "color" or "debug" or "log"); }
    /// <summary>Ad alanı: başka yerlerde kimlik olarak da kullanılıyor olabilir, ayrıca denetlenir.</summary>
    public static bool AdMi(string ad) => Sozcukler(ad).LastOrDefault() is "name" or "names";

    static readonly Regex Diyalog = new(@"dialog|speech|\bsay|talk|conversation|quip|bark|line$|lines$|quote|subtitle|chat|greeting|farewell", O | RegexOptions.IgnoreCase);
    static readonly Regex Aciklama = new(@"desc|detail|summary|info$|flavou?r|bio|tooltip|effect", O | RegexOptions.IgnoreCase);
    static readonly Regex Egitim = new(@"tutorial|hint|tip$|tips$|instruction|help|guide", O | RegexOptions.IgnoreCase);
    static readonly Regex Secenek = new(@"choice|answer|option|response|reply", O | RegexOptions.IgnoreCase);
    static readonly Regex Anlati = new(@"story|lore|narrat|letter|book|journal|diary|intro|outro|epilogue|prologue|synopsis|paragraph|credit", O | RegexOptions.IgnoreCase);
    static readonly Regex Sistem = new(@"error|warning|notif|message$|msg$|alert|status", O | RegexOptions.IgnoreCase);

    /// <summary>Metnin görevi; adlar yoldan ("menu/quit") ya da sınıftan ("DialogueNode.text") gelebilir.</summary>
    public static MetinTuru Tur(string yol, string deger = null)
    {
        yol ??= "";
        if (Secenek.IsMatch(yol) && (deger == null || deger.Length < 90) && !Regex.IsMatch(yol, "menu|setting", RegexOptions.IgnoreCase)) return MetinTuru.Secenek;
        if (Diyalog.IsMatch(yol)) return MetinTuru.Diyalog;
        if (Egitim.IsMatch(yol)) return MetinTuru.Egitim;
        if (Aciklama.IsMatch(yol)) return MetinTuru.Aciklama;
        if (Anlati.IsMatch(yol)) return MetinTuru.Anlati;
        if (Sistem.IsMatch(yol)) return MetinTuru.Sistem;
        if (AdMi(yol)) return MetinTuru.Ad;
        if (deger != null && deger.Length > 60) return MetinTuru.Bilinmiyor;
        return MetinTuru.Arayuz;
    }
    static readonly Regex Konusan = new(@"^(?:speaker|speakername|character|charactername|actor|actorname|who|npc|npcname|talker|from|person|narrator|speakerid|char)$", O | RegexOptions.IgnoreCase);
    public static bool KonusanMi(string ad) => ad != null && Konusan.IsMatch(ad.Replace("_", "").Replace("m_", ""));
}

/// <summary>Dil kodları ve dosya adlarından dil anlama.</summary>
public static class Dil
{
    const RegexOptions O = RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;
    const string DigerKod = "de|fr|es|it|ru|ja|jp|zh|cn|tw|hk|ko|kr|pt|br|pl|nl|sv|cs|cz|hu|uk|ua|sr|srb|ar|th|vi|id|da|dk|fi|nb|no|nn|ro|bg|el|gr|he|hi|fa|ms|sk|sl|hr|lt|lv|et|ca|eu|gl|hy|ka|kk|az|mn|fil|la|eo|cht|chs|jpn|kor|deu|ger|fra|fre|spa|esp|ita|rus|por|ptb|pol|nld|swe|ces|hun|ukr|ara|tha|vie|dan|fin|nor|ron|bul|ell|heb|hin";
    const string DigerAd = "german|deutsch|french|fran[cç]ais|spanish|espa[nñ]ol|italian|italiano|russian|русский|japanese|日本語|chinese|中文|简体中文|繁體中文|schinese|tchinese|korean|한국어|koreana|portuguese|portugu[eê]s|brazilian|polish|polski|dutch|nederlands|swedish|svenska|czech|čeština|hungarian|magyar|ukrainian|українська|serbian|arabic|العربية|thai|ไทย|vietnamese|tiếng việt|indonesian|danish|dansk|finnish|suomi|norwegian|norsk|romanian|bulgarian|greek|hebrew|hindi|persian|malay|slovak|croatian|latin|catalan|latam";
    static readonly Regex En = new(@"^(?:en|eng|english|en[-_ ]?(?:us|gb|uk|ca|au|001)|english\s*(?:\(.*\)|[-_ ].*))$", O);
    static readonly Regex Tr = new(@"^(?:tr|tur|turkish|t[uü]rk[cç]e|tr[-_ ]?tr|turkish\s*\(.*\))$", O);
    // bölge kodu ancak bilinen bir ülkeyse dil sayılır; bitişik yazım yalnız yerleşik çiftlerde ("ptbr"): "data", "items", "node", "hero" dil değildir
    const string Bolge = "cn|tw|hk|sg|mo|br|pt|mx|es|ar|co|cl|la|fr|ca|be|ch|de|at|it|ru|jp|kr|pl|nl|se|cz|hu|ua|rs|sa|ae|eg|th|vn|dk|fi|ro|bg|gr|il|ir|my|sk|si|hr|lt|lv|ee|kz|ph|hans|hant|latn|cyrl|\\d{3}";
    const string Bitisik = "zhcn|zhtw|zhhk|zhhans|zhhant|ptbr|ptpt|esmx|eses|es419|esla|frfr|frca|dede|itit|ruru|jajp|jpjp|kokr|krkr|plpl|nlnl|svse|cscz|huhu|ukua|arsa|thth|vivn|idid|dadk|fifi|nbno|nono|roro|bgbg|elgr|heil|hiin|sksk|slsi|hrhr";
    static readonly Regex Diger = new($@"^(?:(?:{DigerKod})|(?!(?:no|id|he|da|it|ca|et|la)[-_ ])(?:{DigerKod})[-_ ](?:{Bolge})|no[-_ ]no|id[-_ ]id|he[-_ ]il|da[-_ ]dk|it[-_ ](?:it|ch)|ca[-_ ]es|et[-_ ]ee|{Bitisik}|(?:{DigerAd})(?:\s*\(.*\)|[-_ ].*)?)$", O);
    static string T(string s) => (s ?? "").Trim().Trim('"', '\'', '[', ']', '$', '*', '#', ' ');
    public static bool Ingilizce(string s) => En.IsMatch(T(s));
    public static bool Turkce(string s) => Tr.IsMatch(T(s));
    public static bool Baska(string s) => Diger.IsMatch(T(s)) && !Ingilizce(s) && !Turkce(s);

    static readonly Regex Uzanti = new(@"\.([A-Za-z0-9]{1,8})$", O);
    static readonly Regex Ayir = new(@"[_\-. ]+", O);
    static readonly Regex Klasor = new(@"(?:^|/)(?:locali[sz]ations?|locales?|langs?|languages?|i18n|l10n|translations?|strings|texts?|loc|nls|messages)(?:/|$)", O);
    /// <summary>Dosya yolundan dil: "en", "tr", "x" (başka bir dil) ya da null (dilsiz).</summary>
    /// <summary>
    /// "Lobby_Fr" gibi kısa kodlu adlar tek başına belirsizdir ("Read_It"); aynı kökün başka dil kodlu kardeşleri ("Lobby_En", "Lobby_De") varsa kesin dildir.
    /// </summary>
    public static Dictionary<string, string> Kardesler(IEnumerable<string> adlar)
    {
        var g = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase); var r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ad in adlar.Distinct())
        {
            var a = ad; while (Uzanti.Match(a) is { Success: true } u && !Dilli(u.Groups[1].Value)) a = a[..u.Index]; var m = SonKod.Match(a); if (!m.Success) continue; var k = m.Groups[1].Value; var d = Ingilizce(k) ? "en" : Turkce(k) ? "tr" : Baska(k) ? "x" : null; if (d == null) continue;
            var kok = a[..m.Groups[1].Index]; if (!g.TryGetValue(kok, out var l)) g[kok] = l = new(StringComparer.OrdinalIgnoreCase); l[ad] = d + ":" + k.ToLowerInvariant();
        }
        foreach (var l in g.Values) { int say = l.Values.Distinct().Count(); if (say >= 3 || say == 2 && l.Values.Any(x => x.StartsWith("en:"))) foreach (var (ad, d) in l) r[ad] = d[..d.IndexOf(':')]; }
        return r;
    }
    static readonly Regex SonKod = new(@"[_\-. (\[]([A-Za-z]{2,3}(?:[-_][A-Za-z]{2,4})?|[A-Za-z]{4,12})[)\]]?$", O);

    /// <summary>Dosya dil klasöründe mi (localization/, lang/, i18n/ ...).</summary>
    public static bool Klasorde(string yol) => Klasor.IsMatch(yol);
    public static string Dosyadan(string yol)
    {
        yol = yol.Replace('\\', '/'); var ad = yol[(yol.LastIndexOfAny(new[] { '/', '|' }) + 1)..]; while (Uzanti.Match(ad) is { Success: true } u && !Dilli(u.Groups[1].Value)) ad = ad[..u.Index];
        string D(string s) => Ingilizce(s) ? "en" : Turkce(s) ? "tr" : Baska(s) ? "x" : null;
        var d = D(ad); if (d != null) return d;
        var p = Ayir.Split(ad); if (p.Length > 1) { d = D(p[^1]) ?? (p.Length > 2 ? D(p[^2] + "-" + p[^1]) : null) ?? D(p[0]); if (d != null && !(d == "x" && p[^1].Length == 2 && !Klasor.IsMatch(yol) && p.Length > 3)) return d; }
        foreach (var k in yol.Split('/').SkipLast(1).Reverse().Take(3)) { d = D(k); if (d != null && (k.Length > 3 || Klasor.IsMatch(yol))) return d; }
        return null;
    }
    // Dillerin birbirinde bulunmayan sık kelimeleri: adından dili anlaşılmayan dosyanın dili içeriğinden bulunur
    static readonly Dictionary<string, HashSet<string>> SikKelime = new()
    {
        ["en"] = K("the you and that this what have are with your not but they was would don't it's i'm we're can't he she"), ["fr"] = K("les des est vous pas une qui dans pour je sur avec mais c'est où être suis ça cette nous fait ils"),
        ["de"] = K("ich nicht und das ist der sie ein mit wir auf den aber für dich mir haben eine auch wenn noch"), ["es"] = K("los una por para las del está pero cómo más el eso esto muy ella tengo hay qué yo"),
        ["it"] = K("che non sono della gli questo perché anche più è della nel ho hai cosa ci alla"), ["pt"] = K("não uma você os mais isso está ele ela da na são também eu meu muito foi"),
        ["nl"] = K("het een niet van dat ik zijn voor maar ook wat heb jij deze naar"), ["pl"] = K("nie się jest że jak tak ale czy tego mnie już tylko"), ["tr"] = K("bir ve bu için çok ama ile değil var yok ben sen gibi daha"),
        ["sv"] = K("och att det som inte jag är på för med har"), ["cs"] = K("že jsem ale jsi jako není když tak být"), ["hu"] = K("nem hogy egy és az van csak meg"), ["ro"] = K("nu este și cu mai pentru dar sunt ești"), ["id"] = K("yang dan tidak ini itu dengan untuk kamu aku"),
    };
    static HashSet<string> K(string s) => s.Split(' ').ToHashSet();
    static readonly Regex KelimeR = new(@"\p{L}+(?:['’]\p{L}+)?", O);
    /// <summary>Uzunca içeriğin dili; karar verilemiyorsa null.</summary>
    public static string Tahmin(string s)
    {
        if (s.Length > 300_000) s = s[..300_000]; var say = SikKelime.Keys.ToDictionary(k => k, _ => 0); int n = 0; foreach (Match m in KelimeR.Matches(s)) { n++; var k = m.Value.ToLowerInvariant().Replace('’', '\''); foreach (var (d, l) in SikKelime) if (l.Contains(k)) say[d]++; }
        var sira = say.OrderByDescending(x => x.Value).ToList(); return sira[0].Value < 8 || sira[0].Value * 30 < n || sira[0].Value < sira[1].Value * 1.6 ? null : sira[0].Key;
    }
    /// <summary>Tek bir söz açıkça İngilizceden başka bir dilde mi (kodun içinde bütün diller yan yana duran oyunlar).</summary>
    /// <summary>Oyun kodları ve biçim etiketleri dil sayılmaz: "k", "color" gibi parçalar yabancı sözcük sanılır.</summary>
    static readonly Regex EtiketR = new(@"<[^<>]*>|\{[^{}\s]*\}|\[/?[a-z_]+(?:=[^\[\]]*)?\]", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    public static bool Yabanci(string s)
    {
        if (Suzgec.Denetim) return false;                                                       // yamalı oyun denetlenirken metinler zaten Türkçedir
        s = EtiketR.Replace(s, " "); var k = KelimeR.Matches(s).Select(m => m.Value.ToLowerInvariant().Replace('’', '\'')).ToList(); if (k.Count < 2) return s.Any(c => c is >= '\u0400' and < '\u0530' or >= '\u3040' and < '\uD7A4'); int en = k.Count(SikKelime["en"].Contains), diger = SikKelime.Where(x => x.Key != "en").Max(x => k.Count(x.Value.Contains)), bilinen = k.Count(Suzgec.IngilizceKelime); bool aksan = s.Any(c => c > 127 && char.IsLetter(c));
        return diger >= 2 && diger > en * 1.5 && (aksan || bilinen * 2 < k.Count) || aksan && bilinen * 10 < k.Count * 4 || k.Count >= 4 && bilinen * 4 < k.Count;
    }
    static readonly Regex Zamir = new(@"\b(?:I|me|my|you|your|we|us|he|she|him|her|I'm|you're|I'll|I've|don't|can't|what's|that's|it's|let's|yeah|hey|okay|oh|gonna|wanna)\b", O), KonusmaAdi = new(@"dialog|yarn|subtitle|conversation|speech|(?:^|[_\W])talk|(?:^|[_\W])bark|cutscene|_lines(?:[_\W]|$)", O | RegexOptions.IgnoreCase);
    /// <summary>Dosya konuşma metni mi: adından ya da içindeki kişi zamirlerinin sıklığından (menü metinlerinde seyrektir).</summary>
    public static bool Konusma(string dosya, string icerik)
    {
        if (KonusmaAdi.IsMatch(dosya)) return true; if (icerik.Length > 400_000) icerik = icerik[..400_000]; icerik = icerik.Replace('’', '\''); int kelime = KelimeR.Matches(icerik).Count; return kelime > 300 && Zamir.Matches(icerik).Count * 100 >= kelime * 9;
    }
    static readonly Regex EnAnahtar = new(@"""(?:en|english|en[-_]us|en[-_]gb)""\s*:|<(?:en|english|en[-_]us)\b|(?:lang|language|locale)\s*=\s*[""'](?:en|english)|^\s*(?:en|english|en[-_]us)\s*:\s*$|^\s*\[\s*(?:en|english|en[-_]us)\s*\]", O | RegexOptions.Multiline);
    /// <summary>İçerikte İngilizce sütunu/anahtarı var (çok dilli dosya). Fransızca ve İspanyolcada "en" sıradan bir kelimedir: yalnız başlık hücresi ya da anahtar sayılır.</summary>
    public static bool IngilizceBolumu(string s)
    {
        if (s.Split('\n', 6).Take(5).Any(l => l.Length < 4000 && l.Split(',', ';', '\t', '|') is { Length: > 1 } h && h.Any(x => Ingilizce(x.Trim().Trim('"'))))) return true;
        return EnAnahtar.IsMatch(s[..Math.Min(s.Length, 200_000)]);
    }
    static bool Dilli(string s) => Ingilizce(s) || Turkce(s) || Baska(s);
    /// <summary>Yol bir dil klasöründe ya da dosya adı dil dosyası gibi.</summary>
    public static bool DilYolu(string yol) { yol = yol.Replace('\\', '/'); return Klasor.IsMatch(yol) || Regex.IsMatch(Path.GetFileName(yol), @"locali[sz]ation|language|translation|^strings|^lang\b|^dialog|^texts?\b|subtitles?", RegexOptions.IgnoreCase); }
}
