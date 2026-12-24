using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TurkceYama.Ceviri;

/// <summary>
/// Çeviri kaynaklarının ayarları. Dosya 1.x ile ortaktır (%APPDATA%\TurkceYama\ceviri_kaynaklari.json): kayıtlı anahtarlar yeniden
/// girilmez. Anahtarlar Windows DPAPI ile yalnız bu kullanıcı ve bu bilgisayar için şifrelenir.
/// </summary>
public sealed class Kaynaklar
{
    public sealed class Kaynak { public bool Etkin { get; set; } = true; public string Anahtar { get; set; } = ""; public string Model { get; set; } = ""; }

    public List<string> Sira { get; set; } = new();
    /// <summary>Alan adı 1.x dosyasıyla aynı kalmalı.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Kaynaklar")]
    public Dictionary<string, Kaynak> Liste { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public sealed record Tanim(string Kod, string Ad, bool AnahtarGerekli, string Ortam, string Model, string Adres, string Aciklama);
    public static readonly Tanim[] Tanimlar =
    {
        new("claude", "Claude (Anthropic)", true, "ANTHROPIC_API_KEY", "claude-opus-5-6", "https://platform.claude.com/settings/keys", "En doğal Türkçe. Ücretli; kullandıkça ödenir."),
        new("gemini", "Google Gemini", true, "GEMINI_API_KEY", "", "https://aistudio.google.com/apikey", "Çok iyi Türkçe, ücretsiz. Birkaç modeli sırayla kullanır; her birinin günlük hakkı ayrıdır."),
        new("openrouter", "OpenRouter (ücretsiz modeller)", true, "OPENROUTER_API_KEY", "z-ai/glm-5.3:free", "https://openrouter.ai/keys", "Ücretsiz modellerde günde 50 istek; program her isteği dolu gönderir."),
        new("groq", "Groq", true, "GROQ_API_KEY", "openai/gpt-oss-120b", "https://console.groq.com/keys", "Çok hızlı; ücretsiz katmanda günde 200 bin jeton."),
        new("mistral", "Mistral", true, "MISTRAL_API_KEY", "mistral-large-latest", "https://console.mistral.ai/api-keys", "Ücretsiz deneme planının kotası geniştir."),
        new("deepl", "DeepL", true, "DEEPL_API_KEY", "", "https://www.deepl.com/pro-api", "Ayda 500 bin harf ücretsiz. Oyun bağlamını bilmez; yedek kaynak."),
        new("yerel", "Yerel model (internetsiz)", false, "", "", "https://huggingface.co/tencent/Hy-MT3-1.8B-GGUF", "Bu bilgisayarda çalışır; anahtar ve kota yok. Diğerleri bitince devreye girer."),
    };
    public static Tanim Bul(string kod) => Tanimlar.FirstOrDefault(t => t.Kod.Equals(kod, StringComparison.OrdinalIgnoreCase));

    static string Dosya => Path.Combine(Yollar.Ayar, "ceviri_kaynaklari.json");
    public static Kaynaklar Yukle()
    {
        Kaynaklar a = null; try { if (File.Exists(Dosya)) a = JsonSerializer.Deserialize<Kaynaklar>(File.ReadAllText(Dosya)); } catch { }
        a ??= new(); a.Liste = new(a.Liste, StringComparer.OrdinalIgnoreCase);
        foreach (var t in Tanimlar) a.Liste.TryAdd(t.Kod, new());
        // 1.x modellerinden kalkmış olanlar yenisine geçer
        var g = a.Liste["groq"]; if (g.Model is "llama-3.3-70b-versatile") g.Model = "";
        if (a.Liste["gemini"].Model is "gemini-flash-latest" or "gemini-2.5-flash" or "gemini-2.5-flash-lite" or "gemini-2.5-pro") a.Liste["gemini"].Model = ""; if (a.Liste["openrouter"].Model is "google/gemma-4-31b-it:free") a.Liste["openrouter"].Model = "";
        return a;
    }
    public void Kaydet() => File.WriteAllText(Dosya, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));

    public string Anahtar(string kod)
    {
        var t = Bul(kod); if (t == null) return "";
        if (t.Ortam.Length > 0 && Environment.GetEnvironmentVariable(t.Ortam) is { Length: > 0 } o) return o.Trim();
        if (!Liste.TryGetValue(kod, out var k) || string.IsNullOrEmpty(k.Anahtar)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(k.Anahtar), null, DataProtectionScope.CurrentUser)); } catch { return ""; }
    }
    public void AnahtarYaz(string kod, string anahtar)
    {
        if (!Liste.TryGetValue(kod, out var k)) Liste[kod] = k = new();
        k.Anahtar = string.IsNullOrWhiteSpace(anahtar) ? "" : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(anahtar.Trim()), null, DataProtectionScope.CurrentUser));
        KotaDefteri.Sil(kod);
    }
    public string Model(string kod) => Liste.TryGetValue(kod, out var k) && !string.IsNullOrWhiteSpace(k.Model) ? k.Model.Trim() : Bul(kod)?.Model ?? "";
    public bool Etkin(string kod) => !Liste.TryGetValue(kod, out var k) || k.Etkin;

    /// <summary>Kullanılabilir kaynakları kalite sırasıyla kurar.</summary>
    public List<Saglayici> Kur(Gunluk g, bool yerel = true)
    {
        var l = new List<Saglayici>();
        foreach (var t in Tanimlar)
        {
            if (!Etkin(t.Kod)) continue; var a = Anahtar(t.Kod); var m = Model(t.Kod);
            if (t.AnahtarGerekli && a.Length == 0) continue;
            switch (t.Kod)
            {
                case "claude": l.Add(new Claude(a, m)); break;
                case "gemini": if (m.Length > 0) l.Add(new Gemini(a, m, 93)); foreach (var (gm, gk) in Gemini.Modeller) if (gm != m) l.Add(new Gemini(a, gm, gk)); break;
                case "openrouter": l.Add(new OpenAiUyumlu("openrouter", "OpenRouter", "https://openrouter.ai/api/v1/chat/completions", a, m, 86) { YiginMetin = 110, YiginHarf = 9000, Ara = TimeSpan.FromSeconds(3.2), Yedekler = m.EndsWith(":free") ? new[] { "prime-intellect/intellect-4:free", "google/gemma-4-31b-it:free" } : null }); break;
                // Groq'ta sınırlar model başınadır (dakikada 8 bin, günde 200 bin jeton): küçük yığın, iki model
                case "groq":
                    l.Add(new OpenAiUyumlu("groq", "Groq", "https://api.groq.com/openai/v1/chat/completions", a, m, 80) { YiginMetin = 45, YiginHarf = 3200, Ara = TimeSpan.FromSeconds(30) }); break;
                case "mistral": l.Add(new OpenAiUyumlu("mistral", "Mistral", "https://api.mistral.ai/v1/chat/completions", a, m, 85) { YiginMetin = 80, YiginHarf = 8000, Ara = TimeSpan.FromSeconds(1.3) }); break;
                case "deepl": l.Add(new DeepL(a)); break;
                case "yerel": if (yerel) { var b = YerelModel.Boylar.FirstOrDefault(x => x.Kod == m) ?? YerelModel.Boylar.Where(YerelModel.Hazir).OrderByDescending(x => x.Kalite).FirstOrDefault() ?? YerelModel.Oner(); l.Add(new YerelModel(b, g)); } break;
            }
        }
        foreach (var s in l) s.EngelYukle();
        return l.OrderByDescending(s => s.Kalite).ToList();
    }
}
