using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TurkceYama;

/// <summary>
/// Oyun klasöründe yapılan her değişikliğin defteri. Kurallar:
///  - Orijinal dosya silinmez: aynı diskte &lt;oyun&gt;\TurkceYama_Yedek altına TAŞINIR, yerine yamalı dosya konur.
///  - Defter, dosyaya dokunulmadan ÖNCE diske yazılır; elektrik kesilse bile geri alma eksiksizdir.
///  - Geri alma birebir orijinali koyar. Oyun bu arada mağazadan güncellendiyse (dosya artık bizim yazdığımız değilse)
///    yeni dosyaya dokunulmaz, eskimiş yedek atılır.
/// Biçim, 1.x sürümünün kayit.json dosyasıyla uyumludur: eski kurulumlar da geri alınabilir.
/// </summary>
public sealed class Yedek
{
    public sealed class Girdi
    {
        public string Yol { get; set; }
        /// <summary>Yedek klasöründeki göreli yol; dosya oyunda yoktuysa (yeni eklendiyse) null.</summary>
        public string Yedek { get; set; }
        public long Boy { get; set; }
        public long Zaman { get; set; }
        public string Ozet { get; set; }
        public long AsilBoy { get; set; }
        public string AsilOzet { get; set; }
        /// <summary>Dosya yerinde değiştirildiyse yalnız ezilen baytların durduğu yedek (büyük paketlerde bütün dosya kopyalanmaz).</summary>
        public string Fark { get; set; }
        public long AsilZaman { get; set; }
        /// <summary>Değişikliğin türü (metin, yazıtipi, görsel): deneme aşaması sorunlu türü ayırıp geri alabilsin.</summary>
        public string Tur { get; set; }
    }
    public sealed class Icerik
    {
        public string Yontem { get; set; } = "dosya";
        public string Surum { get; set; }
        public string Motor { get; set; }
        public bool Tamam { get; set; }
        public int Metin { get; set; }
        public int Toplam { get; set; }
        public DateTime Tarih { get; set; }
        public List<Girdi> Dosyalar { get; set; } = new();
        public List<string> Klasorler { get; set; } = new();
        /// <summary>Oyunun, bizim eklediğimiz dosyalardan kendisinin ürettiği dosyalar (derlenmiş betik gibi): kaldırırken onlar da silinir.</summary>
        public List<string> Turetilen { get; set; } = new();
    }

    public const string KlasorAdi = "TurkceYama_Yedek";
    public readonly string Kok;
    public Icerik K { get; private set; } = new();
    public string Klasor => Path.Combine(Kok, KlasorAdi);
    string DefterYolu => Path.Combine(Klasor, "kayit.json");

    public static bool Kurulu(string kok) => kok != null && File.Exists(Path.Combine(kok, KlasorAdi, "kayit.json"));

    public Yedek(string oyunKok)
    {
        Kok = Path.GetFullPath(oyunKok);
        if (!File.Exists(DefterYolu)) return;
        K = JsonSerializer.Deserialize<Icerik>(File.ReadAllText(DefterYolu)) ?? new();
        YarimiTamamla();
    }

    /// <summary>Defter yazıldıktan sonra kesilen (elektrik, kapatma) dosya değişimini bitirir; defterle klasör hep aynı şeyi söyler.</summary>
    void YarimiTamamla()
    {
        foreach (var g in K.Dosyalar)
        {
            var yan = Tam(g) + ".ty_yeni"; if (!File.Exists(yan)) continue;
            if (new FileInfo(yan).Length != g.Boy) { File.Delete(yan); continue; }
            if (g.Yedek != null)
            {
                var y = Path.Combine(Klasor, g.Yedek);
                if (!File.Exists(y) && File.Exists(Tam(g))) { Directory.CreateDirectory(Path.GetDirectoryName(y)); Tasi(Tam(g), y); }
            }
            Tasi(yan, Tam(g), true);
        }
    }

    public void Kaydet()
    {
        Directory.CreateDirectory(Klasor);
        var g = DefterYolu + ".yeni";
        File.WriteAllText(g, JsonSerializer.Serialize(K, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
        Tasi(g, DefterYolu, true);
    }

    /// <summary>Dosyanın kısa özeti: boy + baş, orta ve son 256 KB. GB'lık dosyalarda da anında hesaplanır.</summary>
    static string Ozetle(string yol)
    {
        using var f = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        const int parca = 256 << 10; var t = new byte[parca];
        h.AppendData(BitConverter.GetBytes(f.Length));
        foreach (var yer in new[] { 0L, Math.Max(0, f.Length / 2 - parca / 2), Math.Max(0, f.Length - parca) }.Distinct())
        {
            f.Position = yer; int n = f.ReadAtLeast(t, parca, false); h.AppendData(t, 0, n);
        }
        return Convert.ToHexString(h.GetHashAndReset())[..32];
    }

    string Tam(Girdi g) => Path.Combine(Kok, g.Yol);

    /// <summary>Oyundaki dosya bizim yazdığımız dosya mı.</summary>
    bool Bizim(Girdi g)
    {
        var f = new FileInfo(Tam(g));
        if (!f.Exists || f.Length != g.Boy) return false;
        if (Math.Abs(f.LastWriteTimeUtc.Ticks - g.Zaman) < TimeSpan.TicksPerSecond * 3) return true;
        return g.Ozet != null && Ozetle(f.FullName) == g.Ozet;       // zaman damgası değişmiş ama içerik bizim
    }

    Girdi Bul(string yol)
    {
        var rel = Path.GetRelativePath(Kok, Path.GetFullPath(yol));
        return K.Dosyalar.FirstOrDefault(g => string.Equals(g.Yol, rel, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Dosyanın orijinali: yama kuruluysa yedekteki, değilse oyundaki. Dosyayı yama eklediyse null.
    /// Motorlar okumayı hep bunun üzerinden yapar; yamanın üstüne yama yazılmaz.
    /// </summary>
    public string Asil(string yol)
    {
        var g = Bul(yol); if (g == null || !Bizim(g)) return yol; if (g.Fark != null) throw new InvalidOperationException("Yerinde yamalı dosya AsilAc ile okunmalı: " + g.Yol);
        if (g.Yedek == null) return null;
        var y = Path.Combine(Klasor, g.Yedek);
        return File.Exists(y) ? y : yol;
    }

    /// <summary>Oyun bu dosyayı bizim eklediğimiz dosyadan üretecek; kurulumdan önce varsa bizim değildir, kaydedilmez.</summary>
    public void Turet(string yol) { var r = Path.GetRelativePath(Kok, Path.GetFullPath(yol)); if (File.Exists(yol) || K.Turetilen.Contains(r)) return; K.Turetilen.Add(r); Kaydet(); }

    // ================= yerinde değiştirme =================
    /// <summary>Dosyanın orijinal içeriği, salt okunur. Yerinde yamalanmış dosyada ezilen baytlar yedekten gelir.</summary>
    public Stream AsilAc(string yol)
    {
        var g = Bul(yol); FileStream Ac(string y) => new(y, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16); if (g?.Fark == null || !Bizim(g)) return Asil(yol) is { } a ? Ac(a) : null; var (boy, l) = FarkOku(g); return new FarkAkisi(Ac(yol), boy, l);
    }
    (long boy, List<(long konum, byte[] veri)> l) FarkOku(Girdi g)
    {
        using var r = new BinaryReader(File.OpenRead(Path.Combine(Klasor, g.Fark))); if (new string(r.ReadChars(4)) != "TYF1") throw new IOException("Yedek bozulmuş görünüyor: " + g.Yol); long boy = r.ReadInt64(); int n = r.ReadInt32(); var l = new List<(long, byte[])>(n); for (int i = 0; i < n; i++) { long k = r.ReadInt64(); int u = r.ReadInt32(); var v = r.ReadBytes(u); if (v.Length != u) throw new IOException("Yedek yarım: " + g.Yol); l.Add((k, v)); }
        return r.ReadInt32() == n ? (boy, l) : throw new IOException("Yedek yarım: " + g.Yol);
    }
    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, out BHFI i); [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, Pack = 4)] struct BHFI { public uint Oz; public long Z1, Z2, Z3; public uint Cilt, BoyU, BoyA, Bag, NoU, NoA; }
    /// <summary>Dosyaya başka bir adla da bağlı (sabit bağ) kaç yer var: yerinde yazmak onları da değiştirirdi.</summary>
    static uint BagSayisi(string yol) { using var h = File.OpenHandle(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); return GetFileInformationByHandle(h, out var i) ? i.Bag : 1; }

    /// <summary>
    /// Büyük dosyayı kopyalamadan değiştirir: verilen yerlere yeni baytları, sonuna eki yazar. Önce ezilecek baytlar yedeklenir ve diske işlenir; yazma yarıda
    /// kesilse bile geri alma dosyayı birebir eski hâline getirir.
    /// </summary>
    public void KoyYerinde(string hedef, IReadOnlyList<(long konum, byte[] veri)> parcalar, IEnumerable<byte[]> ek, string tur = "metin")
    {
        hedef = Path.GetFullPath(hedef); if (!hedef.StartsWith(Kok + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Oyun klasörü dışına yazılamaz: " + hedef); var rel = Path.GetRelativePath(Kok, hedef); if (Bul(hedef) is { } eskiG) { if (Bizim(eskiG)) throw new InvalidOperationException("Önce eski yama geri alınmalı: " + rel); K.Dosyalar.Remove(eskiG); }
        if (BagSayisi(hedef) > 1) { var yan = Path.Combine(Yollar.Gecici, "yy_" + Guid.NewGuid().ToString("N")); File.Copy(hedef, yan); using (var f = new FileStream(yan, FileMode.Open, FileAccess.ReadWrite)) Yaz(f); Koy(hedef, yan, tur); return; }
        var fi = new FileInfo(hedef); long boy = fi.Length; var g = new Girdi { Yol = rel, Fark = rel + ".fark", Tur = tur, AsilBoy = boy, AsilOzet = Ozetle(hedef), AsilZaman = fi.LastWriteTimeUtc.Ticks }; var fy = Path.Combine(Klasor, g.Fark); Directory.CreateDirectory(Path.GetDirectoryName(fy));
        using (var o = new FileStream(hedef, FileMode.Open, FileAccess.Read, FileShare.Read)) using (var d = new FileStream(fy, FileMode.Create)) using (var w = new BinaryWriter(d))
        {
            w.Write("TYF1".ToCharArray()); w.Write(boy); w.Write(parcalar.Count); foreach (var (k, v) in parcalar) { int n = (int)Math.Max(0, Math.Min(v.Length, boy - k)); var e = new byte[n]; o.Position = k; o.ReadExactly(e); w.Write(k); w.Write(n); w.Write(e); } w.Write(parcalar.Count); w.Flush(); d.Flush(true);
        }
        K.Dosyalar.Add(g); g.Boy = -1; Kaydet(); using (var f = Israrla(hedef, () => new FileStream(hedef, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))) { Yaz(f); f.Flush(true); } fi.Refresh(); g.Boy = fi.Length; g.Zaman = fi.LastWriteTimeUtc.Ticks; g.Ozet = Ozetle(hedef); Kaydet();
        void Yaz(FileStream f) { f.Position = f.Length; foreach (var v in ek) f.Write(v); foreach (var (k, v) in parcalar) { f.Position = k; f.Write(v); } }
    }
    void YerindeGeri(Girdi g)
    {
        var (boy, l) = FarkOku(g); var yol = Tam(g); using (var f = Israrla(yol, () => new FileStream(yol, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))) { foreach (var (k, v) in l) { f.Position = k; f.Write(v); } f.SetLength(boy); f.Flush(true); }
        if (g.AsilOzet != null && Ozetle(yol) != g.AsilOzet) throw new IOException($"{g.Yol} eski hâline getirilemedi. Mağazadan \"dosyaları doğrula\" kullan."); if (g.AsilZaman > 0) File.SetLastWriteTimeUtc(yol, new DateTime(g.AsilZaman, DateTimeKind.Utc)); File.Delete(Path.Combine(Klasor, g.Fark));
    }

    /// <summary>Kilitli dosyada en çok kaç kez denenir (toplam yarım dakikaya yakın).</summary>
    internal static int Sabir = 40;
    /// <summary>Virüs tarayıcısı, Windows araması ya da mağaza bir dosyayı kısa süre kilitleyebilir: beklenip yeniden denenir. Açılmıyorsa hangi dosya olduğu söylenir.</summary>
    static T Israrla<T>(string yol, Func<T> yap)
    {
        for (int i = 0; ; i++)
        {
            try { return yap(); }
            catch (Exception e) when (e is IOException && (e.HResult & 0xFFFF) is 32 or 33 || e is UnauthorizedAccessException && File.Exists(yol))
            {
                if (i >= Sabir) throw new IOException($"{Path.GetFileName(yol)} başka bir program tarafından kullanılıyor. Oyunu, mağazayı ve varsa virüs tarayıcısının taramasını kapatıp yeniden dene.", e); Thread.Sleep(Math.Min(900, 100 + i * 40));
            }
        }
    }
    static void Tasi(string a, string b, bool ustune = false) => Israrla(File.Exists(b) ? b : a, () => { File.Move(a, b, ustune); return true; });

    /// <summary>Hazır (yazılmış ve denetlenmiş) dosyayı oyuna koyar; oyunda karşılığı varsa yedeğe taşır.</summary>
    public void Koy(string hedef, string hazir, string tur = "metin")
    {
        hedef = Path.GetFullPath(hedef);
        if (!hedef.StartsWith(Kok + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Oyun klasörü dışına yazılamaz: " + hedef);
        var rel = Path.GetRelativePath(Kok, hedef);
        KlasorAc(Path.GetDirectoryName(hedef));
        var yan = hedef + ".ty_yeni"; Tasi(hazir, yan, true);        // farklı diskten geliyorsa önce oyunun diskine
        var f = new FileInfo(yan);
        var g = Bul(hedef);
        bool ustune = g != null && Bizim(g);                              // aynı dosyaya ikinci yazış: asıl yedek zaten duruyor
        if (g == null || !ustune)
        {
            // oyun güncellenmiş: eski sürümün yedeği işe yaramaz. Defterden önce silinir ki yarıda kesilirse yeni orijinalin yerine geçmesin
            if (g != null) { K.Dosyalar.Remove(g); if (g.Yedek != null && File.Exists(Path.Combine(Klasor, g.Yedek))) File.Delete(Path.Combine(Klasor, g.Yedek)); }
            bool vardi = File.Exists(hedef);
            g = new Girdi { Yol = rel, Yedek = vardi ? rel : null, Tur = tur };
            if (vardi) { g.AsilBoy = new FileInfo(hedef).Length; g.AsilOzet = Ozetle(hedef); }
            K.Dosyalar.Add(g);
        }
        else if (!string.IsNullOrEmpty(tur) && g.Tur != null && !g.Tur.Contains(tur)) g.Tur += "+" + tur;
        g.Boy = f.Length; g.Zaman = f.LastWriteTimeUtc.Ticks; g.Ozet = Ozetle(yan);
        Kaydet();                                                          // önce defter
        if (!ustune && g.Yedek != null)
        {
            var y = Path.Combine(Klasor, g.Yedek); Directory.CreateDirectory(Path.GetDirectoryName(y));
            Tasi(hedef, y, true);
        }
        Tasi(yan, hedef, true);
    }

    /// <summary>Metin/bayt içeriği doğrudan koyar.</summary>
    public void Koy(string hedef, byte[] icerik, string tur = "metin")
    {
        var g = Path.Combine(Yollar.Gecici, "k_" + Guid.NewGuid().ToString("N")); File.WriteAllBytes(g, icerik); Koy(hedef, g, tur);
    }

    void KlasorAc(string k)
    {
        var yeni = new List<string>();
        for (var d = k; !Directory.Exists(d); d = Path.GetDirectoryName(d)) yeni.Add(Path.GetRelativePath(Kok, d));
        if (yeni.Count == 0) return;
        K.Klasorler.AddRange(yeni); Kaydet(); Directory.CreateDirectory(k);
    }

    /// <summary>Bütün değişiklikleri (ya da yalnız süzgece uyanları) geri alır.</summary>
    /// <returns>geri konan dosya, oyun güncellendiği için dokunulmayan dosya</returns>
    public (int geri, int guncel) GeriAl(Func<Girdi, bool> suzgec = null)
    {
        int geri = 0, guncel = 0; var kalan = new List<Girdi>();
        foreach (var g in Enumerable.Reverse(K.Dosyalar))
        {
            if (suzgec != null && !suzgec(g)) { kalan.Insert(0, g); continue; }
            var yol = Tam(g);
            // Boy -1: yerinde yazma yarıda kesilmiş; ezilen baytlar yedekte olduğu için yine geri alınabilir
            bool bizim = Bizim(g); if (g.Fark != null) { if (!File.Exists(Path.Combine(Klasor, g.Fark))) continue; if (File.Exists(yol) && (bizim || g.Boy == -1)) { YerindeGeri(g); geri++; } else { File.Delete(Path.Combine(Klasor, g.Fark)); guncel++; } continue; }
            if (g.Yedek == null) { if (bizim) { File.Delete(yol); geri++; } continue; }
            var y = Path.Combine(Klasor, g.Yedek);
            if (!File.Exists(y)) continue;                                  // yarıda kalmış kurulum: bu dosyaya hiç dokunulmamıştı
            if (!File.Exists(yol) || bizim)
            {
                if (g.AsilOzet != null && Ozetle(y) != g.AsilOzet) throw new IOException($"Yedek bozulmuş görünüyor: {g.Yol}. Mağazadan \"dosyaları doğrula\" kullan.");
                Tasi(y, yol, true); geri++;
            }
            else { File.Delete(y); guncel++; }
        }
        K.Dosyalar = kalan;
        if (kalan.Count > 0) { Kaydet(); return (geri, guncel); }
        foreach (var t in K.Turetilen) { var y = Path.Combine(Kok, t); if (File.Exists(y)) File.Delete(y); }
        foreach (var k in K.Klasorler.OrderByDescending(x => x.Length))
            try { var t = Path.Combine(Kok, k); if (Directory.Exists(t) && !Directory.EnumerateFileSystemEntries(t).Any()) Directory.Delete(t); } catch { }
        if (Directory.Exists(Klasor)) Directory.Delete(Klasor, true);
        K = new();
        return (geri, guncel);
    }

    /// <summary>Mağaza güncellemesi/doğrulaması yüzünden artık yamalı olmayan dosya sayısı.</summary>
    public int Ezilen() => K.Dosyalar.Count(g => !Bizim(g));
}

/// <summary>Yerinde yamalanmış dosyanın orijinalini gösteren salt okunur akış.</summary>
sealed class FarkAkisi(Stream taban, long boy, List<(long konum, byte[] veri)> l) : Stream
{
    long _k; readonly List<(long konum, byte[] veri)> _l = l.OrderBy(x => x.konum).ToList(); public override bool CanRead => true; public override bool CanSeek => true; public override bool CanWrite => false; public override long Length => boy; public override long Position { get => _k; set => _k = value; }
    public override int Read(byte[] b, int o, int n)
    {
        n = (int)Math.Min(n, boy - _k); if (n <= 0) return 0; taban.Position = _k; int r = taban.Read(b, o, n); foreach (var (k, v) in _l) { if (k >= _k + r) break; long a = Math.Max(k, _k), z = Math.Min(k + v.Length, _k + r); if (z > a) Buffer.BlockCopy(v, (int)(a - k), b, (int)(o + a - _k), (int)(z - a)); } _k += r; return r;
    }
    public override long Seek(long o, SeekOrigin s) => _k = s == SeekOrigin.Begin ? o : s == SeekOrigin.Current ? _k + o : boy + o; public override void Flush() { } public override void SetLength(long v) => throw new NotSupportedException(); public override void Write(byte[] b, int o, int n) => throw new NotSupportedException();
    protected override void Dispose(bool d) { if (d) taban.Dispose(); base.Dispose(d); }
}
