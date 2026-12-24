using System.Resources;
using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using TurkceYama.Ceviri;
using TurkceYama.Motorlar.Kod;

namespace TurkceYama.Motorlar.Net;

/// <summary>
/// .NET ile yazılmış oyunlar: XNA, FNA, MonoGame (Terraria, Celeste türü) ve benzerleri. Metinler dört yerde durur: oyunun kodunda (ekrana giden sabitler, akış
/// çözümlemesiyle), programa gömülü dil dosyalarında, Content içindeki .xnb sözlüklerinde ve açık metin dosyalarında. SpriteFont'lara Türkçe harf eklenir.
/// </summary>
public sealed class XnaMotor : Motor
{
    public override string Ad => ".NET (XNA/MonoGame)";
    static readonly string[] Cerceve = { "Microsoft.Xna.Framework", "MonoGame.Framework", "FNA" }; static readonly Regex DilKlasoru = new(@"^tr(?:-TR)?$", RegexOptions.IgnoreCase);

    public override int Tani(Oyun o)
    {
        if (Directory.EnumerateDirectories(o.Kok, "*_Data").Any()) return 0; bool kit = o.Var("FNA.dll") || o.Var("MonoGame.Framework.dll") || Directory.EnumerateFiles(o.Kok, "MonoGame.Framework*.dll").Any(); if (kit) return 80;
        foreach (var e in Derlemeler(o.Kok).Take(6)) try { using var m = ModuleDefinition.ReadModule(e, new ReaderParameters { ReadingMode = ReadingMode.Deferred }); if (m.AssemblyReferences.Any(r => Cerceve.Any(c => r.Name.StartsWith(c, StringComparison.Ordinal)))) return 80; } catch (Exception x) when (x is BadImageFormatException or IOException) { } return 0;
    }
    static IEnumerable<string> Derlemeler(string kok) => Directory.EnumerateFiles(kok, "*.exe").Concat(Directory.EnumerateFiles(kok, "*.dll")).Where(f => !KodAnaliz.SistemMi(f)).OrderByDescending(f => new FileInfo(f).Length);
    static IEnumerable<string> Dosyalar(string kok) => Directory.EnumerateFiles(kok, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 8, IgnoreInaccessible = true }).Where(f => { var g = Path.GetRelativePath(kok, f); return !g.StartsWith(Yedek.KlasorAdi, StringComparison.OrdinalIgnoreCase) && !g.StartsWith("TurkceYama", StringComparison.OrdinalIgnoreCase); }).Order(StringComparer.OrdinalIgnoreCase);

    public override string ResmiTurkce(Oyun o)
    {
        if (Directory.EnumerateDirectories(o.Kok).FirstOrDefault(d => DilKlasoru.IsMatch(Path.GetFileName(d)) && Directory.EnumerateFiles(d, "*.resources.dll").Any()) is { } k) return Path.GetFileName(k) + " dil klasörü";
        foreach (var e in Derlemeler(o.Kok)) try { using var m = ModuleDefinition.ReadModule(e, new ReaderParameters { ReadingMode = ReadingMode.Deferred }); if (m.Resources.OfType<EmbeddedResource>().Select(r => r.Name).FirstOrDefault(n => Regex.IsMatch(n, @"(?:^|[._\-])(?:tr[-_]TR|turkish)(?:[._\-]|$)", RegexOptions.IgnoreCase)) is { } r1) return "programa gömülü " + r1; } catch (BadImageFormatException) { }
        return Dosyalar(o.Kok).Select(f => Path.GetRelativePath(o.Kok, f).Replace('\\', '/')).FirstOrDefault(f => Regex.IsMatch(f, @"\.(?:xnb|json|txt|xml|csv|ya?ml)$", RegexOptions.IgnoreCase) && Dil.Dosyadan(f) == "tr");
    }

    public override void Gez(Baglam b)
    {
        var tum = Dosyalar(b.Oyun.Kok).ToList(); var kardes = Dil.Kardesler(tum.Select(f => Path.GetRelativePath(b.Oyun.Kok, f).Replace('\\', '/'))); var hazir = new List<(string yol, byte[] v, string tur)>();
        Kod(b, hazir); GenelMotor.MetinDosyalari(b, tum.Where(f => !f.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase)), kardes, hazir); foreach (var f in tum.Where(f => f.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase))) { b.Iptal.ThrowIfCancellationRequested(); Icerik(b, f, kardes, hazir); }
        foreach (var (yol, v, tur) in hazir) b.Koy(yol, v, tur); var p = new KlasorPaket(b, b.Oyun.Kok, x => Regex.IsMatch(x, @"\.(?:ttf|otf|png|jpe?g|bmp)$", RegexOptions.IgnoreCase) && !x.StartsWith("TurkceYama", StringComparison.OrdinalIgnoreCase)); Love.YaziTipleri(b, p); Love.Resimleri(b, p); if (b.Yaz) p.Kaydet(b);
    }

    // ================= .xnb =================
    static void Icerik(Baglam b, string f, Dictionary<string, string> kardes, List<(string, byte[], string)> hazir)
    {
        var g = Path.GetRelativePath(b.Oyun.Kok, f).Replace('\\', '/'); if (new FileInfo(f).Length > 64 << 20) return; Xnb x; try { x = Xnb.Ac(b.Oku(f)); } catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException or IOException) { b.Say("açılamayan içerik"); return; } if (x == null) return; var dil = kardes.TryGetValue(g, out var kd) ? kd : Dil.Dosyadan(g[..^4]); if (dil is not (null or "en")) return;
        if (x.Tur == "SpriteFontReader") { if (!b.YaziTipleri) return; try { if (x.Turkcelestir(out var r) is { } y) { b.Say("yazı tipi"); b.G?.Ayrinti($"{g}: {r}"); if (b.Yaz) hazir.Add((f, y, "yazıtipi")); } else if (r != null) b.G?.Ayrinti($"{g}: {r}"); } catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException) { b.G?.Ayrinti($"{g}: yazı tipi okunamadı ({e.Message})"); } return; }
        if (x.Tur == "Texture2DReader") { if (b.Resimler == null || x.Resim() is not { } r || !b.Resimler.Ilgili(g, r.en, r.boy)) return; var y = b.Resimler.Al(new Resim { Kimlik = g, Ad = Path.GetFileNameWithoutExtension(g), En = r.en, Boy = r.boy, Piksel = r.piksel }); if (y != null && b.Yaz) hazir.Add((f, x.ResimYaz(y, r.en, r.boy), "görsel")); return; }
        if (x.Tur is not ("DictionaryReader`2" or "ListReader`1" or "ArrayReader`1" or "StringReader") || x.Metinler() is not { Count: > 0 } l) return; var de = new List<(Xnb.Yazi, string)>(); bool dilli = dil == "en" || Dil.Klasorde(g);
        foreach (var y in l)
        {
            var s = y.Metin; var an = y.Yol.TrimStart('/'); if (s.Length < 2) continue;
            // "Parsnip/35/10/Basic -75/Parsnip/A spring tuber..." türü kayıt: yalnız cümle olan bölümleri metindir
            if (s.Count(c => c == '/') >= 3 && s.Split('/').Any(q => double.TryParse(q, out _))) { var p = s.Split('/'); bool dg = false; for (int i = 0; i < p.Length; i++) if (Suzgec.Cumle(p[i], 3) && Suzgec.Metin(p[i]) && b.Al(new Metin { Kimlik = $"{g}|{an}/{i}", Kaynak = p[i], Anahtar = an, Yer = g, Tur = MetinTuru.Aciklama }) is string t) { p[i] = t.Replace('/', '-'); dg = true; } if (dg) de.Add((y, string.Join('/', p))); continue; }
            if (!Suzgec.Metin(s, dilli) || !dilli && !Suzgec.Cumle(s, 2) && !Alan.Guclu(an) || Dil.Yabanci(s)) continue; if (b.Al(new Metin { Kimlik = $"{g}|{an}", Kaynak = s, Anahtar = an, Yer = g, Tur = Alan.Tur(g + "/" + an, s) }) is string tr) de.Add((y, tr));
        }
        if (b.Yaz && de.Count > 0) hazir.Add((f, x.Yaz(de), "metin"));
    }

    // ================= program =================
    static readonly Regex Sesli = new("[aeiouyAEIOUY]", RegexOptions.Compiled);
    static void Kod(Baglam b, List<(string, byte[], string)> hazir)
    {
        var l = Derlemeler(b.Oyun.Kok).Where(f => new FileInfo(f).Length < 80 << 20).Where(Yonetilen).ToList(); if (l.Count == 0) return; b.G?.Ilerle("Oyun kodu çözümleniyor", double.NaN); using var k = new KodAnaliz(l.Select(f => (b.Asil(f), f)), b.Oyun.Kok); var degisen = new HashSet<ModuleDefinition>(); int n = 0;
        if (b.Yamali && b.Ham != null) { foreach (var m in k.Metinler) b.Ham.Add(m.Metin); foreach (var s in k.KancaSozlugu()) b.Ham.Add(s); } bool Insan(string s) => Suzgec.Metin(s) && Sesli.IsMatch(s) && !Dil.Yabanci(s);
        static string Ad(MethodDefinition y) { var t = y.DeclaringType; while (t.DeclaringType != null && t.Name.Contains('<')) t = t.DeclaringType; var ic = Regex.Match(y.DeclaringType.Name + "." + y.Name, @"<(\w+)>"); return t.Name + "." + (ic.Success ? ic.Groups[1].Value : y.Name); }
        // ekranda görünen ama başka yerde karşılaştırılan sözler yalnız ekrana giderken çevrilir
        var kanca = new Dictionary<string, string>(StringComparer.Ordinal); foreach (var m in k.Metinler) if (m.Kullanim.HasFlag(Kullanim.Gorunur) && (m.Kullanim != Kullanim.Gorunur || MetinAkisi.Engelli(m.Metin, m.Kisitlar, out _)) && Insan(m.Metin) && Suzgec.Ingilizce(m.Metin) && !kanca.ContainsKey(m.Metin)) if (b.Al(new Metin { Kimlik = "ekran|" + m.Metin, Kaynak = m.Metin, Yer = "kod:" + Ad(m.Yontem).Split('.')[0], Anahtar = Ad(m.Yontem), Tur = Alan.Tur(Ad(m.Yontem), m.Metin) }) is string t) kanca[m.Metin] = t;
        if (b.Yaz && kanca.Count > 0) { var (d, yer) = k.KancaTak(kanca); degisen.UnionWith(d); if (yer > 0) b.Say("ekranda çevrilen ad", kanca.Count); }
        foreach (var bl in k.Birlesikler)
        {
            if (bl.Parcalar.Any(p => p.sabit != null && p.sabit.Metin.Any(char.IsLetter) && (p.sabit.Kullanim != Kullanim.Gorunur || MetinAkisi.Engelli(p.sabit.Metin, p.sabit.Kisitlar, out _)))) continue; var s = KodAnaliz.BirlesikMetin(bl, out var adlar); var ic = string.Concat(bl.Parcalar.Where(p => p.sabit != null).Select(p => p.sabit.Metin + " ")); if (!Suzgec.Metin(ic) || !Regex.IsMatch(ic, "[A-Za-z]{2,}") || s.Contains('⟪') || Dil.Yabanci(ic)) continue; foreach (var p in bl.Parcalar) if (p.sabit != null) p.sabit.Parcasi = bl; bl.Islendi = true; var yer = Ad(bl.Yontem);
            if (b.Al(new Metin { Kimlik = $"kod|{bl.Yontem.Module.Name}|{bl.Yontem.FullName}|{bl.Ofset}", Kaynak = s, Anahtar = yer, Yer = "kod:" + yer.Split('.')[0], Tur = Alan.Tur(yer, s), Birlesik = true }) is string t && b.Yaz && KodAnaliz.BirlesikYaz(bl, t, adlar)) { degisen.Add(bl.Yontem.Module); n++; }
        }
        foreach (var m in k.Metinler)
        {
            if (m.Parcasi is { Islendi: true } || m.Kullanim != Kullanim.Gorunur || !Insan(m.Metin) || MetinAkisi.Engelli(m.Metin, m.Kisitlar, out var koru)) continue; var yer = Ad(m.Yontem);
            if (b.Al(new Metin { Kimlik = $"kod|{m.Yontem.Module.Name}|{m.Yontem.FullName}|{m.Ofset}", Kaynak = m.Metin, Anahtar = yer, Yer = "kod:" + yer.Split('.')[0], Tur = Alan.Tur(yer, m.Metin), Koru = koru, Not = m.Parcasi != null ? "code joins this piece with other values; keep leading/trailing spaces" : null }) is string t && b.Yaz) { m.Komut.Operand = t; degisen.Add(m.Yontem.Module); n++; }
        }
        // programa gömülü dil dosyaları (Terraria.Localization.Content.en-US.json, Strings.resources)
        foreach (var md in k.Moduller)
        {
            var kay = md.Resources.OfType<EmbeddedResource>().ToList(); var kd = Dil.Kardesler(kay.Select(r => r.Name.Replace('.', '/'))); for (int i = 0; i < kay.Count; i++)
            {
                var r = kay[i]; if (r.Name.StartsWith("TurkceYama")) continue; var dil = kd.TryGetValue(r.Name.Replace('.', '/'), out var x) ? x : GomuluDil(r.Name); if (dil is not (null or "en")) continue; var v = r.GetResourceData(); byte[] y = r.Name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase) ? Kaynaklar(b, md.Name + "|" + r.Name, v) : MetinDosyasi.Uzantilar.IsMatch(r.Name) ? new MetinDosyasi { Dosya = md.Name + "|" + r.Name, DilMi = dil == "en", Al = m => { if (m.Yer.Length == 0) m.Yer = r.Name; return b.Al(m); } }.Gez(v) : null;
                if (y != null && b.Yaz) { md.Resources[md.Resources.IndexOf(r)] = new EmbeddedResource(r.Name, r.Attributes, y); degisen.Add(md); }
            }
        }
        if (n > 0) b.Say("kod yazısı", n); foreach (var m in degisen) { var ms = new MemoryStream(); try { m.Write(ms); hazir.Add((k.Dosya[m], ms.ToArray(), "kod")); } catch (Exception e) when (e is NotSupportedException or ArgumentException or AssemblyResolutionException or InvalidOperationException) { b.G?.Uyar($"{m.Name} yazılamadı ({e.Message}); koddaki metinler İngilizce kaldı."); } }
    }
    static string GomuluDil(string ad) { var m = Regex.Match(ad, @"(?:^|[._\-])([a-z]{2}(?:[-_][A-Za-z]{2,4})?)(?=[._\-])"); foreach (Match x in Regex.Matches(ad, @"(?<=^|[._])([A-Za-z]{2,3}[-_][A-Za-z]{2,4}|english|german|french|spanish|italian|russian|polish|portuguese|chinese|japanese|korean)(?=[._]|$)", RegexOptions.IgnoreCase)) { if (Dil.Ingilizce(x.Value)) return "en"; if (Dil.Turkce(x.Value)) return "tr"; if (Dil.Baska(x.Value)) return "x"; } _ = m; return null; }
    static bool Yonetilen(string f) { try { using var s = File.OpenRead(f); using var pe = new System.Reflection.PortableExecutable.PEReader(s); return pe.HasMetadata && pe.PEHeaders.CorHeader.Flags.HasFlag(System.Reflection.PortableExecutable.CorFlags.ILOnly); } catch (Exception e) when (e is BadImageFormatException or IOException or InvalidOperationException) { return false; } }
    /// <summary>.resources: metinler çevrilir, öteki değerler ham hâliyle geçirilir.</summary>
    static byte[] Kaynaklar(Baglam b, string ad, byte[] v)
    {
        try
        {
            using var o = new ResourceReader(new MemoryStream(v)); var ms = new MemoryStream(); bool dg = false; using (var w = new ResourceWriter(ms)) { foreach (System.Collections.DictionaryEntry e in o) { var k = (string)e.Key; o.GetResourceData(k, out var tur, out var ham); if (tur == "ResourceTypeCode.String") { var s = new BinaryReader(new MemoryStream(ham)).ReadString(); if (Suzgec.Metin(s) && !Dil.Yabanci(s) && Alan.Bak(k) != Alan.Durum.Ic && b.Al(new Metin { Kimlik = ad + "|" + k, Kaynak = s, Anahtar = k, Yer = ad.Split('|')[^1], Tur = Alan.Tur(k, s) }) is string t) { s = t; dg = true; } w.AddResource(k, s); } else return null; } w.Generate(); } return dg ? ms.ToArray() : null;
        }
        catch (Exception e) when (e is ArgumentException or BadImageFormatException or NotSupportedException or IOException or InvalidOperationException or System.Runtime.Serialization.SerializationException) { return null; }
    }
}
