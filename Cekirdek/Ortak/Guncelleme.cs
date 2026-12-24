using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace TurkceYama;

/// <summary>Programın kendi güncellemesi: GitHub'daki son sürüme günde bir bakılır, kullanıcı isterse indirilip kurulur. Çeviriler ve ayarlar başka klasörde durduğu için etkilenmez.</summary>
public static class Guncelleme
{
    const string Depo = "navicationa-bl/turkce-yama"; public sealed record Surum(Version No, string Adres, string Ozet, long Boy, string Notlar);
    public static Version Simdiki => typeof(Guncelleme).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(2, 0, 0); static string Iz => Path.Combine(Yollar.Ayar, "guncelleme.txt");
    static HttpClient Istemci() { var c = new HttpClient { Timeout = TimeSpan.FromMinutes(20) }; c.DefaultRequestHeaders.UserAgent.ParseAdd("TurkceYama"); return c; }

    /// <summary>Yeni sürüm varsa bilgisi. Günde en çok bir kez sorar; internet yoksa ses çıkarmaz.</summary>
    public static async Task<Surum> Bak(bool zorla, CancellationToken iptal)
    {
        try
        {
            if (!zorla && File.Exists(Iz) && DateTime.UtcNow - File.GetLastWriteTimeUtc(Iz) < TimeSpan.FromHours(20)) return null; using var c = Istemci(); c.Timeout = TimeSpan.FromSeconds(15); using var d = JsonDocument.Parse(await c.GetStringAsync($"https://api.github.com/repos/{Depo}/releases/latest", iptal)); File.WriteAllText(Iz, DateTime.UtcNow.ToString("o")); var r = d.RootElement; if (!Version.TryParse(r.GetProperty("tag_name").GetString()?.TrimStart('v'), out var no) || no <= Simdiki) return null;
            foreach (var a in r.GetProperty("assets").EnumerateArray()) { var ad = a.GetProperty("name").GetString(); if (ad != null && ad.StartsWith("TurkceYama-") && ad.EndsWith(".zip")) return new(no, a.GetProperty("browser_download_url").GetString(), a.TryGetProperty("digest", out var g) ? g.GetString() : null, a.GetProperty("size").GetInt64(), r.TryGetProperty("body", out var b) ? b.GetString() : ""); }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or KeyNotFoundException or IOException or UnauthorizedAccessException or OperationCanceledException) { } return null;
    }
    /// <summary>İndirir, özetini doğrular ve açar; yeni programın yolunu döndürür.</summary>
    public static async Task<string> Indir(Surum s, Action<double> ilerle, CancellationToken iptal)
    {
        var k = Path.Combine(Yollar.Gecici, "guncelleme_" + s.No); if (Directory.Exists(k)) Directory.Delete(k, true); Directory.CreateDirectory(k); var zip = Path.Combine(k, "paket.zip"); using (var c = Istemci()) using (var y = await c.GetAsync(s.Adres, HttpCompletionOption.ResponseHeadersRead, iptal)) { y.EnsureSuccessStatusCode(); long top = y.Content.Headers.ContentLength ?? s.Boy, n = 0; await using var g = await y.Content.ReadAsStreamAsync(iptal); await using var f = File.Create(zip); var t = new byte[1 << 17]; for (int o; (o = await g.ReadAsync(t, iptal)) > 0;) { await f.WriteAsync(t.AsMemory(0, o), iptal); n += o; ilerle?.Invoke(top > 0 ? n / (double)top : 0); } }
        if (s.Ozet?.StartsWith("sha256:") == true) { await using var f = File.OpenRead(zip); if (!Convert.ToHexString(await SHA256.HashDataAsync(f, iptal)).Equals(s.Ozet[7..], StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("İndirilen güncelleme bozuk; yeniden dene."); }
        var ac = Path.Combine(k, "program"); ZipFile.ExtractToDirectory(zip, ac); File.Delete(zip); return Directory.EnumerateFiles(ac, "TurkceYama.exe", SearchOption.AllDirectories).FirstOrDefault() ?? throw new InvalidDataException("Güncelleme paketinde program bulunamadı.");
    }
    /// <summary>Yeni sürüm, bu program kapanınca kendini onun klasörüne kopyalayıp yeniden başlatır.</summary>
    public static void Baslat(string yeniExe) { var b = new ProcessStartInfo(yeniExe) { UseShellExecute = false }; foreach (var a in new[] { "guncelle", AppContext.BaseDirectory.TrimEnd('\\'), Environment.ProcessId.ToString() }) b.ArgumentList.Add(a); Process.Start(b)?.Dispose(); }
    /// <summary>Güncellemenin ikinci yarısı; yeni sürümün içinde çalışır. Olmazsa nedenini döndürür: eski program olduğu gibi duruyordur.</summary>
    public static string Uygula(string hedef, int pid)
    {
        try { using var p = Process.GetProcessById(pid); p.WaitForExit(30_000); } catch (ArgumentException) { }
        try { YerineKoy(AppContext.BaseDirectory, hedef); return null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
    }
    public static void Ac(string hedef) => Process.Start(new ProcessStartInfo(Path.Combine(hedef, "TurkceYama.exe")) { UseShellExecute = false, WorkingDirectory = hedef })?.Dispose();

    /// <summary>
    /// Klasördeki programı yenisiyle değiştirir. Önce değişen bütün dosyalar yan adla yazılır, sonra tek tek yer değiştirir; biri bile olmazsa hepsi geri alınır,
    /// yani yarı eski yarı yeni bir program kalmaz. Kullanımdaki programın üstüne yazılamaz ama adı değiştirilebilir: arkada açık kalmış bir pencere engel olmaz.
    /// </summary>
    internal static void YerineKoy(string kaynak, string hedef)
    {
        const string Y = ".ty_yeni", E = ".ty_eski"; static void Sil(string f) { try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } } foreach (var u in new[] { Y, E }) foreach (var f in Directory.EnumerateFiles(hedef, "*" + u, SearchOption.AllDirectories)) Sil(f);
        var l = new List<string>(); int n = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(kaynak, "*", SearchOption.AllDirectories)) { var h = Path.Combine(hedef, Path.GetRelativePath(kaynak, f)); if (Ayni(f, h)) continue; Directory.CreateDirectory(Path.GetDirectoryName(h)); l.Add(h); File.Copy(f, h + Y, true); }
            for (; n < l.Count; n++) { if (File.Exists(l[n])) File.Move(l[n], l[n] + E, true); File.Move(l[n] + Y, l[n]); }
        }
        catch { for (int i = Math.Min(n, l.Count - 1); i >= 0; i--) if (File.Exists(l[i] + E)) File.Move(l[i] + E, l[i], true); else if (i < n) Sil(l[i]); foreach (var h in l) Sil(h + Y); throw; }
        foreach (var h in l) Sil(h + E);
    }
    static bool Ayni(string a, string b)
    {
        if (!File.Exists(b) || new FileInfo(a).Length != new FileInfo(b).Length) return false; using var x = File.OpenRead(a); using var y = new FileStream(b, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var p = new byte[1 << 17]; var q = new byte[1 << 17];
        for (int o; (o = x.ReadAtLeast(p, p.Length, false)) > 0;) if (y.ReadAtLeast(q, q.Length, false) != o || !p.AsSpan(0, o).SequenceEqual(q.AsSpan(0, o))) return false; return true;
    }
}
