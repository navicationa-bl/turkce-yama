using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TurkceYama.Ceviri;

/// <summary>
/// Oyunun künyesi: tür, ton, karakterlerin konuşma biçimi ve terim sözlüğü. Çeviriden ÖNCE bir kez çıkarılır; her yığına eklenir.
/// Böylece bir silahın adı menüde de konuşmada da aynı kalır, karakterler oyun boyunca aynı ağızla konuşur.
/// </summary>
public sealed class Kunye
{
    public sealed class Kisi { [JsonPropertyName("name")] public string Ad { get; set; } [JsonPropertyName("voice")] public string Agiz { get; set; } }
    public sealed class Terim { [JsonPropertyName("en")] public string En { get; set; } [JsonPropertyName("tr")] public string Tr { get; set; } }

    [JsonPropertyName("summary")] public string Ozet { get; set; } = "";
    [JsonPropertyName("tone")] public string Ton { get; set; } = "";
    /// <summary>Oyuncuya hitap: sen / siz.</summary>
    [JsonPropertyName("address")] public string Hitap { get; set; } = "sen";
    [JsonPropertyName("characters")] public List<Kisi> Kisiler { get; set; } = new();
    [JsonPropertyName("glossary")] public List<Terim> Terimler { get; set; } = new();
    [JsonPropertyName("keep")] public List<string> Dokunma { get; set; } = new();
    /// <summary>Künyeyi çıkaran kaynak; "" ise yalnız yerel sayımla kuruldu (daha iyisi bulununca yenilenir).</summary>
    [JsonPropertyName("by")] public string Yapan { get; set; } = "";

    [JsonIgnore] HashSet<string> _adlar;
    /// <summary>Çevrilmeyen adlar (karakterler ve marka/yer adları), kelime kelime.</summary>
    [JsonIgnore] public IReadOnlySet<string> Adlar => _adlar ??= Kisiler.Select(k => k.Ad).Concat(Dokunma).Concat(Terimler.Where(t => t.En == t.Tr).Select(t => t.En))
        .Where(x => !string.IsNullOrWhiteSpace(x)).SelectMany(x => Regex.Matches(x, @"[\p{L}']+").Select(m => m.Value)).ToHashSet(StringComparer.Ordinal);

    static readonly HashSet<string> Siradan = new(StringComparer.OrdinalIgnoreCase) { "The", "A", "An", "I", "You", "He", "She", "It", "We", "They", "This", "That", "What", "Why", "How", "When", "Where", "Who", "Yes", "No", "Oh", "Hey", "And", "But", "So", "If", "Is", "Are", "Do", "Don't", "My", "Your", "In", "On", "At", "To", "Of", "For", "There", "Then", "Well", "Just", "Not", "All", "Can", "Let", "OK", "Okay", "Please", "Press", "Now", "Here", "That's", "It's", "I'm", "You're" };

    /// <summary>Metinlerde sık geçen, cümle ortasında da büyük harfle yazılan sözler: terim ve ad adayları.</summary>
    public static List<(string Soz, int Sayi)> Adaylar(IReadOnlyList<Metin> l)
    {
        var say = new Dictionary<string, int>(StringComparer.Ordinal); var orta = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in l)
        {
            var s = Regex.Replace(m.Kaynak, @"<[^<>]{1,200}>|\{[^{}]*\}|\\n|\n", " ");
            if (s.Length < 2 || s.Count(char.IsUpper) > s.Count(char.IsLower)) continue;       // tamamı büyük yazılar yanıltır
            foreach (Match k in Regex.Matches(s, @"\b[A-Z][a-z'’]+(?:[ -](?:of |the |and )?[A-Z][a-z'’]+){0,3}\b"))
            {
                var w = k.Value; var ilk = w.Split(' ')[0];
                if (Siradan.Contains(w) || Siradan.Contains(ilk) && !w.Contains(' ')) continue;
                if (Siradan.Contains(ilk)) w = w[(ilk.Length + 1)..];
                say[w] = say.GetValueOrDefault(w) + 1;
                if (k.Index > 0 && !".!?:\"“\n".Contains(s[..k.Index].TrimEnd().LastOrDefault())) orta.Add(w);
            }
        }
        return say.Where(x => x.Value >= 3 && orta.Contains(x.Key) || x.Value >= 2 && x.Key.Contains(' ') && orta.Contains(x.Key)).OrderByDescending(x => x.Value).Select(x => (x.Key, x.Value)).Take(140).ToList();
    }

    /// <summary>Oyunu iyi anlatan örnek: her bölümden azar azar, çeşitli uzunlukta.</summary>
    static List<string> Ornek(IReadOnlyList<Metin> l, int n)
    {
        var r = new List<string>(); var gor = new HashSet<string>();
        var diyalog = l.Where(m => m.Kaynak.Length is > 25 and < 260).ToList(); if (diyalog.Count == 0) diyalog = l.Where(m => m.Kaynak.Length < 260).ToList();
        for (int i = 0; i < n && diyalog.Count > 0; i++) { var m = diyalog[(int)((long)i * diyalog.Count / n)]; if (gor.Add(m.Kaynak)) r.Add((m.Konusan != null ? m.Konusan + ": " : "") + Regex.Replace(m.Kaynak, @"<[^<>]{1,200}>|\s+", " ").Trim()); }
        return r;
    }

    public static async Task<Kunye> Cikar(string oyun, IReadOnlyList<Metin> l, Saglayici s, CancellationToken iptal)
    {
        var kisiler = l.Where(m => m.Konusan != null).GroupBy(m => m.Konusan).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} ({g.Count()})").Take(40).ToList();
        var aday = Adaylar(l);
        const string sistem = """
            You prepare the localization brief for translating a video game from English to Turkish. A team of translators will follow it, so decide every recurring term once, the way Turkish players and professional Turkish localizers would say it.
            Reply with ONLY this JSON:
            {"summary":"2-3 sentences in English: genre, setting, plot premise","tone":"one sentence in English: humor, darkness, formality, era","address":"sen or siz: how the game addresses the player","characters":[{"name":"as in game","voice":"short English note on personality, age, how they should sound in Turkish and whether they say sen or siz"}],"glossary":[{"en":"term","tr":"Turkish"}],"keep":["names and brands that stay untranslated"]}
            Rules:
            - characters: only the important ones, at most 25.
            - glossary: recurring game terms, weapons, items, places, factions, mechanics, modes; at most 90 entries. Translate meaningful names naturally (Iron Sword → Demir Kılıç). "tr" is the bare dictionary form that works on its own (Deck → Deste, never Destesi; Hand → El) and never slang or a phonetic copy when a real Turkish word exists (debuffed → zayıflatılmış, not debaf). Put a term with "tr" equal to "en" only when Turkish players really use the English word (Boss, Combo).
            - A name that is wordplay or an ordinary word used as a name: decide what serves a Turkish player best.
            - No generic menu words (Play, Settings, Quit).
            """;
        var istem = new StringBuilder().AppendLine($"Game: {oyun}");
        if (kisiler.Count > 0) istem.AppendLine("Speakers (line count): " + string.Join(", ", kisiler));
        istem.AppendLine("Frequent capitalized terms: " + string.Join(", ", aday.Select(a => $"{a.Soz} ({a.Sayi})")));
        istem.AppendLine("Sample lines:"); foreach (var x in Ornek(l, s.YiginHarf > 5000 ? 110 : 50)) istem.AppendLine("- " + x);
        var c = await s.Sor(sistem, istem.ToString(), iptal);
        var m = Regex.Match(c ?? "", @"\{[\s\S]*\}"); if (!m.Success) return null;
        Kunye k; try { k = JsonSerializer.Deserialize<Kunye>(m.Value); } catch (JsonException) { return null; }
        k.Terimler = k.Terimler?.Where(t => !string.IsNullOrWhiteSpace(t?.En) && !string.IsNullOrWhiteSpace(t.Tr) && t.En.Length < 60).DistinctBy(t => t.En.ToLowerInvariant()).ToList() ?? new();
        k.Kisiler = k.Kisiler?.Where(x => !string.IsNullOrWhiteSpace(x?.Ad)).ToList() ?? new(); k.Dokunma ??= new(); k.Yapan = s.Kod;
        return k;
    }

    /// <summary>Verilen metinlerde geçen terimler (yığına yalnız gerekenler eklenir).</summary>
    public List<Terim> Gecenler(IEnumerable<string> l)
    {
        var liste = l.ToList(); var hep = string.Join("\n", liste);
        var r = Terimler.Where(t => Regex.IsMatch(hep, @"(?<!\w)" + Regex.Escape(t.En) + @"(?:e?s|'s)?(?!\w)", RegexOptions.IgnoreCase)).ToList();
        var var = new HashSet<string>(r.Select(t => t.En), StringComparer.OrdinalIgnoreCase); foreach (var s in liste) foreach (var t in AdGecen(s)) if (r.Count < 60 && var.Add(t.En)) r.Add(t);
        return r;
    }

    // ---------------- oyunun çevrilmiş adları ----------------
    readonly Dictionary<string, List<Terim>> _adIndeksi = new(StringComparer.OrdinalIgnoreCase); static readonly Regex Kelime = new(@"[\p{L}\p{N}]+", RegexOptions.Compiled);
    /// <summary>Çevrilmiş eşya/karakter/beceri adı: adın geçtiği cümlelerde aynı karşılık kullanılsın diye sözlüğe katılır.</summary>
    public void AdEkle(string en, string tr)
    {
        var m = Kelime.Match(en); if (!m.Success || m.Index > 0 || en.Length is < 3 or > 48 || en.Count(c => c == ' ') > 6) return; lock (_adIndeksi) { if (!_adIndeksi.TryGetValue(m.Value, out var l)) _adIndeksi[m.Value] = l = new(); if (!l.Any(t => t.En.Equals(en, StringComparison.OrdinalIgnoreCase))) l.Add(new Terim { En = en, Tr = tr }); }
    }
    /// <summary>Metinde geçen adlar. Tek kelimelik ad (Strength) yalnız aynen, büyük harfiyle ve cümle başı dışında geçiyorsa addır.</summary>
    IEnumerable<Terim> AdGecen(string s)
    {
        if (_adIndeksi.Count == 0) yield break;
        foreach (Match m in Kelime.Matches(s))
        {
            if (!_adIndeksi.TryGetValue(m.Value, out var l)) continue;
            foreach (var t in l)
            {
                int son = m.Index + t.En.Length; if (son > s.Length || t.En.Length == s.Trim().Length || son < s.Length && char.IsLetterOrDigit(s[son]) && !(s[son] == 's' && (son + 1 == s.Length || !char.IsLetterOrDigit(s[son + 1])))) continue; bool cok = t.En.Contains(' ');
                if (string.Compare(s, m.Index, t.En, 0, t.En.Length, cok ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) != 0) continue;
                if (!cok) { int o = m.Index - 1; while (o >= 0 && (s[o] == ' ' || s[o] == '"')) o--; if (o < 0 || ".!?:\n".Contains(s[o])) continue; } yield return t;
            }
        }
    }

    internal static readonly JsonSerializerOptions Duz = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
}

/// <summary>Sohbet modellerine verilen yönergeler.</summary>
public static class Yonerge
{
    /// <summary>Boşlukla başlayan metin: oyun önüne bir sayı ya da ad yazar.</summary>
    public const string OnekNotu = "the game prints a number (e.g. 1) or a name directly in front of this text, so the Turkish must read correctly after it and must not start with a number of its own; e.g. ' in 4 chance to win' -> ' / 4 olasılıkla kazanırsın', ' cards left' -> ' kart kaldı'";

    /// <summary>Kodun değişkenlerin çevresine koyduğu parçalar: sıra ve boş yerler değişemez.</summary>
    public const string SiraNotu = "the code prints the {..} values between fixed pieces: keep the {..} in the same order, and put words only where the English has words (if the English starts with a {..}, so must the Turkish)";

    public static string Sistem(string oyun, Kunye k, Ayarlar a, bool kisa)
    {
        var b = new StringBuilder();
        b.AppendLine($"You are the lead Turkish localizer of the video game \"{oyun}\". Turn its English text into Turkish that reads as if the game had been written in Turkish by a native writer.");
        if (k != null)
        {
            if (k.Ozet.Length > 0) b.AppendLine("GAME: " + k.Ozet);
            if (k.Ton.Length > 0) b.AppendLine("TONE: " + k.Ton);
        }
        var hitap = a.Hitap is "sen" or "siz" ? a.Hitap : k?.Hitap?.Contains("siz") == true ? "siz" : "sen";
        b.AppendLine($"""
            VOICE
            - Translate what is meant, not the words; rebuild the sentence in natural Turkish order. If a Turkish speaker would never say it that way, rewrite it.
            - Dialogue sounds like that person talking today: "ya, işte, hani, yahu, lan" only where the character would say it. Idioms become the Turkish idiom ("Whatever floats your boat" → "Keyfin bilir"; "I'm out" → "Ben yokum"; "Fine." → "İyi, tamam."). Hesitation too ("Uh..." → "Şey...").
            - The game addresses the player as "{hitap}". Between characters choose sen/siz by their relationship and stay consistent. Drop needless pronouns.
            - Jokes, threats and sarcasm must work in Turkish. {(a.Argo == "yumusak" ? "Soften swearing to mild words." : "Swearing keeps its strength; do not censor and do not add any.")}
            INTERFACE
            - Buttons and menus: short and idiomatic; verbs as a command, never "-mek/-mak" (Play → Oyna, Continue → Devam Et, Quit → Çıkış, Apply → Uygula). Status: "Loading..." → "Yükleniyor...".
            - A verb phrase with "?" offers the player an action ("Sleep until nightfall?", "Borrow the key?"): really ask it ("Gece olana kadar uyumak ister misin?", "Anahtarı ödünç alalım mı?"), never a command followed by "?" ("Uyu?").
            - Items, skills, places: natural noun phrases in Title Case (Health Potion → Can İksiri). Terms players use: Health → Can, Damage → Hasar, Fire Rate → Atış Hızı, Reload → Şarjör Değiştir, Checkpoint → Kontrol Noktası, Loot → Ganimet.
            - type "picture": the words are painted on an image and were read by OCR, so letters may be misread; work out the intended English first. Keep the Turkish about as long as the English. If the English has several lines, give the same number of lines, each one the Turkish of that line. Return the English unchanged if it is a logo, a brand, the title of this or any other game (posters that advertise a game), a studio's name, a person's signature, or not readable as words.
            VARIABLES
            - <1>...</1> and <1/> are formatting; {"{0}"}, {"{name}"}, #1#, %s, [name] and ⟪1⟫ are filled in by the game. Copy each exactly once, around the Turkish words that carry the same meaning. ⟪1⟫, ⟪2⟫ keep their order.
            - Never glue a suffix onto a variable: the game cannot apply vowel harmony. Rephrase: "You got {"{0}"}" → "Kazanılan: {"{0}"}" or "{"{0}"} kazandın", never "{"{0}"}'ı aldın".
            - Signs in front of numbers stay as they are: $5, +3, X2, 50%.
            - Sentences are often split over several items. Every item needs its own Turkish words in reading order; never leave one out, merge two or write a remark such as "(merged with previous line)".
            - Keep line breaks (\n) and end punctuation in the same places. A "|" only marks where the original text box wraps: read across it and write one flowing Turkish text without "|", but keep a "|" where one statement ends and an unrelated one begins.
            """);
        if (k != null && k.Kisiler.Count > 0 && !kisa) b.AppendLine("CHARACTERS\n" + string.Join("\n", k.Kisiler.Take(25).Select(x => $"- {x.Ad}: {x.Agiz}")));
        if (k != null && k.Dokunma.Count > 0) b.AppendLine("KEEP AS IS: " + string.Join(", ", k.Dokunma.Take(kisa ? 25 : 60)));
        b.AppendLine("""
            INPUT is JSON: "items" has i (number), en (text) and optionally type, who (speaker), key (developer's id, reveals meaning), at (screen/scene), note, max (longest length in letters that fits). Neighboring items appear near each other in the game: use them to pick the right sense. "glossary" is binding for the word choice; inflect it as Turkish grammar needs (Deck → Deste: Green Deck → Yeşil Deste, Your Deck → Desten). "before" shows lines just before, for continuity.
            Reply with ONLY {"t":[{"i":1,"tr":"..."}]} containing every i once.
            """);
        return b.ToString();
    }

    public const string AdDenetimi = """
        You check the NAMES (items, characters, skills, cards, places, titles) of a Turkish game localization made by weaker translators. Each item has the English name (en), its Turkish (tr), where it is used (key) and sometimes "clash": another English name that got the very same Turkish.
        Report only entries that are really wrong and give the right Turkish for them:
        - unrelated or wrong meaning, or the wrong sense for this game and place ("Medium" the spirit card → "Medyum", not "Orta")
        - misspelled or invented Turkish words ("Erimiş" for The Hermit → "Ermiş")
        - a clash: give this one a different fitting name
        - translated differently from the rest of its own family
        Real people, brands and invented words stay as they are. Leave correct names alone, do not polish taste. Keep names short, Title Case.
        Reply with ONLY {"t":[{"i":1,"tr":"right Turkish"}]}; {"t":[]} if all are fine.
        """;

    public const string Gozden = """
        You are the senior editor of a Turkish game localization. Each item has the English text (en) and a draft Turkish translation (tr) made by a weaker machine translator.
        Find drafts that are wrong, unnatural, literal, inconsistent with the glossary, or use the wrong sense, and rewrite those. Leave good drafts alone.
        Keep <1>...</1>, <1/>, {0}, {name}, %s, [name], ⟪1⟫ exactly once each; never glue a suffix onto a variable.
        Reply with ONLY {"t":[{"i":1,"tr":"better Turkish"}]} listing just the items you changed; {"t":[]} if all are good.
        """;
}
