using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using SkiaSharp;

namespace TurkceYama.Motorlar.Unity;

/// <summary>
/// Ekran yazılarının kutusuna sığmasını hesaplar: metnin eni oyunun kendi yazı tipindeki harf genişliklerinden, kutunun ölçüsü sahne ağacındaki
/// çapalardan, düğmenin görünen zemini üst nesnelerdeki resimden bulunur. Türkçesi İngilizcesinden uzun olan yazı gerektiği kadar küçültülür.
/// </summary>
public sealed class UnityYerlesim(UnityDosya u)
{
    /// <summary>Yazı boyu 1 iken harf enleri ve satır yüksekliği.</summary>
    public sealed class Olcu
    {
        public readonly Dictionary<char, float> En = new(); public float Ort = 0.52f, Satir = 1.2f; public (string, long)? Kaynak;
        public float Al(char c) { if (En.TryGetValue(c, out var v)) return v; var t = c switch { 'ş' => 's', 'Ş' => 'S', 'ğ' => 'g', 'Ğ' => 'G', 'ı' => 'i', 'İ' => 'I', 'ö' => 'o', 'Ö' => 'O', 'ü' => 'u', 'Ü' => 'U', 'ç' => 'c', 'Ç' => 'C', 'â' => 'a', 'î' => 'i', 'û' => 'u', '’' => '\'', '“' or '”' => '"', _ => c }; return En.TryGetValue(t, out v) ? v : char.IsWhiteSpace(c) ? Ort * 0.5f : Ort; }
        public void Bitir() { var l = En.Where(k => char.IsLetter(k.Key)).Select(k => k.Value).ToList(); if (l.Count > 5) Ort = l.Average(); }
    }
    readonly Dictionary<(string, long), Olcu> _yt = new(); public int Kuculen, Olculen, Hatali; /** geliştirme: bu yazının ölçüleri yazdırılsın */ public static readonly string Izle = Environment.GetEnvironmentVariable("TY_OLCU");
    /// <summary>Dizi alanının öğeleri; alan bu sürümde yoksa boş (olmayan alanın alt alanını istemek kitaplıkta hata verir).</summary>
    static List<AssetTypeValueField> Dizi(AssetTypeValueField f) { if (f == null || f.IsDummy) return []; var a = f["Array"]; return a.IsDummy ? [] : a.Children; }

    /// <summary>Dosyadaki yazı tiplerinin ölçülerini toplar (metinler yazılmadan önce bütün dosyalarda çağrılır).</summary>
    public void Topla(UnityDosya.Dosya d) { try { ToplaIc(d); } catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { Hatali++; } }
    void ToplaIc(UnityDosya.Dosya d)
    {
        foreach (var v in d.Varliklar)
        {
            var turde = new Dictionary<ushort, bool>(); var ad = v.name.ToLowerInvariant();
            foreach (var i in v.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
            {
                if (i.ByteSize < 300) continue; ushort bn = i.GetScriptIndex(v.file); if (!turde.TryGetValue(bn, out var tv)) turde[bn] = tv = u.Sablon(d, v, i)?.Children.Any(c => c.Name is "m_GlyphTable" or "m_glyphInfoList") == true; if (!tv && bn != 0xFFFF) continue; if (!tv && u.Sablon(d, v, i)?.Children.Any(c => c.Name is "m_GlyphTable" or "m_glyphInfoList") != true) continue;
                var x = u.Oku(d, v, i, false); if (x == null) continue; var o = new Olcu(); var yf = x["m_FaceInfo"]; var ef = x["m_fontInfo"]; var kt = Dizi(x["m_CharacterTable"]); float boy = 0, olcek = 1;
                if (!yf.IsDummy && !yf["m_PointSize"].IsDummy) { boy = Sayi(yf["m_PointSize"]); olcek = yf["m_Scale"].IsDummy ? 1 : yf["m_Scale"].AsFloat; if (boy > 0 && yf["m_LineHeight"].AsFloat > 0) o.Satir = yf["m_LineHeight"].AsFloat / boy * olcek; }
                if (kt.Count > 0 && boy > 0)
                {
                    var gl = new Dictionary<uint, float>(); foreach (var g in Dizi(x["m_GlyphTable"])) gl[g["m_Index"].AsUInt] = g["m_Metrics"]["m_HorizontalAdvance"].AsFloat * (g["m_Scale"].IsDummy ? 1 : g["m_Scale"].AsFloat);
                    foreach (var k in kt) if (k["m_Unicode"].AsUInt <= 0xFFFF && gl.TryGetValue(k["m_GlyphIndex"].AsUInt, out var a)) o.En[(char)k["m_Unicode"].AsUInt] = a / boy * olcek;
                }
                else if (!ef.IsDummy && !x["m_glyphInfoList"].IsDummy)
                {
                    boy = ef["PointSize"].AsFloat; if (boy <= 0) continue; olcek = ef["Scale"].IsDummy || ef["Scale"].AsFloat <= 0 ? 1 : ef["Scale"].AsFloat; if (ef["LineHeight"].AsFloat > 0) o.Satir = ef["LineHeight"].AsFloat / boy * olcek;
                    foreach (var g in Dizi(x["m_glyphInfoList"])) if (g["id"].AsInt is > 0 and <= 0xFFFF) o.En[(char)g["id"].AsInt] = g["xAdvance"].AsFloat / boy * olcek;
                }
                var kf = x["m_SourceFontFile"]; if (o.En.Count < 20 && !kf.IsDummy && kf["m_PathID"].AsLong != 0 && UnityDosya.Hedef(v, kf["m_FileID"].AsInt) is { } h) o.Kaynak = (h.ToLowerInvariant(), kf["m_PathID"].AsLong);
                if (o.En.Count >= 20 || o.Kaynak != null) { o.Bitir(); _yt[(ad, i.PathId)] = o; }
            }
            foreach (var i in v.file.GetAssetsOfType(AssetClassID.Font))
            {
                if (i.ByteSize < 200 || i.ByteSize > 40 << 20) continue; var fs = d.Am.GetTemplateBaseField(v, i).Children.FirstOrDefault(c => c.Name == "m_FontData")?.Children.FirstOrDefault(c => c.Name == "Array"); if (fs != null) fs.ValueType = AssetValueType.ByteArray; var x = u.Oku(d, v, i, false); if (x == null) continue;
                var o = new Olcu(); var ham = UnityFont.Bayt(x["m_FontData"]);
                if (ham is { Length: > 1000 })
                {
                    using var sd = SKData.CreateCopy(ham); using var tf = SKTypeface.FromData(sd); if (tf == null) continue; using var f = new SKFont(tf, 1000); f.GetFontMetrics(out var m); o.Satir = Math.Clamp((m.Descent - m.Ascent + m.Leading) / 1000f, 0.8f, 2f);
                    for (int c = 32; c < 0x180; c++) if (tf.ContainsGlyph(c)) o.En[(char)c] = f.MeasureText(((char)c).ToString()) / 1000f; foreach (var c in "‘’“”…–—•") if (tf.ContainsGlyph(c)) o.En[c] = f.MeasureText(c.ToString()) / 1000f;
                }
                else if (!x["m_CharacterRects"].IsDummy)
                {
                    float boy = x["m_FontSize"].IsDummy ? 0 : x["m_FontSize"].AsFloat; var kr = Dizi(x["m_CharacterRects"]); if (kr.Count < 20) continue; if (boy <= 1) boy = Math.Max(1, kr.Max(k => Math.Abs(k["vert"]["height"].AsFloat))); if (!x["m_LineSpacing"].IsDummy && x["m_LineSpacing"].AsFloat > 0) o.Satir = x["m_LineSpacing"].AsFloat / boy; foreach (var k in kr) if (k["index"].AsUInt <= 0xFFFF) o.En[(char)k["index"].AsUInt] = k["advance"].AsFloat / boy;
                }
                if (o.En.Count >= 20) { o.Bitir(); _yt[(ad, i.PathId)] = o; }
            }
        }
    }
    static float Sayi(AssetTypeValueField f) => f.TemplateField.ValueType is AssetValueType.Float ? f.AsFloat : f.AsInt;
    Olcu Bul(AssetsFileInstance v, AssetTypeValueField p)
    {
        if (p.IsDummy || p["m_PathID"].AsLong == 0 || UnityDosya.Hedef(v, p["m_FileID"].AsInt) is not { } h || !_yt.TryGetValue((h.ToLowerInvariant(), p["m_PathID"].AsLong), out var o)) return null; if (o.Kaynak is { } k && o.En.Count < 20) return _yt.GetValueOrDefault(k); return o;
    }

    static readonly Regex Etiket = new("<[^<>]*>");
    static string Duz(string s, bool buyuk) { s = Etiket.Replace(s.Replace("\r", ""), ""); return buyuk ? s.ToUpper(new System.Globalization.CultureInfo("tr-TR")) : s; }
    public static float En(Olcu o, string satir, float ara) { float t = 0; foreach (var c in satir) t += o.Al(c) + ara; return t; }
    /// <summary>Metin verilen ende (yazı boyu 1 cinsinden) kaç satır tutar; sığmayan uzun sözcük bölünür.</summary>
    public static int Satirlar(Olcu o, string s, float en, float ara)
    {
        int n = 0; foreach (var p in s.TrimEnd('\n', ' ').Split('\n')) { n++; float x = 0; foreach (var k in p.Split(' ')) { float w = En(o, k, ara), b = o.Al(' ') + ara; if (x > 0 && x + b + w > en) { n++; x = w; } else x += (x > 0 ? b : 0) + w; if (w > en && en > 0) { n += (int)(w / en); x = w % en; } } } return n;
    }

    /// <summary>Yazının boyunu Türkçesi kutusuna sığacak biçimde ayarlar. Ölçülebildiyse true (küçültmek gerekmemiş olabilir); false: ölçü bilinmiyor.</summary>
    public bool Sigdir(AssetsFileInstance v, AssetTypeValueField x, string en, string tr, UnityKutu k) { try { return SigdirIc(v, x, en, tr, k); } catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { Hatali++; return false; } }
    bool SigdirIc(AssetsFileInstance v, AssetTypeValueField x, string en, string tr, UnityKutu k)
    {
        bool tmp = !x["m_fontSize"].IsDummy; var fd = x["m_FontData"]; if (!tmp && fd.IsDummy) return false; var o = Bul(v, tmp ? x["m_fontAsset"] : fd["m_Font"]); if (o == null) return false; var kutu = k.Kutu(x["m_GameObject"]); if (kutu is not { } kt || kt.en < 4 && !Dunya(x)) return false;
        bool oto = tmp ? !x["m_enableAutoSizing"].IsDummy && x["m_enableAutoSizing"].AsBool : fd["m_BestFit"].AsBool; float fs = tmp ? oto ? x["m_fontSizeMax"].AsFloat : x["m_fontSize"].AsFloat : oto ? fd["m_MaxSize"].AsInt : fd["m_FontSize"].AsInt; if (fs <= 0 || fs > 5000) return false;
        int stil = tmp && !x["m_fontStyle"].IsDummy ? x["m_fontStyle"].AsInt : 0; bool buyuk = (stil & 0x10) != 0, kay = tmp ? !x["m_enableWordWrapping"].IsDummy ? x["m_enableWordWrapping"].AsBool : x["m_TextWrappingMode"].IsDummy || x["m_TextWrappingMode"].AsInt is 1 or 2 : fd["m_HorizontalOverflow"].AsInt == 0; float ara = tmp && !x["m_characterSpacing"].IsDummy ? x["m_characterSpacing"].AsFloat * 0.01f : 0; if ((stil & 1) != 0) ara += 0.02f;
        float W = kt.en, H = kt.boy; if (tmp && !x["m_margin"].IsDummy) { var m = x["m_margin"]; W -= m["x"].AsFloat + m["z"].AsFloat; H -= m["y"].AsFloat + m["w"].AsFloat; } if (W <= 0) return false; float birim = fs * (Dunya(x) ? 0.1f : 1); var e = Duz(en, buyuk); var t = Duz(tr, buyuk); if (e.Length == 0 || t.Length == 0) return true; Olculen++;
        float We = e.Split('\n').Max(s => En(o, s, ara)) * birim, Wt = t.Split('\n').Max(s => En(o, s, ara)) * birim, zemin = k.Zemin(x["m_GameObject"]) is { } z && We <= z ? z < W ? z * 0.93f : z < W * 1.15f && !e.Contains('\n') && We <= W ? Math.Max(We, z * 0.88f) /* tek satırlık düğme yazısı kenarlara dayanmaz */ : float.MaxValue : float.MaxValue, satir = o.Satir * birim * (tmp || fd["m_LineSpacing"].IsDummy ? 1 : Math.Max(0.5f, fd["m_LineSpacing"].AsFloat)); float yer = Math.Min(W, zemin); float s0 = 1; if (Izle != null && tr.Contains(Izle, StringComparison.OrdinalIgnoreCase)) Console.WriteLine($"  ölçü [{tr.Replace('\n', '/')}] kutu {W:0}x{H:0} zemin {k.Zemin(x["m_GameObject"]):0} İng {We:0} Türkçe {Wt:0} yer {yer:0} punto {fs:0.#} oto {oto} kayar {kay} uzar {k.Uzar(x["m_GameObject"])}");
        bool uzar = k.Uzar(x["m_GameObject"]);
        if (!kay || !e.Contains('\n') && We <= yer * 1.005f)
        {
            // İngilizcesi tek satır: Türkçesi de olabildiğince tek satır kalır
            float sinir = kay ? yer : Math.Min(zemin, Math.Max(W, We)); if (Wt <= sinir * 1.005f) return true; s0 = sinir / Wt;
            if (kay && s0 < 0.78f && !uzar) for (float s = 1; s >= 0.6f; s -= 0.04f) if (Satirlar(o, t, yer / (birim * s), ara) * satir * s <= H * 1.04f && EnUzun(o, t, ara) * birim * s <= yer) { if (s > s0) { s0 = s; if (yer < W * 0.98f) Daralt(x, tmp, W, yer, k); } break; }
            if (kay && uzar && s0 < 0.78f && EnUzun(o, t, ara) * birim <= yer) return true; s0 = Math.Max(s0, 0.55f);
        }
        else
        {
            if (uzar) return true; int ne = Satirlar(o, e, yer / birim, ara), nt = Satirlar(o, t, yer / birim, ara); float izin = Math.Max(H * 1.02f, ne * satir * 1.01f); if (nt * satir <= izin && EnUzun(o, t, ara) * birim <= yer) return true;
            for (s0 = 0.97f; s0 > 0.62f; s0 -= 0.03f) if (Satirlar(o, t, yer / (birim * s0), ara) * satir * s0 <= izin && EnUzun(o, t, ara) * birim * s0 <= yer) break;
        }
        if (s0 >= 0.995f) return true; Kuculen++;
        if (tmp) { float yb = MathF.Round(fs * s0 * 20) / 20; if (oto) { x["m_fontSizeMax"].AsFloat = yb; x["m_fontSizeMin"].AsFloat = Math.Min(x["m_fontSizeMin"].AsFloat, yb * 0.8f); x["m_fontSize"].AsFloat = Math.Min(x["m_fontSize"].AsFloat, yb); } else { x["m_fontSize"].AsFloat = yb; if (!x["m_fontSizeBase"].IsDummy) x["m_fontSizeBase"].AsFloat = yb; } }
        else { int yb = Math.Max(6, (int)(fs * s0)); if (oto) { fd["m_MaxSize"].AsInt = yb; fd["m_MinSize"].AsInt = Math.Min(fd["m_MinSize"].AsInt, Math.Max(5, (int)(yb * 0.8f))); fd["m_FontSize"].AsInt = Math.Min(fd["m_FontSize"].AsInt, yb); } else fd["m_FontSize"].AsInt = yb; }
        return true;
    }
    static bool Dunya(AssetTypeValueField x) => !x["m_isOrthographic"].IsDummy && !x["m_isOrthographic"].AsBool && !x["m_fontSize"].IsDummy;
    static float EnUzun(Olcu o, string s, float ara) => s.Split(' ', '\n').Max(k => En(o, k, ara));
    /// <summary>Yazı kutusu düğmenin zemininden genişse iki satıra bölünen yazı zeminin içinde kalsın.</summary>
    static void Daralt(AssetTypeValueField x, bool tmp, float w, float yer, UnityKutu k) { if (!tmp || x["m_margin"].IsDummy) return; float p = (w - yer) / 2; x["m_margin"]["x"].AsFloat += p; x["m_margin"]["z"].AsFloat += p; }
}

/// <summary>Bir varlık dosyasındaki sahne ağacı: arayüz kutularının gerçek ölçüsü, düğme zemini.</summary>
public sealed class UnityKutu(UnityDosya u, UnityDosya.Dosya d, AssetsFileInstance v)
{
    readonly Dictionary<long, (float en, float boy)?> _kutu = new(); readonly Dictionary<long, List<AssetTypeValueField>> _bil = new(); readonly Dictionary<long, float?> _zemin = new();
    AssetTypeValueField Al(AssetTypeValueField p) { if (p.IsDummy || p["m_FileID"].AsInt != 0) return null; long id = p["m_PathID"].AsLong; if (id == 0) return null; var i = v.file.GetAssetInfo(id); return i == null ? null : u.Oku(d, v, i, false); }
    /// <summary>Nesnenin bileşenleri; ilki konumudur (Transform / RectTransform).</summary>
    List<AssetTypeValueField> Bilesenler(AssetTypeValueField go)
    {
        if (go.IsDummy || go["m_FileID"].AsInt != 0) return new(); long id = go["m_PathID"].AsLong; if (_bil.TryGetValue(id, out var l)) return l; l = new(); if (Al(go) is { } g && !g["m_Component"].IsDummy) foreach (var c in g["m_Component"]["Array"].Children) if (Al(c["component"].IsDummy ? c["second"] : c["component"]) is { } b) l.Add(b); return _bil[id] = l;
    }
    static AssetTypeValueField Konum(List<AssetTypeValueField> l) => l.FirstOrDefault(b => !b["m_SizeDelta"].IsDummy);
    AssetTypeValueField Ust(AssetTypeValueField konum) => konum == null || konum["m_Father"].IsDummy ? null : Al(konum["m_Father"])?["m_GameObject"];
    /// <summary>Kutunun eni ve boyu; esneyen çapalarda üst kutudan hesaplanır, en üstte tuvalin başvuru çözünürlüğü kullanılır.</summary>
    public (float en, float boy)? Kutu(AssetTypeValueField go, int derin = 0)
    {
        if (go == null || go.IsDummy || derin > 24) return null; long id = go["m_PathID"].AsLong; if (_kutu.TryGetValue(id, out var o)) return o; _kutu[id] = null; var bil = Bilesenler(go); var r = Konum(bil); if (r == null) return null;
        if (bil.Any(b => !b["m_RenderMode"].IsDummy && !b["m_PixelPerfect"].IsDummy) && Ust(r) is null or { IsDummy: true })
        {
            var ol = bil.FirstOrDefault(b => !b["m_ReferenceResolution"].IsDummy); var ca = bil.First(b => !b["m_RenderMode"].IsDummy && !b["m_PixelPerfect"].IsDummy); if (ca["m_RenderMode"].AsInt == 2) return _kutu[id] = (r["m_SizeDelta"]["x"].AsFloat, r["m_SizeDelta"]["y"].AsFloat);
            if (ol != null && ol["m_UiScaleMode"].AsInt == 1) return _kutu[id] = (ol["m_ReferenceResolution"]["x"].AsFloat, ol["m_ReferenceResolution"]["y"].AsFloat); return _kutu[id] = (1920, 1080);
        }
        var a = r["m_AnchorMin"]; var b2 = r["m_AnchorMax"]; float dx = b2["x"].AsFloat - a["x"].AsFloat, dy = b2["y"].AsFloat - a["y"].AsFloat, sx = r["m_SizeDelta"]["x"].AsFloat, sy = r["m_SizeDelta"]["y"].AsFloat; float en = sx, boy = sy;
        if (dx > 0.0001f || dy > 0.0001f) { if (Kutu(Ust(r), derin + 1) is not { } u2) return null; en = u2.en * dx + sx; boy = u2.boy * dy + sy; } if (en <= 0.01f || boy < 0) return null; return _kutu[id] = (en, boy);
    }
    /// <summary>Yazının üstünde durduğu görünür zeminin (düğme, levha) eni, yazının kendi ölçüsünde; yoksa null.</summary>
    public float? Zemin(AssetTypeValueField go)
    {
        long id = go["m_PathID"].AsLong; if (_zemin.TryGetValue(id, out var z)) return z; float olcek = 1; var s = go; float? sonuc = null;
        for (int i = 0; i < 3 && sonuc == null; i++)
        {
            var kn = Konum(Bilesenler(s)); if (kn == null) break; var lo = kn["m_LocalScale"]; if (!lo.IsDummy && lo["x"].AsFloat > 0) olcek *= lo["x"].AsFloat; s = Ust(kn); if (s == null || s.IsDummy) break;
            foreach (var b in Bilesenler(s)) if (!b["m_Sprite"].IsDummy && !b["m_FillAmount"].IsDummy || !b["m_Texture"].IsDummy && !b["m_UVRect"].IsDummy) { if (b["m_Enabled"].IsDummy || b["m_Enabled"].AsInt != 0) if (b["m_Color"].IsDummy || b["m_Color"]["a"].AsFloat > 0.05f) if (Kutu(s) is { } k) sonuc = k.en / olcek; break; }
        }
        return _zemin[id] = sonuc;
    }
    /// <summary>Kutunun boyu içeriğe göre uzuyor mu (ContentSizeFitter ya da düzen grubu).</summary>
    public bool Uzar(AssetTypeValueField go)
    {
        var bil = Bilesenler(go); if (bil.Any(b => !b["m_VerticalFit"].IsDummy && b["m_VerticalFit"].AsInt != 0)) return true; var ust = Ust(Konum(bil)); if (ust == null || ust.IsDummy) return false; return Bilesenler(ust).Any(b => !b["m_ChildControlHeight"].IsDummy && b["m_ChildControlHeight"].AsInt != 0);
    }
}
