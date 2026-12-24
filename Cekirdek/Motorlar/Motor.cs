using TurkceYama.Ceviri;

namespace TurkceYama.Motorlar;

/// <summary>Bilgisayarda bulunan bir oyun.</summary>
public sealed class Oyun
{
    public string Ad, Kok, Magaza = "Klasör", Kimlik, Exe;
    public Motor Motor;
    /// <summary>Oyunun kendi exe'leri (kurulum/çökme bildirimi araçları hariç).</summary>
    public IReadOnlyList<string> Exeler => _exeler ??= ExeBul(Kok);
    IReadOnlyList<string> _exeler;

    static readonly string[] Yabanci = { "crash", "unins", "redist", "setup", "vc_", "dxsetup", "dotnet", "easyanticheat", "battleye", "launcher_helper", "notification_helper", "elevate", "ffmpeg", "steamcmd" };
    static List<string> ExeBul(string kok)
    {
        try { return Directory.GetFiles(kok, "*.exe").Where(f => !Yabanci.Any(y => Path.GetFileName(f).Contains(y, StringComparison.OrdinalIgnoreCase))).OrderByDescending(f => new FileInfo(f).Length).ToList(); }
        catch { return new(); }
    }
    public bool Var(params string[] parca) { var y = Path.Combine(new[] { Kok }.Concat(parca).ToArray()); return File.Exists(y) || Directory.Exists(y); }
    public override string ToString() => $"{Ad} [{Motor?.Ad ?? "?"}]";
}

/// <summary>Oyundaki bir resim. Pikseller düz RGBA (32 bit, önden çarpılmamış) olarak istendiğinde çözülür.</summary>
public sealed class Resim
{
    public string Kimlik, Ad; public int En, Boy;
    public Func<byte[]> Piksel;
    /// <summary>Atlasın içindeki parçalar (sprite adları ve yerleri): yazının ne olduğunu ele verir, yeni yazı parçasının dışına taşmaz.</summary>
    public List<(string Ad, int X, int Y, int En, int Boy)> Parcalar;
}

/// <summary>Motor bulduğu her resmi buna verir: değişmeyecekse null, değişecekse aynı ölçüde yeni RGBA döner.</summary>
public interface IResimAlici
{
    byte[] Al(Resim r);
    /// <summary>Bu ada/ölçüye sahip resim çözülmeye değer mi (küçük simgeler ve normal haritaları çözülmeden elenir).</summary>
    bool Ilgili(string ad, int en, int boy);
}

/// <summary>Motorun bir gezintisi için gereken her şey. Aynı gezinti çıkarma, yazma ve denetleme için kullanılır.</summary>
public sealed class Baglam
{
    public Oyun Oyun; public Yedek Yedek; public IMetinAlici Metinler; public IResimAlici Resimler; public Gunluk G; public CancellationToken Iptal;
    /// <summary>Değişiklikler oyuna yazılacak mı.</summary>
    public bool Yaz;
    /// <summary>Denetim gezintisi: orijinal yerine oyundaki (yamalı) dosyalar okunur.</summary>
    public bool Yamali;
    /// <summary>Yazı tiplerine Türkçe harf eklensin mi.</summary>
    public bool YaziTipleri = true;
    /// <summary>Yalnız oyunun yazı tipleri isteniyor (Ttf.Goren): bunu bilen motor metinlere ve koda hiç bakmaz.</summary>
    public bool YalnizYaziTipi;
    /// <summary>Motorun oyuncuya söyleyecekleri ("Oyunda dili İngilizce seç" gibi).</summary>
    public readonly List<string> Notlar = new();
    public readonly Dictionary<string, int> Sayac = new();
    /// <summary>Çıkarırken öğrenilen ve yazarken yeniden kullanılacak kararlar (hangi alan metin, hangisi kod); projede saklanır.</summary>
    public Dictionary<string, string> Hafiza = new();
    /// <summary>Denetim gezintisinde motorun gördüğü ham metin parçaları: parçalı cümlelerin yazılıp yazılmadığı buradan anlaşılır.</summary>
    public HashSet<string> Ham;
    public void Say(string ne, int n = 1) => Sayac[ne] = Sayac.GetValueOrDefault(ne) + n;

    public string Yol(string goreli) => Path.Combine(Oyun.Kok, goreli);
    /// <summary>Okunacak dosya: yama kuruluysa yedekteki orijinal.</summary>
    public string Asil(string yol) => Yamali ? yol : Yedek.Asil(yol) ?? yol;
    /// <summary>Denetim sırasında bile yamadan önceki dosya (oyunun kodu gibi, yalnız çözümlenen dosyalar için).</summary>
    public string Orijinal(string yol) => Yedek.Asil(yol) ?? yol;
    public bool BizimEk(string yol) => Yedek.Asil(yol) == null;
    /// <summary>Okunacak dosyanın akışı; yerinde yamalanmış büyük paketlerde de orijinali verir.</summary>
    public Stream AsilAc(string yol) => Yamali ? new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16) : Yedek.AsilAc(yol);
    public void KoyYerinde(string yol, IReadOnlyList<(long konum, byte[] veri)> parca, IEnumerable<byte[]> ek, string tur) { Yedek.KoyYerinde(yol, parca, ek, tur); Say("dosya"); }
    public byte[] Oku(string yol) => File.ReadAllBytes(Asil(yol));
    public void Koy(string yol, byte[] v, string tur) { Yedek.Koy(yol, v, tur); Say("dosya"); }
    public void Koy(string yol, string hazir, string tur) { Yedek.Koy(yol, hazir, tur); Say("dosya"); }
    public string Al(Metin m) => Ceviri.Suzgec.YolGibi(m.Kaynak) ? null : Metinler?.Al(m);
}

public abstract class Motor
{
    public abstract string Ad { get; }
    /// <summary>0: bu motor değil; 1-100: ne kadar emin.</summary>
    public abstract int Tani(Oyun o);
    /// <summary>Oyunun resmî Türkçesi varsa nerede olduğunu söyler.</summary>
    public virtual string ResmiTurkce(Oyun o) => null;
    /// <summary>
    /// Oyunun bütün metin, resim ve yazı tiplerini gezer. Metinler b.Al ile verilir; dönen Türkçe metin (varsa) yerine konur.
    /// b.Yaz ise değişen dosyalar b.Koy ile oyuna yazılır. Çıkarma ve yazma aynı kodu kullandığı için
    /// "çıkarıldı ama yazılamadı" durumu oluşmaz.
    /// </summary>
    public abstract void Gez(Baglam b);
    /// <summary>Oyunu başlatmak için komut; null ise mağaza bağlantısı ya da ana exe kullanılır.</summary>
    public virtual string BaslatilacakExe(Oyun o) => o.Exe ?? o.Exeler.FirstOrDefault();

    public static readonly List<Motor> Hepsi = new();
    static Motor() { foreach (var t in typeof(Motor).Assembly.GetTypes().Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(Motor)))) Hepsi.Add((Motor)Activator.CreateInstance(t)); }

    /// <summary>Klasördeki oyunun motorunu bulur.</summary>
    /// <param name="genel">Hiçbir motor tanınmazsa açık metin dosyalarına da bakılsın (bütün klasörü taradığı için yavaştır).</param>
    public static Motor Bul(Oyun o, bool genel = false)
    {
        Motor en = null; int puan = 0;
        foreach (var m in Hepsi) { if (m is GenelMotor != genel) continue; int p; try { p = m.Tani(o); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { p = 0; } if (p > puan) { puan = p; en = m; } }
        return en;
    }
}
