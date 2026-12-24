using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;

namespace TurkceYama.Ceviri;

/// <summary>Sağlayıcı şimdilik kullanılamıyor (kota, sınır, geçersiz anahtar): verilen süre boyunca atlanır.</summary>
public sealed class KotaHatasi(string m, TimeSpan sure, bool kalici = false) : Exception(m)
{
    public TimeSpan Sure { get; } = sure;
    /// <summary>Anahtar geçersiz ya da model yok: beklemek çözmez, kullanıcıya söylenir.</summary>
    public bool Kalici { get; } = kalici;
}

/// <summary>İstek modele fazla büyük geldi ya da cevap yarıda kesildi: yığın bölünüp yeniden denenir.</summary>
public sealed class YiginBuyuk(string m) : Exception(m);

/// <summary>
/// Bir çeviri kaynağı. İki tür vardır: sohbet modelleri (oyun künyesi, konuşan kişi, sözlük, kurallar anlar) ve klasik çeviri
/// servisleri (yalnız metin alır). Yığın büyüklükleri sağlayıcının kota türüne göre seçilir: istek sayısı sınırlı olanlara
/// (Gemini, OpenRouter) büyük, jeton sayısı sınırlı olanlara (Groq) küçük yığın gider.
/// </summary>
public abstract class Saglayici
{
    public string Kod { get; init; }
    public string Ad { get; protected init; }
    public int Kalite { get; init; }
    /// <summary>Bir istekte en çok kaç metin ve kaç harf.</summary>
    public int YiginMetin { get; init; } = 40;
    public int YiginHarf { get; init; } = 4000;
    /// <summary>Aynı anda kaç istek.</summary>
    public int Kosut { get; init; } = 1;
    /// <summary>İki istek arası en az süre (dakika sınırına takılmamak için).</summary>
    public TimeSpan Ara { get; init; } = TimeSpan.Zero;
    public bool Yerel { get; init; }
    /// <summary>Yönerge ve JSON anlayan sohbet modeli mi.</summary>
    public virtual bool Sohbet => true;

    public DateTime EngelSonu { get; private set; }
    public string EngelNedeni { get; private set; }
    public bool Engelli => DateTime.UtcNow < EngelSonu;
    public void Engelle(TimeSpan s, string neden) { EngelSonu = DateTime.UtcNow + s; EngelNedeni = neden; KotaDefteri.Yaz(Kod, EngelSonu, neden); }
    public void EngelYukle() { if (KotaDefteri.Oku(Kod) is (DateTime t, string n) && t > DateTime.UtcNow) { EngelSonu = t; EngelNedeni = n; } }

    /// <summary>İsteğin büyüklüğüne göre beklenecek en uzun süre: küçük istek asılı kaldıysa dakikalarca beklenmez.</summary>
    protected static TimeSpan Sinir(string istem) => TimeSpan.FromSeconds(Math.Clamp(45 + istem.Length / 180, 45, 150));

    /// <summary>Sistem yönergesi + kullanıcı mesajı; düz metin (JSON) cevap.</summary>
    public virtual Task<string> Sor(string sistem, string istem, CancellationToken iptal, byte[] gorsel = null) => throw new NotSupportedException();
    /// <summary>Klasik servisler: aynı sırayla çeviriler; çevrilemeyen null.</summary>
    public virtual Task<string[]> Cevir(IReadOnlyList<string> l, string baglam, CancellationToken iptal) => throw new NotSupportedException();
    /// <summary>Görsel (resim) girdisi alabiliyor mu.</summary>
    public virtual bool GorselGorur => false;
    public virtual void Kapat() { }

    protected static readonly HttpClient Http = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(5) }) { Timeout = TimeSpan.FromMinutes(4) };

    /// <summary>HTTP hatalarını anlamlı istisnalara çevirir; sunucunun söylediği bekleme süresine uyar.</summary>
    protected static async Task<string> Gonder(HttpRequestMessage istek, CancellationToken iptal)
    {
        using var y = await Http.SendAsync(istek, iptal).ConfigureAwait(false);
        var s = await y.Content.ReadAsStringAsync(iptal).ConfigureAwait(false);
        if (y.IsSuccessStatusCode) return s;
        int k = (int)y.StatusCode; var kisa = Kisalt(s);
        if (k == 429 || k == 456 || k == 503 || k == 529 || k == 403 && s.Contains("quota", StringComparison.OrdinalIgnoreCase))
            throw new KotaHatasi($"{k} {kisa}", BeklemeSuresi(k, s, y.Headers));
        if (k is 401 or 403) throw new KotaHatasi($"anahtar kabul edilmedi ({k}): {kisa}", TimeSpan.FromHours(12), true);
        if (k is 402) throw new KotaHatasi($"hesapta bakiye yok ({k})", TimeSpan.FromHours(12), true);
        if (k == 404) throw new KotaHatasi($"model bulunamadı ({k}): {kisa}", TimeSpan.FromHours(12), true);
        if (k == 413 || s.Contains("context_length", StringComparison.OrdinalIgnoreCase) || s.Contains("too large", StringComparison.OrdinalIgnoreCase)) throw new YiginBuyuk(kisa);
        throw new HttpRequestException($"{k} {kisa}");
    }

    static TimeSpan BeklemeSuresi(int kod, string govde, HttpResponseHeaders b)
    {
        if (kod == 456) return TimeSpan.FromHours(12);                                       // DeepL aylık kota
        if (b.RetryAfter?.Delta is TimeSpan d) return d + TimeSpan.FromSeconds(1);
        if (b.RetryAfter?.Date is DateTimeOffset t) return t - DateTimeOffset.UtcNow + TimeSpan.FromSeconds(1);
        var m = Regex.Match(govde, @"(?:retry(?:Delay""\s*:\s*""| in )|try again in )\s*(?:(\d+)h)?\s*(?:(\d+)m(?!s))?\s*(?:([\d.]+)s)?", RegexOptions.IgnoreCase);
        bool gunluk = Regex.IsMatch(govde, @"PerDay|per day|daily|\bRPD\b|\bTPD\b|free-models-per-day", RegexOptions.IgnoreCase);
        double sn = 0;
        if (m.Success) { double S(int i) => double.TryParse(m.Groups[i].Value, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0; sn = S(1) * 3600 + S(2) * 60 + S(3); }
        if (gunluk) return TimeSpan.FromSeconds(Math.Max(sn, 1800));
        return TimeSpan.FromSeconds(sn > 0 ? sn + 1 : kod is 503 or 529 ? 45 : 60);
    }

    protected static string Kisalt(string s) { s = Regex.Replace(s ?? "", @"\s+", " "); return s.Length > 220 ? s[..220] + "…" : s; }
    protected static HttpRequestMessage Json(string adres, JsonNode g) => new(HttpMethod.Post, adres) { Content = new StringContent(g.ToJsonString(), Encoding.UTF8, "application/json") };
}

/// <summary>Kotası dolan kaynakları program kapansa da hatırlar; her açılışta boşuna denenmez.</summary>
static class KotaDefteri
{
    static readonly object K = new(); static string Dosya => Path.Combine(Yollar.Ayar, "kota.json");
    sealed class G { public DateTime Son { get; set; } public string Neden { get; set; } }
    static Dictionary<string, G> Yukle() { try { return JsonSerializer.Deserialize<Dictionary<string, G>>(File.ReadAllText(Dosya)) ?? new(); } catch { return new(); } }
    public static void Yaz(string kod, DateTime son, string neden)
    {
        if (son - DateTime.UtcNow < TimeSpan.FromMinutes(5)) return;
        lock (K) { var d = Yukle(); d[kod] = new G { Son = son, Neden = neden }; try { File.WriteAllText(Dosya, JsonSerializer.Serialize(d)); } catch { } }
    }
    public static (DateTime, string)? Oku(string kod) { lock (K) return Yukle().TryGetValue(kod, out var g) ? (g.Son, g.Neden) : null; }
    public static void Sil(string kod) { lock (K) { var d = Yukle(); if (d.Remove(kod)) try { File.WriteAllText(Dosya, JsonSerializer.Serialize(d)); } catch { } } }
}

// ===================== Claude =====================
public sealed class Claude : Saglayici
{
    readonly Anthropic.AnthropicClient _c; readonly string _model;
    public Claude(string anahtar, string model)
    {
        _c = new Anthropic.AnthropicClient { ApiKey = anahtar }; _model = model;
        Kod = "claude"; Ad = $"Claude ({model})"; Kalite = 95; YiginMetin = 80; YiginHarf = 9000; Kosut = 3;
    }
    public override bool GorselGorur => true;
    public override async Task<string> Sor(string sistem, string istem, CancellationToken iptal, byte[] gorsel = null)
    {
        try
        {
            var icerik = new List<BetaContentBlockParam>();
            if (gorsel != null) icerik.Add(new BetaImageBlockParam { Source = new BetaBase64ImageSource { Data = Convert.ToBase64String(gorsel), MediaType = "image/png" } });
            icerik.Add(new BetaTextBlockParam { Text = istem });
            var y = await _c.Beta.Messages.Create(new MessageCreateParams
            {
                Model = _model, MaxTokens = 16000,
                // Güvenlik sınıflandırıcısı bir yığını reddederse sunucu aynı istekte yedek modele geçer
                Betas = ["server-side-fallback-2026-07-01"], Fallbacks = new Default(),
                OutputConfig = new BetaOutputConfig { Effort = Effort.Medium },
                // Yönerge ve oyun künyesi her istekte aynı: önbelleğe alınır, maliyet düşer
                System = new List<BetaTextBlockParam> { new() { Text = sistem, CacheControl = new BetaCacheControlEphemeral() } },
                Messages = [new BetaUserMessageParam { Content = icerik }],
            }, iptal).ConfigureAwait(false);
            if (y.StopReason == "max_tokens") throw new YiginBuyuk("cevap yarıda kesildi");
            if (y.StopReason == "refusal") throw new YiginBuyuk("model bu metinleri çevirmek istemedi");
            return string.Concat(y.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text));
        }
        catch (AnthropicRateLimitException e) { throw new KotaHatasi("429 " + Kisalt(e.Message), TimeSpan.FromMinutes(1)); }
        catch (AnthropicUnauthorizedException e) { throw new KotaHatasi("anahtar kabul edilmedi: " + Kisalt(e.Message), TimeSpan.FromHours(12), true); }
        catch (AnthropicApiException e) when (e.Message.Contains("credit balance")) { throw new KotaHatasi("hesapta bakiye yok", TimeSpan.FromHours(12), true); }
        catch (AnthropicApiException e) { throw new HttpRequestException(Kisalt(e.Message), e); }
    }
}

// ===================== Gemini =====================
public sealed class Gemini : Saglayici
{
    readonly string _anahtar, _model; int _takilma;
    /// <summary>Ücretsiz katmanı olan metin modelleri, Türkçe kalitesine göre. Her modelin günlük hakkı ayrıdır.</summary>
    public static readonly (string Model, int Kalite)[] Modeller =
    {
        ("gemini-4-hydrogen", 92), ("gemini-helium", 91), ("gemini-3.8-flash", 90), ("gemini-3.6-flash", 89), ("gemini-3-flash-preview", 88), ("gemini-3.5-flash-lite", 83), ("gemini-3.1-flash-lite", 82),
    };
    /// <summary>Düşünme düzeyi: çeviride "low" yeter, cevap süresini kısaltır.</summary>
    public string Dusunme { get; init; } = "low";
    public Gemini(string anahtar, string model, int kalite = 90)
    {
        _anahtar = anahtar; _model = model;
        // Ücretsiz katman günlük İSTEK sayısıyla sınırlı: yığınlar büyük tutulur
        Kod = "gemini:" + model; Ad = $"Gemini ({model})"; Kalite = kalite; YiginMetin = 120; YiginHarf = 10000; Ara = TimeSpan.FromSeconds(12);
    }
    public override bool GorselGorur => true;
    public override async Task<string> Sor(string sistem, string istem, CancellationToken iptal, byte[] gorsel = null)
    {
        var parca = new JsonArray();
        if (gorsel != null) parca.Add(new JsonObject { ["inlineData"] = new JsonObject { ["mimeType"] = "image/png", ["data"] = Convert.ToBase64String(gorsel) } });
        parca.Add(new JsonObject { ["text"] = istem });
        using var i = Json($"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent", new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = sistem }) },
            ["contents"] = new JsonArray(new JsonObject { ["role"] = "user", ["parts"] = parca }),
            ["generationConfig"] = Ayar(sistem.Contains("{\"t\":[")),
            // Oyun metinleri şiddet/küfür içerebilir; yerelleştirme için süzgeç gevşetilir
            ["safetySettings"] = new JsonArray(new[] { "HARASSMENT", "HATE_SPEECH", "DANGEROUS_CONTENT", "SEXUALLY_EXPLICIT" }.Select(k => (JsonNode)new JsonObject { ["category"] = "HARM_CATEGORY_" + k, ["threshold"] = "BLOCK_ONLY_HIGH" }).ToArray()),
        });
        i.Headers.Add("x-goog-api-key", _anahtar);
        // yoğun saatlerde istek cevapsız asılı kalabiliyor: beklemek yerine sıradaki kaynağa geçilir
        using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal); var sinir = Sinir(istem); sure.CancelAfter(sinir); string ham;
        try { ham = await Gonder(i, sure.Token).ConfigureAwait(false); _takilma = 0; }
        catch (OperationCanceledException) when (!iptal.IsCancellationRequested) { throw new KotaHatasi($"{sinir.TotalSeconds:0} saniyede cevap gelmedi", TimeSpan.FromMinutes(3 * Math.Pow(2, Math.Min(4, _takilma++)))); }
        catch (KotaHatasi e) when (e.Message.StartsWith("503")) { throw new KotaHatasi("503 model yoğun", TimeSpan.FromSeconds(40 * Math.Pow(2, Math.Min(5, _takilma++)))); }
        using var d = JsonDocument.Parse(ham);
        if (!d.RootElement.TryGetProperty("candidates", out var a) || a.GetArrayLength() == 0) throw new YiginBuyuk("model bu metinleri çevirmek istemedi");
        if (a[0].TryGetProperty("finishReason", out var f) && f.GetString() is "MAX_TOKENS" or "SAFETY" or "PROHIBITED_CONTENT" or "RECITATION" or "BLOCKLIST") throw new YiginBuyuk("cevap yarıda kesildi (" + f.GetString() + ")");
        var sb = new StringBuilder();
        if (a[0].TryGetProperty("content", out var c) && c.TryGetProperty("parts", out var p)) foreach (var x in p.EnumerateArray()) if (x.TryGetProperty("text", out var t) && !(x.TryGetProperty("thought", out var dus) && dus.GetBoolean())) sb.Append(t.GetString());
        return sb.ToString();
    }
    JsonObject Ayar(bool ceviri)
    {
        var g = new JsonObject { ["responseMimeType"] = "application/json", ["maxOutputTokens"] = 40000 }; if (Dusunme != null) g["thinkingConfig"] = new JsonObject { ["thinkingLevel"] = Dusunme };
        // şema verilmezse küçük modeller listenin ilk öğesinden sonra durabiliyor
        if (ceviri) g["responseSchema"] = JsonNode.Parse("""{"type":"OBJECT","properties":{"t":{"type":"ARRAY","items":{"type":"OBJECT","properties":{"i":{"type":"INTEGER"},"tr":{"type":"STRING"}},"required":["i","tr"]}}},"required":["t"]}""");
        return g;
    }
}

// ===================== OpenAI uyumlu servisler =====================
public sealed class OpenAiUyumlu : Saglayici
{
    readonly string _anahtar, _model, _adres; readonly bool _json; int _takilma;
    /// <summary>OpenRouter: ilk model yoğunsa sunucu aynı istekte sıradakine geçer.</summary>
    public string[] Yedekler { get; init; }
    public OpenAiUyumlu(string kod, string ad, string adres, string anahtar, string model, int kalite, bool json = true)
    {
        _anahtar = anahtar; _model = model; _adres = adres; _json = json; Kod = kod; Ad = $"{ad} ({model})"; Kalite = kalite;
    }
    public override async Task<string> Sor(string sistem, string istem, CancellationToken iptal, byte[] gorsel = null)
    {
        try { return await Sor(sistem, istem, _json, iptal).ConfigureAwait(false); }
        // bazı modeller JSON kipini doğrulayamıyor: kipsiz yeniden dene
        catch (HttpRequestException e) when (e.Message.Contains("json_validate_failed") || e.Message.Contains("response_format")) { return await Sor(sistem, istem, false, iptal).ConfigureAwait(false); }
    }
    async Task<string> Sor(string sistem, string istem, bool json, CancellationToken iptal)
    {
        var g = new JsonObject
        {
            ["model"] = _model, ["temperature"] = 0.3,
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "system", ["content"] = sistem }, new JsonObject { ["role"] = "user", ["content"] = istem }),
        };
        if (json) g["response_format"] = new JsonObject { ["type"] = "json_object" };
        if (_model.Contains("gpt-oss")) { g["reasoning_effort"] = "low"; if (Kod == "groq") { g["include_reasoning"] = false; g["max_completion_tokens"] = 8000; } }
        if (Yedekler != null) g["models"] = new JsonArray(Yedekler.Prepend(_model).Distinct().Take(3).Select(x => (JsonNode)x).ToArray());
        using var i = Json(_adres, g); i.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _anahtar); using var sure = CancellationTokenSource.CreateLinkedTokenSource(iptal); var sinir = Sinir(istem); sure.CancelAfter(sinir); string hamc;
        try { hamc = await Gonder(i, sure.Token).ConfigureAwait(false); _takilma = 0; }
        catch (OperationCanceledException) when (!iptal.IsCancellationRequested) { throw new KotaHatasi($"{sinir.TotalSeconds:0} saniyede cevap gelmedi", TimeSpan.FromMinutes(3 * Math.Pow(2, Math.Min(4, _takilma++)))); }
        catch (KotaHatasi e) when (e.Message.Contains("upstream")) { throw new KotaHatasi("429 model yoğun", TimeSpan.FromSeconds(60 * Math.Pow(2, Math.Min(5, _takilma++)))); }
        using var d = JsonDocument.Parse(hamc);
        if (!d.RootElement.TryGetProperty("choices", out var c) || c.GetArrayLength() == 0) return null;
        if (c[0].TryGetProperty("finish_reason", out var f) && f.ValueKind == JsonValueKind.String && f.GetString() == "length") throw new YiginBuyuk("cevap yarıda kesildi");
        var ic = c[0].GetProperty("message").GetProperty("content");
        return ic.ValueKind == JsonValueKind.String ? ic.GetString() : null;
    }
}

// ===================== DeepL =====================
public sealed class DeepL : Saglayici
{
    readonly string _anahtar;
    public DeepL(string anahtar) { _anahtar = anahtar; Kod = "deepl"; Ad = "DeepL"; Kalite = 72; YiginMetin = 50; YiginHarf = 20000; Kosut = 2; }
    public override bool Sohbet => false;
    public override async Task<string[]> Cevir(IReadOnlyList<string> l, string baglam, CancellationToken iptal)
    {
        // Etiketler XML olarak bildirilir: DeepL onları cümledeki karşılıklarına taşır
        using var i = Json(_anahtar.EndsWith(":fx") ? "https://api-free.deepl.com/v2/translate" : "https://api.deepl.com/v2/translate", new JsonObject
        {
            ["text"] = new JsonArray(l.Select(x => (JsonNode)Xml(x)).ToArray()), ["source_lang"] = "EN", ["target_lang"] = "TR",
            ["context"] = baglam, ["tag_handling"] = "xml", ["ignore_tags"] = new JsonArray("x"), ["split_sentences"] = "nonewlines",
        });
        i.Headers.TryAddWithoutValidation("Authorization", "DeepL-Auth-Key " + _anahtar);
        using var d = JsonDocument.Parse(await Gonder(i, iptal).ConfigureAwait(false));
        var r = d.RootElement.GetProperty("translations").EnumerateArray().Select(t => Duz(t.GetProperty("text").GetString())).ToArray();
        return r.Length == l.Count ? r : null;
    }
    static readonly Regex Deg = new(@"⟪\d+⟫|\{[^{}]{1,120}\}|\[[A-Za-z_][\w.!:']*\]|%(?:\d+\$)?[-+0#]*\d*(?:\.\d+)?[sdifuxX]", RegexOptions.Compiled);
    internal static string Xml(string s)
    {
        s = s.Replace("&", "&amp;"); s = Regex.Replace(s, @"<(?!/?\d{1,2}/?>)", "&lt;"); s = Regex.Replace(s, @"(?<!</?\d{1,2}/?)>", "&gt;");
        s = Regex.Replace(s, @"<(/?)(\d{1,2})(/?)>", "<$1t$2$3>");
        return Deg.Replace(s, m => "<x>" + m.Value + "</x>");
    }
    internal static string Duz(string s) => WebUtility.HtmlDecode(Regex.Replace(Regex.Replace(s, @"</?x>", ""), @"<(/?)t(\d{1,2})\s*(/?)>", "<$1$2$3>"));
}
