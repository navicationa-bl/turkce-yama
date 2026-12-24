using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;
using TurkceYama.YaziTipi;

namespace TurkceYama.Motorlar.RpgMaker;

/// <summary>RPG Maker XP, VX ve VX Ace: Ruby verileri (rxdata/rvdata/rvdata2), şifreli arşivleri, betiklerdeki arayüz yazıları ve yazı tipleri.</summary>
public sealed class RgssMotor : Motor
{
    public override string Ad => "RPG Maker XP/VX/Ace"; static string Arsiv(Oyun o) => new[] { "*.rgss3a", "*.rgss2a", "*.rgssad" }.SelectMany(p => Directory.GetFiles(o.Kok, p)).FirstOrDefault();
    static string Uzanti(Oyun o) { var d = Path.Combine(o.Kok, "Data"); return Directory.Exists(d) ? new[] { ".rvdata2", ".rvdata", ".rxdata" }.FirstOrDefault(u => File.Exists(Path.Combine(d, "System" + u))) : null; }
    public override int Tani(Oyun o) { try { return Arsiv(o) != null || Uzanti(o) != null ? 97 : 0; } catch (IOException) { return 0; } }

    Baglam _b; bool _r19, _xp; int _en;
    public override string ResmiTurkce(Oyun o) => null;
    public override void Gez(Baglam b)
    {
        _b = b; var ay = Arsiv(b.Oyun); RgssArsiv ar = null; var dosya = new List<(string ad, Func<byte[]> oku, Action<byte[]> yaz)>(); var arsivDeg = new List<(RgssArsiv.Girdi, byte[])>(); try
        {
            if (ay != null) { ar = new RgssArsiv(b.AsilAc(ay)); foreach (var g in ar.Dosyalar.GroupBy(g => g.Ad.ToLowerInvariant()).Select(g => g.Last())) { var x = g; dosya.Add((g.Ad, () => ar.Oku(x), v => arsivDeg.Add((x, v)))); } } var arsivli = dosya.Select(d => d.ad.ToLowerInvariant()).ToHashSet();
            foreach (var k in new[] { "Data", "Fonts" }) { var d = Path.Combine(b.Oyun.Kok, k); if (Directory.Exists(d)) foreach (var f in Directory.GetFiles(d)) { var ad = k + "/" + Path.GetFileName(f); if (arsivli.Contains(ad.ToLowerInvariant())) continue; var y = f; dosya.Add((ad, () => b.Oku(y), v => b.Koy(y, v, k == "Data" ? "metin" : "yazıtipi"))); } }
            var veri = dosya.Where(d => Regex.IsMatch(d.ad, @"^Data/.*\.r[vx]data2?$", RegexOptions.IgnoreCase) && !Regex.IsMatch(d.ad, @"/(?:Animations|Tilesets|MapInfos|Areas)\.", RegexOptions.IgnoreCase)).OrderBy(d => d.ad, StringComparer.OrdinalIgnoreCase).ToList(); if (veri.Count == 0) throw new NotSupportedException("Oyunun veri dosyaları bulunamadı."); _r19 = veri[0].ad.EndsWith("2"); _xp = veri[0].ad.EndsWith(".rxdata", StringComparison.OrdinalIgnoreCase); var agac = new List<(string ad, RNesne n, bool birebir, Action<byte[]> yaz)>();
            foreach (var (ad, oku, yaz) in veri) { b.Iptal.ThrowIfCancellationRequested(); try { var h = oku(); var n = RubyMarshal.Oku(h); agac.Add((Path.GetFileNameWithoutExtension(ad), n, RubyMarshal.Yaz(n).AsSpan().SequenceEqual(h), yaz)); } catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException or OverflowException) { b.G?.Ayrinti($"{ad}: {e.Message}"); } }
            _en = 0; foreach (var (_, n, _, _) in agac) Olc(n, new(ReferenceEqualityComparer.Instance)); _en = Math.Clamp(_en, _xp ? 44 : 40, 62); foreach (var (ad, n, birebir, yaz) in agac) { b.Iptal.ThrowIfCancellationRequested(); _degisti = false; if (ad.Equals("Scripts", StringComparison.OrdinalIgnoreCase)) Betikler(n); else Veri(ad, n); if (!_degisti || !b.Yaz) continue; if (!birebir) { b.G?.Ayrinti(ad + ": yapısı tam korunamadığı için yazılmadı"); continue; } yaz(RubyMarshal.Yaz(n)); }
            if (b.YaziTipleri) foreach (var (ad, oku, yaz) in dosya.Where(d => Regex.IsMatch(d.ad, @"\.(?:ttf|otf)$", RegexOptions.IgnoreCase))) try { if (Ttf.Turkcelestir(oku(), out var rapor) is { } y) { b.Say("yazı tipi"); b.G?.Ayrinti($"{ad}: {rapor}"); if (b.Yaz) yaz(y); } } catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException) { b.G?.Ayrinti($"{ad}: yazı tipi okunamadı ({e.Message})"); }
            if (b.Resimler != null) Resimler(ar, arsivDeg); if (!b.Yaz || arsivDeg.Count == 0) return; var (parca, ek) = ar.Hazirla(arsivDeg); ar.Dispose(); ar = null; b.KoyYerinde(ay, parca, ek, "metin");
        }
        finally { ar?.Dispose(); }
    }
    bool _degisti;
    static readonly Regex KodR = new(@"\\[A-Za-z]{1,3}\[[^\]]*\]|\\[.|!><^$\\{}]|\\[A-Za-z]", RegexOptions.Compiled);
    static bool Komut(RNesne n) => n.T == 'o' && n.Ad == "RPG::EventCommand"; static int Kod(RNesne n) => (int)(n.Al("@code")?.Sayi ?? 0); static List<RNesne> Par(RNesne n) => n.Al("@parameters")?.L;
    void Olc(RNesne n, HashSet<RNesne> g) { if (!g.Add(n)) return; if (Komut(n) && Kod(n) == 401 && Par(n) is { Count: > 0 } p && p[0].Yazi is { } s) _en = Math.Max(_en, Math.Min(62, KodR.Replace(s, "").Length)); if (n.L != null) foreach (var x in n.L) Olc(x, g); if (n.S != null) foreach (var (_, d) in n.S) Olc(d, g); if (n.Oz != null) foreach (var (_, d) in n.Oz) Olc(d, g); }

    string Al(string kimlik, string s, string yer, MetinTuru tur, string anahtar, string kim = null, string not = null, int en = 0, int sat = 0) { if (string.IsNullOrEmpty(s) || !Suzgec.Metin(s, true) || Dil.Yabanci(s)) return null; var t = _b.Al(new Metin { Kimlik = kimlik, Kaynak = s, Yer = yer, Tur = tur, Anahtar = anahtar, Konusan = kim, Not = not, SatirGenisligi = en, SatirSayisi = sat }); return _b.Yaz ? t : null; }
    void Alan_(RNesne o, string alan, string kimlik, string yer, MetinTuru tur, string anahtar = null, string not = null) { if (o.Al(alan) is { T: '"' } s && Al(kimlik + "|" + alan, s.Yazi, yer, tur, anahtar ?? yer + "." + alan.TrimStart('@'), null, not) is { } t) { s.Yaz(t, _r19); _degisti = true; } }
    void Dizi(RNesne a, string kimlik, string yer, MetinTuru tur) { if (a?.L != null) for (int i = 0; i < a.L.Count; i++) if (a.L[i] is { T: '"' } s && Al($"{kimlik}|{i}", s.Yazi, yer, tur, yer) is { } t) { s.Yaz(t, _r19); _degisti = true; } }
    void Veri(string ad, RNesne n)
    {
        if (ad == "System") { Alan_(n, "@currency_unit", "System", "System", MetinTuru.Ad); Alan_(n, "@game_title", "System", "System", MetinTuru.Ad); foreach (var x in new[] { "@elements", "@skill_types", "@weapon_types", "@armor_types" }) Dizi(n.Al(x), "System|" + x, "System:" + x[1..], MetinTuru.Ad); foreach (var tx in new[] { "@terms", "@words" }) if (n.Al(tx) is { Oz: { } oz } t) foreach (var (a, d) in oz.ToList()) if (d.T == '"') Alan_(t, a, "System|terms", "System:terms", MetinTuru.Arayuz); else Dizi(d, "System|terms|" + a, "System:" + a[1..], MetinTuru.Arayuz); return; }
        if (Regex.IsMatch(ad, @"^Map\d+$")) { Alan_(n, "@display_name", ad, ad, MetinTuru.Ad); if (n.Al("@events")?.S is { } ev) foreach (var (k, e) in ev) Olay(e, ad, $"{ad}|{k.Sayi}"); return; } if (n.L == null) return;
        for (int i = 0; i < n.L.Count; i++)
        {
            var y = n.L[i]; if (y.T != 'o') continue; var k = $"{ad}|{i}"; switch (ad) { case "Actors": case "Classes": case "Enemies": Alan_(y, "@name", k, ad, MetinTuru.Ad); Alan_(y, "@nickname", k, ad, MetinTuru.Ad); Alan_(y, "@description", k, ad, MetinTuru.Aciklama); break; case "Skills": case "Items": case "Weapons": case "Armors": case "States": Alan_(y, "@name", k, ad, MetinTuru.Ad); Alan_(y, "@description", k, ad, MetinTuru.Aciklama, y.Al("@name")?.Yazi); foreach (var m in new[] { "@message1", "@message2", "@message3", "@message4" }) Alan_(y, m, k, ad, MetinTuru.Sistem, null, Yonerge.OnekNotu); break; case "CommonEvents": Komutlar(y.Al("@list"), ad + ":" + y.Al("@name")?.Yazi, k); break; case "Troops": Olay(y, ad, k); break; }
        }
    }
    void Olay(RNesne e, string ad, string kimlik) { if (e.Al("@pages")?.L is { } p) for (int i = 0; i < p.Count; i++) Komutlar(p[i].Al("@list"), ad + ":" + (e.Al("@name")?.Yazi is { } n && !Regex.IsMatch(n, @"^EV\d+$") ? n : kimlik.Split('|')[^1]), $"{kimlik}|{i}"); }
    void Komutlar(RNesne liste, string yer, string kimlik)
    {
        if (liste?.L is not { } l) return; for (int i = 0; i < l.Count; i++)
        {
            var c = l[i]; if (!Komut(c) || Par(c) is not { } p) continue; int kod = Kod(c); if (_xp && kod == 101 || !_xp && kod == 401 || kod == 405)
            {
                // XP'de ilk satır 101 komutunun kendisindedir; VX ve Ace'te 101 yalnız yüz resmini taşır
                int b = i; var s = new List<string>(); while (i < l.Count && (i == b || Kod(l[i]) == (kod == 405 ? 405 : 401)) && Par(l[i]) is { Count: > 0 } q && q[0].T == '"') { s.Add(q[0].Yazi); i++; } if (i == b) continue; i--; var tam = string.Join("\n", s); var kim = Regex.Match(tam, @"^\\[Nn]{1,2}?<([^>]+)>|^\\C\[\d+\]([^\\\n:]{2,24}):?\\C\[0\]\s*\n|^([A-Z][\w' ]{1,20}):\s*\n"); if (Al($"{kimlik}|{b}", tam, yer, kod == 405 ? MetinTuru.Anlati : MetinTuru.Diyalog, null, kim.Success ? kim.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value : null, null, _en, kod == 405 ? 0 : 4) is not { } t) continue; var y = (t.Contains('\n') || KodR.Replace(t, "").Length <= _en ? t : Etiket.SatirlaraBol(t, _en)).Split('\n'); var girinti = c.Al("@indent"); l.RemoveRange(b, s.Count);
                for (int k = 0; k < y.Length; k++) l.Insert(b + k, new RNesne { T = 'o', Ad = "RPG::EventCommand", Oz = new() { ("@parameters", new RNesne { T = '[', L = new() { RNesne.Metin(y[k], _r19) } }), ("@indent", girinti), ("@code", RNesne.Tam(_xp && k == 0 ? 101 : kod == 405 ? 405 : 401)) } }); i = b + y.Length - 1; _degisti = true; continue;
            }
            if (kod == 102 && p.Count > 0) Dizi(p[0], $"{kimlik}|{i}", yer, MetinTuru.Secenek); else if (kod is 320 or 324 && p.Count > 1 && p[1] is { T: '"' } a && Al($"{kimlik}|{i}", a.Yazi, yer, MetinTuru.Ad, "name") is { } ta) { a.Yaz(ta, _r19); _degisti = true; } else if (kod == 402 && p.Count > 1 && p[1] is { T: '"' } se && _b.Yaz) { /* düzenleyicinin notu; oyun sıra numarasına bakar */ }
        }
    }

    // ================= betiklerdeki yazılar =================
    static readonly Regex Dizgi = new(@"(?<on>[\w.@$:]*\s*(?:=\s*|\(\s*(?:[^()""'\n]*,\s*)?|\s))(?<q>[""'])(?<m>(?:(?!\k<q>)[^\\\n#]|\\.|\#(?!\{))*)\k<q>", RegexOptions.Compiled);
    void Betikler(RNesne n)
    {
        if (n.L == null) return; for (int i = 0; i < n.L.Count; i++)
        {
            if (n.L[i].L is not { Count: >= 3 } e || e[2].B == null) continue; var ad = e[1].Yazi ?? ""; string s; try { using var z = new ZLibStream(new MemoryStream(e[2].B), CompressionMode.Decompress); using var m = new MemoryStream(); z.CopyTo(m); s = Encoding.UTF8.GetString(m.ToArray()); } catch (InvalidDataException) { continue; }
            bool sozluk = Regex.IsMatch(ad, @"^\W*Vocab\b") || Regex.IsMatch(s, @"(?m)^\s*module\s+Vocab\b"); var sat = s.Split('\n'); bool d = false, vocab = false; for (int j = 0; j < sat.Length; j++)
            {
                var h = sat[j]; if (Regex.IsMatch(h, @"^\s*#")) continue; if (Regex.IsMatch(h, @"^\s*module\s+Vocab\b")) vocab = true; else if (Regex.IsMatch(h, @"^end\b")) vocab = false; sat[j] = Dizgi.Replace(h, m => { var on = m.Groups["on"].Value.Trim(); var ham = m.Groups["m"].Value; var q = m.Groups["q"].Value; var t = q == "\"" ? ham.Replace("\\n", "\n").Replace("\\\"", "\"").Replace("\\\\", "\\") : ham.Replace("\\'", "'"); bool ekran = vocab && sozluk || Regex.IsMatch(on, @"(?:draw_text(?:_ex)?|add_command|set_text|\bprint_text|show_message)\s*\("); if (!(ekran ? Suzgec.Metin(t, true) && Suzgec.Ingilizce(t) : Regex.IsMatch(on, @"^[A-Z]\w*\s*=$") && Suzgec.Cumle(t, 3))) return m.Value; if (Al($"betik|{ad}|{j}|{m.Index}", t, "betik:" + ad, t.Length > 50 ? MetinTuru.Aciklama : MetinTuru.Arayuz, on.TrimEnd('=', '(', ' ')) is not { } y) return m.Value; d = true; return m.Groups["on"].Value + q + (q == "\"" ? y.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") : y.Replace("'", "\\'")) + q; });
            }
            if (!d) continue; using var o = new MemoryStream(); using (var z = new ZLibStream(o, CompressionLevel.Optimal, true)) z.Write(Encoding.UTF8.GetBytes(string.Join("\n", sat))); e[2].B = o.ToArray(); _degisti = true;
        }
    }

    void Resimler(RgssArsiv ar, List<(RgssArsiv.Girdi, byte[])> deg)
    {
        static bool Uygun(string ad) => Regex.IsMatch(ad, @"^Graphics/(?:Pictures|Titles\w*|System|Gameovers)/.*\.(?:png|jpe?g|bmp)$", RegexOptions.IgnoreCase); void Bak(string ad, Func<byte[]> oku, Action<byte[]> yaz) { _b.Iptal.ThrowIfCancellationRequested(); var v = oku(); if (Gorsel.ResimDosyasi.Olcu(v) is not (int en, int boy) || !_b.Resimler.Ilgili(ad, en, boy)) return; if (_b.Resimler.Al(new Resim { Kimlik = ad, Ad = Path.GetFileNameWithoutExtension(ad), En = en, Boy = boy, Piksel = () => Gorsel.ResimDosyasi.Coz(v) }) is { } y && _b.Yaz) { yaz(Gorsel.ResimDosyasi.Kodla(y, en, boy, Path.GetExtension(ad))); _b.Say("görsel"); } }
        if (ar != null) foreach (var g in ar.Dosyalar.Where(g => Uygun(g.Ad))) Bak(g.Ad, () => ar.Oku(g), v => deg.Add((g, v))); var d = Path.Combine(_b.Oyun.Kok, "Graphics"); if (Directory.Exists(d)) foreach (var f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories)) { var ad = Path.GetRelativePath(_b.Oyun.Kok, f).Replace('\\', '/'); if (Uygun(ad)) Bak(ad, () => _b.Oku(f), v => _b.Koy(f, v, "görsel")); }
    }
}
