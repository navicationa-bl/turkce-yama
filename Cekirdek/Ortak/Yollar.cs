using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace TurkceYama;

/// <summary>Uygulamanın kullandığı klasörler. Büyük dosyalar (araçlar, modeller, projeler) boş yeri çok olan diske konur.</summary>
public static class Yollar
{
    static string _veri;

    /// <summary>Program dosyalarının klasörü.</summary>
    public static string Program => AppContext.BaseDirectory;

    /// <summary>Küçük ayar dosyaları (%APPDATA%\TurkceYama).</summary>
    public static string Ayar => Olustur(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TurkceYama"));

    /// <summary>Araçlar, modeller ve proje dosyaları.</summary>
    public static string Veri
    {
        get
        {
            if (_veri != null) return _veri;
            var secim = Environment.GetEnvironmentVariable("TY_VERI");
            if (string.IsNullOrWhiteSpace(secim)) secim = Ayarlar.Simdiki.VeriKlasoru;
            if (string.IsNullOrWhiteSpace(secim)) secim = Oner();
            return _veri = Olustur(secim);
        }
    }

    public static string Araclar => Olustur(Path.Combine(Veri, "Araclar"));
    public static string Projeler => Olustur(Path.Combine(Veri, "Projeler"));
    public static string Gecici => Olustur(Path.Combine(Veri, "Gecici"));
    /// <summary>Programla gelen sabit veriler (sözlükler, kelime listeleri).</summary>
    public static string Sabit => Path.Combine(Program, "Veri");

    /// <summary>
    /// Sistem diskinde bol yer varsa %LOCALAPPDATA%; yoksa en boş sabit disk. Oyun yamalarken yedekler ve modeller
    /// birkaç GB tutabildiği için küçük SSD'leri doldurmamak gerekir.
    /// </summary>
    static string Oner()
    {
        var yerel = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TurkceYama");
        try
        {
            var sistem = new DriveInfo(Path.GetPathRoot(yerel));
            if (sistem.AvailableFreeSpace > 40L << 30) return yerel;
            var en = DriveInfo.GetDrives()
                .Where(d => d.DriveType == DriveType.Fixed && d.IsReady && d.DriveFormat == "NTFS")
                .OrderByDescending(d => d.AvailableFreeSpace).FirstOrDefault();
            if (en != null && en.AvailableFreeSpace > sistem.AvailableFreeSpace * 1.5) return Path.Combine(en.Name, "TurkceYama");
        }
        catch { /* sürücü bilgisi okunamadı: varsayılan yer */ }
        return yerel;
    }

    static string Olustur(string k) { Directory.CreateDirectory(k); return k; }

    /// <summary>Dosya adında kullanılamayan karakterleri temizler.</summary>
    public static string Guvenli(string s) => string.Join("_", s.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');

    /// <summary>Yolun bulunduğu diskteki boş yer (bayt); bilinmiyorsa çok büyük bir sayı.</summary>
    public static long BosYer(string yol)
    {
        try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(yol))).AvailableFreeSpace; } catch { return long.MaxValue; }
    }
}

/// <summary>Kullanıcı ayarları (%APPDATA%\TurkceYama\ayarlar2.json).</summary>
public sealed class Ayarlar
{
    public string VeriKlasoru { get; set; } = "";
    /// <summary>Steam dışındaki, elle eklenmiş oyun klasörleri.</summary>
    public List<string> EkOyunlar { get; set; } = new();
    public bool Gorseller { get; set; } = true;
    public bool KendisiDenesin { get; set; } = true;
    /// <summary>Karakterlerin oyuncuya hitabı: "oto" (oyunun tonuna göre), "sen", "siz".</summary>
    public string Hitap { get; set; } = "oto";
    /// <summary>Küfür/argo: "aynen" (kaynaktaki sertlikte) ya da "yumusak".</summary>
    public string Argo { get; set; } = "aynen";

    static Ayarlar _simdiki;
    static string Dosya => Path.Combine(Yollar.Ayar, "ayarlar2.json");
    public static Ayarlar Simdiki => _simdiki ??= Yukle();

    static Ayarlar Yukle()
    {
        try { if (File.Exists(Dosya)) return JsonSerializer.Deserialize<Ayarlar>(File.ReadAllText(Dosya)) ?? new(); } catch { }
        return new();
    }

    public void Kaydet()
    {
        var g = Dosya + ".yeni";
        File.WriteAllText(g, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        File.Move(g, Dosya, true);
    }
}

/// <summary>Uzun işlerin günlüğü ve ilerlemesi. Arayüz, komut satırı ve alt süreç aynı sınıfı dinler.</summary>
public sealed class Gunluk
{
    public enum Duzey { Bilgi, Iyi, Uyari, Hata, Ayrinti }
    public event Action<Duzey, string> Satir;
    public event Action<string, double> Asama;     // aşama adı, 0..1 (NaN: belirsiz)

    public void Yaz(string s, Duzey d = Duzey.Bilgi) => Satir?.Invoke(d, s);
    public void Iyi(string s) => Yaz(s, Duzey.Iyi);
    public void Uyar(string s) => Yaz(s, Duzey.Uyari);
    public void Hata(string s) => Yaz(s, Duzey.Hata);
    public void Ayrinti(string s) => Yaz(s, Duzey.Ayrinti);
    public void Ilerle(string asama, double oran) => Asama?.Invoke(asama, oran);

    /// <summary>Arayüzün alt süreci için: her olay tek satır JSON.</summary>
    public static Gunluk Json()
    {
        var g = new Gunluk(); var k = new object(); long son = 0; string sonA = null; void Y(object o) { var s = JsonSerializer.Serialize(o); lock (k) { Console.Out.WriteLine(s); Console.Out.Flush(); } }
        g.Satir += (d, s) => Y(new { t = "yaz", d = d.ToString(), m = s }); g.Asama += (a, o) => { long z = Environment.TickCount64; if (a == sonA && z - son < 120 && o < 0.999) return; son = z; sonA = a; Y(new { t = "ilerle", m = a, o = double.IsNaN(o) ? -1 : o }); }; return g;
    }

    /// <summary>Komut satırı için: her şeyi konsola yazar.</summary>
    public static Gunluk Konsol(bool ayrintili = false)
    {
        var g = new Gunluk(); string son = null; double sonOran = -1;
        g.Satir += (d, s) => { if (d != Duzey.Ayrinti || ayrintili) Console.WriteLine((d switch { Duzey.Iyi => "✔ ", Duzey.Uyari => "! ", Duzey.Hata => "✖ ", Duzey.Ayrinti => "  · ", _ => "  " }) + s); };
        g.Asama += (a, o) => { if (a != son || o - sonOran >= 0.1) { son = a; sonOran = o; Console.WriteLine(double.IsNaN(o) ? $"[{a}]" : $"[{a}] %{o * 100:0}"); } };
        return g;
    }
}

/// <summary>Dış program çalıştırma.</summary>
public static class Surec
{
    /// <summary>Programı çalıştırıp çıktısını döndürür; sıfırdan farklı çıkış kodunda hata fırlatır.</summary>
    public static string Calistir(string exe, IEnumerable<string> arg, CancellationToken iptal = default, string klasor = null)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = klasor ?? Path.GetDirectoryName(exe),
        };
        foreach (var a in arg) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        using var _ = iptal.Register(() => { try { p.Kill(true); } catch { } });
        var hata = p.StandardError.ReadToEndAsync(); var cikti = p.StandardOutput.ReadToEnd(); p.WaitForExit();
        iptal.ThrowIfCancellationRequested();
        if (p.ExitCode != 0) throw new Exception($"{Path.GetFileName(exe)} başarısız ({p.ExitCode}): {Kisalt(hata.Result + cikti, 600)}");
        return cikti + hata.Result;
    }
    static string Kisalt(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}
