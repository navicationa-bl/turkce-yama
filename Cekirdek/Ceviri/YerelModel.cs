using System.Diagnostics;
using System.Net.Sockets;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TurkceYama.Ceviri;

/// <summary>
/// Bu bilgisayarda çalışan çeviri modeli (Tencent Hy-MT3, Apache 2.0; llama.cpp ile). İnternet, anahtar ve kota gerekmez:
/// diğer kaynakların kotası bitse de oyun hiçbir zaman yarım kalmaz. Hy-MT3 oyun yerelleştirme verisiyle eğitilmiştir;
/// oyun bilgisi, terim sözlüğü ve etiket koruma yönergelerini kendi eğitildiği biçimde alır.
/// </summary>
public sealed class YerelModel : Saglayici
{
    public sealed record Boy(string Kod, string Ad, string Dosya, string Depo, long Bayt, double BellekGb, int Kalite);
    public static readonly Boy[] Boylar =
    {
        new("1.8b", "Hy-MT3 1.8B (her bilgisayar)", "Hy-MT3-1.8B-Q4_K_M.gguf", "tencent/Hy-MT3-1.8B-GGUF", 1_348_432_160, 2.0, 62),
        new("7b", "Hy-MT3 7B (16 GB bellek)", "Hy-MT3-7B-Q4_K_M.gguf", "tencent/Hy-MT3-7B-GGUF", 5_145_000_000, 6.5, 74),
    };

    readonly Boy _boy; Process _surec; int _port; readonly SemaphoreSlim _kilit = new(1); readonly Gunluk _g;
    static readonly HttpClient H = new() { Timeout = TimeSpan.FromMinutes(10) };

    public YerelModel(Boy boy, Gunluk g)
    {
        _boy = boy; _g = g; Kod = "yerel"; Ad = $"Yerel model ({boy.Ad.Split('(')[0].Trim()})"; Kalite = boy.Kalite; Yerel = true;
        YiginMetin = 12; YiginHarf = 900; Kosut = 2;
    }
    public override bool Sohbet => false;

    static string Klasor => Path.Combine(Yollar.Araclar, "yerel_model");
    public static string ModelYolu(Boy b) => Path.Combine(Klasor, b.Dosya);
    public static bool Hazir(Boy b) => File.Exists(ModelYolu(b));

    /// <summary>Bilgisayarın belleğine uygun en iyi model.</summary>
    public static Boy Oner()
    {
        double top = ToplamBellek() / (double)(1 << 30);
        return top >= 15 ? Boylar[1] : Boylar[0];
    }

    [StructLayout(LayoutKind.Sequential)] struct Bellek { public uint Boy, Yuk; public ulong Top, Bos, TopSayfa, BosSayfa, TopSanal, BosSanal, Ek; }
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Bellek b);
    static Bellek BellekDurumu() { var b = new Bellek { Boy = (uint)Marshal.SizeOf<Bellek>() }; GlobalMemoryStatusEx(ref b); return b; }
    static ulong ToplamBellek() => BellekDurumu().Top;
    public static double BosBellekGb() => BellekDurumu().Bos / (double)(1 << 30);

    /// <summary>Modeli indirir (kaldığı yerden sürer) ve programını hazırlar.</summary>
    public static async Task Hazirla(Boy b, Gunluk g, CancellationToken iptal)
    {
        await AracKutusu.Hazirla("llama", g, iptal);
        if (!Hazir(b)) await AracKutusu.Indir($"https://huggingface.co/{b.Depo}/resolve/main/{b.Dosya}?download=true", ModelYolu(b), b.Bayt, "Yerel çeviri modeli indiriliyor", g, iptal);
    }

    async Task Baslat(CancellationToken iptal)
    {
        await _kilit.WaitAsync(iptal);
        try
        {
            if (_surec is { HasExited: false }) return;
            if (!Hazir(_boy)) throw new KotaHatasi("yerel model indirilmemiş", TimeSpan.FromHours(1), true);
            // Bellek yetmiyorsa bilgisayarı kilitlemek yerine sırayı diğer kaynaklara bırak
            if (BosBellekGb() < _boy.BellekGb * 0.55) throw new KotaHatasi($"boş bellek az ({BosBellekGb():0.0} GB); yerel model en az {_boy.BellekGb * 0.55:0.0} GB ister", TimeSpan.FromMinutes(3));
            _port = BosPort();
            int cekirdek = Math.Max(2, Environment.ProcessorCount / 2);
            var psi = new ProcessStartInfo(await AracKutusu.Hazirla("llama", _g, iptal)) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var a in new[] { "-m", ModelYolu(_boy), "--host", "127.0.0.1", "--port", _port.ToString(), "-c", "8192", "-np", Kosut.ToString(), "-t", cekirdek.ToString(), "--no-webui", "--jinja" }) psi.ArgumentList.Add(a);
            _surec = Process.Start(psi); AltSurecler.Bagla(_surec);
            try { _surec.PriorityClass = ProcessPriorityClass.BelowNormal; } catch { }      // kullanıcı bilgisayarı kullanmayı sürdürebilsin
            string son = ""; _surec.ErrorDataReceived += (_, e) => { if (e.Data != null) son = e.Data; }; _surec.OutputDataReceived += (_, _) => { }; _surec.BeginErrorReadLine(); _surec.BeginOutputReadLine();
            for (int i = 0; i < 240; i++)
            {
                if (_surec.HasExited) throw new KotaHatasi("yerel model açılamadı: " + (_surec.ExitCode == unchecked((int)0xC0000135) ? "Microsoft Visual C++ çalışma zamanı kurulu değil" : Kisalt(son)), TimeSpan.FromMinutes(30));
                try { using var y = await H.GetAsync($"http://127.0.0.1:{_port}/health", iptal); if (y.IsSuccessStatusCode) return; } catch (HttpRequestException) { }
                await Task.Delay(500, iptal);
            }
            Kapat(); throw new KotaHatasi("yerel model zamanında açılmadı", TimeSpan.FromMinutes(30));
        }
        finally { _kilit.Release(); }
    }

    static int BosPort() { using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp); s.Bind(new IPEndPoint(IPAddress.Loopback, 0)); return ((IPEndPoint)s.LocalEndPoint).Port; }

    async Task<string> Uret(string istem, int azamiJeton, CancellationToken iptal)
    {
        var g = new JsonObject
        {
            ["messages"] = new JsonArray(new JsonObject { ["role"] = "user", ["content"] = istem }),
            ["temperature"] = 0.3, ["top_p"] = 0.6, ["top_k"] = 20, ["repeat_penalty"] = 1.05, ["max_tokens"] = azamiJeton, ["cache_prompt"] = true,
        };
        using var y = await H.PostAsync($"http://127.0.0.1:{_port}/v1/chat/completions", new StringContent(g.ToJsonString(), System.Text.Encoding.UTF8, "application/json"), iptal);
        var s = await y.Content.ReadAsStringAsync(iptal);
        if (!y.IsSuccessStatusCode) throw new HttpRequestException(Kisalt(s));
        using var d = JsonDocument.Parse(s);
        return d.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()?.Trim();
    }

    public override async Task<string[]> Cevir(IReadOnlyList<string> l, string baglam, CancellationToken iptal)
    {
        await Baslat(iptal);
        var r = new string[l.Count];
        // Kısa metinler tek JSON'da birlikte gider: hem hızlı hem birbirlerine bağlam olurlar
        if (l.Count > 1)
        {
            var o = new JsonObject(); for (int i = 0; i < l.Count; i++) o[(i + 1).ToString()] = l[i];
            var girdi = o.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            var c = await Uret($"{Arkaplan(baglam)}### Task\nTranslate the user-facing text within the following JSON data into Turkish.\n\n### Strict Rules\n1. **Structure Preservation:** You MUST preserve the original JSON data structure, nesting, hierarchy, and indentation exactly as they are.\n2. **Selective Translation:** Translate ONLY the values.\n3. **No Modification:** Strictly DO NOT translate or change any tags, keys or variable placeholders (such as <1>, {{0}}, %s, ⟪1⟫).\n\n### Data Input\n{girdi}", girdi.Length + 200, iptal);
            var m = Regex.Match(c ?? "", @"\{[\s\S]*\}");
            if (m.Success)
                try { if (JsonNode.Parse(m.Value) is JsonObject j) for (int i = 0; i < l.Count; i++) if (j[(i + 1).ToString()] is JsonValue v && v.TryGetValue<string>(out var s)) r[i] = s; } catch (JsonException) { }
        }
        for (int i = 0; i < l.Count; i++) r[i] ??= await Tek(l[i], baglam, iptal);
        return r;
    }

    Task<string> Tek(string s, string baglam, CancellationToken iptal) => Uret(string.IsNullOrEmpty(baglam)
        ? $"Translate the following text into Turkish. Note that you should only output the translated result without any additional explanation:\n\n{s}"
        : $"{Arkaplan(baglam)}Please translate the following text into Turkish, taking the provided background information into consideration. Only output the translated result without any additional explanation.\n\n[Source Text]\n{s}", s.Length + 120, iptal);
    static string Arkaplan(string b) => string.IsNullOrWhiteSpace(b) ? "" : $"[Background Information]\n{b.Trim()}\n\n";

    public override void Kapat() { try { if (_surec is { HasExited: false }) _surec.Kill(true); } catch { } _surec = null; }
}

/// <summary>Başlattığımız yardımcı programlar, biz kapanınca (çöksek bile) kapansın diye Windows iş nesnesine bağlanır.</summary>
public static class AltSurecler
{
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string ad);
    [DllImport("kernel32")] static extern bool SetInformationJobObject(IntPtr i, int tur, ref Sinir b, int boy);
    [DllImport("kernel32")] static extern bool AssignProcessToJobObject(IntPtr i, IntPtr s);
    [StructLayout(LayoutKind.Sequential)]
    struct Sinir
    {
        public long SurecZaman, IsZaman; public uint Bayrak; public UIntPtr EnAz, EnCok; public uint Etkin; public UIntPtr Yakinlik; public uint Oncelik, Plan;
        public ulong O1, O2, O3, B1, B2, B3; public UIntPtr SurecBellek, IsBellek, TepeSurec, TepeIs;
    }
    static readonly IntPtr Is = Kur();
    static IntPtr Kur()
    {
        var i = CreateJobObject(IntPtr.Zero, null); var s = new Sinir { Bayrak = 0x2000 /* KILL_ON_JOB_CLOSE */ };
        SetInformationJobObject(i, 9, ref s, Marshal.SizeOf<Sinir>()); return i;
    }
    public static void Bagla(Process p) { try { AssignProcessToJobObject(Is, p.Handle); } catch { } }
}
