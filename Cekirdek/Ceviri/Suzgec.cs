using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace TurkceYama.Ceviri;

/// <summary>
/// Hangi metinlerin insan için yazıldığını, hangilerinin oyunun iç işleyişine ait olduğunu ayırır;
/// çevirilerin dilini de denetler. Kelime listeleri Veri klasöründedir.
/// </summary>
public static class Suzgec
{
    const RegexOptions O = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    /// <summary>Yamalı oyun geri okunurken açılır: Türkçe metinler İngilizce ölçütlere takılmasın.</summary>
    [ThreadStatic] public static bool Denetim;

    static readonly Lazy<FrozenSet<string>> _ingilizce = new(() => Yukle("ingilizce.txt"));
    static FrozenSet<string> Yukle(string ad)
    {
        var y = Path.Combine(Yollar.Sabit, ad);
        return File.Exists(y) ? File.ReadLines(y).Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0).ToFrozenSet() : FrozenSet<string>.Empty;
    }
    static readonly Regex TurkceIz = new(@"[ğışĞİŞ]|\b(?:oyun|ayarlar|başla|devam|çıkış|yeni|yükle|kaydet|seçenekler|evet|hayır|geri|bir|için|ile|ve|değil|basın?|tuş\w*|dil|ses|kapat|aç|oyna|yapımcılar)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    /// <summary>Ekrandan okunan yazıda Türkçe var mı (en az iki iz).</summary>
    public static bool TurkceIzi(string s) => TurkceIz.Matches(s).Select(m => m.Value.ToLowerInvariant()).Distinct().Count() >= 2;
    public static bool IngilizceKelime(string k) => _ingilizce.Value.Contains(k.ToLowerInvariant());

    static readonly Regex Temizle = new(@"<[^<>]{1,200}>|\{[^{}]{0,120}\}|\[/?[a-z_]+(?:[= ][^\[\]]*)?\]|\\[A-Za-z]{1,12}\[[^\]]*\]|%[-+0-9.]*[sdifxu]|⟪\d+⟫|\[[A-Za-z_][\w.!:']*\]", O);
    static readonly Regex Kelime = new(@"[A-Za-z][A-Za-z'’]*", O);

    // Kod, dosya yolu, tanımlayıcı, veri kırıntısı
    static readonly Regex Kodumsu = new(
        @"^\s*[A-Za-z0-9]+(?:_[A-Za-z0-9.\-]*)+\s*$" +                    // back_to_menu, menu_option_5-4
        @"|^\s*[a-z]+(?:[A-Z][a-z0-9]*)+\s*$" +                           // playerName
        @"|^\s*[A-Z][a-z0-9]+(?:[A-Z][a-z0-9]+){1,}\s*$" +                // PlayerController
        @"|^\s*[\w\-./\\]+\.(?:png|jpe?g|ogg|wav|mp3|json|txt|ini|csv|xml|dat|sav|ttf|otf|exe|dll|cs|lua|js|prefab|unity|asset|shader|mat|bank|fbx|anim|cfg|yaml|yml|tga|dds|webm|mp4)\s*$" +
        @"|^\s*[\w\-./\\]+\.(?:png|jpe?g|webp|tres|tscn|gdc?|wav|ogg|mp3|ttf|prefab|uasset)\b\s*[\d:#]*\s*$|^\s*\w+=\S*\s*$|^\s*[\w.-]+/(?:[\w./-]|%[sd]|\{\w*\})*\s*$" +
        @"|^\s*<\w+>/\S*\s*$|://|^\s*#?[0-9A-Fa-f]{6,}\s*$|^\s*[\w-]+(?:/[\w-]+)+/?\s*$|^\s*/[\w./-]+\s*$|^\s*[A-Za-z_][\w-]*(?:\.[\w-]+)+\s*$" + // yol, onaltılık, /komut, paket.kimlik
        @"|^\s*(?:m_|k_|_)[A-Za-z]|^\s*[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)+\s*(?:\(.*\))?\s*$" + // a.b.c()
        @"|[A-Za-z_]\w*\([^)]*\)\s*[;{]|\bfor\s*\(|\bif\s*\([^)]*[=<>]|=>|\+=|&&|\|\||!=|==|\breturn\b.*;|\bvar\s+\w+\s*=|\bvoid\b|\bfloat\d?\b.*;" + // kod satırı
        @"|^\s*(?:SELECT|INSERT|UPDATE|DELETE)\s.+\s(?:FROM|INTO|SET)\s|^\s*(?:GET|POST)\s/|^\s*Content-Type" +
        @"|^\s*\{.*""\w+""\s*:|^\s*<\?xml", O);
    /// <summary>Ekranda görünen alanda bile metin olmayan şeyler: adres, dosya adı, alt çizgili anahtar.</summary>
    static readonly Regex KesinKod = new(
        @"^\s*(?=\S*_)[\w.\-]+\s*$|^\s*/[a-z][\w./-]*\s*$|://|^\s*[\w\-./\\]+\.(?:png|jpe?g|ogg|wav|mp3|json|txt|ini|csv|xml|dat|sav|ttf|otf|exe|dll|cs|lua|js|prefab|unity|asset|shader|mat|webm|mp4)\s*$|^\s*#?[0-9A-Fa-f]{8,}\s*$", O);
    const string Uzanti = "png|jpe?g|gif|bmp|webp|tga|dds|svg|ico|psd|ogg|wav|mp3|flac|opus|m4a|midi?|mp4|avi|webm|ogv|mov|lua|js|ts|json|xml|ya?ml|toml|ini|cfg|conf|csv|tsv|txt|md|html?|css|fnt|ttf|otf|woff2?|glsl|frag|vert|fs|vs|shader|hlsl|fx|atlas|tmx|tsx|bin|dat|sav|save|pak|zip|love|exe|dll|so|py|rb|cs|gdc?|tscn|tres|res|unity|asset|prefab|mat|anim|controller|bundle|uasset|umap|bank|bytes";
    static readonly Regex YolR = new($@"^(?:https?|ftp|file|res|user|steam|wss?)://\S*$|^(?!.*\s.*\s)\S*\.(?:{Uzanti})$|^[^\r\n]*[/\\][^\r\n]*\.(?:{Uzanti})$|^\S*[/\\]$|^\.{{0,2}}[/\\]\S+$|^(?-i:[a-z0-9_\-.◦]+(?:[/\\][a-z0-9_\-.◦]+){{2,}})$|^(?:assets?|resources?|data|images?|img|sprites?|textures?|sounds?|audio|music|fonts?|graphics|gfx|sfx|maps?|levels?|scenes?|scripts?|shaders?)[/\\]\S*$", O | RegexOptions.IgnoreCase);
    /// <summary>Parçalardan birleşen metin de dosya yolu olabilir: "resources/textures/{scale}x/Jokers.png". Yer tutucular tek harf sayılır; bütün motorların metinleri buradan geçer.</summary>
    public static bool YolGibi(string s)
    {
        if (Denetim || string.IsNullOrEmpty(s) || s.Length > 400) return false; if (!s.Contains('/') && !s.Contains('\\') && !s.Contains('.')) return false; var t = Regex.Replace(s, @"\{[^{}]*\}|<[^<>]*>|%[-+0-9.]*[sdifxu]", "◦").Trim(); if (!YolR.IsMatch(t)) return false;
        // "Edit settings.ini", "and/or", "W/A/S/D" yazıdır
        return !(t.Count(char.IsWhiteSpace) > 0 && !t.Contains('/') && !t.Contains('\\')) && !Regex.IsMatch(t, @"^[A-Z◦](?:/[A-Z◦])+$");
    }
    static readonly Regex Yilan = new(@"^[#$@&%!(""']*[A-Za-z0-9]+(?:_[A-Za-z0-9]+)+[#$@&%!)""',.;:]*$|^[\w-]+(?:/[\w-]+){2,}$|^\w+/\w+_\w+$", O), Tireli = new(@"^\s*[a-z]+(?:-[a-z0-9]+){2,}\s*$|^\s*[a-z]+(?:-[a-z]+)*-?\d+\s*$", O);
    /// <summary>"chat_finished chat/career/040", "belly_rgb head_2 head_3", "idle-ear-wiggle0": boşluklu da olsa komut ya da ad listesi.</summary>
    static bool KomutMu(string t, bool ekranda)
    {
        if (!ekranda && Tireli.IsMatch(t)) return true; if (!t.Contains('_') && !t.Contains('/')) return false; var p = t.Split(new[] { ' ', '\n', '\t', '\r' }, StringSplitOptions.RemoveEmptyEntries); int n = p.Count(x => Yilan.IsMatch(x)); return n * (ekranda ? 2 : 4) >= p.Length && n > 0;
    }
    static readonly Regex IkiliR = new(@"^\s*([A-Z][a-z]{1,9})\s?/\s?([A-Z][a-z]{1,9})\s*$", O);
    /// <summary>"On/Off", "Win/Loss": yol değil, iki kelimelik arayüz yazısı.</summary>
    static bool Ikili(string s) { var m = IkiliR.Match(s); return m.Success && IngilizceKelime(m.Groups[1].Value) && IngilizceKelime(m.Groups[2].Value); }
    static readonly Regex ParcaEtiket = new(@"<[^<>]*$|^[^<>]*>", O);
    static readonly Regex Tarih = new(@"%[AaBbdHIjMmpSUwWYyefF]", O);
    /// <summary>Harf dizisi (yazı tipi haritası, klavye sırası).</summary>
    static readonly Regex Alfabe = new(@"abcdefgh|qwertyuiop", O | RegexOptions.IgnoreCase);
    static readonly Regex HexRenk = new(@"^#?[0-9a-fA-F]{3,8}$", O);
    static readonly Regex Surum = new(@"^\s*v?\d+(?:[.\d]+)+[a-z]?\d*\s*$", O);

    /// <summary>
    /// Metin oyuncuya gösterilmek için yazılmış olabilir mi. Kesin olmadığı yerde motorun kendi bilgisi (alan adı, akış) karar verir;
    /// burası yalnız "bu kesinlikle metin değil" der.
    /// </summary>
    /// <param name="ekranda">Alanın ekranda göründüğü kesin (etiket bileşeni, dil dosyası): "On/Off", "PlayerOne" gibi kod görünümlü metin de alınır.</param>
    public static bool Metin(string s, bool ekranda = false)
    {
        if (string.IsNullOrWhiteSpace(s) || s.Length > 30000) return false;
        if (Denetim) return s.Any(char.IsLetter);
        var t = Temizle.Replace(s, " "); if (Tarih.Matches(s).Count >= 2 && Tarih.Replace(t, " ").Count(char.IsLetter) < 2) return false;      // "%A, %B %d %Y, %H:%M"
        int harf = 0, latin = 0; foreach (var c in t) if (char.IsLetter(c)) { harf++; if (c < 0x250) latin++; }
        if (harf < 2 || latin * 2 < harf) return false;                     // yalnız sayı/simge ya da Latin dışı yazı
        if (Surum.IsMatch(s) || HexRenk.IsMatch(s.Trim()) && !IngilizceKelime(s.Trim())) return false;
        if (ekranda ? KesinKod.IsMatch(s) : Kodumsu.IsMatch(s) && !Ikili(s)) return false; if (KomutMu(t, ekranda)) return false;
        if (ParcaEtiket.IsMatch(s) && !t.Contains(' ')) return false; if (Alfabe.IsMatch(s)) return false;
        var k = Kelime.Matches(t); if (k.Count == 0) return false;
        // seslisiz tek "kelime" (HP, XP, FPS, WASD): kısaltma, çevrilmez
        if (k.Count == 1) { var w = k[0].Value; if (w.Length <= 1 || w.Length <= 5 && w.ToUpperInvariant() == w && !Regex.IsMatch(w, "[AEIOUY]") || w.Length == 2 && w.ToUpperInvariant() == w && w is not ("NO" or "ON" or "OK" or "UP" or "GO" or "BY" or "TO")) return false; }
        return true;
    }

    /// <summary>Boşluklu, gerçek bir cümle ya da söz öbeği mi (akışı bilinmeyen alanlarda aranan sıkı ölçüt).</summary>
    public static bool Cumle(string s, int enAz = 3)
    {
        if (Denetim) return s != null && s.Any(char.IsLetter);
        if (!Metin(s)) return false;
        var k = Kelime.Matches(Temizle.Replace(s, " ")).Select(m => m.Value).ToList();
        if (k.Count < enAz) return false;
        int bilinen = k.Count(IngilizceKelime);
        return bilinen * 10 >= k.Count * 6;
    }

    /// <summary>Tek kelimelik/kısa metin İngilizce mi (rastgele ad ya da kod değil).</summary>
    public static bool Ingilizce(string s)
    {
        var k = Kelime.Matches(Temizle.Replace(s, " ")).Select(m => m.Value).Where(x => x.Length >= 2).ToList();
        return k.Count > 0 && k.Count(IngilizceKelime) * 2 >= k.Count;
    }

    static readonly FrozenSet<string> TurkceIsaret = new[] { "ve", "bir", "bu", "için", "ile", "değil", "olarak", "çok", "daha", "var", "yok", "sen", "ben", "ama", "gibi", "kadar", "sonra", "oyun", "ayarlar", "geri", "devam", "çıkış", "evet", "hayır", "ses", "müzik", "tamam", "iptal" }.ToFrozenSet();
    /// <summary>Uzunca bir metnin Türkçe olduğunu anlar (oyunda resmî Türkçe var mı denetimi).</summary>
    public static bool Turkce(string s)
    {
        if (string.IsNullOrEmpty(s)) return false;
        int ozel = 0, harf = 0; foreach (var c in s) { if (!char.IsLetter(c)) continue; harf++; if ("ğışİĞŞ".Contains(c)) ozel++; }
        if (harf < 200) return ozel >= 3 && Regex.Matches(s.ToLowerInvariant(), @"\p{L}+").Any(m => TurkceIsaret.Contains(m.Value));
        int isaret = Regex.Matches(s.ToLowerInvariant(), @"\p{L}+").Count(m => TurkceIsaret.Contains(m.Value));
        return ozel * 100 > harf * 2 && isaret >= 5;
    }

    // Türkçe cümlede tek başına bulunmaması gereken İngilizce kelimeler
    static readonly FrozenSet<string> Kalinti = new[] { "the", "and", "you", "your", "with", "this", "that", "have", "has", "will", "are", "was", "were", "they", "their", "from", "what", "when", "where", "which", "would", "should", "could", "there", "been", "being", "about", "into", "these", "those", "than", "because", "please", "press", "click", "enter", "must", "cannot", "don't", "it's", "you're", "i'm" }.ToFrozenSet();

    /// <summary>Çeviride İngilizce kalmış cümle parçası var mı (kaynakta tırnak içinde/özel ad olarak geçenler sayılmaz).</summary>
    public static bool IngilizceKalmis(string kaynak, string ceviri)
    {
        var t = Kelime.Matches(Temizle.Replace(Regex.Replace(ceviri, @"</?\d+/?>", " "), " ")).Select(m => m.Value).ToList();
        // "The Witcher", "Will Newell": ardından yine büyük harfli kelime gelen "The/Will" özel adın parçasıdır
        int kal = 0; for (int i = 0; i < t.Count; i++) if (Kalinti.Contains(t[i].ToLowerInvariant()) && (char.IsLower(t[i][0]) || i + 1 < t.Count && char.IsLower(t[i + 1][0]))) kal++;
        if (kal == 0) return false;
        return kal >= 2 || t.Count <= 6;
    }

    /// <summary>
    /// Metin yalnız özel addan mı oluşuyor (çevrilmeden kalması doğal): "Steam", "Unity", "Larry", "Gabriel's"…
    /// </summary>
    public static bool OzelAd(string s, IReadOnlySet<string> adlar)
    {
        var k = Kelime.Matches(Temizle.Replace(s, " ")).Select(m => Regex.Replace(m.Value, "['’]s$", "")).ToList();
        return k.Count is > 0 and <= 4 && k.All(x => adlar != null && adlar.Contains(x) || char.IsUpper(x[0]) && !IngilizceKelime(x));
    }
}
