using System.Diagnostics; using System.Runtime.InteropServices; using System.Text;
using Mono.Cecil; using Mono.Cecil.Cil; using TurkceYama; using TurkceYama.Motorlar; using Microsoft.Win32;
namespace TyTest;

/// <summary>
/// Kurulu bir Unity (Mono) oyununu test sürücüsüyle arkada çalıştırır: sahneleri gezer, görüntü alır, yazıları listeler. Oyunun dosyaları ve
/// kayıtları önce yedeklenir, bitince aynen geri konur. Steam'e bağlanılmaz (başarım, oynama süresi etkilenmesin).
/// </summary>
static class SurucuKos
{
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h, nint a, int x, int y, int w, int b, uint f);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow(); [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint h);
    public static int Calistir(string oyun, string cikti, int sure)
    {
        var o = Directory.Exists(oyun) ? Oyunlar.Klasorden(oyun) : Oyunlar.Hepsi().First(x => x.Ad.Contains(oyun, StringComparison.OrdinalIgnoreCase)); var veri = Directory.GetDirectories(o.Kok, "*_Data").First(d => Directory.Exists(Path.Combine(d, "Managed"))); var man = Path.Combine(veri, "Managed"); var exe = Path.Combine(o.Kok, Path.GetFileName(veri)[..^5] + ".exe");
        if (Guvenlik.AcikOyun(o.Kok) is { } acik) throw new Exception("Oyun açık: " + acik.ProcessName); Directory.CreateDirectory(cikti); foreach (var f in Directory.GetFiles(cikti)) if (Path.GetExtension(f) is ".jpg" or ".tsv" or ".txt") File.Delete(f);
        var yedekKok = Path.Combine(Yollar.Veri, "KayitYedekleri", "surucu"); var ozAd = string.Concat(o.Ad.Split(Path.GetInvalidFileNameChars())); Directory.CreateDirectory(yedekKok);
        // önceki gezi yarım kaldıysa oyundaki kayıtlar kullanıcının değildir: üstüne yeni yedek alınmaz
        if (Directory.GetDirectories(yedekKok, ozAd + "_*").FirstOrDefault() is { } yarim) throw new Exception($"Önceki geziden geri konmamış yedek var, önce o geri konmalı: {yarim}");
        var yedek = Path.Combine(yedekKok, ozAd + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss")); Directory.CreateDirectory(yedek); bool kayitYoktu = false; var degisen = new List<string>(); var surucuDll = Path.Combine(man, "TySurucu.dll"); string kayit = null, kayitYedek = Path.Combine(yedek, "kayit"), reg = null;
        try
        {
            Derle(man, surucuDll); (kayit, reg) = KayitYeri(veri); kayitYoktu = kayit != null && !Directory.Exists(kayit);
            if (kayit != null && !kayitYoktu)
            {
                if (Directory.GetFiles(kayit, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) > 600L << 20) throw new Exception("Kayıt klasörü çok büyük, gezi yapılmadı: " + kayit); Kopyala(kayit, kayitYedek);
                foreach (var f in Directory.GetFiles(kayit, "*", SearchOption.AllDirectories)) if (!Ayni(f, f.Replace(kayit, kayitYedek))) throw new Exception("Kayıt yedeklenemedi, gezi yapılmadı: " + f);
            }
            if (reg != null) { using var p = Process.Start(new ProcessStartInfo("reg.exe", $"export \"HKCU\\{reg}\" \"{Path.Combine(yedek, "kayit.reg")}\" /y") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true }); p.WaitForExit(); if (p.ExitCode != 0 || !File.Exists(Path.Combine(yedek, "kayit.reg"))) throw new Exception("Oyunun ayarları yedeklenemedi, gezi yapılmadı"); }
            Console.WriteLine($"kayıt: {kayit}; tercihler: {reg}"); int say = 0; var cozucu = new Cozucu(); cozucu.AddSearchDirectory(man); var yeni = new Dictionary<string, byte[]>();
            foreach (var f in Directory.GetFiles(man, "*.dll"))
            {
                var ad = Path.GetFileName(f); if (ad.StartsWith("Unity", StringComparison.OrdinalIgnoreCase) || ad.StartsWith("System", StringComparison.OrdinalIgnoreCase) || ad.StartsWith("Mono.", StringComparison.OrdinalIgnoreCase) || ad is "mscorlib.dll" or "netstandard.dll" or "TySurucu.dll" or "Newtonsoft.Json.dll") continue;
                AssemblyDefinition a; try { a = AssemblyDefinition.ReadAssembly(f, new ReaderParameters { InMemory = true, AssemblyResolver = cozucu }); } catch { continue; }
                using (a) { if (!Yama(a.MainModule, surucuDll, ref say)) continue; var ms = new MemoryStream(); a.Write(ms); yeni[f] = ms.ToArray(); }
            }
            cozucu.Dispose(); foreach (var (f, y) in yeni) { var ad = Path.GetFileName(f); File.Copy(f, Path.Combine(yedek, ad)); degisen.Add(ad); File.WriteAllBytes(f, y); }
            Console.WriteLine($"{say} yöntem, değişen: {string.Join(", ", degisen)}");
            var bi = new ProcessStartInfo(exe, "-screen-fullscreen 0 -screen-width 1280 -screen-height 720 -popupwindow") { WorkingDirectory = o.Kok, UseShellExecute = false }; bi.Environment["TY_SURUCU"] = Path.GetFullPath(cikti);
            var on = GetForegroundWindow(); var pr = Process.Start(bi); var sw = Stopwatch.StartNew(); nint pencere = 0;
            while (!pr.HasExited && sw.Elapsed.TotalSeconds < sure) { Thread.Sleep(pencere == 0 ? 30 : 400); pr.Refresh(); var h = pr.MainWindowHandle; if (h != 0) { SetWindowPos(h, 1, 1400, 50, 0, 0, 0x0001 | 0x0010 | 0x4000); if (h != pencere) { pencere = h; if (on != 0) SetForegroundWindow(on); } } }
            Console.WriteLine(pr.HasExited ? $"kapandı ({pr.ExitCode}) {sw.Elapsed.TotalSeconds:0} sn" : $"süre doldu, kapatılıyor {sw.Elapsed.TotalSeconds:0} sn"); if (!pr.HasExited) { pr.Kill(true); pr.WaitForExit(8000); }
        }
        finally
        {
            // her adım ayrı denenir ve doğrulanır; doğrulanmayan yedek asla silinmez
            var ek = new List<string>(); foreach (var p in Process.GetProcesses()) try { if (p.Id != Environment.ProcessId && p.MainModule?.FileName.StartsWith(o.Kok, StringComparison.OrdinalIgnoreCase) == true) { p.Kill(true); p.WaitForExit(8000); } } catch { }
            foreach (var ad in degisen) if (!Dene(() => File.Copy(Path.Combine(yedek, ad), Path.Combine(man, ad), true)) || !Ayni(Path.Combine(yedek, ad), Path.Combine(man, ad))) ek.Add("oyun dosyası " + ad); if (File.Exists(surucuDll) && !Dene(() => File.Delete(surucuDll))) ek.Add("TySurucu.dll silinemedi");
            if (kayit != null && Directory.Exists(kayitYedek))
            {
                foreach (var f in Directory.GetFiles(kayitYedek, "*", SearchOption.AllDirectories)) { var h = f.Replace(kayitYedek, kayit); bool gunluk = Path.GetFileName(f) is "output_log.txt" or "Player.log" or "Player-prev.log"; bool ok = Dene(() => { Directory.CreateDirectory(Path.GetDirectoryName(h)); File.Copy(f, h, true); File.SetLastWriteTimeUtc(h, File.GetLastWriteTimeUtc(f)); }, gunluk ? 3 : 20); if (!gunluk && !(ok && Ayni(f, h))) ek.Add("kayıt " + h); }
                foreach (var f in Directory.GetFiles(kayit, "*", SearchOption.AllDirectories)) if (!File.Exists(f.Replace(kayit, kayitYedek))) Dene(() => File.Delete(f), 3);
            }
            else if (kayit != null && kayitYoktu && Directory.Exists(kayit)) Dene(() => Directory.Delete(kayit, true), 5);
            if (reg != null && File.Exists(Path.Combine(yedek, "kayit.reg"))) { try { using (var k = Registry.CurrentUser.OpenSubKey(Path.GetDirectoryName(reg), true)) k?.DeleteSubKeyTree(Path.GetFileName(reg), false); using var p = Process.Start(new ProcessStartInfo("reg.exe", $"import \"{Path.Combine(yedek, "kayit.reg")}\"") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true }); p.WaitForExit(); if (p.ExitCode != 0) ek.Add("kayıt defteri"); } catch (Exception e) { ek.Add("kayıt defteri: " + e.Message); } }
            if (ek.Count == 0) { Directory.Delete(yedek, true); Console.WriteLine("oyunun dosyaları ve kayıtları geri kondu, doğrulandı"); } else { Console.WriteLine($"DİKKAT: geri konamayanlar: {string.Join("; ", ek)}. Yedek duruyor: {yedek}"); }
        }
        return 0;
    }
    /// <summary>Başvurulan kitaplıkları bellekten okur: oyunun dosyaları açık kalmaz.</summary>
    sealed class Cozucu : DefaultAssemblyResolver { public override AssemblyDefinition Resolve(AssemblyNameReference n, ReaderParameters p) { p.InMemory = true; return base.Resolve(n, p); } }
    static (string klasor, string reg) KayitYeri(string veri)
    {
        var a = Path.Combine(veri, "app.info"); if (!File.Exists(a)) return (null, null); var s = File.ReadAllLines(a); if (s.Length < 2) return (null, null);
        var k = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "AppData", "LocalLow", s[0], s[1]); var r = $"Software\\{s[0]}\\{s[1]}"; using var key = Registry.CurrentUser.OpenSubKey(r); return (k, key == null ? null : r);
    }
    static bool Dene(Action a, int kez = 20) { for (int i = 0; i < kez; i++) try { a(); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(400); } return false; }
    static bool Ayni(string a, string b) { try { using var x = File.OpenRead(a); using var y = File.OpenRead(b); return x.Length == y.Length && System.Security.Cryptography.SHA256.HashData(x).AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(y)); } catch (IOException) { return false; } }
    static void Kopyala(string a, string b) { Directory.CreateDirectory(b); foreach (var d in Directory.GetDirectories(a, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(d.Replace(a, b)); foreach (var f in Directory.GetFiles(a, "*", SearchOption.AllDirectories)) { var h = f.Replace(a, b); try { File.Copy(f, h, true); File.SetLastWriteTimeUtc(h, File.GetLastWriteTimeUtc(f)); } catch (IOException e) { Console.WriteLine("kopyalanamadı: " + e.Message); } } }
    static void Derle(string man, string hedef)
    {
        var kaynak = Path.Combine(KaynakKok(), "Testler", "Surucu", "TySurucu.cs"); var csc = Directory.GetDirectories(@"C:\Program Files\dotnet\sdk").OrderBy(x => x).Last() + @"\Roslyn\bincore\csc.dll"; var b = new StringBuilder(); b.AppendLine("/nologo /nostdlib /noconfig /target:library /langversion:7 /nowarn:1701,1702,0618 /optimize+"); b.AppendLine($"/out:\"{hedef}\"");
        foreach (var f in Directory.GetFiles(man, "*.dll")) { var ad = Path.GetFileName(f); if (ad is "mscorlib.dll" or "System.dll" or "System.Core.dll" or "netstandard.dll" || ad.StartsWith("UnityEngine") && !ad.StartsWith("UnityEngine.UI.") ) b.AppendLine($"/r:\"{f}\""); } b.AppendLine($"\"{kaynak}\"");
        var rsp = Path.Combine(Path.GetTempPath(), "surucu.rsp"); File.WriteAllText(rsp, b.ToString()); using var p = Process.Start(new ProcessStartInfo("dotnet", $"\"{csc}\" @\"{rsp}\"") { UseShellExecute = false, RedirectStandardOutput = true }); var s = p.StandardOutput.ReadToEnd(); p.WaitForExit(); if (p.ExitCode != 0) throw new Exception("Sürücü derlenemedi:\n" + s);
    }
    static string KaynakKok([System.Runtime.CompilerServices.CallerFilePath] string dosya = null) => Environment.GetEnvironmentVariable("TY_KAYNAK") ?? Path.GetDirectoryName(Path.GetDirectoryName(dosya));
    static bool Yama(ModuleDefinition m, string surucu, ref int say)
    {
        bool deg = false; using var s = AssemblyDefinition.ReadAssembly(surucu, new ReaderParameters { InMemory = true }); var bas = s.MainModule.GetType("TySurucu").Methods.First(x => x.Name == "Baslat"); MethodReference r = null;
        foreach (var t in m.GetTypes().ToList())
        {
            // Steam'e bağlanılmasın
            if (t.Namespace == "Steamworks") foreach (var y in t.Methods.Where(y => y.HasBody && (t.Name == "SteamAPI" && y.Name is "Init" or "RestartAppIfNecessary" && y.ReturnType.FullName == "System.Boolean" || t.Name == "SteamClient" && y.Name == "RestartAppIfNecessary"))) { y.Body = new MethodBody(y); var il = y.Body.GetILProcessor(); il.Emit(OpCodes.Ldc_I4_0); il.Emit(OpCodes.Ret); deg = true; }
            if (t.Namespace == "Steamworks" && t.Name == "SteamClient") foreach (var y in t.Methods.Where(y => y.HasBody && y.Name == "Init" && y.ReturnType.FullName == "System.Void")) { y.Body = new MethodBody(y); var il = y.Body.GetILProcessor(); var ist = m.ImportReference(m.TypeSystem.Object.Resolve().Module.GetType("System.Exception").Methods.First(c => c.IsConstructor && c.Parameters.Count == 1 && c.Parameters[0].ParameterType.FullName == "System.String")); il.Emit(OpCodes.Ldstr, "Steam yok (deneme)"); il.Emit(OpCodes.Newobj, ist); il.Emit(OpCodes.Throw); deg = true; }
            if (t.IsAbstract || !Betik(t)) continue; foreach (var y in t.Methods.Where(y => y.HasBody && !y.IsStatic && y.Name is "Awake" or "Start" && y.Parameters.Count == 0 && y.Body.Instructions.Count > 0)) { r ??= m.ImportReference(bas); y.Body.GetILProcessor().InsertBefore(y.Body.Instructions[0], Instruction.Create(OpCodes.Call, r)); say++; deg = true; }
        }
        return deg;
    }
    static bool Betik(TypeDefinition t) { for (int i = 0; i < 12 && t?.BaseType != null; i++) { if (t.BaseType.FullName == "UnityEngine.MonoBehaviour") return true; try { t = t.BaseType.Resolve(); } catch { return false; } } return false; }
}
