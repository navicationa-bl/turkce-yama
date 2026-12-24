using UndertaleModLib;
using UndertaleModLib.Models;
using UndertaleModLib.Util;

namespace TurkceYama.Motorlar.GameMaker;

/// <summary>
/// Doku sayfaları. Sayfa ilk istendiğinde çözülür, değiştiyse kendi biçiminde (PNG, QOI, BZ2+QOI) geri kodlanır; bellekte aynı anda birkaç sayfa durur.
/// Yeni resimler (yazı tipi harfleri) oyunun sayfalarına dokunmadan yeni sayfalara dizilir.
/// </summary>
sealed class GmDoku : IDisposable
{
    sealed class Sayfa { public UndertaleEmbeddedTexture T; public GMImage Ham; public GMImage.ImageFormat Bicim; public bool Degisti; public long Son; }
    readonly UndertaleData _d; readonly Baglam _b; readonly string _klasor; readonly Dictionary<UndertaleEmbeddedTexture, Sayfa> _s = new(ReferenceEqualityComparer.Instance); long _an; readonly List<(int w, int h, byte[] p, UndertaleTexturePageItem i)> _yeni = new();
    /// <summary>Değişen dış doku dosyaları (GameMaker 2022.9+ dinamik doku grupları): oyuna data.win ile birlikte konur.</summary>
    public readonly List<(string yol, byte[] veri)> DisDosyalar = new(); public int DegisenSayfa { get; private set; }
    public GmDoku(UndertaleData d, Baglam b, string veriYolu) { _d = d; _b = b; _klasor = Path.GetDirectoryName(veriYolu); }

    string DisYol(UndertaleEmbeddedTexture t) { var g = t.TextureInfo; if (g?.Name == null) return null; var y = Path.GetFullPath(Path.Join(_klasor, g.Directory?.Content, g.Name.Content + "_" + t.IndexInGroup + g.Extension?.Content)); return y.StartsWith(_klasor, StringComparison.OrdinalIgnoreCase) && File.Exists(y) ? y : null; }
    Sayfa Ac(UndertaleEmbeddedTexture t)
    {
        if (_s.TryGetValue(t, out var s)) { s.Son = ++_an; return s; } GMImage g;
        if (t.TextureExternal) { var y = DisYol(t); if (y == null) return null; using var f = new MemoryStream(_b.Oku(y)); using var r = new FileBinaryReader(f); var td = new UndertaleEmbeddedTexture.TexData(); td.Unserialize(r, f.Length, true); g = td.Image; } else g = t.TextureData?.Image;
        if (g == null || g.Width <= 1) return null; while (_s.Count >= 3) { var es = _s.Values.MinBy(x => x.Son); Kapat(es); } s = new Sayfa { T = t, Bicim = g.Format, Ham = g.ConvertToRawBgra(), Son = ++_an }; return _s[t] = s;
    }
    void Kapat(Sayfa s)
    {
        _s.Remove(s.T); if (!s.Degisti) return; var g = s.Ham.ConvertToFormat(s.Bicim == GMImage.ImageFormat.Dds ? GMImage.ImageFormat.Png : s.Bicim); DegisenSayfa++;
        if (!s.T.TextureExternal) { s.T.TextureData.Image = g; return; } using var m = new MemoryStream(); using (var w = new BinaryWriter(m, System.Text.Encoding.UTF8, true)) g.WriteToBinaryWriter(w, true); DisDosyalar.Add((DisYol(s.T), m.ToArray()));
    }

    static bool Icinde(Sayfa s, UndertaleTexturePageItem i) => i.SourceX + i.SourceWidth <= s.Ham.Width && i.SourceY + i.SourceHeight <= s.Ham.Height;
    /// <summary>Parçanın sayfadaki pikselleri (düz RGBA, üstten alta); sayfa okunamıyorsa null.</summary>
    public byte[] Oku(UndertaleTexturePageItem i)
    {
        if (i?.TexturePage == null || i.SourceWidth == 0 || i.SourceHeight == 0 || Ac(i.TexturePage) is not { } s || !Icinde(s, i)) return null; var k = s.Ham.GetRawImageData(); int w = i.SourceWidth, h = i.SourceHeight; var r = new byte[w * h * 4];
        for (int y = 0; y < h; y++) { int a = ((i.SourceY + y) * s.Ham.Width + i.SourceX) * 4, b = y * w * 4; for (int x = 0; x < w; x++, a += 4, b += 4) { r[b] = k[a + 2]; r[b + 1] = k[a + 1]; r[b + 2] = k[a]; r[b + 3] = k[a + 3]; } } return r;
    }
    /// <summary>Aynı ölçüdeki yeni pikselleri parçanın yerine yazar.</summary>
    public bool Yaz(UndertaleTexturePageItem i, byte[] p)
    {
        if (Ac(i.TexturePage) is not { } s || !Icinde(s, i) || p.Length != i.SourceWidth * i.SourceHeight * 4) return false; var k = s.Ham.GetRawImageData(); int w = i.SourceWidth, h = i.SourceHeight;
        for (int y = 0; y < h; y++) { int a = ((i.SourceY + y) * s.Ham.Width + i.SourceX) * 4, b = y * w * 4; for (int x = 0; x < w; x++, a += 4, b += 4) { k[a + 2] = p[b]; k[a + 1] = p[b + 1]; k[a] = p[b + 2]; k[a + 3] = p[b + 3]; } } s.Degisti = true; return true;
    }

    /// <summary>Yeni resim: yeri Bitir çağrılınca belli olur.</summary>
    public UndertaleTexturePageItem Yeni(int w, int h, byte[] rgba, int kutuW, int kutuH, int hedefX = 0, int hedefY = 0)
    {
        var i = new UndertaleTexturePageItem { SourceWidth = (ushort)w, SourceHeight = (ushort)h, TargetX = (ushort)hedefX, TargetY = (ushort)hedefY, TargetWidth = (ushort)w, TargetHeight = (ushort)h, BoundingWidth = (ushort)kutuW, BoundingHeight = (ushort)kutuH }; _yeni.Add((w, h, rgba, i)); return i;
    }

    /// <summary>Bekleyen resimleri yeni sayfalara dizer ve değişen sayfaları kodlar.</summary>
    public void Bitir()
    {
        foreach (var s in _s.Values.ToList()) Kapat(s); if (_yeni.Count == 0) return; const int Bosluk = 2; int enBuyuk = _d.EmbeddedTextures.Where(t => t != null && !t.TextureExternal).Select(t => Math.Max(t.TextureData.Image?.Width ?? 0, t.TextureData.Image?.Height ?? 0)).DefaultIfEmpty(2048).Max(); int en = Math.Clamp(Math.Max(enBuyuk, _yeni.Max(y => Math.Max(y.w, y.h)) + 2 * Bosluk), 1024, 8192), g2 = 1; while (g2 < en) g2 *= 2; en = g2;
        var sira = _yeni.OrderByDescending(y => y.h).ThenByDescending(y => y.w).ToList(); int no = 0;
        while (sira.Count > 0)
        {
            var kalan = new List<(int w, int h, byte[] p, UndertaleTexturePageItem i)>(); var yer = new List<(int x, int y, int w, int h, byte[] p, UndertaleTexturePageItem i)>(); int gx = Bosluk, gy = Bosluk, satir = 0; foreach (var (w, h, p, i) in sira) { if (gx + w + Bosluk > en) { gx = Bosluk; gy += satir + Bosluk; satir = 0; } if (gy + h + Bosluk > en) { kalan.Add((w, h, p, i)); continue; } yer.Add((gx, gy, w, h, p, i)); gx += w + Bosluk; satir = Math.Max(satir, h); }
            int W = 64, H = 64, sagEn = yer.Max(y => y.x + y.w) + Bosluk, altEn = yer.Max(y => y.y + y.h) + Bosluk; while (W < sagEn) W *= 2; while (H < altEn) H *= 2; var g = new GMImage(W, H); var k = g.GetRawImageData();
            foreach (var (x, y, w, h, p, _) in yer) for (int b = 0; b < h; b++) { int a = ((y + b) * W + x) * 4, c = b * w * 4; for (int q = 0; q < w; q++, a += 4, c += 4) { k[a] = p[c + 2]; k[a + 1] = p[c + 1]; k[a + 2] = p[c]; k[a + 3] = p[c + 3]; } }
            var ornek = _d.EmbeddedTextures.FirstOrDefault(t => t != null); var t = new UndertaleEmbeddedTexture { Name = new UndertaleString("ty_doku" + no), Scaled = ornek?.Scaled ?? 0, TextureWidth = W, TextureHeight = H }; t.TextureData.Image = g.ConvertToPng(); t.TextureLoaded = true; _d.EmbeddedTextures.Add(t);
            _d.TextureGroupInfo?.FirstOrDefault(x => x != null && (x.Name?.Content == "Default" || x.Name?.Content == "default"))?.TexturePages?.Add(new UndertaleResourceById<UndertaleEmbeddedTexture, UndertaleChunkTXTR>(t)); foreach (var (x, y, _, _, _, i) in yer) { i.SourceX = (ushort)x; i.SourceY = (ushort)y; i.TexturePage = t; i.Name = new UndertaleString("ty_parca" + _d.TexturePageItems.Count); _d.TexturePageItems.Add(i); } sira = kalan; no++;
        }
        _yeni.Clear();
    }
    public void Dispose() => _s.Clear();
}
