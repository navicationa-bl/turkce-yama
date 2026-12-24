using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TurkceYama.Motorlar;

namespace TurkceYama.Arayuz;

public abstract class Bildiren : INotifyPropertyChanged { public event PropertyChangedEventHandler PropertyChanged; protected bool Koy<T>(ref T a, T d, [CallerMemberName] string ad = null) { if (EqualityComparer<T>.Default.Equals(a, d)) return false; a = d; PropertyChanged?.Invoke(this, new(ad)); return true; } public void Degisti(params string[] ad) { foreach (var x in ad) PropertyChanged?.Invoke(this, new(x)); } }

/// <summary>Soldaki listede bir oyun.</summary>
public sealed class OyunOge : Bildiren
{
    public readonly Oyun O; public OyunOge(Oyun o) { O = o; _kurulu = Yedek.Kurulu(o.Kok); }
    public string Ad => O.Ad; public string Alt => O.Motor == null ? "Motoru tanınmadı" : O.Motor.Ad + (O.Magaza is "Klasör" ? "" : " · " + O.Magaza); bool _kurulu; public bool Kurulu { get => _kurulu; set { if (Koy(ref _kurulu, value)) Degisti(nameof(Rozet), nameof(RozetRenk)); } }
    string _durum; /** çalışırken: "%42", "Sırada" */ public string Durum { get => _durum; set { if (Koy(ref _durum, value)) Degisti(nameof(Rozet), nameof(RozetRenk)); } } public string Rozet => _durum ?? (_kurulu ? "Türkçe" : ""); public Brush RozetRenk => (Brush)Application.Current.FindResource(_durum != null ? "Sari" : "Yesil");
    ImageSource _resim; bool _arandi; public ImageSource Resim { get { if (!_arandi) { _arandi = true; Task.Run(() => { var r = KapakBul(false); if (r != null) Application.Current?.Dispatcher.BeginInvoke(() => { _resim = r; Degisti(nameof(Resim)); }); }); } return _resim; } }
    /// <summary>Steam'in kendi resim önbelleğindeki kapak; yoksa exe simgesi.</summary>
    public ImageSource KapakBul(bool genis)
    {
        if (O.Magaza == "Steam" && Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") is string s) { var k = Path.Combine(s, "appcache", "librarycache"); var ad = genis ? new[] { "library_hero.jpg", "header.jpg", "library_header.jpg" } : new[] { "library_600x900.jpg", "library_capsule.jpg", "header.jpg", "library_header.jpg" }; foreach (var a in ad) { var y = Path.Combine(k, O.Kimlik + "_" + a); if (File.Exists(y)) return Yukle(y, genis ? 1400 : 96); var d = Path.Combine(k, O.Kimlik); if (Directory.Exists(d) && Directory.EnumerateFiles(d, a, SearchOption.AllDirectories).FirstOrDefault() is { } z) return Yukle(z, genis ? 1400 : 96); } }
        if (genis) return null; try { var exe = O.Exe ?? O.Exeler.FirstOrDefault(); if (exe == null) return null; var bi = new SHFILEINFO(); if (SHGetFileInfo(exe, 0, ref bi, System.Runtime.InteropServices.Marshal.SizeOf<SHFILEINFO>(), 0x100) == IntPtr.Zero || bi.h == IntPtr.Zero) return null; var r = Imaging.CreateBitmapSourceFromHIcon(bi.h, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); r.Freeze(); DestroyIcon(bi.h); return r; } catch (Exception e) when (e is IOException or ArgumentException) { return null; }
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)] struct SHFILEINFO { public IntPtr h; public int i; public uint a; [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 260)] public string ad; [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 80)] public string tur; } [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string y, uint a, ref SHFILEINFO b, int n, uint f); [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    public static BitmapSource Yukle(string y, int en) { try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; if (en > 0) b.DecodePixelWidth = en; b.UriSource = new Uri(y); b.EndInit(); b.Freeze(); return b; } catch (Exception e) when (e is IOException or NotSupportedException or FileFormatException) { return null; } }
    /// <summary>Arka planda öğrenilenler: resmî Türkçe, hile koruması.</summary>
    public string Resmi, Koruma, Kilit; public bool Cevrimici, Bakildi;
}

public sealed record GunlukSatir(string Saat, string Metin, Brush Renk);

/// <summary>Bir oyunun işini alt süreçte yürütür ve olaylarını arayüze taşır.</summary>
public sealed class IsYurutucu : Bildiren
{
    public readonly OyunOge Oge; public readonly ObservableCollection<GunlukSatir> Gunluk = new(); public readonly List<string> Notlar = new(); Process _p; bool _durdur; readonly Stopwatch _z = new(); double _asBas; TimeSpan _asZ; public readonly DateTime Bas = DateTime.Now; public IsYurutucu(OyunOge o) { Oge = o; }
    string _adim = ""; public string Adim { get => _adim; private set => Koy(ref _adim, value); } string _asama = "Hazırlanıyor"; public string Asama { get => _asama; private set => Koy(ref _asama, value); } double _oran = -1; public double Oran { get => _oran; private set { if (Koy(ref _oran, value)) Degisti(nameof(Belirsiz), nameof(Yuzde)); } } public bool Belirsiz => _oran < 0; public double Yuzde => Math.Max(0, _oran) * 100; string _kalan = ""; public string Kalan { get => _kalan; private set => Koy(ref _kalan, value); } public bool Calisiyor { get; private set; } public bool Basarili { get; private set; } public string Goruntu; public string SonHata; public event Action Bitti;
    static Brush B(string s) => (Brush)Application.Current.FindResource(s);
    /// <summary>Alt süreç sayıları 9,893 biçiminde yazar.</summary>
    static string Sayi(string s) => System.Text.RegularExpressions.Regex.Replace(s, @"(?<=\d),(?=\d{3}(?!\d))", ".");
    public void Ekle(string m, string d = "Bilgi") { m = Sayi(m); Gunluk.Add(new(DateTime.Now.ToString("HH:mm:ss"), m, B(d switch { "Iyi" => "Yesil", "Uyari" => "Sari", "Hata" => "Kirmizi", "Ayrinti" => "Soluk", _ => "Yazi" }))); if (Gunluk.Count > 3000) Gunluk.RemoveAt(0); if (d == "Hata") SonHata = m; }

    public async Task Baslat(params string[] arg)
    {
        Calisiyor = true; _z.Start(); var ps = new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 }; ps.ArgumentList.Add("is"); foreach (var a in arg) ps.ArgumentList.Add(a); ps.ArgumentList.Add("--json"); ps.ArgumentList.Add("--ayrinti"); int kod = -1; try
        {
            _p = Process.Start(ps); SurecGrubu.Ekle(_p); var hata = _p.StandardError.ReadToEndAsync(); string s; while ((s = await _p.StandardOutput.ReadLineAsync()) != null) Isle(s); await _p.WaitForExitAsync(); kod = _p.ExitCode; var h = await hata; if (kod != 0 && !_durdur && h.Trim().Length > 0) Ekle(h.Trim().Split('\n')[0], "Hata");
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException) { Ekle(e.Message, "Hata"); }
        // oyuna yazarken durdurulduysa yarım yama bırakılmaz
        if (_durdur && Adim == "kur" && Yedek.Kurulu(Oge.O.Kok)) { try { await Task.Run(() => new Yedek(Oge.O.Kok).GeriAl()); Ekle("Durduruldu; oyun orijinal hâline döndü.", "Uyari"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Ekle("Orijinale dönülemedi: " + e.Message, "Hata"); } } else if (_durdur) Ekle("Durduruldu. Yapılan çeviriler saklandı; yeniden başlatınca kaldığı yerden sürer.", "Uyari"); Basarili = kod == 0 && !_durdur; Calisiyor = false; Oge.Durum = null; Oge.Kurulu = Yedek.Kurulu(Oge.O.Kok); Bitti?.Invoke();
    }
    public void Durdur() { _durdur = true; try { _p?.Kill(true); } catch (InvalidOperationException) { } }
    void Isle(string s)
    {
        if (s.Length < 2 || s[0] != '{') { if (s.Trim().Length > 0) Ekle(s, "Ayrinti"); return; } try
        {
            using var d = JsonDocument.Parse(s); var r = d.RootElement; var m = r.GetProperty("m").GetString(); if (r.GetProperty("t").GetString() == "ilerle") { if (m != Asama) { Asama = m; _asBas = r.GetProperty("o").GetDouble(); _asZ = _z.Elapsed; } Oran = r.GetProperty("o").GetDouble(); Oge.Durum = Oran >= 0 && Adim == "cevir" ? $"%{Oran * 100:0}" : "Çalışıyor"; double gec = Oran - _asBas, sn = (_z.Elapsed - _asZ).TotalSeconds; Kalan = Oran > 0 && gec > 0.02 && sn > 8 ? Sure(sn / gec * (1 - Oran)) : ""; return; }
            if (m.StartsWith("@adim ")) { Adim = m[6..]; Asama = Adim switch { "cikar" => "Metinler bulunuyor", "cevir" => "Çevriliyor", "kur" => "Oyuna yazılıyor", "dene" => "Oyun deneniyor", _ => Asama }; Oran = -1; Kalan = ""; _asBas = 0; _asZ = _z.Elapsed; return; } if (m.StartsWith("@goruntu ")) { Goruntu = m[9..]; return; } if (m.StartsWith("@not ")) { Notlar.Add(m[5..]); Ekle(m[5..]); return; } Ekle(m, r.GetProperty("d").GetString());
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { Ekle(s, "Ayrinti"); }
    }
    static string Sure(double sn) => sn < 50 ? "bir dakikadan az kaldı" : sn < 3600 ? $"yaklaşık {Math.Ceiling(sn / 60):0} dakika kaldı" : $"yaklaşık {sn / 3600:0.#} saat kaldı";
}

/// <summary>Çeviri tablosunda bir satır.</summary>
public sealed class CeviriSatiri : Bildiren { public string Kaynak { get; init; } public int Sinif { get; init; } public string Konusan { get; init; } public string Yer { get; init; } public string Kaynakci { get; set; } public string Sorun { get; init; } string _h; public string Hedef { get => _h; set { if (Koy(ref _h, value)) Degisen?.Invoke(this); } } public static Action<CeviriSatiri> Degisen; public void Sessiz(string h) { _h = h; } }
/// <summary>Resimler sekmesinde bir kart.</summary>
public sealed class ResimOge : Bildiren { public string Kimlik { get; init; } public string Ad { get; init; } public string Yazi { get; init; } public string Once { get; init; } public string Sonra { get; init; } public string Not { get; init; } bool _acik; public bool Acik { get => _acik; set { if (Koy(ref _acik, value)) Degisen?.Invoke(this); } } public static Action<ResimOge> Degisen; public void Sessiz(bool a) => _acik = a; bool _eski; public bool Eski { get => _eski; set { if (Koy(ref _eski, value)) Degisti(nameof(Goster), nameof(Etiket)); } } ImageSource _o, _s; public ImageSource Goster => _eski || Sonra == null ? _o ??= Once == null ? null : OyunOge.Yukle(Once, 420) : _s ??= OyunOge.Yukle(Sonra, 420); public string Etiket => Sonra == null ? Not : _eski ? "Orijinal" : "Türkçe"; }
