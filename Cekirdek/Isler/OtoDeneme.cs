using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;
using TurkceYama.Motorlar;

namespace TurkceYama.Isler;

/// <summary>
/// Kurulumdan sonra oyunu bir kez açar: açılışta çöküyor mu, ekranda Türkçe görünüyor mu. Çöküyorsa değişiklikler türüne göre (resim, yazı tipi, kod, metin)
/// sırayla geri alınıp yeniden denenir; sorun hangisindeyse yalnız o orijinaline döner. Kullanıcının açtığı hiçbir programa dokunulmaz.
/// </summary>
public sealed class OtoDeneme(Oyun o, Gunluk g)
{
    public sealed record Sonuc(bool Acildi, bool Coktu, bool TurkceGoruldu, string Not, string Goruntu);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumCb cb, IntPtr p); delegate bool EnumCb(IntPtr h, IntPtr p); [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RC r); [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, int f); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, char[] s, int n); [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l); struct RC { public int L, T, R, B; }

    /// <summary>Oyunun klasöründen çalışan, biz başlattıktan sonra açılmış süreçler.</summary>
    List<Process> Surecler(DateTime bas) => Surecler(o, bas);
    internal static List<Process> Surecler(Oyun o, DateTime bas)
    {
        var l = new List<Process>(); foreach (var p in Process.GetProcesses()) { try { if (p.StartTime >= bas && p.MainModule?.FileName is { } y && y.StartsWith(o.Kok + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) { l.Add(p); continue; } } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { } p.Dispose(); } return l;
    }
    /// <summary>Pencerenin iç ölçüsü; kapanmış ya da görünmüyorsa null.</summary>
    internal static (int en, int boy)? Pencereler0(IntPtr h) => h != IntPtr.Zero && IsWindowVisible(h) && GetClientRect(h, out var r) ? (r.R, r.B) : null;
    internal static List<(IntPtr h, string ad, int en, int boy)> Pencereler(int pid) { var l = new List<(IntPtr, string, int, int)>(); EnumWindows((h, _) => { GetWindowThreadProcessId(h, out var q); if (q != pid || !IsWindowVisible(h)) return true; GetClientRect(h, out var r); var t = new char[256]; int n = GetWindowText(h, t, 256); l.Add((h, new string(t, 0, n), r.R, r.B)); return true; }, IntPtr.Zero); return l; }
    /// <summary>Steam'in oyunun üstünde gösterdiği bildirimler Windows dilindedir; oyunun yazısı sayılmaz.</summary>
    static readonly Regex Bildirim = new(@"steam|shift\s*\+\s*tab|aray[üu]zden|oyundayken|[şs]una bas[ıi]n|ba[şs]ar[ıi]m kazan", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    static readonly Regex CokmePenceresi = new(@"crash|has stopped|unhandled|exception|fatal|error|hata|çalışmayı durdurdu|UnityCrashHandler|code error|failed to", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    Process Baslat()
    {
        if (o.Magaza == "Steam" && o.Kimlik != null) { Process.Start(new ProcessStartInfo("steam://rungameid/" + o.Kimlik) { UseShellExecute = true })?.Dispose(); return null; } var exe = o.Motor.BaslatilacakExe(o) ?? o.Exe ?? o.Exeler.FirstOrDefault() ?? throw new InvalidOperationException("Oyunun çalıştırılacak dosyası bulunamadı."); return Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
    }

    /// <summary>Oyunu açar, izler, ekranını okur ve kapatır.</summary>
    public async Task<Sonuc> Dene(CancellationToken iptal, int saniye = 80)
    {
        if (Guvenlik.AcikOyun(o.Kok) != null) return new(false, false, false, "Oyun zaten açık; deneme yapılmadı.", null); var bas = DateTime.Now.AddSeconds(-1); g.Ilerle("Oyun deneniyor", double.NaN); using var ilk = Baslat(); var z = Stopwatch.StartNew(); DateTime? pencere = null; bool goruldu = false, turkce = false; string goruntu = null, neden = null; bool coktu = false; Gorsel.Ocr ocr = null; int sonBakis = 0;
        try
        {
            while (true)
            {
                await Task.Delay(700, iptal); var l = Surecler(bas); try
                {
                    var pen = l.SelectMany(p => { try { return Pencereler(p.Id).Select(x => (p, x)); } catch (InvalidOperationException) { return Enumerable.Empty<(Process p, (IntPtr h, string ad, int en, int boy) x)>(); } }).ToList(); if (l.Count > 0) goruldu = true; if (pen.Any(x => x.x.en > 200 && x.x.boy > 150)) pencere ??= DateTime.Now;
                    if (l.Any(p => p.ProcessName.Contains("CrashHandler", StringComparison.OrdinalIgnoreCase) && Pencereler(p.Id).Count > 0) || pen.FirstOrDefault(x => CokmePenceresi.IsMatch(x.x.ad) && x.x.en < 900) is { p: not null } hp && (hp.x.ad is var had && !string.Equals(had, o.Ad, StringComparison.OrdinalIgnoreCase))) { coktu = true; neden = "çökme penceresi açıldı"; break; }
                    if (goruldu && l.Count == 0) { await Task.Delay(1500, iptal); var son = Surecler(bas); bool bitti = son.Count == 0; foreach (var p in son) p.Dispose(); if (bitti) { coktu = true; neden = pencere == null ? "oyun penceresi açılmadan kapandı" : "oyun kendiliğinden kapandı"; break; } }
                    if (!goruldu && z.Elapsed.TotalSeconds > 90) { return new(false, false, false, "Oyun başlatılamadı (Steam bir onay penceresi gösteriyor olabilir).", null); }
                    if (pencere is { } pz && (DateTime.Now - pz).TotalSeconds > 8 + sonBakis * 9) { sonBakis++; var ana = pen.OrderByDescending(x => (long)x.x.en * x.x.boy).FirstOrDefault(); if (ana.p != null && Cek(ana.x.h, ana.x.en, ana.x.boy) is { } resim) { ocr ??= new Gorsel.Ocr(); var (rgba, en, boy) = resim; var metin = string.Join(" ", ocr.Oku(rgba, en, boy, iptal, true).Select(s => s.Metin).Where(m => !Bildirim.IsMatch(m))); if (Suzgec.TurkceIzi(metin)) { turkce = true; } var y = Path.Combine(Yollar.Gecici, "deneme_" + Yollar.Guvenli(o.Ad) + ".png"); File.WriteAllBytes(y, Gorsel.ResimDosyasi.Kodla(rgba, en, boy, ".png")); goruntu = y; } }
                    if (pencere is { } p2 && (DateTime.Now - p2).TotalSeconds > (turkce ? 14 : saniye)) break; if (z.Elapsed.TotalSeconds > 180) break;
                }
                finally { foreach (var p in l) p.Dispose(); }
            }
        }
        finally { ocr?.Dispose(); await Kapat(bas); }
        return new(goruldu, coktu, turkce, neden, goruntu);
    }
    /// <summary>Yalnız bu denemede açılan oyunu kapatır: önce nazikçe, kapanmazsa sonlandırarak.</summary>
    async Task Kapat(DateTime bas) { foreach (var p in Surecler(bas)) using (p) try { foreach (var x in Pencereler(p.Id)) PostMessage(x.h, 0x10, IntPtr.Zero, IntPtr.Zero); } catch (InvalidOperationException) { } for (int i = 0; i < 8; i++) { await Task.Delay(700); var l = Surecler(bas); int n = l.Count; foreach (var p in l) p.Dispose(); if (n == 0) return; } foreach (var p in Surecler(bas)) using (p) try { p.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr h); [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr h); [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h); [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr h); [DllImport("gdi32.dll")] static extern bool GdiFlush(); [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BI b, uint u, out IntPtr v, IntPtr s, uint o); [StructLayout(LayoutKind.Sequential)] struct BI { public int Boy, En, Yuk; public short Duzlem, Bit; public int Sik, Ham, X, Y, Renk, Onemli, Palet; }
    internal static (byte[], int, int)? Cek(IntPtr h, int en, int boy)
    {
        if (en < 64 || boy < 64) return null; var dc = CreateCompatibleDC(IntPtr.Zero); if (dc == IntPtr.Zero) return null; var bi = new BI { Boy = 40, En = en, Yuk = -boy, Duzlem = 1, Bit = 32 }; var bmp = CreateDIBSection(dc, ref bi, 0, out var veri, IntPtr.Zero, 0); var v = new byte[en * boy * 4]; try { if (bmp == IntPtr.Zero) return null; var eski = SelectObject(dc, bmp); bool ok = PrintWindow(h, dc, 3); GdiFlush(); if (ok) Marshal.Copy(veri, v, 0, v.Length); SelectObject(dc, eski); if (!ok) return null; } finally { if (bmp != IntPtr.Zero) DeleteObject(bmp); DeleteDC(dc); } for (int i = 0; i < v.Length; i += 4) { (v[i], v[i + 2]) = (v[i + 2], v[i]); v[i + 3] = 255; } return (v, en, boy);
    }

    /// <summary>Dener; çökerse sorunlu değişiklik türünü bulup geri alır.</summary>
    public async Task<Sonuc> DeneVeOnar(CancellationToken iptal)
    {
        var s = await Dene(iptal); if (!s.Coktu) return s; g.Uyar($"Oyun açılışta kapandı ({s.Not}). Sorunlu bölüm aranıyor…"); foreach (var (tur, ad) in new[] { ("görsel", "resimler"), ("yazıtipi", "yazı tipleri"), ("kanca", "ekran kancası"), ("kod", "oyun kodundaki yazılar") })
        {
            var y = new Yedek(o.Kok); if (!y.K.Dosyalar.Any(d => d.Tur?.Contains(tur) == true)) continue; y.GeriAl(d => d.Tur?.Contains(tur) == true); g.Yaz($"{char.ToUpper(ad[0], new("tr-TR"))}{ad[1..]} geri alındı, yeniden deneniyor…"); s = await Dene(iptal); if (!s.Coktu) { g.Uyar($"Sorun {ad} bölümündeydi; o bölüm orijinal bırakıldı, kalan Türkçe çalışıyor."); return s with { Not = ad + " geri alındı" }; }
        }
        // yama bütünüyle kaldırıldığında da kapanıyorsa sorun yamadan değildir
        if (Yedek.Kurulu(o.Kok)) new Yedek(o.Kok).GeriAl(); var t = await Dene(iptal); if (t.Coktu) { g.Uyar("Oyun yamasız hâliyle de açılışta kapanıyor; sorun yamadan kaynaklanmıyor. Yama kaldırıldı."); return t with { Not = "oyun yamasız da açılmıyor" }; } g.Hata("Oyun yamayla açılmadı; yama bütünüyle geri alındı, oyun orijinal hâlinde."); return s with { Not = "yama geri alındı" };
    }
}
