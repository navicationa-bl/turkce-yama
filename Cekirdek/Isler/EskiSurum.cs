using TurkceYama.Motorlar;

namespace TurkceYama.Isler;

/// <summary>
/// Programın 1.x sürümünden kalanlar. Eski sürüm bazı oyunları ayrı bir kopyadan açıyordu (veri klasöründeki "Kurulu" ve masaüstünde "Oyun (Türkçe)" kısayolu);
/// yama artık oyunun kendi içinde olduğundan o kopya eski çeviriyi göstermeye devam eder. Kısayol oyunun kendisine çevrilir. Kopya silinmez: yeri söylenir, karar kullanıcınındır.
/// </summary>
static class EskiSurum
{
    public static void Kisayollar(Oyun o, Gunluk g)
    {
        var kurulu = Path.Combine(Yollar.Veri, "Kurulu"); if (!Directory.Exists(kurulu)) return; foreach (var (hedef, arg, yol) in Kisayol.Hepsi())
        {
            if (!Path.GetFileName(yol).EndsWith("(Türkçe).lnk", StringComparison.OrdinalIgnoreCase) || !hedef.StartsWith(o.Kok + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue; int i = arg.IndexOf(kurulu + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase); if (i < 0) continue; var ad = arg[(i + kurulu.Length + 1)..].Split('\\', '/', '"')[0];
            try { Kisayol.Olustur(yol, hedef, o.Ad); g.Yaz($"\"{Path.GetFileNameWithoutExtension(yol)}\" kısayolu artık oyunun kendisini açıyor. Eski sürümün ayrı kopyasına gerek kalmadı, istersen silebilirsin: {Path.Combine(kurulu, ad)}"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException) { g.Ayrinti("Eski kısayol değiştirilemedi: " + e.Message); }
        }
    }
}
