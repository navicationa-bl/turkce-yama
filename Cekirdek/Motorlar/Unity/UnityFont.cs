using AssetsTools.NET;
using AssetsTools.NET.Extra;
using TurkceYama.Gorsel;
using TurkceYama.YaziTipi;

namespace TurkceYama.Motorlar.Unity;

/// <summary>
/// Oyunun kendi yazı tiplerine eksik Türkçe harfleri ekler: TextMeshPro (yeni ve eski biçim, çok sayfalı atlas), eski usul bitmap Font
/// ve içinde TTF/OTF taşıyan dinamik fontlar. Atlasta boş yer yoksa atlas yukarı doğru büyütülür; var olan harfler yerinde kalır.
/// </summary>
public sealed class UnityFont(UnityDosya u, Baglam b)
{
    readonly HashSet<char> _gerek = new(GlifUretici.Harfler);
    public readonly List<string> Rapor = new();
    /// <summary>Çevirilerde geçen şapkalı harfler de istenir.</summary>
    public void Gerekli(string s) { foreach (var c in s) if (GlifUretici.Sapkali.Contains(c)) _gerek.Add(c); }

    public void Uygula(UnityDosya.Dosya d)
    {
        foreach (var v in d.Varliklar)
        {
            var turde = new Dictionary<ushort, bool>();
            foreach (var i in v.file.GetAssetsOfType(AssetClassID.MonoBehaviour).ToList())
            {
                if (i.ByteSize < 300) continue; ushort bn = i.GetScriptIndex(v.file); if (turde.TryGetValue(bn, out var tv) && !tv) continue; var x = u.Oku(d, v, i, false); if (x == null) continue;
                if (bn != 0xFFFF && !turde.ContainsKey(bn) && !(turde[bn] = x.TemplateField.Children.Any(c => c.Name is "m_GlyphTable" or "m_glyphInfoList"))) continue;
                bool yeni = !x["m_CharacterTable"].IsDummy && !x["m_GlyphTable"].IsDummy, eski = !x["m_glyphInfoList"].IsDummy && !x["m_fontInfo"].IsDummy; if (!yeni && !eski) continue;
                if (yeni && x["m_CharacterTable"]["Array"].Children.Count == 0 && eski && x["m_glyphInfoList"]["Array"].Children.Count > 0) yeni = false; string ad = x["m_Name"].AsString;
                try
                {
                    if (yeni && !x["m_AtlasPopulationMode"].IsDummy && x["m_AtlasPopulationMode"].AsInt != 0 && !x["m_SourceFontFile"].IsDummy && x["m_SourceFontFile"]["m_PathID"].AsLong != 0) continue;   // dinamik: TTF yamanır
                    if (u.Oku(d, v, i, true) == null) { Rapor.Add($"Yazı tipi {ad}: güvenle yazılamıyor, atlandı"); continue; }
                    int n = yeni ? Yeni(d, v, x) : Eski(d, v, x); if (n > 0) { UnityDosya.Degistir(d, v, i, x, "yazıtipi"); b.Say("yazı tipi"); Rapor.Add($"Yazı tipi {ad}: {n} harf eklendi"); } else if (n < 0) Rapor.Add($"Yazı tipi {ad}: Türkçe harf eklenemedi");
                }
                catch (Exception e) when (e is not OperationCanceledException) { Rapor.Add($"Yazı tipi {ad}: atlandı ({e.Message.Split('\n')[0]})"); }
            }
            foreach (var i in v.file.GetAssetsOfType(AssetClassID.Font).ToList())
            {
                if (i.ByteSize < 200 || i.ByteSize > 40 << 20) continue;
                // font verisi bayt dizisi olarak okunsun (bayt başına nesne GB'larca bellek tutuyordu)
                var fs = d.Am.GetTemplateBaseField(v, i).Children.FirstOrDefault(c => c.Name == "m_FontData")?.Children.FirstOrDefault(c => c.Name == "Array"); if (fs != null) fs.ValueType = AssetValueType.ByteArray;
                var x = u.Oku(d, v, i, true); if (x == null || x["m_FontData"].IsDummy) continue; var ad = x["m_Name"].AsString;
                try
                {
                    var ham = Bayt(x["m_FontData"]);
                    if (ham is { Length: > 1000 }) { var t = Ttf.Turkcelestir(ham, out var rp); if (t == null) continue; BaytYaz(x["m_FontData"], t); UnityDosya.Degistir(d, v, i, x, "yazıtipi"); b.Say("yazı tipi"); Rapor.Add($"Yazı tipi {ad}: {rp}"); }
                    else { int n = Bitmap(d, v, x); if (n > 0) { UnityDosya.Degistir(d, v, i, x, "yazıtipi"); b.Say("yazı tipi"); Rapor.Add($"Yazı tipi {ad}: {n} harf eklendi (bitmap)"); } }
                }
                catch (Exception e) when (e is not OperationCanceledException) { Rapor.Add($"Yazı tipi {ad}: atlandı ({e.Message.Split('\n')[0]})"); }
            }
        }
    }

    /// <summary>Dosyadaki görüntü yazı tipleri (TextMeshPro): adı, harfi veren işlev ve harf biçiminin saydamlıkta değil parlaklıkta olup olmadığı.</summary>
    IEnumerable<(string ad, Func<char, Glif> bul, bool renkte)> Atlaslar(UnityDosya.Dosya d)
    {
        foreach (var v in d.Varliklar) foreach (var i in v.file.GetAssetsOfType(AssetClassID.MonoBehaviour).ToList())
            {
                if (i.ByteSize < 300 || u.Sablon(d, v, i) is not { } sb || !sb.Children.Any(c => c.Name is "m_GlyphTable" or "m_glyphInfoList") || u.Oku(d, v, i, false) is not { } x) continue; Func<char, Glif> bul; Atlas ilk = null; bool eski = !x["m_glyphInfoList"].IsDummy && x["m_glyphInfoList"]["Array"].Children.Count > 0;
                if (eski)
                {
                    var a = ilk = AtlasAc(d, v, x["atlas"]); if (a == null) continue; int pay = Math.Max(1, (int)x["m_fontInfo"]["Padding"].AsFloat); static int Y(AssetTypeValueField g, string ad) => (int)MathF.Round(g[ad].AsFloat); var hr = new Dictionary<char, AssetTypeValueField>(); foreach (var g in x["m_glyphInfoList"]["Array"].Children) if (g["id"].AsInt is > 0 and <= 0xFFFF) hr[(char)g["id"].AsInt] = g;
                    bul = c => !hr.TryGetValue(c, out var g) ? null : g["width"].AsFloat <= 0 ? new Glif { Adv = g["xAdvance"].AsFloat } : Kes(a, Y(g, "x"), a.Y - Y(g, "y") - Y(g, "height"), Y(g, "width"), Y(g, "height"), pay, g["xOffset"].AsFloat, g["yOffset"].AsFloat, g["xAdvance"].AsFloat);
                }
                else
                {
                    var gl = new Dictionary<uint, AssetTypeValueField>(); foreach (var g in x["m_GlyphTable"]["Array"].Children) gl[g["m_Index"].AsUInt] = g; var hr = new Dictionary<char, AssetTypeValueField>(); foreach (var k in x["m_CharacterTable"]["Array"].Children) if (k["m_Unicode"].AsUInt <= 0xFFFF && gl.TryGetValue(k["m_GlyphIndex"].AsUInt, out var g)) hr[(char)k["m_Unicode"].AsUInt] = g;
                    int pay = !x["m_AtlasPadding"].IsDummy && x["m_AtlasPadding"].AsInt > 0 ? x["m_AtlasPadding"].AsInt : 5; var sayfa = new Dictionary<int, Atlas>(); var tx = x["m_AtlasTextures"]["Array"]; ilk = Sayfa(0); Atlas Sayfa(int no) => sayfa.TryGetValue(no, out var a) ? a : sayfa[no] = AtlasAc(d, v, !tx.IsDummy && tx.Children.Count > no ? tx[no] : x["m_AtlasTexture"].IsDummy ? x["atlas"] : x["m_AtlasTexture"]);
                    bul = c => { if (!hr.TryGetValue(c, out var g)) return null; var r = g["m_GlyphRect"]; var m = g["m_Metrics"]; float adv = m["m_HorizontalAdvance"].AsFloat; var a = Sayfa(g["m_AtlasIndex"].IsDummy ? 0 : g["m_AtlasIndex"].AsInt); return a == null || r["m_Width"].AsInt <= 0 ? new Glif { Adv = adv } : Kes(a, r["m_X"].AsInt, r["m_Y"].AsInt, r["m_Width"].AsInt, r["m_Height"].AsInt, pay, m["m_HorizontalBearingX"].AsFloat, m["m_HorizontalBearingY"].AsFloat, adv); };
                }
                bool renkte = ilk is { K: 4 } && Enumerable.Range(0, ilk.P.Length / 4).All(k => ilk.P[k * 4 + 3] == 255); yield return (x["m_Name"].AsString, bul, renkte);
            }
    }
    /// <summary>Oyunun yazı tiplerini Ttf.Goren'e verir: dosya olarak duranları olduğu gibi, yalnız harf atlası olanları çizgiye çevirerek.</summary>
    public void Goster(UnityDosya.Dosya d)
    {
        if (Ttf.Goren == null) return; foreach (var v in d.Varliklar) foreach (var i in v.file.GetAssetsOfType(AssetClassID.Font).ToList())
            {
                if (i.ByteSize < 200 || i.ByteSize > 40 << 20) continue; var fs = d.Am.GetTemplateBaseField(v, i).Children.FirstOrDefault(c => c.Name == "m_FontData")?.Children.FirstOrDefault(c => c.Name == "Array"); if (fs != null) fs.ValueType = AssetValueType.ByteArray; if (u.Oku(d, v, i, false) is { } x && Bayt(x["m_FontData"]) is { Length: > 1000 } ham) Ttf.Goren(ham);
            }
        foreach (var (ad, bul, renkte) in Atlaslar(d)) try { if (Ttf.Cizimden(ad, bul, renkte) is { } t) Ttf.Goren(t); } catch (Exception e) when (e is not OperationCanceledException) { b.G?.Ayrinti($"Yazı tipi {ad}: çizgiye çevrilemedi ({e.Message.Split('\n')[0]})"); }
    }

    /// <summary>Dosyadaki görüntü yazı tipleriyle örnek bir yazı çizer (gri, yukarıdan aşağı): harflerin gerçek görünüşünü denetlemek için.</summary>
    internal IEnumerable<(string ad, byte[] gri, int en, int boy)> Ornek(UnityDosya.Dosya d, string yazi)
    {
        foreach (var (ad, bul, _) in Atlaslar(d))
            {
                var l = yazi.Select(c => (c, g: bul(c))).ToList(); if (l.All(t => t.g == null)) continue; float en = 8, ust = 1, alt = 0; foreach (var (_, g) in l) { if (g == null) { en += 12; continue; } en += Math.Max(g.Adv, 1); ust = Math.Max(ust, g.By); alt = Math.Min(alt, g.By - g.H); }
                int W = (int)en + 24, H = (int)(ust - alt) + 16; var p = new byte[W * H]; float kx = 6; int taban = (int)ust + 8;
                foreach (var (_, g) in l)
                {
                    if (g == null) { for (int j = 0; j < 10; j++) for (int k = 0; k < 8; k++) p[(taban - j - 1) * W + (int)kx + k] = 90; kx += 12; continue; }
                    if (g.W > 0) for (int j = 0; j < g.H; j++) for (int k = 0; k < g.W; k++) { int px = (int)MathF.Round(kx + g.Bx) + k, py = taban - (int)MathF.Round(g.By) + (g.H - 1 - j); if (px < 0 || py < 0 || px >= W || py >= H) continue; float s = Math.Clamp((g.Alfa(k, j) - 104) / 44f, 0, 1); int n = py * W + px; p[n] = Math.Max(p[n], (byte)(s * 255)); } kx += g.Adv;
                }
                yield return (ad, p, W, H);
            }
    }

    internal static byte[] Bayt(AssetTypeValueField f)
    {
        if (f.IsDummy) return null; if (f.Value != null && f.Value.ValueType == AssetValueType.ByteArray) return f.AsByteArray; var a = f["Array"]; if (a.IsDummy) return null;
        if (a.Value != null && a.Value.ValueType == AssetValueType.ByteArray) return a.AsByteArray; return a.Children?.Select(c => unchecked((byte)c.AsInt)).ToArray();
    }
    internal static void BaytYaz(AssetTypeValueField f, byte[] v)
    {
        if (f.Value != null && f.Value.ValueType == AssetValueType.ByteArray) { f.AsByteArray = v; return; } var a = f["Array"]; if (a.Value != null && a.Value.ValueType == AssetValueType.ByteArray) { a.AsByteArray = v; return; }
        var ornek = a.Children[0]; var l = new List<AssetTypeValueField>(v.Length); foreach (var x in v) { var c = ornek.Clone(); c.AsInt = ornek.Value.ValueType == AssetValueType.Int8 ? (sbyte)x : x; l.Add(c); } a.Children = l;
    }

    // ---------------- atlas ----------------
    sealed class Atlas { public byte[] P; public int G, Y, K, EskiY, Bicim; public AssetFileInfo Bilgi; public AssetTypeValueField Alan; public Yerlestirici Yer; public bool Degisti; }

    Atlas AtlasAc(UnityDosya.Dosya d, AssetsFileInstance v, AssetTypeValueField pptr)
    {
        if (pptr.IsDummy || pptr["m_FileID"].AsInt != 0) return null; var i = v.file.GetAssetInfo(pptr["m_PathID"].AsLong); if (i == null) return null; var x = u.Oku(d, v, i, true); if (x == null) return null;
        int g = x["m_Width"].AsInt, y = x["m_Height"].AsInt, f = x["m_TextureFormat"].AsInt; if (g < 16 || y < 16) return null; var ham = Bayt(x["image data"]); if (ham == null || ham.Length == 0) ham = u.AkisOku(d, x["m_StreamData"]); if (ham == null) return null;
        var a = new Atlas { G = g, Y = y, EskiY = y, Bilgi = i, Alan = x, Bicim = f, Yer = new Yerlestirici(g, y) };
        if (f is Doku.Alpha8 or Doku.R8) { if (ham.Length < g * y) return null; a.K = 1; a.P = ham[..(g * y)]; }
        else { a.P = Doku.Coz(ham, f, g, y); if (a.P == null) return null; a.K = 4; if (f == Doku.BC4) { var t = new byte[g * y]; for (int k = 0; k < t.Length; k++) t[k] = a.P[k * 4]; a.P = t; a.K = 1; a.Bicim = Doku.R8; } }
        return a;
    }
    void AtlasYaz(UnityDosya.Dosya d, AssetsFileInstance v, Atlas a)
    {
        var x = a.Alan; x["m_Height"].AsInt = a.Y; byte[] veri = a.P; int f = a.K == 1 ? a.Bicim is Doku.R8 ? Doku.R8 : Doku.Alpha8 : Doku.RGBA32, mip = 1;
        if (a.K == 4 && !x["m_MipCount"].IsDummy && x["m_MipCount"].AsInt > 1) { mip = 1; for (int g = a.G, y = a.Y; g > 1 || y > 1; g /= 2, y /= 2) mip++; veri = Doku.Kodla(null, ref f, a.G, a.Y, mip, a.P, null); }
        x["m_TextureFormat"].AsInt = f; if (!x["m_MipCount"].IsDummy) x["m_MipCount"].AsInt = mip; if (!x["m_MipMap"].IsDummy) x["m_MipMap"].AsBool = mip > 1; BaytYaz(x["image data"], veri);
        if (!x["m_CompleteImageSize"].IsDummy) x["m_CompleteImageSize"].AsUInt = (uint)veri.Length; var sd = x["m_StreamData"]; if (!sd.IsDummy) { sd["offset"].AsLong = 0; sd["size"].AsUInt = 0; sd["path"].AsString = ""; }
        UnityDosya.Degistir(d, v, a.Bilgi, x, "yazıtipi");
    }
    static Glif Kes(Atlas a, int x, int y, int w, int h, int pay, float bx, float by, float adv)
    {
        var r = new Glif { W = w, H = h, Pay = pay, K = a.K, Bx = bx, By = by, Adv = adv }; r.P = new byte[r.G * r.Y * a.K];
        for (int j = 0; j < r.Y; j++) { int sy = y - pay + j; if (sy < 0 || sy >= a.EskiY) continue; for (int i = 0; i < r.G; i++) { int sx = x - pay + i; if (sx < 0 || sx >= a.G) continue; Buffer.BlockCopy(a.P, (sy * a.G + sx) * a.K, r.P, (j * r.G + i) * a.K, a.K); } }
        return r;
    }
    /// <summary>Harfi atlasa yerleştirir; gövdenin atlastaki köşesini döner.</summary>
    static (int x, int y)? Koy(Atlas a, Glif g)
    {
        var p = a.Yer.Bul(g.G + 1, g.Y + 1); if (p == null) { int yeniY = Math.Max(a.Y + 64, a.Y * 5 / 4) / 4 * 4; while (yeniY < a.Y + g.Y + 1) yeniY += 64; if (yeniY > 8192) return null; Array.Resize(ref a.P, a.G * yeniY * a.K); a.Y = yeniY; a.Yer.Buyut(yeniY); p = a.Yer.Bul(g.G + 1, g.Y + 1); if (p == null) return null; }
        var (x, y) = p.Value; for (int j = 0; j < g.Y; j++) Buffer.BlockCopy(g.P, j * g.G * a.K, a.P, ((y + j) * a.G + x) * a.K, g.G * a.K); a.Degisti = true; return (x + g.Pay, y + g.Pay);
    }

    /// <summary>Eksik harfleri üretip atlasa koyar. ekle: yazı tipine yeni harf; harf zaten varsa (noktasız 'i') yerini yenisi alır.</summary>
    int Ortak(Func<char, Glif> bul, Func<char, Atlas> atlas, bool sdf, float adim, Func<char, bool> var, Action<char, Atlas, int, int, Glif> ekle)
    {
        var ur = new GlifUretici(bul, sdf, adim); int n = 0; bool hata = false; var yapilacak = _gerek.Where(c => !var(c)).ToList(); if (yapilacak.Count == 0) return 0; if (ur.Noktasizi) yapilacak.Add('i');
        // önce hepsi yazı tipinin kendi harflerinden üretilir, sonra yazılır: yeni harfler birbirine örnek olmaz
        foreach (var (c, g) in yapilacak.Select(c => (c, ur.Uret(c))).ToList())
        {
            var a = atlas(c); if (g == null || a == null || Koy(a, g) is not (int x, int y)) { hata = true; continue; } ekle(c, a, x, y, g); n++;
        }
        return n == 0 && hata ? -1 : n;
    }
    static char TabanHarf(char c) => c switch { 'ç' => 'c', 'ğ' => 'g', 'ı' or 'î' => 'i', 'ö' => 'o', 'ş' => 's', 'ü' or 'û' => 'u', 'Ç' => 'C', 'Ğ' => 'G', 'İ' or 'Î' => 'I', 'Ö' => 'O', 'Ş' => 'S', 'Ü' or 'Û' => 'U', 'â' => 'a', _ => 'A' };

    int Yeni(UnityDosya.Dosya d, AssetsFileInstance v, AssetTypeValueField x)
    {
        var kt = x["m_CharacterTable"]["Array"]; var gt = x["m_GlyphTable"]["Array"]; if (kt.Children.Count < 20) return 0; var gl = new Dictionary<uint, AssetTypeValueField>(); foreach (var g in gt.Children) gl[g["m_Index"].AsUInt] = g;
        var hr = new Dictionary<char, (AssetTypeValueField k, AssetTypeValueField g)>(); foreach (var k in kt.Children) { uint un = k["m_Unicode"].AsUInt; if (un <= 0xFFFF && gl.TryGetValue(k["m_GlyphIndex"].AsUInt, out var g)) hr[(char)un] = (k, g); }
        if (_gerek.All(hr.ContainsKey) || !hr.ContainsKey('s') && !hr.ContainsKey('S') || !hr.ContainsKey('e') && !hr.ContainsKey('E')) return 0; var ornek = hr.TryGetValue('s', out var o1) ? o1 : hr['S'];
        int pay = !x["m_AtlasPadding"].IsDummy && x["m_AtlasPadding"].AsInt > 0 ? x["m_AtlasPadding"].AsInt : 5; bool sdf = x["m_AtlasRenderMode"].IsDummy || (x["m_AtlasRenderMode"].AsInt & 0x60) != 0 || x["m_AtlasRenderMode"].AsInt == 0; if (!sdf) pay = Math.Min(pay, 1);
        var tx = x["m_AtlasTextures"]["Array"]; var atl = new Dictionary<int, Atlas>();
        Atlas Sayfa(int no) { if (atl.TryGetValue(no, out var a)) return a; var pp = !tx.IsDummy && tx.Children.Count > no ? tx[no] : no > 0 ? null : x["m_AtlasTexture"].IsDummy ? x["atlas"] : x["m_AtlasTexture"]; a = pp == null ? null : AtlasAc(d, v, pp); if (a != null) foreach (var g in gt.Children) if (No(g) == no) { var r = g["m_GlyphRect"]; if (r["m_Width"].AsInt > 0) a.Yer.Dolu(r["m_X"].AsInt - pay, r["m_Y"].AsInt - pay, r["m_Width"].AsInt + 2 * pay, r["m_Height"].AsInt + 2 * pay); } return atl[no] = a; }
        static int No(AssetTypeValueField g) => g["m_AtlasIndex"].IsDummy ? 0 : g["m_AtlasIndex"].AsInt; var cep = new Dictionary<char, Glif>();
        Glif Bul(char c)
        {
            if (cep.TryGetValue(c, out var g)) return g; if (!hr.TryGetValue(c, out var h)) return cep[c] = null; var r = h.g["m_GlyphRect"]; var m = h.g["m_Metrics"]; var a = Sayfa(No(h.g)); int w = r["m_Width"].AsInt, yk = r["m_Height"].AsInt; if (a == null || w <= 0 || yk <= 0) return cep[c] = null;
            return cep[c] = Kes(a, r["m_X"].AsInt, r["m_Y"].AsInt, w, yk, pay, m["m_HorizontalBearingX"].AsFloat, m["m_HorizontalBearingY"].AsFloat, m["m_HorizontalAdvance"].AsFloat);
        }
        if (Bul(hr.ContainsKey('s') ? 's' : 'S') == null) return -1; uint sira = gl.Keys.Max() + 1; int Harf(char c) => hr.TryGetValue(TabanHarf(c), out var h) || hr.TryGetValue(char.ToUpperInvariant(TabanHarf(c)), out h) ? No(h.g) : 0;
        int n = Ortak(Bul, c => Sayfa(Harf(c)), sdf, 255f / (2 * (pay + 1)), hr.ContainsKey, (c, a, ax, ay, gf) =>
        {
            var g = ornek.g.Clone(); g["m_Index"].AsUInt = sira; if (!g["m_AtlasIndex"].IsDummy) g["m_AtlasIndex"].AsInt = Harf(c); var r = g["m_GlyphRect"]; r["m_X"].AsInt = ax; r["m_Y"].AsInt = ay; r["m_Width"].AsInt = gf.W; r["m_Height"].AsInt = gf.H;
            var m = g["m_Metrics"]; m["m_Width"].AsFloat = gf.W; m["m_Height"].AsFloat = gf.H; m["m_HorizontalBearingX"].AsFloat = gf.Bx; m["m_HorizontalBearingY"].AsFloat = gf.By; m["m_HorizontalAdvance"].AsFloat = gf.Adv; gt.Children.Add(g);
            if (hr.TryGetValue(c, out var eski)) { eski.k["m_GlyphIndex"].AsUInt = sira++; return; } var k = ornek.k.Clone(); k["m_Unicode"].AsUInt = c; k["m_GlyphIndex"].AsUInt = sira; kt.Children.Add(k); hr[c] = (k, g); sira++;
        });
        if (n <= 0) return n; if (!x["m_CharacterTable"].IsDummy) Sirala(kt, "m_Unicode");
        foreach (var (no, a) in atl) if (a is { Degisti: true })
            {
                if (a.Y != a.EskiY && no == 0) { if (!x["m_AtlasHeight"].IsDummy) x["m_AtlasHeight"].AsInt = a.Y; var cs = x["m_CreationSettings"]; if (!cs.IsDummy && !cs["atlasHeight"].IsDummy) cs["atlasHeight"].AsInt = a.Y; if (!x["m_fontInfo"].IsDummy && !x["m_fontInfo"]["AtlasHeight"].IsDummy) x["m_fontInfo"]["AtlasHeight"].AsFloat = a.Y; MalzemeBoy(d, v, a); }
                AtlasYaz(d, v, a);
            }
        return n;
    }
    static void Sirala(AssetTypeValueField dizi, string alan) { var l = dizi.Children.OrderBy(c => c[alan].AsUInt).ToList(); dizi.Children.Clear(); dizi.Children.AddRange(l); }

    /// <summary>Eski TMP (Unity 5-2018.2): tek harf listesi, y yukarıdan ölçülür.</summary>
    int Eski(UnityDosya.Dosya d, AssetsFileInstance v, AssetTypeValueField x)
    {
        var gt = x["m_glyphInfoList"]["Array"]; if (gt.Children.Count < 20) return 0; var hr = new Dictionary<char, AssetTypeValueField>(); foreach (var g in gt.Children) if (g["id"].AsInt is > 0 and <= 0xFFFF) hr[(char)g["id"].AsInt] = g;
        if (_gerek.All(hr.ContainsKey) || !hr.ContainsKey('s') && !hr.ContainsKey('S')) return 0; var ornek = hr.TryGetValue('s', out var o1) ? o1 : hr['S']; var a = AtlasAc(d, v, x["atlas"]); if (a == null) return -1;
        var fi = x["m_fontInfo"]; int pay = Math.Max(1, (int)fi["Padding"].AsFloat); bool sdf = x["fontAssetType"].IsDummy || x["fontAssetType"].AsInt != 2; if (!sdf) pay = 1; int eskiY = a.Y;
        static int Y(AssetTypeValueField g, string ad) => (int)MathF.Round(g[ad].AsFloat); foreach (var g in gt.Children) if (g["width"].AsFloat > 0) a.Yer.Dolu(Y(g, "x") - pay, eskiY - Y(g, "y") - Y(g, "height") - pay, Y(g, "width") + 2 * pay, Y(g, "height") + 2 * pay);
        var cep = new Dictionary<char, Glif>(); Glif Bul(char c) { if (cep.TryGetValue(c, out var gf)) return gf; if (!hr.TryGetValue(c, out var g) || g["width"].AsFloat <= 0) return cep[c] = null; int w = Y(g, "width"), h = Y(g, "height"); return cep[c] = Kes(a, Y(g, "x"), eskiY - Y(g, "y") - h, w, h, pay, g["xOffset"].AsFloat, g["yOffset"].AsFloat, g["xAdvance"].AsFloat); }
        var ekler = new List<(AssetTypeValueField g, int y, int h)>();
        int n = Ortak(Bul, _ => a, sdf, 255f / (2 * (pay + 1)), hr.ContainsKey, (c, _, ax, ay, gf) => { var g = hr.TryGetValue(c, out var eski) ? eski : ornek.Clone(); g["id"].AsInt = c; g["x"].AsFloat = ax; g["width"].AsFloat = gf.W; g["height"].AsFloat = gf.H; g["xOffset"].AsFloat = gf.Bx; g["yOffset"].AsFloat = gf.By; g["xAdvance"].AsFloat = gf.Adv; ekler.Add((g, ay, gf.H)); hr[c] = g; });
        if (n <= 0) return n; int buyume = a.Y - eskiY; var yeniler = ekler.Select(e => e.g).ToHashSet();
        if (buyume > 0) { foreach (var g in gt.Children) if (!yeniler.Contains(g)) g["y"].AsFloat += buyume; fi["AtlasHeight"].AsFloat = a.Y; MalzemeBoy(d, v, a); }   // atlas üstten büyüdü: yukarıdan ölçülen y'ler kayar
        foreach (var (g, y, h) in ekler) { g["y"].AsFloat = a.Y - y - h; if (!gt.Children.Contains(g)) gt.Children.Add(g); } if (!fi["CharacterCount"].IsDummy) fi["CharacterCount"].AsInt = gt.Children.Count; AtlasYaz(d, v, a); return n;
    }

    /// <summary>Resimden yapılmış eski usul Font: harfler m_CharacterRects içinde, konumları dokuya oranlı.</summary>
    int Bitmap(UnityDosya.Dosya d, AssetsFileInstance v, AssetTypeValueField x)
    {
        var kr = x["m_CharacterRects"]["Array"]; if (kr.IsDummy || kr.Children.Count < 30) return 0; var hr = new Dictionary<char, AssetTypeValueField>(); foreach (var g in kr.Children) if (g["index"].AsUInt <= 0xFFFF) hr[(char)g["index"].AsUInt] = g;
        if (_gerek.All(hr.ContainsKey) || !hr.ContainsKey('s') && !hr.ContainsKey('S') || !hr.ContainsKey('a') && !hr.ContainsKey('A')) return 0; var a = AtlasAc(d, v, x["m_Texture"]); if (a == null) return -1; var ornek = hr.TryGetValue('s', out var o1) ? o1 : hr['S'];
        (int x, int y, int w, int h) Yer(AssetTypeValueField g) { var r = g["uv"]; float ux = r["x"].AsFloat * a.G, uy = r["y"].AsFloat * a.EskiY, uw = r["width"].AsFloat * a.G, uh = r["height"].AsFloat * a.EskiY; if (uh < 0) { uy += uh; uh = -uh; } return ((int)MathF.Round(ux), (int)MathF.Round(uy), (int)MathF.Round(uw), (int)MathF.Round(uh)); }
        if (kr.Children.Any(g => !g["flipped"].IsDummy && g["flipped"].AsBool || g["uv"]["width"].AsFloat < 0) || ornek["uv"]["height"].AsFloat < 0) return -1;      // döndürülerek paketlenmiş
        foreach (var g in kr.Children) { var (gx, gy, w, h) = Yer(g); a.Yer.Dolu(gx - 1, gy - 1, w + 2, h + 2); }
        // harf kutusu ile dokudaki kutu aynı ölçüdeyse 1:1, değilse font ölçeklenmiş demektir
        float olcek = ornek["vert"]["width"].AsFloat / Math.Max(1, Yer(ornek).w); if (olcek <= 0) return -1; var cep = new Dictionary<char, Glif>();
        Glif Bul(char c) { if (cep.TryGetValue(c, out var gf)) return gf; if (!hr.TryGetValue(c, out var g)) return cep[c] = null; var (gx, gy, w, h) = Yer(g); if (w <= 0 || h <= 0) return cep[c] = null; var vr = g["vert"]; return cep[c] = Kes(a, gx, gy, w, h, 0, vr["x"].AsFloat / olcek, vr["y"].AsFloat / olcek, g["advance"].AsFloat / olcek); }
        var ekler = new List<(AssetTypeValueField g, int x, int y, Glif gf)>(); int n = Ortak(Bul, _ => a, false, 0, hr.ContainsKey, (c, _, ax, ay, gf) => { var g = hr.TryGetValue(c, out var eski) ? eski : ornek.Clone(); g["index"].AsUInt = c; ekler.Add((g, ax, ay, gf)); hr[c] = g; });
        if (n <= 0) return n; if (a.Y != a.EskiY) foreach (var g in kr.Children) { var r = g["uv"]; float o = (float)a.EskiY / a.Y; r["y"].AsFloat *= o; r["height"].AsFloat *= o; }
        foreach (var (g, gx, gy, gf) in ekler)
        {
            var r = g["uv"]; r["x"].AsFloat = (float)gx / a.G; r["y"].AsFloat = (float)gy / a.Y; r["width"].AsFloat = (float)gf.W / a.G; r["height"].AsFloat = (float)gf.H / a.Y; var vr = g["vert"]; vr["x"].AsFloat = gf.Bx * olcek; vr["y"].AsFloat = gf.By * olcek; vr["width"].AsFloat = gf.W * olcek; vr["height"].AsFloat = -gf.H * olcek; g["advance"].AsFloat = gf.Adv * olcek; if (!kr.Children.Contains(g)) kr.Children.Add(g);
        }
        AtlasYaz(d, v, a); return n;
    }

    void MalzemeBoy(UnityDosya.Dosya d, AssetsFileInstance v, Atlas a)
    {
        foreach (var i in v.file.GetAssetsOfType(AssetClassID.Material))
        {
            var x = u.Oku(d, v, i, true); if (x == null) continue; bool bizim = false; foreach (var t in x["m_SavedProperties"]["m_TexEnvs"]["Array"].Children) if (t["first"].AsString == "_MainTex" && t["second"]["m_Texture"]["m_FileID"].AsInt == 0 && t["second"]["m_Texture"]["m_PathID"].AsLong == a.Bilgi.PathId) bizim = true; if (!bizim) continue;
            foreach (var f in x["m_SavedProperties"]["m_Floats"]["Array"].Children) if (f["first"].AsString == "_TextureHeight") { f["second"].AsFloat = a.Y; UnityDosya.Degistir(d, v, i, x, "yazıtipi"); }
        }
    }
}
