using System.Windows;

namespace TurkceYama.Arayuz;

/// <summary>Aynı exe iki iş görür: arayüz ve ("is" ile başlatılınca) arayüzün işlerini yapan alt süreç. Ağır iş ayrı süreçte olduğu için pencere donmaz, bitince bellek geri verilir.</summary>
static class Program
{
    [STAThread]
    static int Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "is") { using var c = new CancellationTokenSource(); Console.CancelKeyPress += (_, e) => { e.Cancel = true; c.Cancel(); }; return TurkceYama.Isler.Komut.Calistir(a[1..], c.Token).GetAwaiter().GetResult(); }
        if (a.Length > 2 && a[0] == "guncelle") { if (Guncelleme.Uygula(a[1], int.Parse(a[2])) is { } sorun) MessageBox.Show("Güncelleme kurulamadı, eski sürüm olduğu gibi duruyor.\n\n" + sorun, "Türkçe Yama", MessageBoxButton.OK, MessageBoxImage.Warning); Guncelleme.Ac(a[1]); return 0; } if (a.Length > 1 && a[0] == "canli") { var cu = new Uygulama(); cu.InitializeComponent(); var cp = new CanliPencere(Motorlar.Oyunlar.Klasorden(a[1]), new Gunluk(), a.Contains("--ustte")); cp.Closed += (_, _) => cu.Shutdown(); cu.Run(cp); return 0; }
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.DefaultThreadCurrentCulture = new("tr-TR"); using var tek = new Mutex(true, "TurkceYama2_tek", out bool ilk); if (!ilk && !a.Contains("--ikinci")) { AnaPencere.VarOlaniGetir(); return 0; } var u = new Uygulama(); u.InitializeComponent(); return u.Run(new AnaPencere());
    }
}
