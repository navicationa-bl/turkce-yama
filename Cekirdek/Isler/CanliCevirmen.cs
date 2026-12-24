using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;
using TurkceYama.Gorsel;
using TurkceYama.Motorlar;

namespace TurkceYama.Isler;

/// <summary>
/// Canlı çeviri: oyunun penceresindeki İngilizce yazılar okunur, çevrilir ve yerleri ile renkleriyle birlikte bildirilir; üstüne çizme işi arayüzündür. Oyunun dosyalarına ve
/// belleğine dokunulmaz. Dosyaları çevrilemeyen oyunlar içindir; çeviriler projede saklanır, aynı yazı ikinci kez beklemez.
/// </summary>
public sealed class CanliCevirmen : IDisposable
{
    /// <summary>Ekranda gösterilecek yazı: pencere içindeki yeri (piksel), Türkçesi, zemin ve yazı rengi.</summary>
    public sealed record Kutu(float X, float Y, float En, float Boy, float Punto, string Metin, string Kaynak, (byte r, byte g, byte b) Zemin, (byte r, byte g, byte b) Renk);
    readonly Oyun _o; readonly Gunluk _g; readonly Proje _p; readonly Ocr _ocr = new(); readonly List<Saglayici> _s; readonly ConcurrentDictionary<string, string> _hazir = new(StringComparer.Ordinal); readonly HashSet<string> _istenen = new(StringComparer.Ordinal); readonly Queue<string> _son = new(); readonly SemaphoreSlim _tek = new(1);
    public IntPtr Pencere { get; private set; } public event Action<IReadOnlyList<Kutu>> Degisti; public event Action<string> Durum; ulong _iz; int _ayni; List<YaziBlogu> _blok = new(); byte[] _resim; int _en, _boy;

    public CanliCevirmen(Oyun o, Gunluk g, List<Saglayici> kaynaklar = null) { _o = o; _g = g; _p = new Proje(o.Ad); _s = kaynaklar ?? Kaynaklar.Yukle().Kur(g).Where(s => !s.Yerel).ToList(); foreach (var ((k, _), c) in _p.Ceviriler()) if (!string.IsNullOrEmpty(c.Hedef)) _hazir.TryAdd(Ad(k), c.Hedef); }
    public void Dispose() { _ocr.Dispose(); _p.Dispose(); foreach (var s in _s) s.Kapat(); }
    static string Ad(string s) => Regex.Replace(s, @"\s+", " ").Trim();

    /// <summary>Oyunun en büyük penceresi; oyun açık değilse sıfır.</summary>
    IntPtr PencereBul() { IntPtr en = IntPtr.Zero; long alan = 0; foreach (var p in OtoDeneme.Surecler(_o, DateTime.MinValue)) using (p) try { foreach (var w in OtoDeneme.Pencereler(p.Id)) if (w.en > 300 && w.boy > 200 && (long)w.en * w.boy > alan) { alan = (long)w.en * w.boy; en = w.h; } } catch (InvalidOperationException) { } return en; }

    public async Task Calis(CancellationToken iptal)
    {
        bool bulundu = false; int yok = 0; while (!iptal.IsCancellationRequested)
        {
            if (Pencere == IntPtr.Zero || yok > 0 && yok % 4 == 0) { var h = PencereBul(); if (h != Pencere) { Pencere = h; _iz = 0; } if (h == IntPtr.Zero) { if (bulundu) { Durum?.Invoke("Oyun kapandı."); Degisti?.Invoke(Array.Empty<Kutu>()); return; } Durum?.Invoke("Oyunun açılması bekleniyor…"); await Task.Delay(1200, iptal); continue; } if (!bulundu) { bulundu = true; Durum?.Invoke("Oyun bulundu, yazılar okunuyor."); } }
            var z = Stopwatch.StartNew(); if (!Kare(iptal)) yok++; else yok = 0; await Task.Delay((int)Math.Clamp(280 - z.ElapsedMilliseconds, 60, 280), iptal);
        }
    }
    /// <summary>Bir kare: görüntü değiştiyse ve durulduysa yazılar yeniden okunur.</summary>
    bool Kare(CancellationToken iptal)
    {
        var b = OtoDeneme.Pencereler0(Pencere); if (b is not (int en, int boy) || en < 200) return false; if (OtoDeneme.Cek(Pencere, en, boy) is not { } r) return false; var (p, w, h) = r; var iz = Iz(p, w, h); if (iz == _iz) { if (++_ayni == 1) Oku(p, w, h, iptal); return true; } _iz = iz; _ayni = 0; return true;
    }
    /// <summary>Görüntünün kaba izi: küçük ışık oynamaları yazıyı yeniden okutmaz.</summary>
    static ulong Iz(byte[] p, int w, int h) { ulong t = 1469598103934665603; for (int y = 0; y < 36; y++) for (int x = 0; x < 64; x++) { int a = 0, n = 0; for (int j = 0; j < 3; j++) for (int i = 0; i < 3; i++) { int k = (Math.Min(h - 1, (y * 3 + j) * h / 108) * w + Math.Min(w - 1, (x * 3 + i) * w / 192)) * 4; a += p[k] + p[k + 1] * 2 + p[k + 2]; n += 4; } t = (t ^ (ulong)(a / n / 14)) * 1099511628211; } return t; }

    /// <summary>Bir görüntüdeki yazıları okur, bilinenleri hemen gösterir, yenileri çevirmeye gönderir.</summary>
    public void Oku(byte[] p, int w, int h, CancellationToken iptal)
    {
        var l = YaziBlogu.Grupla(_ocr.Oku(p, w, h, iptal, true)).SelectMany(Ayir).Where(b => b.Satirlar.Average(s => s.Guven) > 0.7f && b.Boy >= 9 && Cevrilir(b.Metin)).ToList(); _blok = l; _resim = p; _en = w; _boy = h; Goster(); var yeni = l.Select(b => Ad(b.Metin)).Where(m => !_hazir.ContainsKey(m)).Distinct().ToList(); lock (_istenen) yeni = yeni.Where(_istenen.Add).ToList(); if (yeni.Count > 0) _ = Task.Run(() => Cevir(yeni, iptal), iptal);
    }
    /// <summary>Alt alta duran menü satırları paragraf değildir: her biri büyük harfle başlayan, noktasız kısa sözlerse ayrı ayrı çevrilir.</summary>
    internal static IEnumerable<YaziBlogu> Ayir(YaziBlogu b)
    {
        if (b.Satirlar.Count < 2) return new[] { b }; var l = b.Satirlar; float ara = Enumerable.Range(1, l.Count - 1).Average(i => l[i].Kutu.Top - l[i - 1].Kutu.Bottom) / b.Boy; bool hepBuyuk = b.Metin.Where(char.IsLetter).All(char.IsUpper); bool menu = l.All(s => { var t = s.Metin.Trim(); return t.Length > 0 && (char.IsUpper(t[0]) || char.IsDigit(t[0])) && t.Split(' ').Length <= 4 && !".,;…".Contains(t[^1]); });
        return menu && (!hepBuyuk || ara > 0.45f) ? l.Select(s => new YaziBlogu { Satirlar = { s } }) : new[] { b };
    }
    static bool Cevrilir(string s) { var m = s.Replace('\n', ' '); if (Suzgec.TurkceIzi(m) || !Suzgec.Metin(m, true)) return false; var k = Regex.Matches(m, @"[A-Za-z][A-Za-z']+").Select(x => x.Value).ToList(); int b = k.Count(x => x.Length > 2 ? Suzgec.IngilizceKelime(x) : x.ToUpperInvariant() is "NO" or "GO" or "ON" or "UP" or "OK" or "TO" or "IS" or "IT" or "OF" or "IN" or "WE" or "MY"); return b > 0 && b * 2 >= k.Count; }

    async Task Cevir(List<string> l, CancellationToken iptal)
    {
        await _tek.WaitAsync(iptal); try
        {
            string onceki; lock (_son) onceki = string.Join("\n", _son); foreach (var s in _s.Where(s => !s.Engelli).ToList())
                try
                {
                    string[] c; if (s.Sohbet)
                    {
                        var y = await s.Sor("You translate on-screen text of a video game from English to natural Turkish, in real time. The items were read by OCR: silently fix misread letters. Keep names, numbers and key names (E, SPACE). Buttons are short commands (\"Start\" = \"Başla\"). Reply with ONLY {\"t\":[{\"i\":1,\"tr\":\"...\"}]}.", JsonSerializer.Serialize(new { game = _o.Ad, earlier = onceki, items = l.Select((x, i) => new { i = i + 1, en = x }) }, Kunye.Duz), iptal); c = Cevirmen.CevapOku(y, l.Count);
                    }
                    else c = await s.Cevir(l, "video game", iptal);
                    var yaz = new List<(string, int, CeviriKaydi)>(); for (int i = 0; i < l.Count; i++) if (c?[i] is { Length: > 0 } t) { _hazir[l[i]] = t; yaz.Add((l[i], 0, new CeviriKaydi { Hedef = t, Kaynakci = "canli:" + s.Kod, Kalite = s.Kalite })); lock (_son) { _son.Enqueue(l[i] + " = " + t); while (_son.Count > 12) _son.Dequeue(); } }
                    _p.CeviriYaz(yaz); Goster(); return;
                }
                catch (KotaHatasi e) { s.Engelle(e.Sure, e.Message); } catch (Exception e) when (e is HttpRequestException or JsonException or YiginBuyuk or IOException || e is OperationCanceledException && !iptal.IsCancellationRequested) { _g.Ayrinti($"{s.Ad}: {e.Message}"); }
            lock (_istenen) foreach (var x in l) _istenen.Remove(x); Durum?.Invoke("Çeviri kaynakları şu an yanıt vermiyor; biraz sonra yeniden denenecek.");
        }
        finally { _tek.Release(); }
    }

    void Goster()
    {
        var p = _resim; var r = new List<Kutu>(); foreach (var b in _blok) { if (!_hazir.TryGetValue(Ad(b.Metin), out var t) || string.Equals(t, Ad(b.Metin), StringComparison.OrdinalIgnoreCase)) continue; var k = b.Kutu; var (z, y) = Renkler(p, _en, _boy, k); bool buyuk = b.Metin.Where(char.IsLetter).All(char.IsUpper); r.Add(new(k.Left, k.Top, k.Width, k.Height, b.Boy, buyuk ? t.ToUpper(new("tr-TR")) : t, b.Metin, z, y)); } Degisti?.Invoke(r);
    }
    /// <summary>Yazının zemini (kutunun kenarındaki baskın renk) ve yazının kendi rengi (zeminden en uzak baskın renk).</summary>
    static ((byte, byte, byte) zemin, (byte, byte, byte) yazi) Renkler(byte[] p, int w, int h, SkiaSharp.SKRect k)
    {
        int x0 = Math.Clamp((int)k.Left - 3, 0, w - 1), x1 = Math.Clamp((int)k.Right + 3, 0, w - 1), y0 = Math.Clamp((int)k.Top - 3, 0, h - 1), y1 = Math.Clamp((int)k.Bottom + 3, 0, h - 1); var kn = new List<int>(); void E(int x, int y) => kn.Add((y * w + x) * 4); for (int x = x0; x <= x1; x += 2) { E(x, y0); E(x, y1); } for (int y = y0; y <= y1; y += 2) { E(x0, y); E(x1, y); }
        byte Orta(IEnumerable<int> l, int q) { var s = l.Select(i => p[i + q]).Order().ToList(); return s.Count == 0 ? (byte)0 : s[s.Count / 2]; } var z = (Orta(kn, 0), Orta(kn, 1), Orta(kn, 2)); var ic = new List<(int i, int f)>(); for (int y = y0; y <= y1; y += Math.Max(1, (y1 - y0) / 24)) for (int x = x0; x <= x1; x += Math.Max(1, (x1 - x0) / 120)) { int i = (y * w + x) * 4; ic.Add((i, Math.Abs(p[i] - z.Item1) + Math.Abs(p[i + 1] - z.Item2) + Math.Abs(p[i + 2] - z.Item3))); } var uz = ic.OrderByDescending(q => q.f).Take(Math.Max(6, ic.Count / 12)).Select(q => q.i).ToList(); return (z, (Orta(uz, 0), Orta(uz, 1), Orta(uz, 2)));
    }
}
