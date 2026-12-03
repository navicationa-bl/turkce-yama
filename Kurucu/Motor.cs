using System.Text;
using Microsoft.Win32;

namespace Kurucu
{
    /// <summary>Paket (Oyunlar\&lt;ad&gt;\oyun.ini) ve oyunun bulunduğu yer.</summary>
    public sealed class Paket
    {
        public string Klasor, Ad, Motor, Exe, Konum;
        /// <summary>Steam'de bulunan, henüz paketi olmayan oyun ("Türkçe yap" paketini oluşturur).</summary>
        public bool Sanal;
        public Dictionary<string, Dictionary<string, string>> Ini;

        public static Paket Oku(string klasor)
        {
            var ini = IniOku(Path.Combine(klasor, "oyun.ini"));
            var o = ini.GetValueOrDefault("Oyun") ?? new();
            return new Paket
            {
                Klasor = klasor, Ini = ini,
                Ad = o.GetValueOrDefault("Ad") ?? Path.GetFileName(klasor),
                Motor = o.GetValueOrDefault("Motor") ?? "?",
                Exe = o.GetValueOrDefault("Exe"),
                Konum = o.GetValueOrDefault("Konum"),
            };
        }

        public static Dictionary<string, Dictionary<string, string>> IniOku(string yol)
        {
            var r = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> b = null;
            if (!File.Exists(yol)) return r;
            foreach (var ham in File.ReadAllLines(yol, Encoding.UTF8))
            {
                var s = ham.Trim();
                if (s.Length == 0 || s[0] == ';') continue;
                if (s[0] == '[') { b = new(StringComparer.OrdinalIgnoreCase); r[s.Trim('[', ']')] = b; continue; }
                int i = s.IndexOf('=');
                if (i > 0 && b != null) b[s[..i].Trim()] = Environment.ExpandEnvironmentVariables(s[(i + 1)..].Trim());
            }
            return r;
        }

        public string MotorAdi => Motor switch
        {
            "unity-mono" => "Unity (Mono)",
            "unity-il2cpp" => "Unity (IL2CPP)",
            "unreal" => "Unreal Engine",
            "gamemaker" => "GameMaker (YYC)",
            "gamemaker-vm" => "GameMaker (VM)",
            "godot" => "Godot",
            _ => Motor
        };
    }

    public static class Motor
    {
        /// <summary>Klasördeki oyunun motorunu tanır.</summary>
        public static string Tani(string kok)
        {
            if (!Directory.Exists(kok)) return "?";
            var exeler = Directory.GetFiles(kok, "*.exe").Where(f => !Regex(f)).ToList();
            if (File.Exists(Path.Combine(kok, "UnityPlayer.dll")) || exeler.Any(e => Directory.Exists(Path.ChangeExtension(e, null) + "_Data")))
                return File.Exists(Path.Combine(kok, "GameAssembly.dll")) ? "unity-il2cpp" : "unity-mono";
            if (Directory.Exists(Path.Combine(kok, "Engine")) || Directory.EnumerateDirectories(kok).Any(d => Directory.Exists(Path.Combine(d, "Content", "Paks"))))
                return "unreal";
            if (File.Exists(Path.Combine(kok, "data.win"))) return "gamemaker-vm";
            if (Directory.GetFiles(kok, "*.pck").Length > 0 || exeler.Any(GomuluGodot)) return "godot";
            if (File.Exists(Path.Combine(kok, "options.ini"))) return "gamemaker";
            return "?";
        }

        static bool Regex(string f)
        {
            var n = Path.GetFileName(f).ToLowerInvariant();
            return n.Contains("crash") || n.StartsWith("unins") || n.Contains("redist") || n.Contains("setup");
        }

        /// <summary>Godot dışa aktarımı pck'yi exe'nin sonuna gömebilir ("GDPC" imzası).</summary>
        static bool GomuluGodot(string exe)
        {
            try
            {
                using var f = File.OpenRead(exe);
                if (f.Length < 16) return false;
                f.Seek(-4, SeekOrigin.End); var b = new byte[4]; f.ReadExactly(b);
                return Encoding.ASCII.GetString(b) == "GDPC";
            }
            catch { return false; }
        }

        /// <summary>Steam kütüphanelerindeki tüm oyun klasörleri.</summary>
        public static List<string> SteamOyunlari()
        {
            var r = new List<string>();
            try
            {
                var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string;
                if (steam == null) return r;
                var kutuphaneler = new List<string> { steam };
                var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                    foreach (var l in File.ReadAllLines(vdf))
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(l, "\"path\"\\s+\"(.+)\"");
                        if (m.Success) kutuphaneler.Add(m.Groups[1].Value.Replace("\\\\", "\\"));
                    }
                foreach (var k in kutuphaneler.Select(x => Path.GetFullPath(x)).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var c = Path.Combine(k, "steamapps", "common");
                    if (Directory.Exists(c)) r.AddRange(Directory.GetDirectories(c));
                }
            }
            catch { }
            return r;
        }

        /// <summary>Paketin oyununu bulur: kayıtlı konum → oyun.ini Konum → Steam kütüphaneleri (Exe adına göre).</summary>
        public static string Bul(Paket p, Dictionary<string, string> kayitli, List<string> steam)
        {
            if (kayitli.TryGetValue(p.Ad, out var k) && Gecerli(p, k)) return k;
            if (p.Konum != null && Gecerli(p, p.Konum)) return p.Konum;
            foreach (var d in steam) if (Gecerli(p, d)) return d;
            return null;
        }

        public static bool Gecerli(Paket p, string kok) => kok != null && p.Exe != null && File.Exists(Path.Combine(kok, p.Exe));
    }
}
