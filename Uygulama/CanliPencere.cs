using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TurkceYama.Isler;
using TurkceYama.Motorlar;

namespace TurkceYama.Arayuz;

/// <summary>Oyunun üstünde duran, tıklamaları geçiren saydam pencere: okunan İngilizce yazıların yerine, aynı zemin ve renkle Türkçesini gösterir.</summary>
sealed class CanliPencere : Window
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int n); [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int n, int v); [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RC r); [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref PT p); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr a, int x, int y, int w, int b, uint f); [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow(); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h); struct RC { public int L, T, R, B; } struct PT { public int X, Y; }
    readonly Canvas _c = new(); readonly CanliCevirmen _v; readonly CancellationTokenSource _iptal = new(); readonly DispatcherTimer _z = new() { Interval = TimeSpan.FromMilliseconds(60) }; readonly TextBlock _durum = new() { Foreground = Brushes.White, FontSize = 14 }; readonly Border _etiket; DateTime _etiketSon; IntPtr _ben; IReadOnlyList<CanliCevirmen.Kutu> _l = Array.Empty<CanliCevirmen.Kutu>(); (int, int, int, int) _yer; readonly bool _hepUstte;
    public event Action<string> Kapandi; string _son;

    public CanliPencere(Oyun o, Gunluk g, bool hepUstte = false)
    {
        _hepUstte = hepUstte; Title = "Türkçe Yama Canlı Çeviri"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true; ShowActivated = false; ResizeMode = ResizeMode.NoResize; Focusable = false; Left = Top = -4000; Width = Height = 10; _etiket = new Border { Background = new SolidColorBrush(Color.FromArgb(0xD8, 0x14, 0x18, 0x1F)), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 7, 14, 8), Child = _durum, Visibility = Visibility.Collapsed }; Canvas.SetLeft(_etiket, 16); Canvas.SetTop(_etiket, 16); Panel.SetZIndex(_etiket, 9); _c.Children.Add(_etiket); Content = _c;
        _v = new CanliCevirmen(o, g); _v.Degisti += l => Dispatcher.BeginInvoke(() => { _l = l; Ciz(); }); _v.Durum += s => Dispatcher.BeginInvoke(() => Durum(s)); _z.Tick += (_, _) => Izle(); SourceInitialized += (_, _) => { _ben = new WindowInteropHelper(this).Handle; SetWindowLong(_ben, -20, GetWindowLong(_ben, -20) | 0x20 | 0x80 | 0x80000 | 0x08000000); };
        Loaded += (_, _) => { _z.Start(); _ = Calis(); }; Closed += (_, _) => { _z.Stop(); _iptal.Cancel(); };
    }
    async Task Calis() { try { await Task.Run(() => _v.Calis(_iptal.Token)); } catch (OperationCanceledException) { } catch (Exception e) when (e is not OutOfMemoryException) { _son = e.Message; } finally { _v.Dispose(); Kapandi?.Invoke(_son); if (!_iptal.IsCancellationRequested) Close(); } }
    void Durum(string s) { _son = s; _durum.Text = s; _etiket.Visibility = Visibility.Visible; _etiketSon = DateTime.Now.AddSeconds(4); Kapanis?.Invoke(s); } public event Action<string> Kapanis;

    /// <summary>Oyun penceresini izler: taşınınca, küçülünce ya da arkaya düşünce uyum sağlar.</summary>
    void Izle()
    {
        if (_etiket.Visibility == Visibility.Visible && DateTime.Now > _etiketSon) _etiket.Visibility = Visibility.Collapsed; var h = _v.Pencere; bool gor = h != IntPtr.Zero && IsWindowVisible(h) && (_hepUstte || GetForegroundWindow() == h); if (!gor) { if (Opacity > 0) Opacity = 0; return; } GetClientRect(h, out var r); var p = new PT(); ClientToScreen(h, ref p); var y = (p.X, p.Y, r.R, r.B); if (y != _yer) { _yer = y; SetWindowPos(_ben, new IntPtr(-1), p.X, p.Y, r.R, r.B, 0x10); Ciz(); } if (Opacity < 1) Opacity = 1;
    }
    static SolidColorBrush F((byte r, byte g, byte b) c) => new(Color.FromRgb(c.r, c.g, c.b));
    void Ciz()
    {
        for (int i = _c.Children.Count - 1; i >= 0; i--) if (!ReferenceEquals(_c.Children[i], _etiket)) _c.Children.RemoveAt(i); var dpi = VisualTreeHelper.GetDpi(this); double k = 1 / dpi.DpiScaleX; double en = _yer.Item3 * k; foreach (var b in _l)
        {
            double w = b.En * k, h = b.Boy * k, pay = Math.Max(2, b.Punto * k * 0.12), azami = Math.Min(Math.Max(w * 1.3, w + b.Punto * k), en - b.X * k); double punto = Math.Clamp(b.Punto * k * 0.82, 9, 90); FormattedText T(double p, double g) => new(b.Metin, new System.Globalization.CultureInfo("tr-TR"), FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), p, Brushes.White, dpi.PixelsPerDip) { MaxTextWidth = Math.Max(20, g) };
            double g1 = w + pay * 2; var ft = T(punto, g1); while (punto > 9 && ft.Height > h * 1.18 + pay) { if (g1 < azami) g1 = Math.Min(azami, g1 + w * 0.1); else punto *= 0.94; ft = T(punto, g1); } double yuk = Math.Max(h, ft.Height); bool orta = Math.Abs((b.X + b.En / 2) * k - en / 2) < en * 0.12; double x = b.X * k - pay - (orta ? (g1 - w - pay * 2) / 2 : 0);
            var kutu = new Border { Background = F(b.Zemin), CornerRadius = new CornerRadius(Math.Min(4, h * 0.15)), Width = g1 + pay, Height = yuk + pay, Child = new TextBlock { Text = b.Metin, Foreground = F(b.Renk), FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.SemiBold, FontSize = punto, TextWrapping = TextWrapping.Wrap, TextAlignment = orta ? TextAlignment.Center : TextAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(pay, 0, 0, 0) } }; Canvas.SetLeft(kutu, Math.Max(0, x)); Canvas.SetTop(kutu, Math.Max(0, b.Y * k - (yuk - h) / 2 - pay / 2)); _c.Children.Add(kutu);
        }
    }
}
