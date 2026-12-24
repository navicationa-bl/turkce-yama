using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;

namespace TurkceYama.Motorlar;

/// <summary>
/// Tanınan motorlardan biriyle yazılmamış oyunlar (stüdyonun kendi motoru, Java, C++…): açıkta ya da zip biçimindeki paketlerde duran dil ve metin dosyaları çevrilir,
/// açık yazı tiplerine Türkçe harf eklenir, resimlerdeki yazılar işlenir. Yalnız gerçekten metin dosyası bulunan oyunda devreye girer.
/// </summary>
public sealed class GenelMotor : Motor
{
    public override string Ad => "Genel"; static readonly Regex Zipli = new(@"\.(?:zip|pk3|pk4|pak|dat|data|res|jar|assets?|bundle|love)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static readonly Regex Disarida = new(@"(?:^|/)(?:_CommonRedist|Redist(?:ributables?)?|DirectX|dotnet|jre|java|runtime|lib|licen[sc]es?|legal|docs?|manual|logs?|crash(?:es|reports?)?|cache|shadercache|EasyAntiCheat|BattlEye|TurkceYama_Yedek|node_modules|\.git)/|(?:^|/)(?:readme|licen[sc]e|changelog|credits_?licen[sc]e|eula|third[-_ ]?party|copying|notice|authors|install|steam_appid|log|version|manifest|package(?:-lock)?|requirements|appsettings|runtimeconfig|deps)\b[^/]*$|\.(?:deps|runtimeconfig)\.json$|\.log$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static IEnumerable<string> Tara(string kok) => Directory.EnumerateFiles(kok, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 7, IgnoreInaccessible = true }).Take(40000).Where(f => !Disarida.IsMatch(Path.GetRelativePath(kok, f).Replace('\\', '/')));

    public override int Tani(Oyun o)
    {
        if (o.Exeler.Count == 0 && !Directory.EnumerateFiles(o.Kok, "*.jar").Any()) return 0; int say = 0, bak = 0; bool Dolu(string ad, Func<byte[]> oku) { var g = Dil.Dosyadan(ad); if (g is not (null or "en")) return false; if (g == null && !Dil.Klasorde(ad) && ++bak > 60) return false; int once = say; try { new MetinDosyasi { Dosya = ad, DilMi = g == "en", Al = m => { if (Suzgec.Cumle(m.Kaynak, 3)) say++; return null; } }.Gez(oku()); } catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException) { } return say >= 25; }
        var l = Tara(o.Kok).ToList(); foreach (var f in l.Where(f => MetinDosyasi.Uzantilar.IsMatch(f)).Select(f => new FileInfo(f)).Where(f => f.Length is > 200 and < 20 << 20).OrderByDescending(f => Dil.Klasorde(Path.GetRelativePath(o.Kok, f.FullName).Replace('\\', '/')) ? 1 : 0).ThenByDescending(f => f.Length).Take(80)) if (Dolu(Path.GetRelativePath(o.Kok, f.FullName).Replace('\\', '/'), () => File.ReadAllBytes(f.FullName))) return 12;
        foreach (var f in l.Where(f => Zipli.IsMatch(f)).Take(40)) { if (!ZipPaket.ZipMi(f)) continue; try { using var z = new ZipPaket(f, f); foreach (var ad in z.Adlar.Where(a => MetinDosyasi.Uzantilar.IsMatch(a) && !Disarida.IsMatch(a)).Take(60)) if (Dolu(ad, () => z.Oku(ad))) return 11; } catch (Exception e) when (e is IOException or InvalidDataException or NotSupportedException) { } } return 0;
    }
    public override string ResmiTurkce(Oyun o) => Tara(o.Kok).Select(f => Path.GetRelativePath(o.Kok, f).Replace('\\', '/')).FirstOrDefault(f => MetinDosyasi.Uzantilar.IsMatch(f) && Dil.Dosyadan(f) == "tr");

    public override void Gez(Baglam b)
    {
        var l = Tara(b.Oyun.Kok).Order(StringComparer.OrdinalIgnoreCase).ToList(); var hazir = new List<(string yol, byte[] v, string tur)>(); MetinDosyalari(b, l, Dil.Kardesler(l.Select(f => Path.GetRelativePath(b.Oyun.Kok, f).Replace('\\', '/'))), hazir); foreach (var (yol, v, tur) in hazir) b.Koy(yol, v, tur);
        var p = new KlasorPaket(b, b.Oyun.Kok, x => Regex.IsMatch(x, @"\.(?:ttf|otf|png|jpe?g|webp|bmp)$", RegexOptions.IgnoreCase) && !Disarida.IsMatch(x)); Love.YaziTipleri(b, p); Love.Resimleri(b, p); if (b.Yaz) p.Kaydet(b);
        foreach (var f in l.Where(f => Zipli.IsMatch(f)))
        {
            b.Iptal.ThrowIfCancellationRequested(); if (b.BizimEk(f) || !ZipPaket.ZipMi(b.Asil(f))) continue; var on = Path.GetRelativePath(b.Oyun.Kok, f).Replace('\\', '/'); using var z = new ZipPaket(f, b.Asil(f)); var kd = Dil.Kardesler(z.Adlar); foreach (var ad in z.Adlar.Where(a => MetinDosyasi.Uzantilar.IsMatch(a) && !Disarida.IsMatch(a)).ToList()) { byte[] v; try { v = z.Oku(ad); } catch (Exception e) when (e is InvalidDataException or NotSupportedException) { continue; } if (Dosya(b, on + "!" + ad, ad, v, kd) is { } y && b.Yaz) z.Koy(ad, y, "metin"); }
            Love.YaziTipleri(b, z); Love.Resimleri(b, z); if (b.Yaz) z.Kaydet(b);
        }
    }

    /// <summary>Açıktaki dil ve metin dosyaları; öteki motorlar da kullanır.</summary>
    internal static void MetinDosyalari(Baglam b, IEnumerable<string> dosyalar, Dictionary<string, string> kardes, List<(string, byte[], string)> hazir)
    {
        foreach (var f in dosyalar) { var g = Path.GetRelativePath(b.Oyun.Kok, f).Replace('\\', '/'); if (!MetinDosyasi.Uzantilar.IsMatch(f) || Disarida.IsMatch(g) || b.BizimEk(f) || new FileInfo(f).Length is < 4 or > 40 << 20) continue; b.Iptal.ThrowIfCancellationRequested(); byte[] v; try { v = b.Oku(f); } catch (IOException) { continue; } if (Dosya(b, g, g, v, kardes) is { } y && b.Yaz) hazir.Add((f, y, "metin")); }
    }
    static byte[] Dosya(Baglam b, string kimlik, string ad, byte[] v, Dictionary<string, string> kardes)
    {
        var dil = kardes.TryGetValue(ad, out var k) ? k : Dil.Dosyadan(ad); if (dil is not (null or "en")) return null; bool dilli = dil == "en" || Dil.Klasorde(ad);
        // ayar dosyası: içinde cümle yoksa dokunulmaz (değerler oyunun ayarıdır)
        if (!dilli && Regex.IsMatch(ad, @"\.(?:ini|cfg|toml|properties|dat|ya?ml|xml|json5?)$", RegexOptions.IgnoreCase)) { int n = 0, c = 0; new MetinDosyasi { Dosya = ad, Kardes = kardes, Al = m => { n++; if (Suzgec.Cumle(m.Kaynak, 3)) c++; return null; } }.Gez(v); if (c < 3 || c * 6 < n) return null; }
        try { return new MetinDosyasi { Dosya = kimlik, DilMi = dilli, Kardes = kardes, Al = m => { if (m.Yer.Length == 0) m.Yer = ad; return b.Al(m); } }.Gez(v); } catch (Exception e) when (e is ArgumentException or InvalidDataException or IndexOutOfRangeException) { b.G?.Ayrinti($"{ad}: okunamadı ({e.Message})"); return null; }
    }
}
