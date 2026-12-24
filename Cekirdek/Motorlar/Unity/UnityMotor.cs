using System.Text;
using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using Mono.Cecil;
using TurkceYama.Ceviri;
using TurkceYama.Gorsel;
using TurkceYama.Motorlar.Kod;

namespace TurkceYama.Motorlar.Unity;

/// <summary>
/// Unity oyunları (Mono ve IL2CPP). Metinler oyunun kendi dosyalarında değiştirilir: sahneler, prefablar, betik verileri, dil tabloları,
/// gömülü metin dosyaları, oyun kodundaki ekran yazıları, yazı tipleri ve dokular. Oyuna eklenti kurulmaz.
/// </summary>
public sealed class UnityMotor : Motor
{
    public override string Ad => "Unity";
    public override int Tani(Oyun o) => UnityDosya.VeriKlasoru(o.Kok) != null ? 90 : 0;
    public override void Gez(Baglam b) { using var g = new UnityGezinti(b); g.Calis(); }

    /// <summary>İlk sahnelerde tam "Türkçe" yazan bir düğme: oyunun dil menüsünde Türkçe var demektir (hızlı bakış; dil tabloları çıkarırken bakılır).</summary>
    public override string ResmiTurkce(Oyun o)
    {
        var veri = UnityDosya.VeriKlasoru(o.Kok); if (veri == null) return null; var y = new Yedek(o.Kok); var ara = new[] { "Türkçe", "TÜRKÇE", "Turkish" }.Select(s => (s, b: BitConverter.GetBytes(Encoding.UTF8.GetByteCount(s)).Concat(Encoding.UTF8.GetBytes(s)).ToArray())).ToList();
        foreach (var ad in new[] { "level0", "level1", "level2", "sharedassets0.assets", "resources.assets" })
        {
            var f = y.Asil(Path.Combine(veri, ad)); if (f == null || !File.Exists(f) || new FileInfo(f).Length > 300 << 20) continue; var v = File.ReadAllBytes(f);
            foreach (var (s, b) in ara) if (v.AsSpan().IndexOf(b) >= 0 && (s != "Turkish" || v.AsSpan().IndexOf(new byte[] { 6, 0, 0, 0, (byte)'G', (byte)'e', (byte)'r', (byte)'m', (byte)'a', (byte)'n' }) >= 0)) return "dil menüsünde Türkçe seçeneği";
        }
        return null;
    }
}

sealed class UnityGezinti : IDisposable
{
    readonly Baglam _b; readonly UnityDosya _u; readonly KodAnaliz _kod; readonly Il2CppAnaliz _il2; readonly MetinAkisi _akis; readonly Guvenlik.Sonuc _guv; readonly bool _cikar;
    readonly HashSet<string> _diller = new(StringComparer.OrdinalIgnoreCase); string _enKod; readonly Dictionary<long, string> _dilAnahtar = new();
    /// <summary>Çıkarma sırasında bekletilen metinler: alan kararları bütün oyun görüldükten sonra verilir.</summary>
    readonly List<(Metin m, string alan, Karar k)> _bekleyen = new();
    readonly Dictionary<string, List<string>> _alanDeger = new(); readonly HashSet<string> _icDeger = new(StringComparer.Ordinal); readonly Dictionary<string, int> _korunan = new();
    readonly HashSet<string> _varlikAd = new(); Dictionary<string, string> _kardes; HashSet<string> _sahnede;
    /// <summary>Hem ekranda görünen hem anahtar olan değerler: veri değişmez, yalnız ekrana giderken çevrilir (KodAnaliz.KancaTak).</summary>
    readonly Dictionary<string, string> _kanca = new(StringComparer.Ordinal); readonly Dictionary<string, Metin> _kancaAday = new(StringComparer.Ordinal);
    enum Karar { Dokunma, Cevir, Belirsiz, AdAlani, Kanca }

    public UnityGezinti(Baglam b)
    {
        _b = b; _u = new UnityDosya(b); _guv = Guvenlik.Denetle(b.Oyun.Kok); _cikar = !b.Yaz; if (b.YalnizYaziTipi) { if (_u.Il2Cpp) _u.Il2CppYukle(); return; } var managed = Path.Combine(_u.Veri, "Managed");
        if (!_u.Il2Cpp && Directory.Exists(managed)) _kod = new KodAnaliz(Directory.GetFiles(managed, "*.dll").Where(f => !KodAnaliz.SistemMi(f)).Select(f => (b.Asil(f), f)).Where(x => x.Item1 != null), managed);
        if (_u.Il2Cpp && _u.Il2CppYukle()) try { _il2 = Il2CppAnaliz.Oku(b.G.Ayrinti, b.Iptal); if (_il2 == null) b.G.Ayrinti("Oyunun işlemci türü desteklenmiyor; alanlar adlarına göre seçilecek."); } catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException)) { b.G.Ayrinti("Derlenmiş kod çözümlenemedi (" + e.Message + "); alanlar adlarına göre seçilecek."); }
        _akis = (MetinAkisi)_kod ?? _il2;
    }

    /// <summary>Resimleri çizecek bölüm için oyunun yazı tiplerini toplar; metinlere bakmaz.</summary>
    void YaziTipleriniGoster()
    {
        var font = new UnityFont(_u, _b); for (int tur = 0; tur < 2; tur++) foreach (var y in _u.Kaynaklar) { _b.Iptal.ThrowIfCancellationRequested(); UnityDosya.Dosya d; try { d = _u.Ac(y); } catch (Exception e) when (e is not OperationCanceledException) { continue; } try { if (tur == 0) _u.BetikleriTopla(d); else font.Goster(d); } finally { _u.Kapat(d); } }
    }

    public void Calis()
    {
        if (_b.YalnizYaziTipi) { YaziTipleriniGoster(); return; }
        _b.G.Ayrinti($"Unity {(_u.Il2Cpp ? "IL2CPP" : "Mono")}, {_u.Kaynaklar.Count} veri dosyası" + (_guv.CevrimiciMi ? $"; çevrimiçi ({string.Join(", ", _guv.Cevrimici)})" : ""));
        var sure = System.Diagnostics.Stopwatch.StartNew(); void Sure(string ne) { _b.G.Ayrinti($"{ne}: {sure.Elapsed.TotalSeconds:0.0} sn (dosya açma {_u.AcSure.TotalSeconds:0.0}, {UnityDosya.SablonSure})"); sure.Restart(); }
        OnTara(); Sure("ön tarama"); var hazir = new List<(string yol, string yeni, string tur)>(); var crc = new List<uint>(); var font = new UnityFont(_u, _b); int no = 0;
        foreach (var y in _u.Kaynaklar)
        {
            _b.Iptal.ThrowIfCancellationRequested(); _b.G.Ilerle(_b.Yaz ? "Oyun dosyaları yazılıyor" : "Oyun dosyaları okunuyor", no++ / (double)_u.Kaynaklar.Count);
            UnityDosya.Dosya d; try { d = _u.Ac(y); } catch (Exception e) when (e is not OperationCanceledException) { _b.G.Ayrinti($"{Path.GetFileName(y)}: açılamadı ({e.Message.Split('\n')[0]})"); continue; }
            try
            {
                if (_b.Yaz && _b.YaziTipleri) font.Uygula(d);
                Metinler(d); if (_b.Resimler != null) Dokular(d); if (!_b.Yaz || d.DegisenNesne == 0) continue;
                if (d.Paket != null) crc.Add(UnityDosya.PaketCrc(d)); hazir.Add((y, _u.Yaz(d), string.Join("+", d.Turler.OrderBy(x => x))));
            }
            finally { _u.Kapat(d); }
        }
        Sure("dosyalar"); DuzDosyalar(hazir); Kod(hazir); Sure("kod"); if (_il2 != null) DerlenmisKod(hazir); if (_cikar) KararVer();
        foreach (var r in font.Rapor.Distinct()) _b.G.Ayrinti(r); if (_yer.Olculen > 0) _b.G.Ayrinti($"{_yer.Olculen} ekran yazısı ölçüldü, kutusuna sığması için {_yer.Kuculen} tanesi küçültüldü." + (_yer.Hatali > 0 ? $" {_yer.Hatali} ölçüm yapılamadı." : "")); if (_u.Bozuk > 0) _b.G.Ayrinti($"{_u.Bozuk} nesne güvenle okunamadı, dokunulmadı.");
        if (_diller.Count > 1 && _enKod != null) _b.Notlar.Add("Oyunun dil ayarı İngilizce olmalı: Türkçe, İngilizcenin yerine yazıldı.");
        if (!_b.Yaz || hazir.Count == 0) return; if (crc.Count > 0) KatalogDuzelt(crc, hazir);
        long gerek = hazir.Sum(h => new FileInfo(h.yeni).Length); if (Yollar.BosYer(_b.Oyun.Kok) < gerek + (200L << 20)) throw new IOException($"{Path.GetPathRoot(_b.Oyun.Kok)} diskinde yer yok: {(gerek >> 20) + 200} MB gerekiyor.");
        _kod?.Dispose(); _u.Birak(); foreach (var (yol, yeni, tur) in hazir) _b.Koy(yol, yeni, tur); EskiEklentiyiTemizle();
    }

    // ================= ön tarama =================
    UnityYerlesim _yer;
    void OnTara()
    {
        _yer = new UnityYerlesim(_u);
        foreach (var y in _u.Kaynaklar)
        {
            _b.Iptal.ThrowIfCancellationRequested(); UnityDosya.Dosya d; try { d = _u.Ac(y); } catch (Exception e) when (e is not OperationCanceledException) { continue; }
            try { _u.BetikleriTopla(d); DilleriBul(d); if (_b.Yaz) _yer.Topla(d); foreach (var v in d.Varliklar) foreach (var i in v.file.GetAssetsOfType(AssetClassID.TextAsset)) if (_u.VarlikAdi(d, v, i) is { Length: > 0 } ad) _varlikAd.Add(ad); } finally { _u.Kapat(d); }
        }
        _kardes = Dil.Kardesler(_varlikAd); _sahnede = _u.SahnedekiBetikler();
        _enKod = _diller.FirstOrDefault(x => x.Equals("en", StringComparison.OrdinalIgnoreCase)) ?? _diller.FirstOrDefault(Dil.Ingilizce) ?? _diller.FirstOrDefault(x => x.StartsWith("en", StringComparison.OrdinalIgnoreCase)) ?? _diller.FirstOrDefault();
        if (_diller.Count > 0) _b.G.Ayrinti($"Dil tabloları: {string.Join(", ", _diller.Order())}; kaynak {_enKod}");
    }
    void Resmi(string nerede) { if (!_b.Yamali && !_b.Yaz) _b.Hafiza["resmi"] = nerede; }

    void DilleriBul(UnityDosya.Dosya d)
    {
        foreach (var v in d.Varliklar)
        {
            var turde = new Dictionary<ushort, bool>();
            foreach (var i in v.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
            {
                if (i.ByteSize < 60) continue; ushort bn = i.GetScriptIndex(v.file); if (turde.TryGetValue(bn, out var tv) && !tv) continue;
                if (bn != 0xFFFF && !turde.ContainsKey(bn) && !(turde[bn] = _u.Sablon(d, v, i)?.Children.Any(c => c.Name is "m_TableData" or "mSource" or "mTerms" or "m_Entries") == true)) continue; var x = _u.Oku(d, v, i, false); if (x == null) continue;
                if (!x["m_TableData"].IsDummy && !x["m_LocaleId"].IsDummy)
                {
                    var kod = x["m_LocaleId"]["m_Code"].AsString ?? ""; if (kod.Length > 0 && x["m_TableData"]["Array"].Children.Count > 0) _diller.Add(kod);
                    if (Dil.Turkce(kod) && x["m_TableData"]["Array"].Children.Count(t => !t["m_Localized"].IsDummy && Suzgec.Metin(t["m_Localized"].AsString, true)) >= 10) Resmi("Unity dil tablosu");
                }
                else if (!x["m_Entries"].IsDummy && !x["m_TableCollectionName"].IsDummy) foreach (var e in x["m_Entries"]["Array"].Children) if (!e["m_Id"].IsDummy && !e["m_Key"].IsDummy) _dilAnahtar[e["m_Id"].AsLong] = e["m_Key"].AsString;
                var i2 = !x["mSource"].IsDummy ? x["mSource"] : x;
                if (!i2["mTerms"].IsDummy && !i2["mLanguages"].IsDummy) { int tr = I2Dil(i2, Dil.Turkce); if (tr >= 0 && i2["mTerms"]["Array"].Children.Count(t => t["Languages"]["Array"].Children.Count > tr && Suzgec.Metin(t["Languages"]["Array"][tr].AsString, true)) >= 10) Resmi("I2 dil tablosu"); }
            }
        }
    }
    static int I2Dil(AssetTypeValueField k, Func<string, bool> uyar) { var d = k["mLanguages"]["Array"]; if (d.IsDummy) return -1; for (int i = 0; i < d.Children.Count; i++) if (!d[i]["Name"].IsDummy && uyar(d[i]["Name"].AsString) || !d[i]["Code"].IsDummy && uyar(d[i]["Code"].AsString)) return i; return -1; }

    // ================= hangi alanlar =================
    readonly Dictionary<(string, string), Karar> _karar = new();
    static readonly Regex AgSinifi = new(@"(?i)server|network|lobby|steam|session|matchmak|netcode|photon|account|login|achievement", RegexOptions.Compiled);
    static bool MotorSinifi(string s) => s.StartsWith("UnityEngine.") || s.StartsWith("Unity.") || s.StartsWith("TMPro.") || s.StartsWith("Cinemachine.") || s.StartsWith("FMODUnity.") || s.StartsWith("DG.Tweening.");

    Karar AlanKarar(string tip, string alan)
    {
        if (tip == null) return Karar.Dokunma; if (_karar.TryGetValue((tip, alan), out var k)) return k; var ad = Alan.Bak(alan); var kul = _akis?.Alan(tip, alan); _kisit[(tip, alan)] = kul?.Kisitlar; if (kul?.GeriOkunuyor == true) _geriOkunan.Add((tip, alan));
        if (kul is { Okunmuyor: true }) k = Karar.Dokunma;                                          // hiçbir kod okumuyor: ekrana gelemez
        else if (kul != null && kul.Kullanim != Kullanim.Yok) k = kul.Kullanim == Kullanim.Gorunur ? Karar.Cevir : kul.Kullanim == Kullanim.Anahtar ? Karar.Dokunma : Karar.Kanca;
        else if (ad == Alan.Durum.Ic || _guv.CevrimiciMi && AgSinifi.IsMatch(tip)) k = Karar.Dokunma;
        else k = Alan.AdMi(alan) ? Karar.AdAlani : ad == Alan.Durum.Gorunur ? Karar.Belirsiz : Karar.Dokunma;
        return _karar[(tip, alan)] = k;
    }
    readonly Dictionary<(string, string), IReadOnlyCollection<Kisit>> _kisit = new(); readonly HashSet<(string, string)> _geriOkunan = new();
    /// <summary>Ekran sözlüğü kodun BÜYÜK/küçük harfe çevirerek ya da kırparak gösterdiği hâlleri de tanır.</summary>
    Dictionary<string, string> EkranSozlugu()
    {
        var r = new Dictionary<string, string>(_kanca, StringComparer.Ordinal); var tr = System.Globalization.CultureInfo.GetCultureInfo("tr-TR"); void Ekle(string en, string t) { if (en.Length > 1 && en != t) r.TryAdd(en, t); }
        foreach (var (en, t) in _kanca) { if (en.Trim() is var k && k != en) Ekle(k, t.Trim()); if (en.IndexOfAny(new[] { '<', '{', '\\' }) >= 0) continue; Ekle(en.ToUpperInvariant(), t.ToUpper(tr)); Ekle(en.ToLowerInvariant(), t.ToLower(tr)); }
        return r;
    }

    /// <summary>Ekrana giderken çevrilecek değer. Aynı değer oyunun her yerinde aynı karşılığı alır.</summary>
    void Kanca(string s, string alan, MetinTuru tur = MetinTuru.Bilinmiyor, List<string> koru = null)
    {
        if (_kancaAday.ContainsKey(s) || !Suzgec.Metin(s) || !Suzgec.Denetim && (!Suzgec.Ingilizce(s) || KodMetniKotu.IsMatch(s))) return;
        var m = new Metin { Kimlik = "ekran|" + s, Kaynak = s, Tur = tur != MetinTuru.Bilinmiyor ? tur : s.Length > 60 ? MetinTuru.Aciklama : MetinTuru.Ad, Anahtar = alan, Yer = "ekran:" + alan.Split('.')[0], Koru = koru }; _kancaAday[s] = m; if (!_cikar && _b.Al(m) is string t) _kanca[s] = t;
    }

    /// <summary>
    /// Çıkarma bitince belirsiz alanlar hakkında karar: alandaki değerlerin çoğu insan metniyse çevrilir; kod parçasına benzeyen ya da
    /// oyunun başka yerinde kimlik olarak geçen değerler taşıyorsa hiç dokunulmaz. Karar saklanır, yazarken aynısı uygulanır.
    /// </summary>
    void KararVer()
    {
        var evet = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (alan, l) in _alanDeger)
        {
            var f = l.Distinct().ToList(); int kod = f.Count(s => !Suzgec.Metin(s)), cumle = f.Count(s => Suzgec.Cumle(s, 3)), kelime = f.Count(s => Suzgec.Metin(s) && Suzgec.Ingilizce(s)), kimlik = f.Count(_icDeger.Contains);
            bool guclu = Alan.Guclu(alan.Split(':')[0].Split('.')[^1]);
            if (guclu ? kod * 3 <= f.Count && kelime * 10 >= f.Count * 4 : kod * 12 <= f.Count && kimlik * 20 <= f.Count && kelime * 10 >= f.Count * 6 || cumle * 10 >= f.Count * 7) evet.Add(alan);
        }
        foreach (var (m, alan, k) in _bekleyen)
        {
            bool al = k == Karar.Cevir || evet.Contains(alan) && (k != Karar.AdAlani || !_icDeger.Contains(m.Kaynak)) || k == Karar.Belirsiz && Suzgec.Cumle(m.Kaynak, 3); if (al) _b.Al(m); else _korunan[alan] = _korunan.GetValueOrDefault(alan) + 1;
        }
        foreach (var m in _kancaAday.Values) _b.Al(m);
        _b.Hafiza["alanlar"] = string.Join("\n", evet.Order()); _b.Hafiza["adlar"] = string.Join("\n", _icDeger.Where(s => s.Length < 60 && !s.Contains('\n')).Take(20000));
        int kn = _korunan.Values.Sum(); if (kn > 0) { _b.Say("oyunun işleyişinde kullanıldığı için dokunulmayan", kn); _b.G.Ayrinti("Dokunulmayan alanlar: " + string.Join(", ", _korunan.Where(x => x.Value > 0).OrderByDescending(x => x.Value).Take(25).Select(x => $"{x.Key} ({x.Value})"))); }
    }
    HashSet<string> _evet, _icler;

    /// <summary>Metni alıcıya verir. Çıkarırken bekletir (karar sonda), yazarken Türkçesini döndürür.</summary>
    string Ver(Metin m, string alan, bool kesin, bool ad = false)
    {
        var k = kesin ? Karar.Cevir : ad ? Karar.AdAlani : Karar.Belirsiz;
        if (_cikar) { if (!kesin) { if (!_alanDeger.TryGetValue(alan, out var l)) _alanDeger[alan] = l = new(); if (l.Count < 4000) l.Add(m.Kaynak); } _bekleyen.Add((m, alan, k)); return null; }
        _evet ??= _b.Hafiza.GetValueOrDefault("alanlar", "").Split('\n').ToHashSet(StringComparer.Ordinal); _icler ??= _b.Hafiza.GetValueOrDefault("adlar", "").Split('\n').ToHashSet(StringComparer.Ordinal);
        if (!kesin && !(_evet.Contains(alan) && (k != Karar.AdAlani || !_icler.Contains(m.Kaynak)) || k == Karar.Belirsiz && Suzgec.Cumle(m.Kaynak, 3))) return null; return _b.Al(m);
    }

    // ================= nesneler =================
    sealed class Yazi { public List<string> Koru; public bool Json; public AssetTypeValueField F; public string Yol, Alan, Anahtar, Konusan; public bool Kesin, Ad, Ekran; public MetinTuru? Tur; public string Not; }

    IEnumerable<Yazi> Alanlar(AssetTypeValueField x, string sinif)
    {
        bool Var(string a) => !x[a].IsDummy; Yazi E(AssetTypeValueField f, string yol) => new() { F = f, Yol = yol, Alan = sinif, Kesin = true, Ekran = true };
        if (Var("m_Text") && Var("m_FontData")) { yield return E(x["m_Text"], "m_Text"); yield break; }
        if (Var("m_text") && Var("m_fontAsset")) { yield return E(x["m_text"], "m_text"); yield break; }
        if (Var("m_Options") && Var("m_CaptionText")) { int n = 0; foreach (var o in x["m_Options"]["m_Options"]["Array"].Children) { if (!o["m_Text"].IsDummy) { var e = E(o["m_Text"], $"m_Options[{n}]"); e.Tur = MetinTuru.Arayuz; e.Anahtar = "dropdown option"; yield return e; } n++; } yield break; }
        if (Var("m_TextComponent") && Var("m_CharacterLimit")) yield break;                       // giriş kutusu: oyuncunun yazdığı
        if (Var("m_TableData") && Var("m_LocaleId"))
        {
            if (x["m_LocaleId"]["m_Code"].AsString != _enKod) yield break; int n = 0;
            foreach (var g in x["m_TableData"]["Array"].Children) { if (!g["m_Localized"].IsDummy) { long id = g["m_Id"].IsDummy ? n : g["m_Id"].AsLong; var an = _dilAnahtar.GetValueOrDefault(id); yield return new() { F = g["m_Localized"], Yol = "t" + id, Alan = "Dil tablosu", Kesin = true, Anahtar = an, Tur = Alan.Tur(an, g["m_Localized"].AsString) }; } n++; }
            yield break;
        }
        var i2 = Var("mSource") ? x["mSource"] : x;
        if (!i2["mTerms"].IsDummy && !i2["mLanguages"].IsDummy)
        {
            int en = I2Dil(i2, Dil.Ingilizce); if (en < 0) en = 0; int n = 0;
            foreach (var t in i2["mTerms"]["Array"].Children) { n++; var l = t["Languages"]["Array"]; if (l.IsDummy || l.Children.Count <= en || !t["TermType"].IsDummy && t["TermType"].AsInt != 0) continue; var an = t["Term"].IsDummy ? null : t["Term"].AsString; yield return new() { F = l[en], Yol = "i2:" + (an ?? n.ToString()), Alan = "I2", Kesin = true, Anahtar = an, Tur = Alan.Tur(an, l[en].AsString) }; }
            yield break;
        }
        if (sinif != null && sinif.EndsWith("VisualTreeAsset")) { foreach (var y in Uxml(x, "")) yield return y; yield break; }
        if (sinif == null || MotorSinifi(sinif)) yield break; foreach (var y in Gez(x, sinif, "", 0)) yield return y;
    }
    static readonly HashSet<string> UxmlAd = new() { "text", "label", "tooltip", "placeholder-text", "placeholderText", "title" };
    IEnumerable<Yazi> Uxml(AssetTypeValueField x, string yol)
    {
        if (x.Children == null) yield break;
        foreach (var c in x.Children)
        {
            if (c.FieldName == "m_Properties" && !c["Array"].IsDummy) { var l = c["Array"].Children; for (int i = 0; i + 1 < l.Count; i += 2) if (l[i].TemplateField.ValueType == AssetValueType.String && UxmlAd.Contains(l[i].AsString)) yield return new() { F = l[i + 1], Yol = $"{yol}.p{i}", Alan = "UXML", Kesin = true, Anahtar = l[i].AsString, Ekran = true }; continue; }
            if (c.TemplateField.ValueType == AssetValueType.String) { if (UxmlAd.Contains(c.FieldName)) yield return new() { F = c, Yol = yol + "." + c.FieldName, Alan = "UXML", Kesin = true, Ekran = true }; continue; }
            var dz = c["Array"]; if (!dz.IsDummy && dz.Children != null) { int n = 0; foreach (var e in dz.Children) { foreach (var y in Uxml(e, $"{yol}.{c.FieldName}[{n}]")) yield return y; n++; } } else if (c.Children is { Count: > 0 }) foreach (var y in Uxml(c, yol + "." + c.FieldName)) yield return y;
        }
    }

    IEnumerable<Yazi> Gez(AssetTypeValueField x, string tip, string yol, int derin)
    {
        if (derin > 12 || x.Children == null) yield break; string konusan = null, ipucu = null;
        // {title:"Dialogue Text", value:"..."} çiftleri (Dialogue System ve benzerleri): anlamı başlık söyler
        var bas = x["title"].IsDummy ? x["key"].IsDummy ? x["name"] : x["key"] : x["title"]; var deg = x["value"];
        if (derin > 0 && !bas.IsDummy && !deg.IsDummy && bas.TemplateField.ValueType == AssetValueType.String && deg.TemplateField.ValueType == AssetValueType.String && bas.AsString is { Length: > 1 } bs)
        {
            var dr = Alan.Bak(Regex.Replace(bs, @"\s+", "")); bool dil = Dil.Baska(bs.Split(' ')[^1]) || Dil.Turkce(bs); if (dr == Alan.Durum.Gorunur && !dil) yield return new() { F = deg, Yol = yol + ".value", Alan = tip + ".value:" + bs, Kesin = Regex.IsMatch(bs, "(?i)dialogue ?text|menu ?text|description"), Anahtar = bs, Tur = Alan.Tur(bs, deg.AsString) };
            else if (deg.AsString is { Length: > 0 } ds) _icDeger.Add(ds); yield break;
        }
        foreach (var c in x.Children) if (c.TemplateField.ValueType == AssetValueType.String) { if (Alan.KonusanMi(c.FieldName) && c.AsString is { Length: > 0 and < 40 } ks) konusan ??= ks; else if (Alan.Sozcukler(c.FieldName).LastOrDefault() is "id" or "key" or "name" && c.AsString is { Length: > 0 and < 60 } ip) ipucu ??= ip; }
        foreach (var c in x.Children)
        {
            var ad = c.FieldName; if (derin == 0 && ad is "m_Name" or "m_GameObject" or "m_Script" or "m_Enabled" or "m_EditorHideFlags" or "m_EditorClassIdentifier") continue; var y = yol.Length == 0 ? ad : yol + "." + ad;
            if (c.TemplateField.ValueType == AssetValueType.String) { if (Tek(c, tip, ad, y) is { } t) { t.Konusan = konusan; t.Anahtar ??= ipucu != null && ipucu != c.AsString ? ipucu + "/" + ad : ad; yield return t; } continue; }
            var dz = c["Array"];
            if (!dz.IsDummy && dz.Children != null)
            {
                if (dz.Children.Count == 0 || dz.Children.Count > 200000) continue;
                if (dz[0].TemplateField.ValueType == AssetValueType.String) { int n = 0; foreach (var e in dz.Children) { if (Tek(e, tip, ad, $"{y}[{n}]") is { } t) { t.Konusan = konusan; t.Anahtar ??= ipucu != null ? ipucu + "/" + ad : ad; yield return t; } n++; } }
                else if (dz[0].Children is { Count: > 0 }) { int n = 0; foreach (var e in dz.Children) { foreach (var t in Gez(e, e.TypeName, $"{y}[{n}]", derin + 1)) { t.Konusan ??= konusan; yield return t; } n++; } }
                continue;
            }
            if (c.FieldName == "m_Arguments" && !x["m_MethodName"].IsDummy && !c["m_StringArgument"].IsDummy)
            {
                // Unity olayı (düğme vb.) bir yöntemi sabit metinle çağırıyor: metin o yöntemde ekrana gidiyorsa çevrilir
                var arg = c["m_StringArgument"]; if (string.IsNullOrEmpty(arg.AsString) || x["m_Mode"].AsInt != 5) continue; var yn = x["m_MethodName"].AsString; var hd = x["m_TargetAssemblyTypeName"].IsDummy ? null : (x["m_TargetAssemblyTypeName"].AsString ?? "").Split(',')[0].Trim(); if (string.IsNullOrEmpty(hd)) hd = HedefTip?.Invoke(x["m_Target"]);
                var pk = hd == null ? null : _akis?.Parametre(hd, yn); if (pk == (Kullanim.Gorunur | Kullanim.Anahtar)) { Kanca(arg.AsString, "Unity olayı." + yn); continue; } bool gor = yn is "set_text" or "SetText" || pk == Kullanim.Gorunur; if (gor) yield return new() { F = arg, Yol = y + ".m_StringArgument", Alan = "Unity olayı", Kesin = true, Anahtar = yn, Ekran = yn is "set_text" or "SetText" }; else if (_cikar) _icDeger.Add(arg.AsString); continue;
            }
            if (c.Children is { Count: > 0 } && !c.TypeName.StartsWith("PPtr<")) foreach (var t in Gez(c, c.TypeName, y, derin + 1)) { t.Konusan ??= konusan; yield return t; }
        }
    }
    /// <summary>O anda gezilen dosyada bir nesne işaretçisinin betik türü.</summary>
    Func<AssetTypeValueField, string> HedefTip;
    Yazi Tek(AssetTypeValueField c, string tip, string alan, string yol)
    {
        var s = c.AsString; if (string.IsNullOrEmpty(s)) return null; if (s.Length > 40 && s[0] is '{' or '[' && s[^1] is '}' or ']' && s.Contains("\":")) return new() { F = c, Yol = yol, Alan = tip + "." + alan, Json = true }; var k = AlanKarar(tip, alan);
        if (k == Karar.Dokunma) { if (_cikar && s.Length < 80) _icDeger.Add(s); return null; }
        // kodun aradığı değer (== "fall" gibi) veri olarak değişmez; ekrana giderken çevrilir
        List<string> koru = null; if (k == Karar.Kanca || MetinAkisi.Engelli(s, _kisit[(tip, alan)], out koru)) { if (_kod != null || _il2 != null && !_geriOkunan.Contains((tip, alan))) { MetinAkisi.Engelli(s, _kisit[(tip, alan)]?.Where(x => x.Tur is KisitTur.Koru or KisitTur.Bol).ToList(), out koru); Kanca(s, tip + "." + alan, Alan.Tur(tip + "." + alan, s), koru); } if (_cikar && s.Length < 80) _icDeger.Add(s); return null; }
        return new() { Koru = koru, F = c, Yol = yol, Alan = tip + "." + alan, Kesin = k == Karar.Cevir, Ad = k == Karar.AdAlani, Tur = Alan.Tur(tip + "." + alan, s) };
    }

    /// <summary>Bu betik türünde çevrilebilecek metin alanı olabilir mi (tür şablonundan; nesneleri tek tek okumadan elemek için).</summary>
    bool TurdeMetinVar(AssetTypeTemplateField t, string sinif)
    {
        bool Var(string a) => t.Children.Any(c => c.Name == a); if (Var("m_Text") || Var("m_text") || Var("m_Options") || Var("m_TableData") || Var("mSource") || Var("mTerms")) return true; if (sinif != null && sinif.EndsWith("VisualTreeAsset")) return true;
        if (sinif == null || MotorSinifi(sinif)) return false; return Ara(t, 0);
        static bool Ara(AssetTypeTemplateField x, int derin)
        {
            if (derin > 12) return false;
            foreach (var c in x.Children)
            {
                if (derin == 0 && c.Name is "m_Name" or "m_GameObject" or "m_Script" or "m_Enabled" || c.Type.StartsWith("PPtr<")) continue; if (c.ValueType == AssetValueType.String) return true;
                var dz = c.Children.FirstOrDefault(k => k.Name == "Array"); if (dz != null && dz.Children.Count > 1) { var e = dz.Children[1]; if (e.ValueType == AssetValueType.String || Ara(e, derin + 1)) return true; continue; } if (c.ValueType == AssetValueType.None && Ara(c, derin + 1)) return true;
            }
            return false;
        }
    }

    void Metinler(UnityDosya.Dosya d)
    {
        foreach (var v in d.Varliklar)
        {
            var yer = d.Paket == null ? d.Ad : d.Ad + "/" + v.name; var nesne = new Nesneler(_u, d, v); HedefTip = nesne.BetikTuru; var kutu = new UnityKutu(_u, d, v);
            foreach (var i in v.file.GetAssetsOfType(AssetClassID.TextAsset))
            {
                if (i.ByteSize > 60 << 20) continue; var x = _u.Oku(d, v, i, false); if (x == null || x["m_Script"].IsDummy) continue; var ad = x["m_Name"].AsString; var ham = x["m_Script"].AsByteArray; if (ham.Length < 8) continue;
                var md = new MetinDosyasi { Dosya = $"{yer}|{ad}", Kardes = _kardes, Al = m => { m.Yer = m.Yer.Length > 0 ? m.Yer : ad; return Ver(m, "Metin dosyası " + ad, true); } }; var y = md.Gez(ham); if (md.Resmi != null) Resmi("metin dosyası " + ad);
                if (y != null && _b.Yaz && _u.Oku(d, v, i, true) is { } x2) { x2["m_Script"].AsByteArray = y; UnityDosya.Degistir(d, v, i, x2, "metin"); }
            }
            foreach (var i in v.file.GetAssetsOfType(AssetClassID.TextMesh).Concat(v.file.GetAssetsOfType(AssetClassID.GUIText)))
            {
                var x = _u.Oku(d, v, i, _b.Yaz); if (x == null || x["m_Text"].IsDummy) continue; var f = x["m_Text"]; if (!Suzgec.Metin(f.AsString, true)) continue; if (!_ekranYolu.TryGetValue(f.AsString, out var no)) _ekranYolu[f.AsString] = no = nesne.Yol(x["m_GameObject"]);
                if (Ver(new Metin { Kimlik = $"{yer}|{i.PathId}|m_Text", Kaynak = f.AsString, Tur = Alan.Tur(no, f.AsString), Anahtar = no, Yer = yer }, "TextMesh", true) is string y && _b.Yaz) { f.AsString = y; UnityDosya.Degistir(d, v, i, x, "metin"); }
            }
            var turde = new Dictionary<ushort, bool>();
            foreach (var i in v.file.GetAssetsOfType(AssetClassID.MonoBehaviour))
            {
                if (i.ByteSize < 40) continue; ushort bn = i.GetScriptIndex(v.file); if (turde.TryGetValue(bn, out var tv) && !tv) continue;
                // önce yalnız şablona bakılır: metin taşıyamayan (çoğu zaman çok büyük) nesneler hiç okunmaz
                if (bn != 0xFFFF && !turde.ContainsKey(bn) && !(turde[bn] = _u.Sablon(d, v, i) is { } sb && TurdeMetinVar(sb, _u.BetikAdi(v, bn)))) continue; var x = _u.Oku(d, v, i, false); if (x == null) continue; var sinif = _u.BetikAdi(v, x); List<(Yazi y, string tr)> yeni = null; string no = null;
                foreach (var y in Alanlar(x, sinif))
                {
                    var s = y.F.AsString;
                    if (y.Json)
                    {
                        // düğüm düzenleyicilerin (NodeCanvas, Behavior Designer ...) alan içine yazdığı JSON
                        var md = new MetinDosyasi { Dosya = $"{yer}|{i.PathId}|{y.Yol}.json", Al = m => { m.Yer = yer + ":" + y.Alan.Split('.')[0]; return Ver(m, y.Alan + ":json:" + (m.Anahtar ?? "").Split('/')[^1], false); } }; if (md.GezYazi(s) is { } yj && _b.Yaz) (yeni ??= new()).Add((y, yj)); continue;
                    }
                    if (!Suzgec.Metin(s, y.Kesin)) continue; if (!y.Kesin && _cikar && !Suzgec.Metin(s)) continue;
                    // kod, ekrandaki bu yazıyı okuyup sabit bir sözcükle karşılaştırıyorsa dokunma
                    if (y.Ekran && _akis?.Karsilastiriliyor(s) == true) { _korunan["(kodda karşılaştırılan ekran yazısı)"] = _korunan.GetValueOrDefault("(kodda karşılaştırılan ekran yazısı)") + 1; continue; }
                    if (y.Ekran && _ekranYolu.TryGetValue(s, out var eno)) no = eno; else { no ??= nesne.Yol(x["m_GameObject"]) ?? (x["m_Name"].IsDummy ? "" : x["m_Name"].AsString) ?? ""; if (y.Ekran) _ekranYolu[s] = no; } var an = y.Anahtar == null ? no : no.Length > 0 && y.Alan is not ("I2" or "Dil tablosu") ? no + "/" + y.Anahtar : y.Anahtar; if (y.Ekran && !BizeAit(no)) continue;
                    var m = new Metin { Kimlik = $"{yer}|{i.PathId}|{y.Yol}", Kaynak = s, Tur = y.Tur ?? EkranTuru(no, s), Konusan = y.Konusan, Anahtar = an, Koru = y.Koru, Yer = y.Alan is "I2" or "Dil tablosu" ? y.Alan + ":" + Bolum(y.Anahtar) : y.Ekran ? yer + ":" + Kok(no) : yer + ":" + (y.Alan.Split('.')[0]), Not = y.Not };
                    if (Ver(m, y.Alan, y.Kesin, y.Ad) is string t && _b.Yaz) (yeni ??= new()).Add((y, t));
                }
                if (yeni == null || _u.Oku(d, v, i, true) == null) continue;
                foreach (var (y, t) in yeni) { var e = y.F.AsString; y.F.AsString = y.Ekran ? BuyukHarfli(x, t) : t; if (y.Ekran && !_yer.Sigdir(v, x, e, y.F.AsString, kutu)) Sigdir(x, e, t, nesne); } UnityDosya.Degistir(d, v, i, x, "metin");
            }
        }
    }
    /// <summary>Aynı ekran yazısı (hazır arayüz parçaları) onlarca sahnede tekrarlanır: sahne yolu yalnız ilk görüldüğünde bulunur.</summary>
    readonly Dictionary<string, string> _ekranYolu = new(StringComparer.Ordinal);
    static string Bolum(string a) { if (string.IsNullOrEmpty(a)) return ""; int i = a.IndexOfAny(new[] { '/', '.', '_' }); return i > 0 ? a[..i] : ""; }
    static string Kok(string yol) { var p = yol.Split('/'); return string.Join("/", p.Take(Math.Min(2, Math.Max(1, p.Length - 1)))); }
    /// <summary>Oyuncunun görmediği hata ayıklama kutuları.</summary>
    static bool BizeAit(string yol) => !Regex.IsMatch(yol, @"(?i)debug ?(?:console|menu|panel|text|ui)|IngameDebugConsole|graphy", RegexOptions.CultureInvariant);
    static MetinTuru EkranTuru(string yol, string s)
    {
        if (Regex.IsMatch(yol, @"(?i)dialog|subtitle|speech|bubble")) return MetinTuru.Diyalog; if (Regex.IsMatch(yol, @"(?i)credit")) return MetinTuru.Anlati; if (Regex.IsMatch(yol, @"(?i)tutorial|hint|tooltip|tip\b")) return MetinTuru.Egitim;
        return s.Length > 70 ? MetinTuru.Aciklama : MetinTuru.Arayuz;
    }

    /// <summary>TMP "tamamı büyük" biçimi İngilizce kuralla büyütür (i→I): Türkçe doğru büyütülüp yazılır.</summary>
    static string BuyukHarfli(AssetTypeValueField x, string t)
    {
        var fs = x["m_fontStyle"]; if (fs.IsDummy || (fs.AsInt & 0x30) == 0 || (fs.AsInt & 0x20) != 0) return t;
        return Regex.Replace(t, @"<[^<>]*>|\{[^{}]*\}|[^<{]+", m => m.Value[0] is '<' or '{' ? m.Value : m.Value.ToUpper(new System.Globalization.CultureInfo("tr-TR")));
    }

    /// <summary>Türkçe metin kutuya sığmayacaksa yazı en çok %30 küçülebilsin; İngilizcesi zaten kutudan taşıyorsa dokunulmaz.</summary>
    static void Sigdir(AssetTypeValueField x, string en, string tr, Nesneler n)
    {
        static int Uz(string s) => Regex.Replace(s, "<[^<>]*>", "").Length; int ue = Uz(en), ut = Uz(tr); if (ut <= ue * 1.08 + 1) return; var f = x["m_fontSize"]; float boy = !f.IsDummy ? f.AsFloat : x["m_FontData"].IsDummy ? 0 : x["m_FontData"]["m_FontSize"].AsInt;
        if (boy > 0 && n.Olcu(x["m_GameObject"]) is (float w, float h) && w > 1 && h > 1) { float olcek = !f.IsDummy && x["m_isOrthographic"].IsDummy == false && !x["m_isOrthographic"].AsBool ? 0.1f : 1; float harf = boy * olcek * 0.52f, satir = boy * olcek * 1.2f; double kap = Math.Floor(w / harf) * Math.Max(1, Math.Floor(h / satir)); if (ut <= kap * 0.85) return; if (ue > kap * 1.35) return; }
        if (!f.IsDummy && !x["m_enableAutoSizing"].IsDummy)
        {
            if (x["m_enableAutoSizing"].AsBool) { var mn = x["m_fontSizeMin"]; if (!mn.IsDummy) mn.AsFloat = Math.Min(mn.AsFloat, f.AsFloat * 0.7f); return; }
            x["m_fontSizeMax"].AsFloat = f.AsFloat; x["m_fontSizeMin"].AsFloat = f.AsFloat * 0.7f; x["m_enableAutoSizing"].AsBool = true; return;
        }
        var fd = x["m_FontData"]; if (fd.IsDummy || fd["m_BestFit"].IsDummy) return; int b = fd["m_FontSize"].AsInt; if (b < 8) return;
        if (!fd["m_BestFit"].AsBool) { fd["m_BestFit"].AsBool = true; fd["m_MaxSize"].AsInt = b; } fd["m_MinSize"].AsInt = Math.Min(fd["m_MinSize"].AsInt, Math.Max(6, (int)(b * 0.7)));
    }

    /// <summary>Sahne ağacı: metin bileşeninin durduğu nesnenin yolu ("PauseMenu/Buttons/Resume") ve kutusunun ölçüsü.</summary>
    sealed class Nesneler(UnityDosya u, UnityDosya.Dosya d, AssetsFileInstance v)
    {
        readonly Dictionary<long, string> _yol = new(); readonly Dictionary<long, (float, float)?> _olcu = new();
        AssetTypeValueField Al(AssetTypeValueField p) { if (p.IsDummy || p["m_FileID"].AsInt != 0) return null; long id = p["m_PathID"].AsLong; if (id == 0) return null; var i = v.file.GetAssetInfo(id); return i == null ? null : u.Oku(d, v, i, false); }
        static AssetTypeValueField Donusum(AssetTypeValueField go) { var l = go["m_Component"]["Array"]; return l.IsDummy || l.Children.Count == 0 ? null : l[0]["component"].IsDummy ? l[0]["second"] : l[0]["component"]; }
        public string Yol(AssetTypeValueField p, int derin = 0)
        {
            if (p.IsDummy || p["m_PathID"].AsLong == 0) return null; long id = p["m_PathID"].AsLong; if (_yol.TryGetValue(id, out var y)) return y; var go = Al(p); if (go == null) return _yol[id] = null; var ad = (go["m_Name"].AsString ?? "").Trim(); _yol[id] = ad; if (derin > 5) return ad;
            var tr = Donusum(go) is { } t ? Al(t) : null; var ust = tr == null || tr["m_Father"].IsDummy ? null : Al(tr["m_Father"]); var u2 = ust == null ? null : Yol(ust["m_GameObject"], derin + 1); if (string.IsNullOrEmpty(u2) || Regex.IsMatch(u2, @"^(?:Canvas|UI|HUD)$")) return _yol[id] = ad;
            y = u2 + "/" + ad; var par = y.Split('/'); if (par.Length > 5) y = string.Join("/", par[^5..]); return _yol[id] = y;
        }
        public string BetikTuru(AssetTypeValueField p) { var x = Al(p); return x == null || x["m_Script"].IsDummy ? null : u.BetikAdi(v, x); }
        /// <summary>Çapaları sabit (esnemeyen) kutunun eni ve boyu.</summary>
        public (float, float)? Olcu(AssetTypeValueField p)
        {
            if (p.IsDummy) return null; long id = p["m_PathID"].AsLong; if (_olcu.TryGetValue(id, out var o)) return o; var go = Al(p); var r = go == null || Donusum(go) is not { } t ? null : Al(t); if (r == null || r["m_SizeDelta"].IsDummy) return _olcu[id] = null; var a = r["m_AnchorMin"]; var b = r["m_AnchorMax"];
            if (a["x"].AsFloat != b["x"].AsFloat || a["y"].AsFloat != b["y"].AsFloat) return _olcu[id] = null; return _olcu[id] = (r["m_SizeDelta"]["x"].AsFloat, r["m_SizeDelta"]["y"].AsFloat);
        }
    }

    // ================= dokular =================
    void Dokular(UnityDosya.Dosya d)
    {
        foreach (var v in d.Varliklar)
        {
            Dictionary<long, List<(string, int, int, int, int)>> parca = null;
            foreach (var i in v.file.GetAssetsOfType(AssetClassID.Texture2D).ToList())
            {
                _b.Iptal.ThrowIfCancellationRequested(); var x = _u.Oku(d, v, i, false); if (x == null) continue; int g = x["m_Width"].AsInt, y = x["m_Height"].AsInt, f = x["m_TextureFormat"].AsInt; var ad = x["m_Name"].AsString ?? ""; if (!_b.Resimler.Ilgili(ad, g, y)) continue; if (!x["m_ImageCount"].IsDummy && x["m_ImageCount"].AsInt != 1) continue;
                byte[] ham = null, eski = null; byte[] Oku() { ham ??= UnityFont.Bayt(x["image data"]) is { Length: > 0 } b ? b : _u.AkisOku(d, x["m_StreamData"]); if (ham == null) return null; eski ??= Doku.Coz(ham, f, g, y); return eski == null ? null : Doku.Ters(eski, g, y); }
                parca ??= Spritelar(d, v); var yeni = _b.Resimler.Al(new Resim { Kimlik = $"{(d.Paket == null ? d.Ad : d.Ad + "/" + v.name)}|{i.PathId}", Ad = ad, En = g, Boy = y, Piksel = Oku, Parcalar = parca.GetValueOrDefault(i.PathId)?.Select(p => (p.Item1, p.Item2, y - p.Item3 - p.Item5, p.Item4, p.Item5)).ToList() });
                if (yeni == null || !_b.Yaz || Oku() == null || _u.Oku(d, v, i, true) == null) continue; int mip = x["m_MipCount"].IsDummy ? !x["m_MipMap"].IsDummy && x["m_MipMap"].AsBool ? (int)Math.Log2(Math.Max(g, y)) + 1 : 1 : x["m_MipCount"].AsInt, yf = f; var veri = Doku.Kodla(ham, ref yf, g, y, mip, Doku.Ters(yeni, g, y), eski);
                x["m_TextureFormat"].AsInt = yf; UnityFont.BaytYaz(x["image data"], veri); if (!x["m_CompleteImageSize"].IsDummy) x["m_CompleteImageSize"].AsUInt = (uint)veri.Length; if (!x["m_StreamingMipmaps"].IsDummy) x["m_StreamingMipmaps"].AsBool = false; if (!x["m_MipsStripped"].IsDummy) x["m_MipsStripped"].AsInt = 0;
                var sd = x["m_StreamData"]; if (!sd.IsDummy) { sd["offset"].AsLong = 0; sd["size"].AsUInt = 0; sd["path"].AsString = ""; } UnityDosya.Degistir(d, v, i, x, "görsel"); _b.Say("resim");
            }
        }
    }
    /// <summary>Doku → üstündeki spritelar (ad ve alttan ölçülen dikdörtgen).</summary>
    Dictionary<long, List<(string, int, int, int, int)>> Spritelar(UnityDosya.Dosya d, AssetsFileInstance v)
    {
        var r = new Dictionary<long, List<(string, int, int, int, int)>>();
        foreach (var i in v.file.GetAssetsOfType(AssetClassID.Sprite))
        {
            var x = _u.Oku(d, v, i, false); if (x == null || x["m_RD"].IsDummy) continue; var t = x["m_RD"]["texture"]; if (t.IsDummy || t["m_FileID"].AsInt != 0 || t["m_PathID"].AsLong == 0) continue; var k = x["m_RD"]["textureRect"];
            if (!r.TryGetValue(t["m_PathID"].AsLong, out var l)) r[t["m_PathID"].AsLong] = l = new(); l.Add((x["m_Name"].AsString, (int)k["x"].AsFloat, (int)k["y"].AsFloat, (int)k["width"].AsFloat, (int)k["height"].AsFloat));
        }
        return r;
    }

    // ================= düz dosyalar =================
    void DuzDosyalar(List<(string, string, string)> hazir)
    {
        var sa = Path.Combine(_u.Veri, "StreamingAssets"); if (!Directory.Exists(sa)) return;
        var hep = Directory.EnumerateFiles(sa, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Order().ToList(); var kardes = Dil.Kardesler(hep.Select(f => Path.GetFileName(f)));
        foreach (var f in hep)
        {
            var ad = Path.GetFileName(f); if (!MetinDosyasi.Uzantilar.IsMatch(ad) || new FileInfo(f).Length > 30 << 20 || ad.StartsWith("catalog") || ad is "settings.json" or "link.xml" || _b.Asil(f) == null) continue; var g = Path.GetRelativePath(_b.Oyun.Kok, f).Replace('\\', '/');
            var md = new MetinDosyasi { Dosya = g, Kardes = kardes, Al = m => { if (m.Yer.Length == 0) m.Yer = g; return Ver(m, "Metin dosyası " + g, true); } }; byte[] y; try { y = md.Gez(_b.Oku(f)); } catch (IOException) { continue; } if (md.Resmi != null) Resmi("metin dosyası " + ad); if (y != null && _b.Yaz) hazir.Add((f, _u.GeciciDosya(y), "metin"));
        }
    }

    // ================= oyun kodu (Mono) =================
    static readonly Regex KodMetniKotu = new(@"^[a-z0-9_]+$|://|^[A-Za-z0-9]+_[A-Za-z0-9_]+$|^\W*$|\{\d+:[^{}]*\}\s*$^", RegexOptions.Compiled);
    void Kod(List<(string, string, string)> hazir)
    {
        if (_kod == null) return; if (_b.Yamali && _b.Ham != null) { foreach (var k in _kod.Metinler) _b.Ham.Add(k.Metin); foreach (var s in _kod.KancaSozlugu()) _b.Ham.Add(s); } int n = 0;
        bool Insan(string s) => Suzgec.Metin(s) && Regex.IsMatch(s, "[aeiouyAEIOUY]") && !KodMetniKotu.IsMatch(s);
        // hem gösterilen hem karşılaştırılan sabitler: yalnız ekrana giderken çevrilir
        foreach (var k in _kod.Metinler) if (k.Kullanim.HasFlag(Kullanim.Gorunur) && (k.Kullanim != Kullanim.Gorunur || MetinAkisi.Engelli(k.Metin, k.Kisitlar, out _)) && Insan(k.Metin) && _kod.Calisir(k.Yontem.DeclaringType, _sahnede)) Kanca(k.Metin, "kod." + Ad(k.Yontem));
        var degisen = new HashSet<ModuleDefinition>(); if (_b.Yaz && _kanca.Count > 0) { var (dg, yer) = _kod.KancaTak(EkranSozlugu()); degisen.UnionWith(dg); if (yer > 0) _b.G.Ayrinti($"Ekrana giderken çevrilen {_kanca.Count} ad, {yer} yerde."); }
        static string Ad(MethodDefinition y) { var t = y.DeclaringType; while (t.DeclaringType != null && t.Name.Contains('<')) t = t.DeclaringType; var ic = Regex.Match(y.DeclaringType.Name + "." + y.Name, @"<(\w+)>"); return t.Name + "." + (ic.Success ? ic.Groups[1].Value : y.Name); }
        foreach (var bl in _kod.Birlesikler)
        {
            if (!_kod.Calisir(bl.Yontem.DeclaringType, _sahnede)) continue;
            // her parçası görünür olan cümle bütün hâlinde çevrilir
            if (bl.Parcalar.Any(p => p.sabit != null && p.sabit.Metin.Any(char.IsLetter) && (p.sabit.Kullanim != Kullanim.Gorunur || MetinAkisi.Engelli(p.sabit.Metin, p.sabit.Kisitlar, out _)))) continue; var s = KodAnaliz.BirlesikMetin(bl, out var adlar); var ic = string.Concat(bl.Parcalar.Where(p => p.sabit != null).Select(p => p.sabit.Metin + " ")); if (!Suzgec.Metin(ic) || !Regex.IsMatch(ic, "[A-Za-z]{2,}") || KodMetniKotu.IsMatch(ic.Trim()) || s.Contains('⟪')) continue;
            foreach (var p in bl.Parcalar) if (p.sabit != null) p.sabit.Parcasi = bl; bl.Islendi = true; var yer = Ad(bl.Yontem);
            if (Ver(new Metin { Kimlik = $"kod|{bl.Yontem.Module.Name}|{bl.Yontem.FullName}|{bl.Ofset}", Kaynak = s, Anahtar = yer, Yer = "kod:" + yer.Split('.')[0], Tur = Alan.Tur(yer, s), Birlesik = true }, "Kod", true) is string t && _b.Yaz && KodAnaliz.BirlesikYaz(bl, t, adlar)) { degisen.Add(bl.Yontem.Module); n++; }
        }
        foreach (var k in _kod.Metinler)
        {
            if (k.Parcasi is { Islendi: true } || k.Kullanim != Kullanim.Gorunur || !Insan(k.Metin) || MetinAkisi.Engelli(k.Metin, k.Kisitlar, out var koru) || !_kod.Calisir(k.Yontem.DeclaringType, _sahnede)) continue; var yer = Ad(k.Yontem);
            if (Ver(new Metin { Kimlik = $"kod|{k.Yontem.Module.Name}|{k.Yontem.FullName}|{k.Ofset}", Kaynak = k.Metin, Anahtar = yer, Yer = "kod:" + yer.Split('.')[0], Tur = Alan.Tur(yer, k.Metin),
                Koru = koru, Not = k.Parcasi != null ? "code joins this piece with other values; keep leading/trailing spaces" : null }, "Kod", true) is string t && _b.Yaz) { k.Komut.Operand = t; degisen.Add(k.Yontem.Module); n++; }
        }
        foreach (var m in degisen) { var g = _u.GeciciDosya(Array.Empty<byte>()); m.Write(g); hazir.Add((_kod.Dosya[m], g, "kod")); } if (n > 0) _b.Say("kod yazısı", n);
    }

    // ================= oyun kodu (IL2CPP) =================
    void DerlenmisKod(List<(string, string, string)> hazir)
    {
        bool Insan(string s) => Suzgec.Metin(s) && Regex.IsMatch(s, "[aeiouyAEIOUY]") && !KodMetniKotu.IsMatch(s); var dll = Path.Combine(_b.Oyun.Kok, "GameAssembly.dll"); if (_b.Yamali && _b.Ham != null) foreach (var s in Il2CppKanca.Sozluk(File.ReadAllBytes(dll)).Values) _b.Ham.Add(s);
        new Il2CppMetin(_b, _u, _il2, Ver).Calis(hazir, Insan, (s, yer) => { if (!_akis.Karsilastiriliyor(s)) Kanca(s, "kod." + yer); }); if (!_b.Yaz) return;
        foreach (var s in _kanca.Keys.Where(_akis.Karsilastiriliyor).ToList()) _kanca.Remove(s); if (_kanca.Count == 0) return;
        var soz = EkranSozlugu(); var yeni = Il2CppKanca.Tak(File.ReadAllBytes(_b.Orijinal(dll)), soz, _il2.EkranGirisleri().Concat(_il2.YolGirisleri(soz.Keys)), _il2.CumleCagrilari(), _il2.IslevSonu, _b.G.Ayrinti); if (yeni != null) { hazir.Add((dll, _u.GeciciDosya(yeni), "kanca")); _b.Say("ekranda çevrilen ad", _kanca.Count); }
    }

    // ================= Addressables =================
    /// <summary>Katalog, değişen paketlerin sağlama toplamını (CRC) taşıyorsa denetim o paketler için kapatılır (0 = denetleme).</summary>
    void KatalogDuzelt(List<uint> crc, List<(string, string, string)> hazir)
    {
        var sa = Path.Combine(_u.Veri, "StreamingAssets"); if (!Directory.Exists(sa)) return;
        foreach (var f in Directory.GetFiles(sa, "catalog*", SearchOption.AllDirectories))
        {
            var v = _b.Oku(f); int n = 0;
            if (f.EndsWith(".bin")) foreach (var c in crc.Where(c => c != 0)) { var a = BitConverter.GetBytes(c); int p = 0; while ((p = v.AsSpan(p).IndexOf(a) is int q and >= 0 ? p + q : -1) >= 0) { v.AsSpan(p, 4).Clear(); n++; p += 4; } }
            else if (f.EndsWith(".json"))
            {
                var s = Regex.Replace(Encoding.UTF8.GetString(v), @"(""m_ExtraDataString""\s*:\s*"")([A-Za-z0-9+/=]+)("")", k =>
                {
                    var x = Convert.FromBase64String(k.Groups[2].Value); foreach (var c in crc.Where(c => c != 0)) { var ara = Encoding.Unicode.GetBytes("\"m_Crc\":" + c); int p = x.AsSpan().IndexOf(ara); if (p < 0) continue; Encoding.Unicode.GetBytes("\"m_Crc\":" + "0".PadRight(c.ToString().Length)).CopyTo(x, p); n++; } return k.Groups[1].Value + Convert.ToBase64String(x) + k.Groups[3].Value;
                });
                v = Encoding.UTF8.GetBytes(s);
            }
            if (n > 0) hazir.Add((f, _u.GeciciDosya(v), "metin"));
        }
    }

    /// <summary>1.x sürümünün kurduğu eklenti: BepInEx yalnız bizim için kurulmuşsa o da gider, başka modlar varsa dokunulmaz.</summary>
    void EskiEklentiyiTemizle()
    {
        var kok = _b.Oyun.Kok; var bep = Path.Combine(kok, "BepInEx"); if (!Directory.Exists(bep)) return; var bizim = Path.Combine(bep, "plugins", "TurkceYama"); var ayar = Path.Combine(bep, "config", "tr.turkceyama.cfg"); if (!Directory.Exists(bizim) && !File.Exists(ayar)) return;
        if (Directory.Exists(bizim)) Directory.Delete(bizim, true); if (File.Exists(ayar)) File.Delete(ayar); bool Bos(string a) { var y = Path.Combine(bep, a); return !Directory.Exists(y) || !Directory.EnumerateFileSystemEntries(y).Any(); }
        if (!Bos("plugins") || !Bos("patchers")) { _b.G.Yaz("Eski Türkçe Yama eklentisi kaldırıldı (BepInEx'teki başka eklentilere dokunulmadı)."); return; }
        Directory.Delete(bep, true); foreach (var f in new[] { "winhttp.dll", "doorstop_config.ini", ".doorstop_version" }) { var y = Path.Combine(kok, f); if (File.Exists(y)) File.Delete(y); } _b.G.Yaz("Eski Türkçe Yama eklentisi ve onun için kurulan BepInEx kaldırıldı; artık gerekmiyor.");
    }

    public void Dispose() { _kod?.Dispose(); _u.Dispose(); }
}
