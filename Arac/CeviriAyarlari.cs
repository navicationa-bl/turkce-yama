using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TurkceYamaArac
{
    /// <summary>
    /// Çeviri kaynakları ayarları: %APPDATA%\TurkceYama\ceviri_kaynaklari.json
    /// API anahtarları Windows DPAPI ile (yalnız bu kullanıcı, bu bilgisayar) şifreli saklanır.
    /// Ortam değişkenleri dosyadakini ezer: ANTHROPIC_API_KEY, GEMINI_API_KEY, DEEPL_API_KEY, GROQ_API_KEY, OPENROUTER_API_KEY.
    /// Kurucu (arayüz) ve TurkceYamaArac (komut satırı) bu dosyayı paylaşır.
    /// </summary>
    public sealed class CeviriAyarlari
    {
        public sealed class Kaynak
        {
            public bool Etkin { get; set; } = true;
            public string Anahtar { get; set; } = "";   // DPAPI + base64
            public string Model { get; set; } = "";
        }

        /// <summary>Kaynakların deneme sırası (önce gelen önce denenir).</summary>
        public List<string> Sira { get; set; } = new(VarsayilanSira);
        public Dictionary<string, Kaynak> Kaynaklar { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public static readonly string[] VarsayilanSira = { "claude", "gemini", "deepl", "groq", "openrouter", "google", "ollama" };

        /// <summary>Kaynak bilgileri: görünen ad, anahtar gerekli mi, ortam değişkeni, varsayılan model, anahtar alma adresi.</summary>
        public static readonly Dictionary<string, (string Ad, bool AnahtarGerekli, string Ortam, string Model, string Adres, string Not)> Bilgi =
            new(StringComparer.OrdinalIgnoreCase)
            {
                ["claude"] = ("Claude (Anthropic)", true, "ANTHROPIC_API_KEY", "claude-opus-5-5", "https://platform.claude.com/settings/keys",
                    "En yüksek kalite (EN→TR karşılaştırmalarında birinci). Ücretli; kullandıkça ödenir."),
                ["gemini"] = ("Google Gemini", true, "GEMINI_API_KEY", "gemini-flash-latest", "https://aistudio.google.com/apikey",
                    "Çok iyi kalite, ücretsiz katman var (sınırlar AI Studio'da görünür)."),
                ["deepl"] = ("DeepL", true, "DEEPL_API_KEY", "", "https://www.deepl.com/pro-api",
                    "Ücretsiz plan: ayda 500.000 karakter. Klasik çeviriden daha doğal."),
                ["groq"] = ("Groq (Llama 3.3 70B, açık model)", true, "GROQ_API_KEY", "llama-3.3-70b-versatile", "https://console.groq.com/keys",
                    "Ücretsiz katman: günde ~1000 istek, çok hızlı."),
                ["openrouter"] = ("OpenRouter (ücretsiz açık modeller)", true, "OPENROUTER_API_KEY", "google/gemma-4-31b-it:free", "https://openrouter.ai/keys",
                    "':free' modeller günde 50 istek. Öntanımlı: Gemma 4 31B (Türkçede en iyi açık model). Ücretsiz modeller zamanla değişir; " +
                    "kalkarsa openrouter.ai/models?q=free listesinden başka ':free' model adı yaz (ya da 'openrouter/free')."),
                ["google"] = ("Google Çeviri (anahtarsız)", false, "", "", "",
                    "Anahtar gerekmez; yoğun kullanımda geçici olarak engeller."),
                ["ollama"] = ("Yerel model (Ollama, çevrimdışı)", false, "", "translategemma", "https://ollama.com/library/translategemma",
                    "İnternetsiz çalışır. Google'ın açık çeviri modeli TranslateGemma önerilir; CPU'da yavaştır."),
            };

        public static string Yol => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TurkceYama", "ceviri_kaynaklari.json");

        public static CeviriAyarlari Yukle()
        {
            CeviriAyarlari a = null;
            try { if (File.Exists(Yol)) a = JsonSerializer.Deserialize<CeviriAyarlari>(File.ReadAllText(Yol)); } catch { }
            a ??= new CeviriAyarlari();
            foreach (var k in VarsayilanSira) { if (!a.Kaynaklar.ContainsKey(k)) a.Kaynaklar[k] = new Kaynak(); if (!a.Sira.Contains(k, StringComparer.OrdinalIgnoreCase)) a.Sira.Add(k); }
            a.Sira = a.Sira.Where(s => Bilgi.ContainsKey(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return a;
        }

        public void Kaydet()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Yol));
            File.WriteAllText(Yol, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }

        public string AnahtarAl(string kaynak)
        {
            if (Bilgi.TryGetValue(kaynak, out var b) && b.Ortam.Length > 0)
            {
                var o = Environment.GetEnvironmentVariable(b.Ortam);
                if (!string.IsNullOrWhiteSpace(o)) return o.Trim();
            }
            if (!Kaynaklar.TryGetValue(kaynak, out var k) || string.IsNullOrEmpty(k.Anahtar)) return "";
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(k.Anahtar), null, DataProtectionScope.CurrentUser)); }
            catch { return ""; }
        }

        public void AnahtarYaz(string kaynak, string anahtar)
        {
            if (!Kaynaklar.TryGetValue(kaynak, out var k)) Kaynaklar[kaynak] = k = new Kaynak();
            k.Anahtar = string.IsNullOrWhiteSpace(anahtar) ? "" :
                Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(anahtar.Trim()), null, DataProtectionScope.CurrentUser));
        }

        public string ModelAl(string kaynak) =>
            Kaynaklar.TryGetValue(kaynak, out var k) && !string.IsNullOrWhiteSpace(k.Model) ? k.Model.Trim() : Bilgi[kaynak].Model;

        public bool Etkin(string kaynak) => !Kaynaklar.TryGetValue(kaynak, out var k) || k.Etkin;
    }
}
