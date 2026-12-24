using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using TurkceYama.Ceviri;
using TurkceYama.Isler;
using TurkceYama.Motorlar;

namespace TurkceYama.Arayuz;

public partial class AnaPencere : Window
{
    readonly ObservableCollection<OyunOge> _oyunlar = new(); readonly Dictionary<OyunOge, IsYurutucu> _isler = new(); readonly Queue<OyunOge> _sira = new(); OyunOge _secili; IsYurutucu _suren; ICollectionView _gorunum; List<CeviriSatiri> _ceviri = new(); bool _yukleniyor;
    static Brush B(string s) => (Brush)Application.Current.FindResource(s);

    public AnaPencere()
    {
        InitializeComponent(); _gorunum = CollectionViewSource.GetDefaultView(_oyunlar); _gorunum.Filter = o => ((OyunOge)o).Ad.Contains(ara.Text.Trim(), StringComparison.CurrentCultureIgnoreCase); liste.ItemsSource = _gorunum; CeviriSatiri.Degisen = CeviriDuzeltildi; ResimOge.Degisen = ResimDegisti; Loaded += async (_, _) => { await OyunlariYukle(); if (!Gorsel.Ocr.Kullanilabilir) EksikBilesen(); _yeni = await Guncelleme.Bak(false, default); if (_yeni != null) { guncel.Content = $"Yeni sürüm {_yeni.No} — güncelle"; guncel.Visibility = Visibility.Visible; } }; StateChanged += (_, _) => { kok.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : default; buyut.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922"; };
        Closing += (_, e) => { _canli?.Close(); if (_suren == null) return; if (MessageBox.Show(this, $"{_suren.Oge.Ad} için iş sürüyor. Kapatırsan durur; yapılan çeviriler saklanır, sonra kaldığı yerden sürer. Kapatılsın mı?", "Türkçe Yama", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) { e.Cancel = true; return; } bool yaziyor = _suren.Adim == "kur"; var o = _suren.Oge.O; _suren.Durdur(); if (yaziyor) { Thread.Sleep(600); try { if (Yedek.Kurulu(o.Kok)) new Yedek(o.Kok).GeriAl(); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { } } };
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h); [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int n);
    public static void VarOlaniGetir() { using var ben = Process.GetCurrentProcess(); foreach (var p in Process.GetProcessesByName(ben.ProcessName)) if (p.Id != ben.Id && p.MainWindowHandle != IntPtr.Zero) { ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); } }

    /// <summary>Resim okuyucu Microsoft Visual C++ çalışma zamanı ister; oyun bilgisayarlarının çoğunda vardır, yoksa resmî indirme adresi önerilir.</summary>
    void EksikBilesen()
    {
        if (MessageBox.Show(this, "Bu bilgisayarda Microsoft Visual C++ çalışma zamanı kurulu değil. Oyunların metinleri yine çevrilir, ama resimlerdeki yazılar ve canlı çeviri çalışmaz.\n\nMicrosoft'un kurulum dosyası indirilsin mi? Kurduktan sonra Türkçe Yama'yı yeniden aç.", "Türkçe Yama", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes) try { Process.Start(new ProcessStartInfo(Gorsel.Ocr.EksikAdres) { UseShellExecute = true })?.Dispose(); } catch (Win32Exception) { }
    }
    Guncelleme.Surum _yeni;
    async void GuncelTik(object s, RoutedEventArgs e)
    {
        if (_yeni == null) return; if (_suren != null) { MessageBox.Show(this, "Bir oyunun işi sürüyor. Bitince güncelleyebilirsin.", "Türkçe Yama", MessageBoxButton.OK, MessageBoxImage.Information); return; } if (MessageBox.Show(this, $"Türkçe Yama {_yeni.No} indirilip kurulsun mu? ({_yeni.Boy / 1048576.0:N0} MB) Çevirilerin ve ayarların kalır.\n\n{(_yeni.Notlar?.Length > 700 ? _yeni.Notlar[..700] + "…" : _yeni.Notlar)}", "Türkçe Yama", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        guncel.IsEnabled = false; try { var x = await Guncelleme.Indir(_yeni, o => Dispatcher.BeginInvoke(() => guncel.Content = $"İndiriliyor %{o * 100:0}"), default); Guncelleme.Baslat(x); Application.Current.Shutdown(); } catch (Exception x) when (x is IOException or InvalidDataException or System.Net.Http.HttpRequestException or UnauthorizedAccessException or OperationCanceledException or Win32Exception) { guncel.IsEnabled = true; guncel.Content = "Güncelle"; MessageBox.Show(this, "Güncelleme yapılamadı: " + x.Message, "Türkçe Yama", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    // ================= oyun listesi =================
    async Task OyunlariYukle()
    {
        listeBos.Text = "Oyunlar aranıyor…"; listeBos.Visibility = _oyunlar.Count == 0 ? Visibility.Visible : Visibility.Collapsed; var l = await Task.Run(Oyunlar.Hepsi); var sec = _secili?.O.Kok; var eski = _oyunlar.ToDictionary(o => o.O.Kok, StringComparer.OrdinalIgnoreCase); _oyunlar.Clear(); foreach (var o in l) _oyunlar.Add(eski.TryGetValue(o.Kok, out var e) ? e : new OyunOge(o)); foreach (var o in _oyunlar.ToList()) if (_isler.GetValueOrDefault(o)?.Calisiyor != true) { if (await Task.Run(() => { try { return Turkcelestirici.YarimiGeriAl(o.O.Kok); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return false; } })) MessageBox.Show(this, $"{o.Ad} için önceki kurulum yarıda kesilmişti; oyun orijinal hâline döndürüldü. İstersen yeniden \"Türkçe Yap\" diyebilirsin, çeviriler duruyor.", "Türkçe Yama", MessageBoxButton.OK, MessageBoxImage.Information); o.Kurulu = Yedek.Kurulu(o.O.Kok); } listeBos.Visibility = _oyunlar.Count == 0 ? Visibility.Visible : Visibility.Collapsed; listeBos.Text = "Yüklü oyun bulunamadı. “Oyun ekle” ile oyunun klasörünü seçebilirsin."; if (sec != null) liste.SelectedItem = _oyunlar.FirstOrDefault(o => o.O.Kok.Equals(sec, StringComparison.OrdinalIgnoreCase));
    }
    void AraDegisti(object s, TextChangedEventArgs e) => _gorunum?.Refresh(); async void Yenile(object s, RoutedEventArgs e) => await OyunlariYukle();
    async void KlasorEkle(object s, RoutedEventArgs e) { var d = new Microsoft.Win32.OpenFolderDialog { Title = "Oyunun klasörünü seç" }; if (d.ShowDialog(this) == true) await Ekle(d.FolderName); }
    async void Birakildi(object s, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f) await Ekle(Directory.Exists(f[0]) ? f[0] : Path.GetDirectoryName(f[0])); }
    async Task Ekle(string k)
    {
        k = Path.GetFullPath(k); var o = await Task.Run(() => Oyunlar.Klasorden(k)); if (o.Motor == null) { MessageBox.Show(this, "Bu klasörde tanınan bir oyun bulunamadı. Oyunun exe dosyasının bulunduğu klasörü seçmeyi dene.", "Türkçe Yama", MessageBoxButton.OK, MessageBoxImage.Information); return; } var a = Ayarlar.Simdiki; if (!_oyunlar.Any(x => x.O.Kok.Equals(o.Kok, StringComparison.OrdinalIgnoreCase))) { a.EkOyunlar.Add(k); a.Kaydet(); await OyunlariYukle(); } liste.SelectedItem = _oyunlar.FirstOrDefault(x => x.O.Kok.Equals(o.Kok, StringComparison.OrdinalIgnoreCase));
    }

    // ================= oyun sayfası =================
    async void OyunSecildi(object s, SelectionChangedEventArgs e)
    {
        if (liste.SelectedItem is not OyunOge o) return; _secili = o; bos.Visibility = ayarSayfa.Visibility = Visibility.Collapsed; oyunSayfa.Visibility = Visibility.Visible; ad.Text = o.Ad; kapak.Source = null; SayfaYenile(); var is_ = _isler.GetValueOrDefault(o); IsBagla(is_); _ = CevirileriYukle(o); _ = ResimleriYukle(o); var r = await Task.Run(() => o.KapakBul(true)); if (_secili == o) kapak.Source = r;
        if (!o.Bakildi && o.O.Motor != null) { await Task.Run(() => { try { var d = Guvenlik.Denetle(o.O.Kok); o.Koruma = d.HileKorumasi; o.Kilit = d.Kilitli; o.Cevrimici = d.CevrimiciMi; if (!o.Kurulu) o.Resmi = o.O.Motor.ResmiTurkce(o.O); } catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException) { } o.Bakildi = true; }); if (_secili == o) SayfaYenile(); }
    }
    void Cip(string m, string renk = "Soluk") => cipler.Children.Add(new Border { Background = new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 8, 0), Child = new TextBlock { Text = m, Foreground = B(renk), FontSize = 12.5 } });
    void Bilgi(string m, string simge, string renk) { bilgiYazi.Text = m; bilgiSimge.Text = simge; bilgiSimge.Foreground = B(renk); }
    void SayfaYenile()
    {
        var o = _secili; if (o == null) return; cipler.Children.Clear(); if (o.O.Motor != null) Cip(o.O.Motor.Ad); Cip(o.O.Magaza); if (o.Kurulu) Cip("Türkçe kurulu", "Yesil"); if (o.Cevrimici) Cip("Çevrimiçi özellikli"); var i = _isler.GetValueOrDefault(o); bool cal = i?.Calisiyor == true, sirada = _sira.Contains(o); geriDon.Visibility = o.Kurulu && !cal ? Visibility.Visible : Visibility.Collapsed; oyna.IsEnabled = !cal; canli.Visibility = o.Koruma == null && !o.Kurulu ? Visibility.Visible : Visibility.Collapsed; canliYazi.Text = _canliOyun == o ? "Canlı çeviriyi kapat" : "Canlı çeviri"; ana.IsEnabled = !cal && o.O.Motor != null && o.Koruma == null && o.Kilit == null; ana.Content = sirada ? "Sıradan çıkar" : _suren != null && !cal ? "Sıraya ekle" : o.Kurulu ? "Yeniden Türkçe Yap" : o.Resmi != null ? "Yine de çevir" : "Türkçe Yap"; ilerleme.Visibility = cal ? Visibility.Visible : Visibility.Collapsed;
        if (o.O.Motor == null) Bilgi("Bu oyunun dosya yapısı tanınmadı, bu yüzden içine Türkçe yazılamıyor. Canlı çeviriyle oynayabilirsin: ekrandaki İngilizce yazıların yerinde Türkçesi görünür.", "\uE946", "Soluk"); else if (o.Koruma != null) Bilgi($"Bu oyunda {o.Koruma} hile koruması var. Dosyaları değiştirmek hesabının yasaklanmasına yol açabileceği için yama kurulmuyor.", "\uE72E", "Kirmizi"); else if (o.Kilit != null) Bilgi(o.Kilit, "\uE72E", "Kirmizi"); else if (cal) Bilgi("Bu pencereyi simge durumuna küçültebilirsin; iş arka planda sürer. Oyunu bu sırada açma.", "\uE946", "Soluk"); else if (sirada) Bilgi("Sırada. Önceki oyun bitince kendiliğinden başlayacak.", "\uE916", "Sari");
        else if (i is { Basarili: false } && i.SonHata != null) Bilgi(i.SonHata + "  Ayrıntılar Günlük sekmesinde.", "\uE783", "Kirmizi"); else if (o.Kurulu) { string not = i?.Notlar.Count > 0 ? "  " + string.Join("  ", i.Notlar.Distinct()) : ""; try { var k = new Yedek(o.O.Kok); int ez = k.Ezilen(); Bilgi(ez > 0 ? $"Oyun güncellenmiş: {ez} dosya yeniden İngilizce oldu. “Yeniden Türkçe Yap” yalnız yeni metinleri çevirir ve yamayı tazeler." : $"Türkçe kurulu: {k.K.Metin:N0} metin{(k.K.Tarih.Year > 2000 ? ", " + k.K.Tarih.ToString("d MMMM yyyy", new System.Globalization.CultureInfo("tr-TR")) : "")}. Değişen dosyaların asılları oyun klasöründeki {Yedek.KlasorAdi} içinde." + not, ez > 0 ? "\uE7BA" : "\uE73E", ez > 0 ? "Sari" : "Yesil"); } catch (Exception x) when (x is IOException or JsonException) { Bilgi("Yama kaydı okunamadı: " + x.Message, "\uE783", "Kirmizi"); } }
        else if (o.Resmi != null) Bilgi($"Bu oyunun resmî Türkçesi var ({o.Resmi}). Oyunun kendi dil ayarından Türkçeyi seçmen daha iyi olur.", "\uE73E", "Yesil"); else Bilgi(o.Bakildi ? "Hazır. “Türkçe Yap” deyince metinler bulunur, çevrilir ve oyunun içine yazılır; değişen her dosyanın aslı yedeklenir." + (o.Cevrimici ? " Oyunun ağ üzerinden gönderdiği metinlere dokunulmaz." : "") : "Oyun inceleniyor…", "\uE946", "Soluk");
    }
    static readonly (string kod, string ad)[] AdimAd = { ("cikar", "Metinleri bul"), ("cevir", "Çevir"), ("kur", "Oyuna yaz"), ("dene", "Dene") };
    void IsBagla(IsYurutucu i) { ilerleme.DataContext = i; gunluk.ItemsSource = i?.Gunluk; Adimlar(i); }
    void Adimlar(IsYurutucu i)
    {
        adimlar.Children.Clear(); if (i == null) return; int su = Array.FindIndex(AdimAd, a => a.kod == i.Adim); for (int n = 0; n < AdimAd.Length; n++) { if (AdimAd[n].kod == "dene" && !Ayarlar.Simdiki.KendisiDenesin) continue; bool bitti = n < su, simdi = n == su; var p = new StackPanel { Orientation = Orientation.Horizontal }; p.Children.Add(new TextBlock { Text = bitti ? "\uE73E" : simdi ? "\uE768" : "\uECCA", FontFamily = (FontFamily)FindResource("Simge"), Foreground = B(bitti ? "Yesil" : simdi ? "Vurgu2" : "Soluk"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center }); p.Children.Add(new TextBlock { Text = AdimAd[n].ad, Margin = new Thickness(8, 0, 0, 0), Foreground = B(simdi ? "Yazi" : "Soluk"), FontWeight = simdi ? FontWeights.SemiBold : FontWeights.Normal }); adimlar.Children.Add(p); } asamaYazi.Text = i.Asama;
    }

    // ================= iş =================
    void AnaTik(object s, RoutedEventArgs e)
    {
        var o = _secili; if (o == null) return; if (_sira.Contains(o)) { var k = _sira.Where(x => x != o).ToList(); _sira.Clear(); foreach (var x in k) _sira.Enqueue(x); o.Durum = null; SayfaYenile(); return; } if (_suren != null) { _sira.Enqueue(o); o.Durum = "Sırada"; SayfaYenile(); return; }
        if (!KaynakVar()) { if (MessageBox.Show(this, "Henüz bir çeviri kaynağı ayarlanmamış. En kolayı ücretsiz Google Gemini anahtarı: Ayarlar'da bağlantısı var, bir dakika sürer.\n\nAyarlar açılsın mı? (“Hayır” dersen yalnız bu bilgisayarda çalışan yerel model kullanılır; ilk seferde yaklaşık 1,3 GB indirir ve daha yavaştır.)", "Türkçe Yama", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) { AyarlarAc(null, null); return; } } _ = Yurut(o);
    }
    CanliPencere _canli; OyunOge _canliOyun;
    /// <summary>Canlı çeviriyi açar ya da kapatır.</summary>
    void CanliTik(object s, RoutedEventArgs e)
    {
        var o = _secili; if (o == null) return; if (_canli != null) { bool ayni = _canliOyun == o; _canli.Close(); if (ayni) return; } if (!KaynakVar()) { MessageBox.Show(this, "Canlı çeviri için internetteki kaynaklardan en az biri gerekiyor. Ayarlar'dan ücretsiz bir Google Gemini anahtarı ekleyebilirsin.", "Türkçe Yama", MessageBoxButton.OK, MessageBoxImage.Information); return; }
        if (!Gorsel.Ocr.Kullanilabilir) { EksikBilesen(); return; }
        var p = new CanliPencere(o.O, new Gunluk()); _canli = p; _canliOyun = o; p.Closed += (_, _) => { if (_canli == p) { _canli = null; _canliOyun = null; } SayfaYenile(); }; p.Kapanis += m => { if (_secili == o) Bilgi("Canlı çeviri açık. " + m + " Oyunu pencere ya da çerçevesiz tam ekran kipinde oyna; özel tam ekranda üstüne yazı çizilemez.", "\uE7B3", "Yesil"); }; p.Show(); SayfaYenile();
    }
    static bool KaynakVar() { var k = Kaynaklar.Yukle(); return Kaynaklar.Tanimlar.Any(t => t.AnahtarGerekli && k.Etkin(t.Kod) && k.Anahtar(t.Kod).Length > 0); }
    async Task Yurut(OyunOge o)
    {
        var i = _isler[o] = _suren = new IsYurutucu(o); i.PropertyChanged += (_, e) => { if (_secili == o && e.PropertyName is nameof(IsYurutucu.Adim) or nameof(IsYurutucu.Asama)) Adimlar(i); if (e.PropertyName == nameof(IsYurutucu.Adim) && i.Adim == "cevir" && _secili == o) _ = CevirileriYukle(o); }; o.Durum = "Çalışıyor"; if (_secili == o) { IsBagla(i); SayfaYenile(); } var a = Ayarlar.Simdiki; var arg = new List<string> { "tam", o.O.Kok }; if (!a.Gorseller) arg.Add("resimsiz"); if (!a.KendisiDenesin) arg.Add("denemesiz"); var is_ = i.Baslat(arg.ToArray()); if (_secili == o) SayfaYenile(); await is_;
        _suren = null; if (_secili == o) { SayfaYenile(); await CevirileriYukle(o); await ResimleriYukle(o); } if (!IsActive) Bildir(); if (_sira.TryDequeue(out var son)) { son.Durum = null; _ = Yurut(son); } else if (_secili != null) SayfaYenile();
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct FW { public int n; public IntPtr h; public uint f, c, t; } [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool FlashWindowEx(ref FW f); void Bildir() { var f = new FW { n = System.Runtime.InteropServices.Marshal.SizeOf<FW>(), h = new System.Windows.Interop.WindowInteropHelper(this).Handle, f = 3 | 12, c = 4 }; FlashWindowEx(ref f); }
    void Durdur(object s, RoutedEventArgs e) { if (_secili != null && _isler.TryGetValue(_secili, out var i) && i.Calisiyor) i.Durdur(); }
    async void GeriDon(object s, RoutedEventArgs e)
    {
        var o = _secili; if (o == null || MessageBox.Show(this, $"{o.Ad} orijinal hâline dönsün mü? Çevirilerin silinmez; istediğinde birkaç saniyede yeniden kurabilirsin.", "Türkçe Yama", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return; geriDon.IsEnabled = false; try { var (g, n) = await Task.Run(() => { if (Guvenlik.AcikOyun(o.O.Kok) is { } p) throw new InvalidOperationException($"Oyun açık ({p.ProcessName}). Kapatıp yeniden dene."); return new Yedek(o.O.Kok).GeriAl(); }); _isler.Remove(o); o.Kurulu = Yedek.Kurulu(o.O.Kok); SayfaYenile(); Bilgi($"Oyun orijinal hâline döndü ({g} dosya){(n > 0 ? $"; {n} dosya oyun güncellendiği için zaten yeniydi" : "")}.", "\uE73E", "Yesil"); } catch (Exception x) when (x is IOException or UnauthorizedAccessException or InvalidOperationException) { MessageBox.Show(this, x.Message, "Türkçe Yama", MessageBoxButton.OK, MessageBoxImage.Warning); } finally { geriDon.IsEnabled = true; }
    }
    void OyunuAc(object s, RoutedEventArgs e) { if (_secili?.O is not { } o) return; try { if (o.Magaza == "Steam" && o.Kimlik != null) Process.Start(new ProcessStartInfo("steam://rungameid/" + o.Kimlik) { UseShellExecute = true }); else { var x = o.Motor?.BaslatilacakExe(o) ?? o.Exe ?? o.Exeler.FirstOrDefault(); if (x == null) { MessageBox.Show(this, "Oyunun çalıştırılacak dosyası bulunamadı.", "Türkçe Yama"); return; } Process.Start(new ProcessStartInfo(x) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(x) }); } } catch (Win32Exception x) { MessageBox.Show(this, "Oyun açılamadı: " + x.Message, "Türkçe Yama"); } }

    // ================= çeviriler =================
    async Task CevirileriYukle(OyunOge o)
    {
        var l = await Task.Run(() => { if (!File.Exists(Path.Combine(Proje.KlasorYolu(o.O.Ad), "proje.db"))) return new List<CeviriSatiri>(); using var p = new Proje(o.O.Ad); var c = p.Ceviriler(); var g = new HashSet<(string, int)>(); var r = new List<CeviriSatiri>(); foreach (var m in p.Metinler()) { int sn = Proje.Sinif(m.Tur); if (!g.Add((m.Kaynak, sn))) continue; c.TryGetValue((m.Kaynak, sn), out var k); var x = new CeviriSatiri { Kaynak = m.Kaynak, Sinif = sn, Konusan = m.Konusan, Yer = m.Yer, Kaynakci = k?.Kaynakci, Sorun = k?.Sorun }; x.Sessiz(k?.Hedef ?? ""); r.Add(x); } return r; }); if (_secili != o) return; _ceviri = l; CeviriSuz(null, null);
    }
    void CeviriSuz(object s, RoutedEventArgs e) { if (ceviriler == null || ceviriBos == null) return; var a = ceviriAra.Text.Trim(); IEnumerable<CeviriSatiri> l = _ceviri; if (yalnizEksik.IsChecked == true) l = l.Where(x => string.IsNullOrEmpty(x.Hedef)); if (a.Length > 0) l = l.Where(x => x.Kaynak.Contains(a, StringComparison.OrdinalIgnoreCase) || x.Hedef?.Contains(a, StringComparison.CurrentCultureIgnoreCase) == true || x.Konusan?.Contains(a, StringComparison.OrdinalIgnoreCase) == true); ceviriler.ItemsSource = l.ToList(); int h = _ceviri.Count(x => !string.IsNullOrEmpty(x.Hedef)); ceviriOzet.Text = _ceviri.Count == 0 ? "" : $"{h:N0} / {_ceviri.Count:N0} çevrildi"; ceviriBos.Visibility = _ceviri.Count == 0 ? Visibility.Visible : Visibility.Collapsed; }
    async void CeviriDuzeltildi(CeviriSatiri x) { var o = _secili; if (o == null) return; await Task.Run(() => { using var p = new Proje(o.O.Ad); p.ElleYaz(x.Kaynak, x.Sinif, x.Hedef?.Trim()); }); if (_secili == o && _isler.GetValueOrDefault(o)?.Calisiyor != true) Bilgi("Düzeltmen kaydedildi. Oyunda görünmesi için “" + (o.Kurulu ? "Yeniden Türkçe Yap" : "Türkçe Yap") + "” düğmesine bas; elle yazdığın çevirilerin üstüne hiçbir zaman yazılmaz.", "\uE70F", "Sari"); }

    // ================= resimler =================
    async Task ResimleriYukle(OyunOge o)
    {
        _yukleniyor = true; var l = await Task.Run(() => { if (!File.Exists(Path.Combine(Proje.KlasorYolu(o.O.Ad), "proje.db"))) return new List<ResimOge>(); using var p = new Proje(o.O.Ad); var g = new HashSet<string>(); var r = new List<ResimOge>(); foreach (var v in p.Gorseller().Values.Where(v => v.Durum != "yok" && v.Kaynak != null).OrderBy(v => v.Dosya == null)) { if (!g.Add(v.Ozet)) continue; var k = JsonSerializer.Deserialize<ResimKaydi>(v.Kaynak); var once = Path.Combine(p.Klasor, "gorsel", v.Ozet + "_asil.png"); var x = new ResimOge { Kimlik = v.Ad, Ad = k.Ad ?? v.Ad, Yazi = string.Join(" / ", k.Blok.Select(b => string.Join(" ", b.L.Select(q => q.M)))), Once = File.Exists(once) ? once : null, Sonra = v.Dosya != null && File.Exists(v.Dosya) ? v.Dosya : null, Not = v.Durum switch { "elendi" => "Güvenle değiştirilemedi, orijinal kaldı", "kapali" => "Kapalı", "ayni" => "Ad ya da marka, olduğu gibi kaldı", _ => "Henüz işlenmedi" } }; x.Sessiz(v.Durum != "kapali"); r.Add(x); } return r; }); if (_secili == o) { resimler.ItemsSource = l; resimBos.Visibility = l.Count == 0 ? Visibility.Visible : Visibility.Collapsed; } _yukleniyor = false;
    }
    void ResimTik(object s, MouseButtonEventArgs e) { if ((s as FrameworkElement)?.DataContext is ResimOge r) r.Eski = !r.Eski; }
    async void ResimDegisti(ResimOge r) { var o = _secili; if (o == null || _yukleniyor) return; await Task.Run(() => { using var p = new Proje(o.O.Ad); var l = p.Gorseller(); if (!l.TryGetValue(r.Kimlik, out var v)) return; foreach (var x in l.Values.Where(x => x.Ozet == v.Ozet)) p.GorselYaz(x with { Durum = r.Acik ? "yazi" : "kapali" }); }); Bilgi((r.Acik ? "Resim yeniden Türkçe olacak." : "Resim orijinal kalacak.") + " Oyuna uygulanması için “Yeniden Türkçe Yap” de.", "\uE70F", "Sari"); }
    void SekmeDegisti(object s, SelectionChangedEventArgs e) { }

    // ================= ayarlar ve pencere =================
    void AyarlarAc(object s, RoutedEventArgs e) { liste.SelectedItem = null; _secili = null; bos.Visibility = oyunSayfa.Visibility = Visibility.Collapsed; ayarSayfa.Visibility = Visibility.Visible; new AyarSayfasi(this, ayarIci).Kur(); }
    void Kucult(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized; void Buyut(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; void KapatTik(object s, RoutedEventArgs e) => Close();
}
