using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TurkceYama.Motorlar;

/// <summary>Bilgisayardaki oyunları bulur: Steam, Epic, GOG, itch, Ubisoft, EA ve kullanıcının eklediği klasörler.</summary>
public static class Oyunlar
{
    public static List<Oyun> Hepsi()
    {
        var l = new List<Oyun>();
        void Dene(Action a) { try { a(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or System.Security.SecurityException) { } }
        Dene(() => Steam(l)); Dene(() => Epic(l)); Dene(() => Gog(l)); Dene(() => Itch(l)); Dene(() => KayitDefteri(l)); Dene(() => MasaustuKisayollari(l));
        foreach (var k in Ayarlar.Simdiki.EkOyunlar) Dene(() => { if (Directory.Exists(k)) l.Add(new Oyun { Ad = AdBul(k), Kok = k, Magaza = "Klasör" }); });
        var gor = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var r = new List<Oyun>();
        foreach (var o in l)
        {
            if (!Directory.Exists(o.Kok)) continue; var h = KokBul(o); if (h == null || !gor.Add(h.Kok)) continue; r.Add(h);
        }
        return r.OrderBy(o => o.Ad, StringComparer.Create(new("tr-TR"), true)).ToList();
    }

    public static Oyun Klasorden(string yol)
    {
        yol = Path.GetFullPath(yol).TrimEnd('\\', '/'); string exe = null; if (File.Exists(yol)) { exe = yol; yol = Path.GetDirectoryName(yol); }
        foreach (var x in Hepsi()) if (string.Equals(x.Kok, yol, StringComparison.OrdinalIgnoreCase)) return x;
        var o = new Oyun { Ad = AdBul(yol), Kok = yol, Exe = exe }; return KokBul(o) ?? o;
    }

    static readonly string[] GenelAd = { "windows", "win64", "win32", "build", "bin", "game", "x64", "windowsnoeditor", "content", "release" };
    static string AdBul(string k)
    {
        var a = Path.GetFileName(k.TrimEnd('\\')); if (GenelAd.Contains(a.ToLowerInvariant()) && Path.GetDirectoryName(k) is string u) a = Path.GetFileName(u);
        return Regex.Replace(a, @"[._](?=\D)|[-_ ]?v?\d+(?:\.\d+)+.*$", " ").Trim();
    }

    /// <summary>Motorun tanındığı klasörü bulur: oyun bazen bir ya da iki alt klasördedir.</summary>
    static Oyun KokBul(Oyun o)
    {
        if ((o.Motor = Motor.Bul(o)) != null) return o;
        foreach (var d in Alt(o.Kok).Concat(Alt(o.Kok).SelectMany(Alt)).Take(60))
        {
            var y = new Oyun { Ad = o.Ad, Kok = d, Magaza = o.Magaza, Kimlik = o.Kimlik }; if ((y.Motor = Motor.Bul(y)) != null) return y;
        }
        o.Motor = Motor.Bul(o, true); return o.Motor != null || o.Exeler.Count > 0 || Alt(o.Kok).Any() ? o : null;           // boş artık klasörler listelenmez
    }
    /// <summary>Mağazasız oyunlar: masaüstündeki kısayolların gösterdiği, oyun motoru tanınan klasörler. Tarayıcı tabanlı programlar (Discord gibi) oyun sayılmaz.</summary>
    static void MasaustuKisayollari(List<Oyun> l)
    {
        foreach (var (hedef, _, yol) in Kisayol.Hepsi())
        {
            if (!hedef.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(hedef)) continue; var k = Path.GetDirectoryName(hedef); if (l.Any(o => k.StartsWith(o.Kok, StringComparison.OrdinalIgnoreCase)) || k.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) continue;
            var o = new Oyun { Ad = Path.GetFileNameWithoutExtension(yol), Kok = k, Exe = hedef }; var m = Motor.Bul(o); if (m is null or GenelMotor or Web.WebMotor || m.Tani(o) < 60) continue; l.Add(new Oyun { Ad = AdBul(k), Kok = k, Exe = hedef, Magaza = "Klasör" });
        }
    }
    static string[] Alt(string k) { try { return Directory.GetDirectories(k).Where(d => Path.GetFileName(d) is not (Yedek.KlasorAdi or "_CommonRedist" or "Redist" or "BepInEx" or "dotnet")).ToArray(); } catch { return Array.Empty<string>(); } }

    static string Vdf(string s, string ad) { var m = Regex.Match(s, "\"" + ad + "\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.IgnoreCase); return m.Success ? m.Groups[1].Value.Replace("\\\\", "\\") : null; }
    static void Steam(List<Oyun> l)
    {
        var s = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string; if (s == null) return;
        var kut = new List<string> { Path.GetFullPath(s) }; var v = Path.Combine(s, "steamapps", "libraryfolders.vdf");
        if (File.Exists(v)) foreach (Match m in Regex.Matches(File.ReadAllText(v), "\"path\"\\s+\"([^\"]+)\"")) kut.Add(Path.GetFullPath(m.Groups[1].Value.Replace("\\\\", "\\")));
        foreach (var k in kut.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var u = Path.Combine(k, "steamapps"); if (!Directory.Exists(u)) continue;
            foreach (var f in Directory.GetFiles(u, "appmanifest_*.acf"))
            {
                var t = File.ReadAllText(f); var ad = Vdf(t, "name"); var kl = Vdf(t, "installdir"); var id = Vdf(t, "appid");
                if (kl == null || ad == null || id == "228980" || ad.StartsWith("Steam Linux Runtime") || ad.StartsWith("Proton ")) continue;
                l.Add(new Oyun { Ad = ad, Kok = Path.Combine(u, "common", kl), Magaza = "Steam", Kimlik = id });
            }
        }
    }
    static void Epic(List<Oyun> l)
    {
        var k = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests"); if (!Directory.Exists(k)) return;
        foreach (var f in Directory.GetFiles(k, "*.item"))
        {
            using var d = JsonDocument.Parse(File.ReadAllText(f)); var r = d.RootElement; string S(string a) => r.TryGetProperty(a, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
            if (S("InstallLocation") is string y) l.Add(new Oyun { Ad = S("DisplayName") ?? Path.GetFileName(y), Kok = Path.GetFullPath(y), Magaza = "Epic", Kimlik = S("AppName"), Exe = S("LaunchExecutable") is string e && e.EndsWith(".exe") ? Path.Combine(y, e.Replace('/', '\\')) : null });
        }
    }
    static void Gog(List<Oyun> l)
    {
        using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games"); if (k == null) return;
        foreach (var a in k.GetSubKeyNames()) { using var g = k.OpenSubKey(a); if (g?.GetValue("path") is string y) l.Add(new Oyun { Ad = g.GetValue("gameName") as string ?? Path.GetFileName(y), Kok = y, Magaza = "GOG", Kimlik = a, Exe = g.GetValue("exe") as string }); }
    }
    static void Itch(List<Oyun> l)
    {
        var k = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "itch", "apps"); if (!Directory.Exists(k)) return;
        foreach (var d in Directory.GetDirectories(k)) l.Add(new Oyun { Ad = AdBul(d).Replace('-', ' '), Kok = d, Magaza = "itch.io" });
    }
    static void KayitDefteri(List<Oyun> l)
    {
        using (var u = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs"))
            if (u != null) foreach (var a in u.GetSubKeyNames()) { using var g = u.OpenSubKey(a); if (g?.GetValue("InstallDir") is string y) l.Add(new Oyun { Ad = Path.GetFileName(y.TrimEnd('/', '\\')), Kok = Path.GetFullPath(y), Magaza = "Ubisoft", Kimlik = a }); }
        using (var u = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\EA Games"))
            if (u != null) foreach (var a in u.GetSubKeyNames()) { using var g = u.OpenSubKey(a); if ((g?.GetValue("Install Dir") ?? g?.GetValue("InstallDir")) is string y) l.Add(new Oyun { Ad = a, Kok = Path.GetFullPath(y), Magaza = "EA" }); }
    }
}
