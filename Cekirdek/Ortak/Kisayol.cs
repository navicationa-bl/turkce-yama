using System.Runtime.InteropServices;

namespace TurkceYama;

/// <summary>Windows kısayolları (.lnk).</summary>
public static class Kisayol
{
    static string[] Masaustleri => new[] { Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory }.Select(Environment.GetFolderPath).Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Desktop")).Where(k => k.Length > 0 && Directory.Exists(k)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    /// <summary>Masaüstündeki kısayollar: hedef, parametreler, kısayolun yeri.</summary>
    public static List<(string hedef, string arg, string yol)> Hepsi()
    {
        var r = new List<(string, string, string)>(); var t = Type.GetTypeFromProgID("WScript.Shell"); if (t == null) return r; dynamic s = Activator.CreateInstance(t); try { foreach (var k in Masaustleri) foreach (var f in Directory.GetFiles(k, "*.lnk")) try { dynamic l = s.CreateShortcut(f); r.Add(((string)l.TargetPath ?? "", (string)l.Arguments ?? "", f)); Marshal.FinalReleaseComObject(l); } catch (COMException) { } } finally { Marshal.FinalReleaseComObject(s); } return r;
    }
    public static void Olustur(string yol, string hedef, string aciklama, string arg = "") { var t = Type.GetTypeFromProgID("WScript.Shell") ?? throw new PlatformNotSupportedException(); dynamic s = Activator.CreateInstance(t); dynamic l = s.CreateShortcut(yol); l.TargetPath = hedef; l.Arguments = arg; l.WorkingDirectory = Path.GetDirectoryName(hedef); l.Description = aciklama; l.IconLocation = hedef + ",0"; l.Save(); Marshal.FinalReleaseComObject(l); Marshal.FinalReleaseComObject(s); }
}
