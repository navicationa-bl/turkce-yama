using System.Windows;

namespace TurkceYama.Arayuz;

public partial class Uygulama : Application
{
    public Uygulama() { DispatcherUnhandledException += (_, e) => { e.Handled = true; try { File.AppendAllText(Path.Combine(Yollar.Ayar, "hata.txt"), $"{DateTime.Now:g} {e.Exception}\n\n"); } catch (IOException) { } MessageBox.Show("Beklenmeyen bir hata oldu: " + e.Exception.Message + "\n\nAyrıntı: " + Path.Combine(Yollar.Ayar, "hata.txt"), "Türkçe Yama", MessageBoxButton.OK, MessageBoxImage.Warning); }; }
}
