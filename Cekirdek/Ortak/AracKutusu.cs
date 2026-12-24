using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace TurkceYama;

/// <summary>
/// Dış açık kaynak araçlar ve modeller programla gelmez; ilk gerektiğinde resmî yayın sayfalarından indirilir.
/// İndirme kaldığı yerden sürer; dosya, programın sınandığı dosyanın aynısı değilse (SHA-256) kullanılmaz.
/// </summary>
public static class AracKutusu
{
    static readonly HttpClient H = new() { Timeout = Timeout.InfiniteTimeSpan };
    static readonly Dictionary<string, SemaphoreSlim> Kilitler = new();

    sealed record Tanim(string Klasor, string Dosya, string Url, string Aciklama, string Ozet); internal static IEnumerable<string> Adlar => Araclar.Keys;
    static readonly Dictionary<string, Tanim> Araclar = new()
    {
        ["llama"] = new("llama", "llama-server.exe", "https://github.com/ggml-org/llama.cpp/releases/download/b13648/llama-b13648-bin-win-cpu-x64.zip", "llama.cpp (MIT): yerel çeviri modelini çalıştırır", "7edfeb5d798100fd4ef02e4f739df2473acb46821c09a72fcd8cc6e798ba2884"),
        ["repak"] = new("repak", "repak.exe", "https://github.com/trumank/repak/releases/download/v0.2.3/repak_cli-x86_64-pc-windows-msvc.zip", "repak (MIT/Apache): Unreal .pak", "6720d602144d75df477a99d5bedb6ea780997546afc335901d4937cafeaa73fa"),
        ["retoc"] = new("retoc", "retoc.exe", "https://github.com/trumank/retoc/releases/download/v0.1.5/retoc_cli-x86_64-pc-windows-msvc.zip", "retoc (MIT): Unreal IoStore", "cc036b06ad3bdcf7003690b00d82719980c374e48a95bf0654f9959148d263aa"),
        ["unity-siniflar"] = new("", "unity_siniflar.tpk", "https://raw.githubusercontent.com/nesrak1/UABEA/5adb448deeefa1b88881f1fa44243009b352db3a/ReleaseFiles/classdata.tpk", "Unity sınıf veritabanı (UABEA, MIT)", "129e1f80f930415db6779fe6089afa75280cb51462bcee812beab6cd81a764c6"),
        ["migan"] = new("gorsel", "migan_pipeline_v2.onnx", "https://huggingface.co/andraniksargsyan/migan/resolve/406830d0fa60666da0071c342ad2fbc8f30c5c64/migan_pipeline_v2.onnx?download=true", "MI-GAN (MIT): resimlerden yazı silme modeli", "6f1f3530a1a2324b19752018ce756088b07973cda8d7d890034ace5c8a48c40b"),
    };

    static SemaphoreSlim Kilit(string ad) { lock (Kilitler) return Kilitler.TryGetValue(ad, out var k) ? k : Kilitler[ad] = new(1); }

    public static bool Var(string ad) { var t = Araclar[ad]; return File.Exists(Path.Combine(Yollar.Araclar, t.Klasor, t.Dosya)); }

    /// <summary>Aracın yolunu verir; yoksa indirip kurar.</summary>
    public static async Task<string> Hazirla(string ad, Gunluk g, CancellationToken iptal)
    {
        var t = Araclar[ad]; var klasor = Path.Combine(Yollar.Araclar, t.Klasor); var hedef = Path.Combine(klasor, t.Dosya);
        if (File.Exists(hedef)) return hedef;
        var k = Kilit(ad); await k.WaitAsync(iptal);
        try
        {
            if (File.Exists(hedef)) return hedef;
            Directory.CreateDirectory(klasor);
            if (!t.Url.Split('?')[0].EndsWith(".zip")) { var ham = hedef + ".denetim"; await Indir(t.Url, ham, 0, t.Aciklama, g, iptal); Dogrula(ham, t.Ozet); File.Move(ham, hedef, true); return hedef; }
            var zip = Path.Combine(Yollar.Gecici, ad + ".zip"); await Indir(t.Url, zip, 0, t.Aciklama, g, iptal); Dogrula(zip, t.Ozet);
            // önce ayrı klasöre açılır; yarım kalan açılış aracı "kurulu" gibi göstermez
            var ara = Path.Combine(Yollar.Gecici, ad + "_ac"); if (Directory.Exists(ara)) Directory.Delete(ara, true);
            ZipFile.ExtractToDirectory(zip, ara); File.Delete(zip);
            var bulunan = Directory.GetFiles(ara, t.Dosya, SearchOption.AllDirectories).FirstOrDefault() ?? throw new Exception($"{t.Dosya} arşivde yok");
            var kok = Path.GetDirectoryName(bulunan);
            foreach (var f in Directory.GetFiles(kok, "*", SearchOption.AllDirectories).OrderBy(f => f == bulunan))      // ana dosya en son
            {
                var h = Path.Combine(klasor, Path.GetRelativePath(kok, f)); Directory.CreateDirectory(Path.GetDirectoryName(h)); File.Move(f, h, true);
            }
            Directory.Delete(ara, true);
            return hedef;
        }
        finally { k.Release(); }
    }
    static void Dogrula(string yol, string ozet) { string v; using (var f = File.OpenRead(yol)) v = Convert.ToHexStringLower(SHA256.HashData(f)); if (v == ozet) return; File.Delete(yol); throw new InvalidOperationException("İndirilen araç beklenen dosya değil, kullanılmadı: " + Path.GetFileName(yol).Replace(".denetim", "")); }
    public static string HazirlaBekle(string ad, Gunluk g = null, CancellationToken iptal = default) => Hazirla(ad, g, iptal).GetAwaiter().GetResult();

    /// <summary>Dosyayı indirir; kesilirse kaldığı yerden sürer.</summary>
    public static async Task Indir(string url, string hedef, long boy, string aciklama, Gunluk g, CancellationToken iptal)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(hedef));
        var ara = hedef + ".indiriliyor"; g?.Yaz(aciklama + "…");
        for (int deneme = 0; ; deneme++)
        {
            try
            {
                long var = File.Exists(ara) ? new FileInfo(ara).Length : 0;
                using var i = new HttpRequestMessage(HttpMethod.Get, url); i.Headers.UserAgent.ParseAdd("TurkceYama/2");
                if (var > 0) i.Headers.Range = new RangeHeaderValue(var, null);
                using var y = await H.SendAsync(i, HttpCompletionOption.ResponseHeadersRead, iptal);
                if (var > 0 && y.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable) { File.Delete(ara); continue; }
                y.EnsureSuccessStatusCode();
                bool surer = y.StatusCode == System.Net.HttpStatusCode.PartialContent; if (!surer) var = 0;
                long top = y.Content.Headers.ContentLength is long l ? l + var : boy;
                if (Yollar.BosYer(hedef) < top - var + (200L << 20)) throw new IOException($"Diskte yer yok: {top >> 20} MB gerekiyor ({Path.GetPathRoot(hedef)})");
                using (var f = new FileStream(ara, surer ? FileMode.Append : FileMode.Create))
                using (var a = await y.Content.ReadAsStreamAsync(iptal))
                {
                    var t = new byte[1 << 17]; long n = var; var son = DateTime.UtcNow;
                    for (int r; (r = await Oku(a, t, iptal)) > 0;)
                    {
                        await f.WriteAsync(t.AsMemory(0, r), iptal); n += r;
                        if (top > 0 && DateTime.UtcNow - son > TimeSpan.FromMilliseconds(400)) { son = DateTime.UtcNow; g?.Ilerle("İndiriliyor", n / (double)top); }
                    }
                    if (top > 0 && n != top) throw new IOException("indirme yarıda kesildi");
                }
                File.Move(ara, hedef, true); return;
            }
            catch (Exception e) when (deneme < 6 && !iptal.IsCancellationRequested && e is HttpRequestException or IOException or TimeoutException && !e.Message.StartsWith("Diskte")) { await Task.Delay(1500 * (deneme + 1), iptal); }
        }
    }
    /// <summary>60 saniye veri gelmezse bağlantı kopmuş sayılır.</summary>
    static async Task<int> Oku(Stream s, byte[] t, CancellationToken iptal)
    {
        using var c = CancellationTokenSource.CreateLinkedTokenSource(iptal); c.CancelAfter(TimeSpan.FromSeconds(60));
        try { return await s.ReadAsync(t, c.Token); } catch (OperationCanceledException) when (!iptal.IsCancellationRequested) { throw new TimeoutException("sunucudan veri gelmiyor"); }
    }
}
