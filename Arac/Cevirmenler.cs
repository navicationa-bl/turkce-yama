using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Beta.Messages;

namespace TurkceYamaArac
{
    /// <summary>Kota/sınır aşıldı: sağlayıcı bir süre atlanır.</summary>
    public sealed class KotaHatasi : Exception
    {
        public TimeSpan Sure { get; }
        public KotaHatasi(string m, TimeSpan sure) : base(m) { Sure = sure; }
    }

    /// <summary>
    /// Bir çeviri kaynağı. Toplu(): parçaları aynı sırayla çevirir; çevrilemeyen öğe null kalır.
    /// Kalite: önbellekteki çevirilerin "daha iyi kaynakla yenile" kararında kullanılır.
    /// </summary>
    public abstract class Cevirmen
    {
        public string Kod { get; init; }
        public string Ad { get; protected set; }
        public int Kalite { get; init; }
        public int PaketSayi { get; init; } = 40;
        public int PaketKarakter { get; init; } = 3000;
        public bool Yerel { get; init; }
        public DateTime EngelSonu = DateTime.MinValue;
        public bool Engelli => DateTime.Now < EngelSonu;
        public abstract string[] Toplu(IReadOnlyList<string> parcalar);
        public virtual void Kapat() { }
        /// <summary>Serbest istem alabilen büyük dil modeli mi (gözden geçirme turu için).</summary>
        public virtual bool Sohbetli => false;
        /// <summary>Sistem + kullanıcı mesajıyla tek istek; düz metin cevap.</summary>
        public virtual string Sor(string sistem, string kullanici) => null;
        public override string ToString() => Ad;

        protected static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(3) };

        protected static void DurumKontrol(HttpResponseMessage y, string govde)
        {
            int k = (int)y.StatusCode;
            if (k == 429 || k == 456 /* DeepL kota */ || (k == 403 && govde.Contains("quota", StringComparison.OrdinalIgnoreCase)))
                throw new KotaHatasi($"{k}: {Kisalt(govde)}", k == 456 ? TimeSpan.FromDays(1) : TimeSpan.FromMinutes(10));
            if (k == 401 || k == 403) throw new KotaHatasi($"{k} (anahtar geçersiz?): {Kisalt(govde)}", TimeSpan.FromDays(1));
            if (!y.IsSuccessStatusCode) throw new HttpRequestException($"{k}: {Kisalt(govde)}");
        }
        protected static string Kisalt(string s) => s.Length > 200 ? s[..200] + "…" : s;

        // ---------- Büyük dil modelleri için ortak yönerge ----------
        /// <summary>Çevrilen oyunun adı (Kurucu TY_OYUN ile verir): modeller belirsiz kelimeleri oyunun bağlamında yorumlar.</summary>
        public static string Oyun = Environment.GetEnvironmentVariable("TY_OYUN");

        public static string OyunBaglami =>
            (string.IsNullOrWhiteSpace(Oyun) ? "" : $"The text comes from the video game \"{Oyun}\"; use what you know about this game (its genre, terms, menus).\n") +
            "Items in one request are usually neighbors in the game's files (same screen/menu): use them as context to pick the right sense of ambiguous words " +
            "(e.g. PRIMARY/SECONDARY as weapon fire modes or menu sections, Act/Layer/Level as game chapters, Charge/Fire/Ammo as gameplay terms) — never unrelated senses like school grades or finance.\n";

        public static string Yonerge => YonergeTemel.Replace("{BAGLAM}", OyunBaglami);

        const string YonergeTemel =
            "You are a professional video game localizer translating English game text into natural, fluent Turkish.\n" +
            "{BAGLAM}" +
            "Rules:\n" +
            "- Translate meaning and tone, not word for word. Use natural Turkish a Turkish gamer would expect.\n" +
            "- UI labels and buttons: short imperative or noun form (Play → Oyna, Quit → Çıkış, Options → Seçenekler), never an infinitive like \"Çıkış yapmak\".\n" +
            "- Keep proper names, character names, made-up words, brand and platform names (Discord, Steam, YouTube...) unchanged.\n" +
            "- Keep numbers, symbols, punctuation style and any placeholder-like fragments exactly.\n" +
            "- Preserve the capitalization style: ALL CAPS stays ALL CAPS (Turkish rules: i→İ, ı→I), Title Case stays title-like.\n" +
            "- Items are separate strings; translate each on its own, do not merge or split them.\n" +
            "Input is a JSON array of English strings. Reply with ONLY a JSON object {\"t\": [...]} containing exactly one Turkish string per input item, in the same order.";

        protected static string GirdiJson(IReadOnlyList<string> p) => JsonSerializer.Serialize(p);

        /// <summary>Model cevabından {"t":[...]} (ya da düz dizi) okur; sayı tutmazsa null.</summary>
        protected static string[] CevapOku(string metin, int n)
        {
            if (string.IsNullOrWhiteSpace(metin)) return null;
            metin = metin.Trim();
            // ```json ... ``` sarmalını at
            var m = Regex.Match(metin, @"```(?:json)?\s*([\s\S]*?)```");
            if (m.Success) metin = m.Groups[1].Value.Trim();
            int a = metin.IndexOfAny(new[] { '{', '[' });
            if (a > 0) metin = metin[a..];
            try
            {
                var dugum = JsonNode.Parse(metin);
                JsonArray dizi = dugum as JsonArray ?? (dugum as JsonObject)?.Select(kv => kv.Value).OfType<JsonArray>().FirstOrDefault();
                if (dizi == null || dizi.Count != n) return null;
                return dizi.Select(x => x?.GetValueKind() == JsonValueKind.String ? x.GetValue<string>() : null).ToArray();
            }
            catch { return null; }
        }
    }

    // ===================== Claude (Anthropic resmî C# SDK) =====================
    public sealed class ClaudeCevirmen : Cevirmen
    {
        readonly AnthropicClient _istemci; readonly string _model;
        public ClaudeCevirmen(string anahtar, string model)
        {
            _istemci = new AnthropicClient { ApiKey = anahtar };
            _model = model;
            Kod = "claude"; Ad = $"Claude ({model})"; Kalite = 10; PaketSayi = 60; PaketKarakter = 5000;
        }

        public override bool Sohbetli => true;
        public override string[] Toplu(IReadOnlyList<string> p) => CevapOku(Sor(Yonerge, GirdiJson(p)), p.Count);

        public override string Sor(string sistem, string kullanici)
        {
            try
            {
                var yanit = _istemci.Beta.Messages.Create(new MessageCreateParams
                {
                    Model = _model,
                    MaxTokens = 16000,
                    // Güvenlik sınıflandırıcısı bir isteği reddederse sunucu tarafında yedek modele geçilir
                    Betas = ["server-side-fallback-2026-07-01"],
                    Fallbacks = new Default(),
                    // Çeviri basit bir iş: düşük efor yeterli, maliyeti ve süreyi düşürür
                    OutputConfig = new BetaOutputConfig { Effort = Effort.Low },
                    System = sistem,
                    Messages = [new BetaUserMessageParam { Content = kullanici }],
                }).GetAwaiter().GetResult();
                if (yanit.StopReason == "refusal") return null;
                return string.Concat(yanit.Content.Select(b => b.Value).OfType<BetaTextBlock>().Select(t => t.Text));
            }
            catch (AnthropicRateLimitException e) { throw new KotaHatasi("429: " + e.Message, TimeSpan.FromMinutes(2)); }
            catch (AnthropicUnauthorizedException e) { throw new KotaHatasi("401 (anahtar geçersiz?): " + e.Message, TimeSpan.FromDays(1)); }
        }
    }

    // ===================== Google Gemini =====================
    public sealed class GeminiCevirmen : Cevirmen
    {
        readonly string _anahtar, _model;
        public GeminiCevirmen(string anahtar, string model)
        {
            _anahtar = anahtar; _model = model;
            Kod = "gemini"; Ad = $"Gemini ({model})"; Kalite = 9; PaketSayi = 60; PaketKarakter = 5000;
        }

        public override bool Sohbetli => true;
        public override string[] Toplu(IReadOnlyList<string> p) => CevapOku(Sor(Yonerge, GirdiJson(p)), p.Count);

        public override string Sor(string sistem, string kullanici)
        {
            var govde = new JsonObject
            {
                ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = sistem }) },
                ["contents"] = new JsonArray(new JsonObject { ["role"] = "user", ["parts"] = new JsonArray(new JsonObject { ["text"] = kullanici }) }),
                ["generationConfig"] = new JsonObject { ["temperature"] = 0.2, ["responseMimeType"] = "application/json" },
            };
            using var istek = new HttpRequestMessage(HttpMethod.Post, $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent")
            { Content = new StringContent(govde.ToJsonString(), Encoding.UTF8, "application/json") };
            istek.Headers.Add("x-goog-api-key", _anahtar);
            using var y = Http.Send(istek);
            var s = y.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            DurumKontrol(y, s);
            using var d = JsonDocument.Parse(s);
            var sb = new StringBuilder();
            foreach (var c in d.RootElement.GetProperty("candidates").EnumerateArray().Take(1))
                if (c.TryGetProperty("content", out var ic) && ic.TryGetProperty("parts", out var parts))
                    foreach (var pr in parts.EnumerateArray()) if (pr.TryGetProperty("text", out var t)) sb.Append(t.GetString());
            return sb.ToString();
        }
    }

    // ===================== OpenAI uyumlu (Groq, OpenRouter) =====================
    public sealed class SohbetCevirmen : Cevirmen
    {
        readonly string _anahtar, _model, _adres;
        public SohbetCevirmen(string kod, string ad, string adres, string anahtar, string model, int kalite)
        {
            _anahtar = anahtar; _model = model; _adres = adres;
            Kod = kod; Ad = $"{ad} ({model})"; Kalite = kalite; PaketSayi = 40; PaketKarakter = 3000;
        }

        public override bool Sohbetli => true;
        public override string[] Toplu(IReadOnlyList<string> p) => CevapOku(Sor(Yonerge, GirdiJson(p)), p.Count);

        public override string Sor(string sistem, string kullanici)
        {
            var govde = new JsonObject
            {
                ["model"] = _model,
                ["temperature"] = 0.2,
                ["response_format"] = new JsonObject { ["type"] = "json_object" },
                ["messages"] = new JsonArray(
                    new JsonObject { ["role"] = "system", ["content"] = sistem },
                    new JsonObject { ["role"] = "user", ["content"] = kullanici }),
            };
            using var istek = new HttpRequestMessage(HttpMethod.Post, _adres) { Content = new StringContent(govde.ToJsonString(), Encoding.UTF8, "application/json") };
            istek.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _anahtar);
            using var y = Http.Send(istek);
            var s = y.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            DurumKontrol(y, s);
            using var d = JsonDocument.Parse(s);
            return d.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
        }
    }

    // ===================== DeepL =====================
    public sealed class DeepLCevirmen : Cevirmen
    {
        readonly string _anahtar;
        public DeepLCevirmen(string anahtar)
        {
            _anahtar = anahtar;
            Kod = "deepl"; Ad = "DeepL"; Kalite = 8; PaketSayi = 50; PaketKarakter = 20000;
        }

        public override string[] Toplu(IReadOnlyList<string> p)
        {
            // ":fx" ile biten anahtarlar ücretsiz plana aittir
            var adres = _anahtar.EndsWith(":fx") ? "https://api-free.deepl.com/v2/translate" : "https://api.deepl.com/v2/translate";
            var govde = new JsonObject
            {
                ["text"] = new JsonArray(p.Select(x => (JsonNode)x).ToArray()),
                ["source_lang"] = "EN",
                ["target_lang"] = "TR",
                ["context"] = (string.IsNullOrWhiteSpace(Oyun) ? "" : $"From the video game \"{Oyun}\". ") +
                              "Short texts from a video game: menus, buttons, item names, dialogue. Neighboring items are from the same screen: " + string.Join(" | ", p.Take(20)),
            };
            using var istek = new HttpRequestMessage(HttpMethod.Post, adres) { Content = new StringContent(govde.ToJsonString(), Encoding.UTF8, "application/json") };
            istek.Headers.TryAddWithoutValidation("Authorization", "DeepL-Auth-Key " + _anahtar);
            using var y = Http.Send(istek);
            var s = y.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            DurumKontrol(y, s);
            using var d = JsonDocument.Parse(s);
            var l = d.RootElement.GetProperty("translations").EnumerateArray().Select(t => t.GetProperty("text").GetString()).ToArray();
            return l.Length == p.Count ? l : null;
        }
    }

    // ===================== Google Çeviri (anahtarsız uç nokta) =====================
    public sealed class GoogleCevirmen : Cevirmen
    {
        public static string KaynakDil = "en";
        public GoogleCevirmen() { Kod = "google"; Ad = "Google Çeviri"; Kalite = 5; PaketSayi = 60; PaketKarakter = 1800; }

        public override string[] Toplu(IReadOnlyList<string> p)
        {
            var r = Tek(string.Join("\n", p)).Replace("\r", "").Split('\n');
            if (r.Length == p.Count) return r;
            if (p.Count == 1) return new[] { string.Join(" ", r) };
            return null;
        }

        static string Tek(string metin)
        {
            var url = $"https://translate.googleapis.com/translate_a/single?client=gtx&sl={KaynakDil}&tl=tr&dt=t";
            using var y = Http.PostAsync(url, new FormUrlEncodedContent(new[] { new KeyValuePair<string, string>("q", metin) })).GetAwaiter().GetResult();
            var s = y.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            DurumKontrol(y, s);
            Thread.Sleep(400);
            using var d = JsonDocument.Parse(s);
            var sb = new StringBuilder();
            foreach (var cumle in d.RootElement[0].EnumerateArray())
                if (cumle.ValueKind == JsonValueKind.Array && cumle[0].ValueKind == JsonValueKind.String) sb.Append(cumle[0].GetString());
            return sb.ToString();
        }
    }

    // ===================== Ollama (yerel, çevrimdışı) =====================
    public sealed class OllamaCevirmen : Cevirmen
    {
        static readonly HttpClient OHttp = new() { Timeout = TimeSpan.FromMinutes(15) };
        System.Diagnostics.Process _surec; string _model; bool? _hazir;
        readonly string _istenen;

        public OllamaCevirmen(string istenenModel)
        {
            _istenen = istenenModel;
            Kod = "ollama"; Ad = "Yerel model (Ollama)"; Kalite = 2; PaketSayi = 15; PaketKarakter = 900; Yerel = true;
        }

        public bool Hazir()
        {
            if (_hazir.HasValue) return _hazir.Value;
            _hazir = false;
            bool Calisiyor() { try { return OHttp.GetAsync("http://localhost:11434/api/tags").Result.IsSuccessStatusCode; } catch { return false; } }
            if (!Calisiyor())
            {
                // Ollama: TY_OLLAMA_EXE, yoksa standart kurulum yeri, yoksa PATH
                var exe = Environment.GetEnvironmentVariable("TY_OLLAMA_EXE");
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
                {
                    var std = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Ollama", "ollama.exe");
                    exe = File.Exists(std) ? std : (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')
                        .Select(d => { try { return Path.Combine(d.Trim(), "ollama.exe"); } catch { return null; } }).FirstOrDefault(f => f != null && File.Exists(f));
                }
                if (exe == null || !File.Exists(exe)) return false;
                var psi = new System.Diagnostics.ProcessStartInfo(exe, "serve") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                var modeller = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(exe)), "modeller");
                if (Directory.Exists(modeller) && Environment.GetEnvironmentVariable("OLLAMA_MODELS") == null) psi.Environment["OLLAMA_MODELS"] = modeller;
                try { _surec = System.Diagnostics.Process.Start(psi); _surec.OutputDataReceived += (_, _) => { }; _surec.ErrorDataReceived += (_, _) => { }; _surec.BeginOutputReadLine(); _surec.BeginErrorReadLine(); }
                catch { return false; }
                // biz başlattık: işimiz bitince kapat (açık kalırsa çağıran program çıktı kanalını bekleyip takılır)
                AppDomain.CurrentDomain.ProcessExit += (_, _) => Kapat();
                for (int i = 0; i < 30 && !Calisiyor(); i++) Thread.Sleep(1000);
                if (!Calisiyor()) return false;
            }
            using var d = JsonDocument.Parse(OHttp.GetStringAsync("http://localhost:11434/api/tags").Result);
            var adlar = d.RootElement.GetProperty("models").EnumerateArray()
                .Select(m => (ad: m.GetProperty("name").GetString(), boy: m.GetProperty("size").GetInt64()))
                .Where(m => !m.ad.Contains("embed")).ToList();
            // istenen model (öntanımlı translategemma) yüklüyse o, yoksa en küçük sohbet modeli
            _model = adlar.Where(m => m.ad.StartsWith(_istenen, StringComparison.OrdinalIgnoreCase)).Select(m => m.ad).FirstOrDefault()
                     ?? adlar.OrderBy(m => m.boy).Select(m => m.ad).FirstOrDefault();
            if (_model == null) return false;
            Ad = $"Yerel model ({_model})";
            _hazir = true; return true;
        }

        bool CeviriModeli => _model.StartsWith("translategemma", StringComparison.OrdinalIgnoreCase);

        string Sor(string istem)
        {
            var istek = JsonSerializer.Serialize(new { model = _model, stream = false, think = false, options = new { temperature = 0.1 }, prompt = istem });
            using var y = OHttp.PostAsync("http://localhost:11434/api/generate", new StringContent(istek, Encoding.UTF8, "application/json")).GetAwaiter().GetResult();
            using var d = JsonDocument.Parse(y.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            return d.RootElement.GetProperty("response").GetString().Trim();
        }

        // TranslateGemma'nın model kartındaki istem biçimi
        static string GemmaIstem(string metin) =>
            "You are a professional English (en) to Turkish (tr) translator. Your goal is to accurately convey the meaning and nuances " +
            "of the original English text while adhering to Turkish grammar, vocabulary, and cultural sensitivities.\n" +
            "Produce only the Turkish translation, without any additional explanations or commentary. Please translate the following " +
            "English text into Turkish:\n\n\n" + metin;

        public override string[] Toplu(IReadOnlyList<string> p)
        {
            if (!Hazir()) return null;
            if (CeviriModeli)
            {
                // satır satır gönder; satır sayısı tutarsa tamam, değilse tek tek
                var r = Sor(GemmaIstem(string.Join("\n", p))).Replace("\r", "").Split('\n').Where(x => x.Trim().Length > 0).ToArray();
                if (r.Length == p.Count) return r.Select(x => x.Trim()).ToArray();
                return p.Select(x => { try { return Sor(GemmaIstem(x)).Trim(); } catch { return null; } }).ToArray();
            }
            // genel sohbet modeli: numaralı liste
            var sb = new StringBuilder("Translate these English video game texts to Turkish. Output format: the same number, a dot, then ONLY the Turkish translation. " +
                "Every line MUST be translated into Turkish words (do not copy the English). Keep placeholders, numbers and brand names unchanged.\n" +
                "Example:\n1. Save Game\n2. Fire\nOutput:\n1. Oyunu Kaydet\n2. Ateş\n\nNow translate:\n");
            for (int i = 0; i < p.Count; i++) sb.Append(i + 1).Append(". ").Append(p[i].Replace('\n', ' ')).Append('\n');
            var cevap = Sor(sb.ToString());
            var sonuc = new string[p.Count];
            foreach (var satir in cevap.Split('\n'))
            {
                var m = Regex.Match(satir.Trim(), @"^(\d+)[\.\)]\s*(.*)$");
                if (m.Success && int.TryParse(m.Groups[1].Value, out int n) && n >= 1 && n <= sonuc.Length && m.Groups[2].Value.Length > 0)
                {
                    var c = m.Groups[2].Value.Trim();
                    if (string.Equals(c, p[n - 1].Trim(), StringComparison.OrdinalIgnoreCase) && p[n - 1].Count(char.IsLetter) >= 3) continue;
                    sonuc[n - 1] = c;
                }
            }
            return sonuc;
        }

        public override void Kapat() { try { if (_surec != null && !_surec.HasExited) _surec.Kill(true); } catch { } _surec = null; }
    }

    /// <summary>Ayarlardaki sıraya göre kullanılabilir çevirmenleri kurar.</summary>
    public static class CevirmenListesi
    {
        public static List<Cevirmen> Kur(CeviriAyarlari a, bool yerelDahil)
        {
            var l = new List<Cevirmen>();
            foreach (var kod in a.Sira)
            {
                if (!a.Etkin(kod)) continue;
                var anahtar = a.AnahtarAl(kod); var model = a.ModelAl(kod);
                bool anahtarVar = anahtar.Length > 0;
                switch (kod.ToLowerInvariant())
                {
                    case "claude" when anahtarVar: l.Add(new ClaudeCevirmen(anahtar, model)); break;
                    case "gemini" when anahtarVar: l.Add(new GeminiCevirmen(anahtar, model)); break;
                    case "deepl" when anahtarVar: l.Add(new DeepLCevirmen(anahtar)); break;
                    case "groq" when anahtarVar: l.Add(new SohbetCevirmen("groq", "Groq", "https://api.groq.com/openai/v1/chat/completions", anahtar, model, 7)); break;
                    case "openrouter" when anahtarVar: l.Add(new SohbetCevirmen("openrouter", "OpenRouter", "https://openrouter.ai/api/v1/chat/completions", anahtar, model, 6)); break;
                    case "google": l.Add(new GoogleCevirmen()); break;
                    case "ollama" when yerelDahil: l.Add(new OllamaCevirmen(model)); break;
                }
            }
            return l;
        }
    }
}
