using System.Diagnostics;
using System.Text;

namespace TurkceYama;

/// <summary>
/// Yama öncesi güvenlik denetimi.
///  - Hile koruması olan oyunda dosya değiştirmek hesabın yasaklanmasına yol açabilir: hiçbir şey kurulmaz, koruma atlatılmaya çalışılmaz.
///  - Çevrimiçi kütüphane bulunursa motorlar daha temkinli davranır (ağ sınıflarındaki belirsiz metinlere dokunulmaz).
///  - Mağaza koruması (Xbox/Microsoft Store) dosyaların okunmasını engelliyorsa bu açıkça söylenir.
/// </summary>
public static class Guvenlik
{
    public sealed class Sonuc
    {
        public string HileKorumasi;
        public string Kilitli;
        public readonly List<string> Cevrimici = new();
        public bool CevrimiciMi => Cevrimici.Count > 0;
        /// <summary>Dosya değiştiren yamaya izin var mı.</summary>
        public bool Yamalanabilir => HileKorumasi == null && Kilitli == null;
    }

    static readonly (string ad, string[] iz)[] Korumalar =
    {
        ("Easy Anti-Cheat", new[] { "easyanticheat", "start_protected_game.exe", "eac_launcher" }),
        ("BattlEye", new[] { "battleye", "beclient", "beservice" }),
        ("nProtect GameGuard", new[] { "gameguard", "gamemon.des", "npggnt" }),
        ("XIGNCODE3", new[] { "xigncode", "x3.xem" }),
        ("Anti-Cheat Expert", new[] { "anticheatexpert", "ace-base", "sguard64.exe" }),
        ("EA AntiCheat", new[] { "eaanticheat" }),
        ("EQU8", new[] { "equ8" }),
        ("PunkBuster", new[] { "punkbuster", "pbsvc.exe" }),
        ("Riot Vanguard", new[] { "vgc.exe", "vgk.sys" }),
        ("FACEIT", new[] { "faceitclient" }),
        ("Hyperion (Roblox)", new[] { "robloxplayerbeta" }),
        ("VAC (CS2/Dota 2)", new[] { "cs2.exe", "dota2.exe", "csgo.exe" }),
    };

    static readonly (string ad, string iz)[] Aglar =
    {
        ("Photon", "photon"), ("Mirror", "mirror"), ("FishNet", "fishnet"), ("Unity Netcode", "unity.netcode"), ("Photon Fusion", "fusion.runtime"),
        ("PlayFab", "playfab"), ("Epic Online Services", "eossdk"), ("Nakama", "nakama"), ("LiteNetLib", "litenetlib"),
        ("Unity Lobby/Relay", "unity.services.multiplayer"), ("Unity Relay", "unity.services.relay"), ("Dissonance", "dissonance"),
        ("Riptide", "riptide"), ("Lidgren", "lidgren"),
    };

    public static Sonuc Denetle(string kok)
    {
        var s = new Sonuc();
        foreach (var y in Gez(kok, 3))
        {
            var ad = Path.GetFileName(y).ToLowerInvariant();
            if (s.HileKorumasi == null)
                foreach (var (k, izler) in Korumalar) if (izler.Any(ad.StartsWith)) { s.HileKorumasi = k; break; }
            if (ad.EndsWith(".dll")) foreach (var (a, iz) in Aglar) if (ad.StartsWith(iz) && !s.Cevrimici.Contains(a)) s.Cevrimici.Add(a);
        }
        // IL2CPP'de kütüphaneler tek dosyada birleşir; adları global-metadata içinde düz metin durur
        foreach (var d in Klasorler(kok, "*_Data"))
        {
            var meta = Path.Combine(d, "il2cpp_data", "Metadata", "global-metadata.dat");
            if (!File.Exists(meta)) continue;
            var t = Encoding.Latin1.GetString(File.ReadAllBytes(meta));
            foreach (var (a, iz) in new[] { ("Photon", "PhotonNetwork"), ("Photon Bolt", "BoltNetwork"), ("Mirror", "Mirror.dll"), ("FishNet", "FishNet.Runtime"), ("Unity Netcode", "Unity.Netcode.Runtime"), ("Photon Fusion", "Fusion.Runtime") })
                if (t.Contains(iz) && !s.Cevrimici.Contains(a)) s.Cevrimici.Add(a);
        }
        s.Kilitli = MagazaKilidi(kok);
        return s;
    }

    /// <summary>Xbox/Microsoft Store oyunlarının programı şifrelidir: dosya okunamıyorsa değiştirilemez de.</summary>
    static string MagazaKilidi(string kok)
    {
        if (!File.Exists(Path.Combine(kok, "MicrosoftGame.config")) && !File.Exists(Path.Combine(kok, "appxmanifest.xml"))) return null;
        foreach (var e in Directory.EnumerateFiles(kok, "*.exe"))
            try { using var f = File.OpenRead(e); f.ReadByte(); }
            catch (UnauthorizedAccessException) { return "Xbox / Microsoft Store koruması dosyaları kilitliyor"; }
            catch (IOException) { }
        return null;
    }

    /// <summary>Oyun şu anda açıksa işlemi, değilse null.</summary>
    public static Process AcikOyun(string kok)
    {
        var bas = Path.GetFullPath(kok).TrimEnd('\\') + "\\";
        foreach (var p in Process.GetProcesses())
            try { if (p.Id > 4 && p.MainModule?.FileName is string f && f.StartsWith(bas, StringComparison.OrdinalIgnoreCase)) return p; } catch { }
        return null;
    }

    static string[] Klasorler(string kok, string desen) { try { return Directory.GetDirectories(kok, desen); } catch { return Array.Empty<string>(); } }

    static IEnumerable<string> Gez(string k, int derinlik)
    {
        string[] l; try { l = Directory.GetFileSystemEntries(k); } catch { yield break; }
        foreach (var f in l)
        {
            if (Path.GetFileName(f).StartsWith("TurkceYama")) continue;
            yield return f;
            if (derinlik > 0 && Directory.Exists(f)) foreach (var a in Gez(f, derinlik - 1)) yield return a;
        }
    }
}
