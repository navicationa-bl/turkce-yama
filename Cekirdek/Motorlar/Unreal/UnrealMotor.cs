using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;
using TurkceYama.YaziTipi;

namespace TurkceYama.Motorlar.Unreal;

/// <summary>
/// Unreal Engine 4 ve 5. Oyunun paketleri değişmez: çeviriler Paks\~mods\TurkceYama_P.pak olarak eklenir; motor "_P" ekli paketi sonra yüklediği için aynı
/// yoldaki dil dosyalarının ve yazı tiplerinin yerine bizimkiler geçer. Dil dosyası bulunmayan oyunlarda metinler varlıkların içinden (FText, metin tabloları,
/// blueprint kodu) toplanır ve oyuna yeni bir dil dosyası kazandırılır.
/// </summary>
public sealed class UnrealMotor : Motor
{
    public override string Ad => "Unreal Engine"; const string Yama = "TurkceYama_P";
    static string Paks(Oyun o) { try { return Directory.GetDirectories(o.Kok).Prepend(o.Kok).Select(d => Path.Combine(d, "Content", "Paks")).FirstOrDefault(d => Directory.Exists(d) && Directory.EnumerateFiles(d).Any(f => f.EndsWith(".pak") || f.EndsWith(".utoc"))); } catch (IOException) { return null; } }
    public override int Tani(Oyun o) => Paks(o) != null ? 95 : 0;
    public override string BaslatilacakExe(Oyun o) => o.Exe ?? o.Exeler.FirstOrDefault() ?? (Paks(o) is { } p ? Directory.GetFiles(Path.GetDirectoryName(Path.GetDirectoryName(p)), "*Shipping.exe", SearchOption.AllDirectories).FirstOrDefault() : null);

    sealed class Kaplar : IDisposable { public readonly List<IDisposable> L = new(); public readonly Dictionary<string, UeDosya> Dosya = new(StringComparer.OrdinalIgnoreCase); public string PakAd; public bool IoStore, Sifreli, Imzali; public string Hata; public void Dispose() { foreach (var x in L) x.Dispose(); } }
    static Kaplar Ac(string paks, bool bizimki, Gunluk g)
    {
        var k = new Kaplar(); var hep = Directory.EnumerateFiles(paks, "*", SearchOption.AllDirectories).Where(f => bizimki || !Path.GetFileName(f).StartsWith("TurkceYama", StringComparison.OrdinalIgnoreCase)).ToList(); k.Imzali = hep.Any(f => f.EndsWith(".sig", StringComparison.OrdinalIgnoreCase));
        foreach (var f in hep.Where(f => f.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)).OrderBy(f => Path.GetFileNameWithoutExtension(f).EndsWith("_P", StringComparison.OrdinalIgnoreCase)).ThenBy(f => f, StringComparer.OrdinalIgnoreCase)) try { var p = new UePak(f); k.L.Add(p); k.PakAd ??= p.Ad; if (p.Sifreli) k.Sifreli = true; foreach (var d in p.Dosyalar) k.Dosya[d.Yol] = d; } catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or OverflowException) { k.Hata = $"{Path.GetFileName(f)}: {e.Message}"; g?.Ayrinti(k.Hata); }
        foreach (var f in hep.Where(f => f.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(f).StartsWith("global", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase)) try { k.IoStore = true; var p = new UeKap(f); k.L.Add(p); if (p.Sifreli) k.Sifreli = true; foreach (var d in p.Dosyalar) k.Dosya[d.Yol] = d; } catch (Exception e) when (e is IOException or InvalidDataException or ArgumentException or OverflowException) { k.Hata = $"{Path.GetFileName(f)}: {e.Message}"; g?.Ayrinti(k.Hata); }
        return k;
    }

    static readonly Regex DilYol = new(@"^(?<hedef>.*/Localization/[^/]+)/(?<dil>[A-Za-z]{2,3}(?:[-_][A-Za-z0-9]+)*)/(?<ad>[^/]+)\.locres$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    static bool MotorDili(string hedef) => Regex.IsMatch(hedef, @"^Engine/|/Localization/(?:Engine|Editor\w*|EngineOverrides|Category|Keywords|PropertyNames|ToolTips|OnlineSubsystem\w*)$|/Plugins/(?:Online|Runtime|Media|Experimental)/", RegexOptions.IgnoreCase);
    /// <summary>Yerelleştirme hedefi → dil → dil dosyaları (bir klasörde birden çok olabilir).</summary>
    static Dictionary<string, Dictionary<string, List<UeDosya>>> Diller(Kaplar k) { var r = new Dictionary<string, Dictionary<string, List<UeDosya>>>(StringComparer.OrdinalIgnoreCase); foreach (var d in k.Dosya.Values) if (DilYol.Match(d.Yol) is { Success: true } m) { var h = r.TryGetValue(m.Groups["hedef"].Value, out var x) ? x : r[m.Groups["hedef"].Value] = new(StringComparer.OrdinalIgnoreCase); (h.TryGetValue(m.Groups["dil"].Value, out var l) ? l : h[m.Groups["dil"].Value] = new()).Add(d); } return r; }
    static string EnDil(IEnumerable<string> d) => d.FirstOrDefault(x => x.Equals("en", StringComparison.OrdinalIgnoreCase)) ?? d.FirstOrDefault(x => Dil.Ingilizce(x.Replace('_', '-')));

    public override string ResmiTurkce(Oyun o)
    {
        using var k = Ac(Paks(o), false, null); foreach (var (h, d) in Diller(k)) if (!MotorDili(h) && d.Keys.FirstOrDefault(x => Dil.Turkce(x.Replace('_', '-'))) is { } tr) try { if (d[tr].SelectMany(f => Locres.Oku(f.Oku()).Hepsi).Count(g => g.Metin.Any("ğışİĞŞçöüÇÖÜ".Contains)) >= 20) return $"{h}/{tr}"; } catch (InvalidDataException) { } return null;
    }

    // ================= gezinti =================
    public override void Gez(Baglam b)
    {
        var paks = Paks(b.Oyun) ?? throw new DirectoryNotFoundException("Content\\Paks bulunamadı"); var proje = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(paks))); using var k = Ac(paks, b.Yamali, b.G); if (k.Dosya.Count == 0) throw new NotSupportedException(k.Sifreli ? "Oyunun paketleri şifreli; içindeki metinler okunamıyor." : "Oyunun paketleri okunamadı. " + k.Hata); if (k.Sifreli) b.G?.Uyar("Bazı paketler şifreli; onlardaki metinler okunamadı.");
        if (k.Imzali && b.Yaz) throw new NotSupportedException("Oyun yalnız imzalı paket yüklüyor; eklenen çeviri paketi çalışmaz."); b.G?.Ayrinti($"{proje}: {k.Dosya.Count:N0} dosya, paket {k.PakAd}{(k.IoStore ? " + IoStore" : "")}"); var sahne = Path.Combine(Yollar.Gecici, "ue_" + Guid.NewGuid().ToString("N"), Yama); int yazilan = 0;
        void Koy(string yol, byte[] v) { var y = Path.Combine(sahne, yol.Replace('/', Path.DirectorySeparatorChar)); Directory.CreateDirectory(Path.GetDirectoryName(y)); File.WriteAllBytes(y, v); yazilan++; }
        try
        {
            var diller = Diller(k); if (b.Yamali) { Denetle(b, diller); return; } var oyunDil = diller.Where(x => !MotorDili(x.Key)).ToList(); var gorulen = new HashSet<(string, string)>(); int enSay = 0;
            foreach (var (h, d) in oyunDil)
            {
                b.Iptal.ThrowIfCancellationRequested(); if (EnDil(d.Keys) is not { } en) continue; foreach (var ed in d[en]) { Locres l; try { l = Locres.Oku(ed.Oku()); } catch (InvalidDataException e) { b.G?.Uyar($"{h}: {e.Message}"); continue; } var hedef = h[(h.LastIndexOf('/') + 1)..]; int n = 0;
                foreach (var g in l.Hepsi) { gorulen.Add((g.Ad, g.Anahtar)); enSay++; if (!Suzgec.Metin(g.Metin, true)) continue; if (b.Al(Yeni($"{hedef}|{g.Ad}|{g.Anahtar}", g.Metin, g.Ad, g.Anahtar, "dil:" + hedef)) is string t && b.Yaz) { g.Metin = t; n++; } } if (n == 0) continue; var v = l.Yaz(); Koy(ed.Yol, v); Koy($"{h}/tr/{Path.GetFileName(ed.Yol)}", v); }
            }
            Varliklar(b, k, proje, oyunDil.Any(x => EnDil(x.Value.Keys) != null) && enSay >= 200, gorulen, oyunDil, Koy); if (b.YaziTipleri) Fontlar(b, k, Koy); Dosyalar(b, k, proje, Koy); if (!b.Yaz || yazilan == 0) return; Paketle(b, k, paks, sahne);
        }
        finally { try { Directory.Delete(Path.GetDirectoryName(sahne), true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        if (b.Yaz) b.Notlar.Add("Türkçe, Windows dili Türkçe olduğunda ya da oyunun dili İngilizce seçildiğinde görünür.");
    }
    static Metin Yeni(string kimlik, string s, string ad, string anahtar, string yer) { bool guid = Regex.IsMatch(anahtar, "^[0-9A-F]{32}$"); return new Metin { Kimlik = kimlik, Kaynak = s, Anahtar = guid ? null : anahtar, Yer = yer + (ad.Length is > 0 and < 60 ? ":" + ad : ""), Tur = Alan.Tur((ad + "/" + (guid ? "" : anahtar)).Trim('/'), s) }; }

    // ================= varlıkların içindeki metinler =================
    static readonly Regex Ilgisiz = new(@"^Engine/|/(?:Textures?|Meshes|StaticMeshes|SkeletalMeshes|Materials?|Animations?|Anims?|Audio|Sounds?|Music|VFX|FX|Niagara|Particles|HLOD|Foliage|Landscape|Megascans|StarterContent|MSPresets)/|/(?:T|M|MI|MF|SM|SK|SKM|A|AM|ABP|NS|NE|PS|S|SW|SC|TX|PHYS|RT|LS)_[^/]+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    /// <summary>Dil dosyasına girmemiş metinleri varlıklardan toplar ve "Game" dil dosyasına ekler (yoksa kurar).</summary>
    void Varliklar(Baglam b, Kaplar k, string proje, bool dilli, HashSet<(string, string)> gorulen, List<KeyValuePair<string, Dictionary<string, List<UeDosya>>>> diller, Action<string, byte[]> koy)
    {
        var l = k.Dosya.Values.Where(d => Regex.IsMatch(d.Yol, @"\.(?:uasset|umap|uexp)$", RegexOptions.IgnoreCase) && d.Boy is > 60 and < 48 << 20 && !Ilgisiz.IsMatch(Path.ChangeExtension(d.Yol, null).Replace('\\', '/'))).OrderBy(d => d.Yol, StringComparer.OrdinalIgnoreCase).ToList(); long top = l.Sum(d => d.Boy); if (dilli && top > 3L << 30 || top > 12L << 30) { l = l.Where(d => Regex.IsMatch(d.Yol, @"/(?:UI|Widgets?|HUD|Menus?|Data\w*|Dialog\w*|Quests?|Items?|Text\w*|Strings?|Local\w*|Blueprints?|Tables?)/|/(?:DT|ST|WBP|BP|DA|UI|W|WB|UMG)_", RegexOptions.IgnoreCase)).ToList(); }
        var bulunan = new (string yol, List<UeMetin.Bulunan> l)[l.Count]; int say = 0, hata = 0; Parallel.For(0, l.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6), CancellationToken = b.Iptal }, i => { try { var v = l[i].Oku(); bool tablo = Regex.IsMatch(l[i].Yol, @"StringTable|/ST_|Strings?\b", RegexOptions.IgnoreCase) || v.AsSpan().IndexOf("StringTable"u8) >= 0; bulunan[i] = (l[i].Yol, UeMetin.Tara(v, tablo).ToList()); } catch (Exception e) when (e is InvalidDataException or IOException or ArgumentException or OverflowException or NotSupportedException) { Interlocked.Increment(ref hata); } if (Interlocked.Increment(ref say) % 500 == 0) b.G?.Ilerle("Oyun varlıkları taranıyor", say / (double)l.Count); });
        if (hata > 0) b.G?.Ayrinti($"{hata} varlık okunamadı"); var yeni = new List<Locres.Girdi>(); foreach (var (yol, bl) in bulunan) if (bl != null) foreach (var x in bl)
                {
                    if (!gorulen.Add((x.Ad, x.Anahtar)) || !Suzgec.Metin(x.Kaynak, true) || Dil.Yabanci(x.Kaynak)) continue; var kisa = Path.GetFileNameWithoutExtension(yol); if (b.Al(Yeni($"varlik|{x.Ad}|{x.Anahtar}", x.Kaynak, x.Ad, x.Anahtar, "varlık:" + kisa)) is string t && b.Yaz) yeni.Add(new Locres.Girdi { Ad = x.Ad, Anahtar = x.Anahtar, KaynakOzet = Locres.Ozet(x.Kaynak), Metin = t });
                }
        if (yeni.Count == 0) return; var kok = $"{proje}/Content/Localization/Game"; foreach (var dil in new[] { "en", "tr" }) koy($"{kok}/{dil}/TurkceYama.locres", Locres.Yeni(yeni).Yaz()); if (!k.Dosya.Keys.Any(y => y.StartsWith(kok + "/", StringComparison.OrdinalIgnoreCase) && y.EndsWith(".locmeta", StringComparison.OrdinalIgnoreCase))) koy($"{kok}/Game.locmeta", Locres.Kunye("en", "en/Game.locres")); b.Say("dil dosyası olmayan metin", yeni.Count);
    }

    // ================= yazı tipleri ve düz dosyalar =================
    static void Fontlar(Baglam b, Kaplar k, Action<string, byte[]> koy)
    {
        foreach (var d in k.Dosya.Values.Where(d => Regex.IsMatch(d.Yol, @"\.(?:ufont|ttf|otf)$", RegexOptions.IgnoreCase) && d.Boy is > 1000 and < 60 << 20 && !d.Yol.StartsWith("Engine/", StringComparison.OrdinalIgnoreCase)).ToList()) { b.Iptal.ThrowIfCancellationRequested(); try { if (Ttf.Turkcelestir(d.Oku(), out var rapor) is { } y) { b.Say("yazı tipi"); b.G?.Ayrinti($"{Path.GetFileName(d.Yol)}: {rapor}"); if (b.Yaz) koy(d.Yol, y); } } catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException) { b.G?.Ayrinti($"{Path.GetFileName(d.Yol)}: yazı tipi okunamadı ({e.Message})"); } }
    }
    static void Dosyalar(Baglam b, Kaplar k, string proje, Action<string, byte[]> koy)
    {
        var l = k.Dosya.Values.Where(d => d.Yol.StartsWith(proje + "/Content/", StringComparison.OrdinalIgnoreCase) && MetinDosyasi.Uzantilar.IsMatch(d.Yol) && !Regex.IsMatch(d.Yol, @"/Localization/|\.(?:ini|cfg|xml|properties)$|licen[sc]e|/Splash/", RegexOptions.IgnoreCase) && d.Boy is > 8 and < 40 << 20).ToList(); var kardes = Dil.Kardesler(l.Select(d => Path.GetFileName(d.Yol)));
        foreach (var d in l) { b.Iptal.ThrowIfCancellationRequested(); var md = new MetinDosyasi { Dosya = d.Yol, Kardes = kardes, Al = m => { if (m.Yer.Length == 0) m.Yer = d.Yol; return b.Al(m); } }; if (md.Gez(d.Oku()) is { } y && b.Yaz) koy(d.Yol, y); }
    }

    // ================= paketleme =================
    static string Kos(string exe, params string[] arg)
    {
        var p = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 }; foreach (var a in arg) p.ArgumentList.Add(a); using var s = Process.Start(p); var h = s.StandardError.ReadToEndAsync(); var c = s.StandardOutput.ReadToEnd(); s.WaitForExit(); return s.ExitCode == 0 ? c + h.Result : throw new InvalidOperationException($"{Path.GetFileName(exe)}: {h.Result.Trim()} {c.Trim()}");
    }
    static void Paketle(Baglam b, Kaplar k, string paks, string sahne)
    {
        var kl = Path.GetDirectoryName(sahne); var pak = Path.Combine(kl, Yama + ".pak"); Kos(AracKutusu.HazirlaBekle("repak", b.G, b.Iptal), "pack", "-q", "--version", k.PakAd ?? "V11", sahne, pak); var mods = Path.Combine(paks, "~mods");
        if (k.IoStore)
        {
            // UE5'te yanında .utoc olmayan paket yüklenmez: boş bir kap eşlik eder; sürüm bilgisi oyunun kendi kabından
            var retoc = AracKutusu.HazirlaBekle("retoc", b.G, b.Iptal); var ornek = Directory.GetFiles(paks, "*.utoc").First(f => !Path.GetFileName(f).StartsWith("global", StringComparison.OrdinalIgnoreCase)); var bilgi = Kos(retoc, "info", ornek); var a = new List<string>(); if (Regex.Match(bilgi, @"^\s*version:\s*(\S+)", RegexOptions.Multiline) is { Success: true } t) a.AddRange(new[] { "--override-toc-version", t.Groups[1].Value }); if (Regex.Match(bilgi, @"container_header_version:\s*Some\((\w+)\)") is { Success: true } h) a.AddRange(new[] { "--override-container-header-version", h.Groups[1].Value }); a.AddRange(new[] { "to-zen", "--version", "UE5_6", sahne, Path.Combine(kl, Yama + ".utoc") }); Kos(retoc, a.ToArray());
        }
        foreach (var u in new[] { ".pak", ".utoc", ".ucas" }) if (File.Exists(Path.Combine(kl, Yama + u))) b.Koy(Path.Combine(mods, Yama + u), Path.Combine(kl, Yama + u), "metin");
    }
    static void Denetle(Baglam b, Dictionary<string, Dictionary<string, List<UeDosya>>> diller) { if (b.Ham == null) return; foreach (var d in diller.Values) foreach (var (dil, fl) in d) if (Dil.Ingilizce(dil.Replace('_', '-')) || Dil.Turkce(dil)) foreach (var f in fl) try { foreach (var g in Locres.Oku(f.Oku()).Hepsi) b.Ham.Add(g.Metin); } catch (InvalidDataException) { } }
}
