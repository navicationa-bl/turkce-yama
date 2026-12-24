using System.Reflection;
using System.Text.RegularExpressions;
using TurkceYama.Motorlar.Kod;
using Underanalyzer;
using Underanalyzer.Decompiler;
using Underanalyzer.Decompiler.AST;
using UndertaleModLib;
using UndertaleModLib.Compiler;
using UndertaleModLib.Decompiler;
using UndertaleModLib.Models;

namespace TurkceYama.Motorlar.GameMaker;

/// <summary>
/// GameMaker (VM) oyununun kodunda her metnin nereye aktığını izler. Kod, Underanalyzer ile söz dizimi ağacına çözülür; ağaçtaki her metin
/// sabiti kendi komutuna birebir bağlıdır (çözmeden önce her "push" komutuna ayrı bir metin nesnesi takılır).
///   Tür    : her kod parçasının hangi nesne/yapı üzerinde çalıştığı bilinir (nesne olayı, with, new, instance_create, işlevi çağıranlar).
///            "obj_shop.name" ile "obj_enemy.name" ayrı izlenir; üst nesnenin kodu alt nesnelerin değişkenlerini görür. Türü çözülemeyen
///            erişim aynı adlı bütün değişkenlere "belki" diye bağlanır.
///   Öğeler : dizi, ds_list, ds_map, ds_grid öğeleri derinlik ve sabit anahtarlarına göre ayrıdır: item[3][0] resim adı, item[3][1] görünen ad olabilir.
/// </summary>
public sealed class GmlAnaliz : MetinAkisi
{
    /// <summary>Kodda geçen bir metin: hangi komutta durduğu ve ne işe yaradığı.</summary>
    public sealed class Sabit
    {
        public UndertaleCode Kod; public UndertaleInstruction Komut; public int Sira; public string Metin, Konusan;
        public Kullanim Kullanim; public IReadOnlyCollection<Kisit> Kisitlar = Array.Empty<Kisit>();
        /// <summary>İlk gittiği yerin adı ("quest_name", "dialogue_add"): ne metni olduğunu ele verir. Alan: oylama için türüyle birlikte.</summary>
        public string Hedef, Alan; public Birlesik Parcasi; /** bulunduğu işlev */ public string Islev; /** başka bir metnin sonuna ekleniyor (metin += "...") */ public bool Ekli; /** ekrana yalnız string_upper'dan geçerek gidiyor */ public bool Buyuk;
        /// <summary>Aynı satırdaki sayılar: dialog[5][1] = "Merhaba"; dialog[5][2] = 7 → {2: 7}. Konuşan kişi numarası gibi bilgiler buradan okunur.</summary>
        public Dictionary<int, int> Satir; /** kod çözülemedi: kullanımı bilinmiyor */ public bool Karanlik; internal int No = -1;
    }
    /// <summary>"Press " + tuş + " to jump" zinciri. Toplam: zinciri bitiren toplama komutu.</summary>
    public sealed class Birlesik { public UndertaleCode Kod; public UndertaleInstruction Toplam; public List<(Sabit sabit, string ad, int[] no)> Parcalar = new(); public bool Ic; public Kullanim Kullanim; internal int No = -1; }
    /// <summary>Metni ekrana çizen ya da ölçen çağrı.</summary>
    public sealed class Cizim { public UndertaleCode Kod; public UndertaleInstruction Komut; public string Islev; public int Arg, Sayi; public int[] No; /** ilk iki parametre sabit sayıysa değeri */ public int? S0, S1; }

    public readonly List<Sabit> Sabitler = new(); public readonly List<Birlesik> Birlesikler = new(); public readonly List<Cizim> Cizimler = new();
    /// <summary>font_add_sprite, font_add gibi yazı tipi kuran çağrılar.</summary>
    public readonly List<Cizim> YaziTipiKuran = new();
    public int Cozulemeyen, KodSayisi; public readonly List<string> Hatalar = new();

    readonly UndertaleData _v; readonly BuiltinList _yerlesik = new(); readonly HashSet<string> _yerlesikDeg, _islevler = new(StringComparer.Ordinal), _eklenti = new(StringComparer.Ordinal), _izlenen;
    readonly Dictionary<UndertaleCode, string> _sahip = new(), _diger = new(); readonly Dictionary<string, string> _nesne = new(StringComparer.Ordinal), _ust = new(StringComparer.Ordinal);
    readonly Dictionary<UndertaleString, Sabit> _bul = new(ReferenceEqualityComparer.Instance); readonly Dictionary<UndertaleFunction, UndertaleInstruction> _cagri = new(ReferenceEqualityComparer.Instance);
    readonly int _dosya; const string Bilinmez = "!";
    bool Gms1 => !_v.IsVersionAtLeast(2);

    public GmlAnaliz(UndertaleData v)
    {
        _v = v; _izlenen = new(Cizen.Keys.Concat(Olcen.Keys).Concat(YaziTipiKur), StringComparer.Ordinal); _dosya = No("X:dosya");
        _yerlesikDeg = new(_yerlesik.InstanceVars.Keys.Concat(_yerlesik.InstanceLimitedVars.Keys).Concat(_yerlesik.GlobalVars.Keys).Concat(_yerlesik.GlobalArrayVars.Keys), StringComparer.Ordinal);
    }

    // ================= ne nerede =================
    static string Sade(string ad) => ad.StartsWith("gml_Script_") ? ad[11..] : ad.StartsWith("gml_GlobalScript_") ? ad[17..] : ad;
    static string Nesne(UndertaleGameObject o) => "O:" + o.Name.Content;
    string Kok(string t) { for (int i = 0; i < 64 && _ust.TryGetValue(t, out var u); i++) t = u; return t; }
    void Sahipler()
    {
        foreach (var o in _v.GameObjects)
        {
            if (o?.Name == null) continue; var t = _nesne[o.Name.Content] = Nesne(o); if (o.ParentId?.Name != null && o.ParentId != o) _ust[t] = Nesne(o.ParentId);
            for (int i = 0; i < o.Events.Count; i++) foreach (var e in o.Events[i]) foreach (var a in e.Actions) if (a.CodeId != null) { _sahip[a.CodeId] = t; if (i == 4 && e.EventSubtype < _v.GameObjects.Count && _v.GameObjects[(int)e.EventSubtype] is { Name: not null } d) _diger[a.CodeId] = Nesne(d); }
        }
        foreach (var r in _v.Rooms) { if (r == null) continue; if (r.CreationCodeId != null) _sahip.TryAdd(r.CreationCodeId, "O:@room"); if (r.GameObjects != null) foreach (var i in r.GameObjects) { if (i?.ObjectDefinition?.Name == null) continue; if (i.CreationCode != null) _sahip.TryAdd(i.CreationCode, Nesne(i.ObjectDefinition)); if (i.PreCreateCode != null) _sahip.TryAdd(i.PreCreateCode, Nesne(i.ObjectDefinition)); } }
        foreach (var s in _v.Scripts) if (s?.Name != null) _islevler.Add(Sade(s.Name.Content)); foreach (var c in _v.Code) if (c?.Name != null && c.Name.Content.StartsWith("gml_Script_")) _islevler.Add(Sade(c.Name.Content));
        foreach (var e in _v.Extensions) foreach (var f in e.Files) foreach (var x in f.Functions) if (x.Name != null) _eklenti.Add(x.Name.Content);
    }

    public void Calis(CancellationToken iptal, Action<double> ilerle = null)
    {
        Sahipler(); var kodlar = _v.Code.Where(c => c != null && c.ParentEntry == null && c.Instructions.Count > 0).ToList(); KodSayisi = kodlar.Count; int bitti = 0;
        var genel = new GlobalDecompileContext(_v); var ayar = new DecompileSettings { CleanupTemplateStrings = false, CreateEnumDeclarations = false, CleanupLocalVarDeclarations = false, CleanupElseToContinue = false, PrintWarnings = false };
        // önce her metin ve ilgili çağrı komutuna kendi nesnesi takılır; ağaçlar çözülünce hepsi geri alınır
        var eskiler = new List<(UndertaleInstruction k, UndertaleResourceById<UndertaleString, UndertaleChunkSTRG> s, UndertaleFunction f)>();
        foreach (var c in kodlar)
        {
            int sira = 0; foreach (var k in c.Instructions)
            {
                if (k.Kind == UndertaleInstruction.Opcode.Call) { if (k.ValueFunction is { } f && _izlenen.Contains(Sade(f.Name.Content))) { var y = new UndertaleFunction { Name = f.Name }; eskiler.Add((k, null, f)); k.ValueFunction = y; _cagri[y] = k; } continue; }
                if (k.Type1 != UndertaleInstruction.DataType.String || k.ValueString is not { Resource: { } r } eski) continue; var tek = new UndertaleString(r.Content); var s = new Sabit { Kod = c, Komut = k, Sira = sira++, Metin = r.Content, Karanlik = true }; Sabitler.Add(s); _bul[tek] = s;
                eskiler.Add((k, eski, null)); k.ValueString = new UndertaleResourceById<UndertaleString, UndertaleChunkSTRG>(tek, eski.CachedId);
            }
        }
        IStatementNode Coz(UndertaleCode c) { try { return new DecompileContext(genel, c, ayar).DecompileToAST(); } catch (Exception e) when (e is not OperationCanceledException) { return null; } }
        try
        {
            // ağaçlar koşut çözülür ama hep aynı sırada okunur: sonuç her çalıştırmada birebir aynı olmalı
            foreach (var (kod, ag) in kodlar.AsParallel().AsOrdered().WithCancellation(iptal).WithDegreeOfParallelism(Math.Clamp(Environment.ProcessorCount * 2 / 3, 1, 16)).WithMergeOptions(ParallelMergeOptions.NotBuffered).Select(c => (c, Coz(c))))
            {
                if (++bitti % 200 == 0) ilerle?.Invoke(bitti / (double)kodlar.Count); if (ag == null) { Cozulemeyen++; continue; }
                try { KodOku(kod, ag); } catch (Exception e) when (e is NullReferenceException or InvalidCastException or ArgumentException or InvalidOperationException) { Cozulemeyen++; Hatalar.Add(kod.Name.Content + ": " + e); }
            }
        }
        finally { foreach (var (k, s, f) in eskiler) if (s != null) k.ValueString = s; else k.ValueFunction = f; }
        YontemleriBagla(); ErisimleriBagla(false); TurSiniflari(); ErisimleriBagla(true); KayitTurleri(); OgeleriYay(); Yay();
        var duz = _buyuten.Count == 0 ? null : DuzGorunen(); foreach (var s in Sabitler) if (s.No >= 0) { s.Kullanim = _d[s.No].Sonuc; s.Kisitlar = KisitlarNo(s.No); s.Buyuk = duz != null && s.Kullanim.HasFlag(Kullanim.Gorunur) && !duz.Contains(s.No); }
        Birlesikler.RemoveAll(b => b.Ic || b.Toplam == null || !b.Parcalar.Any(p => p.sabit != null) || !b.Parcalar.Any(p => p.sabit == null)); foreach (var b in Birlesikler) { if (b.No >= 0) b.Kullanim = _d[b.No].Sonuc; foreach (var p in b.Parcalar) if (p.sabit != null) p.sabit.Parcasi = b; }
    }

    // ================= kapsam =================
    /// <summary>Kodun o anda üzerinde çalıştığı nesne (Tur), "other" (Diger) ve içinde bulunduğu işlev.</summary>
    sealed class Kapsam { public UndertaleCode Kod; public string Yerel, Islev, Tur, Diger; public int Donus = -1; public Kapsam Icinde(string tur) => new() { Kod = Kod, Yerel = Yerel, Islev = Islev, Tur = tur, Diger = Tur, Donus = Donus }; }
    int _yontemSay;
    void KodOku(UndertaleCode kod, IStatementNode ag)
    {
        var ad = kod.Name.Content; _yontemNo = ++_yontemSay; var k = new Kapsam { Kod = kod, Yerel = ad, Tur = _sahip.GetValueOrDefault(kod) ?? "O:@global", Diger = _diger.GetValueOrDefault(kod) };
        if (ad.StartsWith("gml_Script_")) { k.Islev = Sade(ad); k.Donus = No("R:" + k.Islev); k.Tur = "?T:" + k.Islev; } _donus = k.Donus; Govde(ag, k); SatirlariBitir();
    }
    static readonly PropertyInfo _ustCagri = typeof(ASTFragmentContext).GetProperty("BaseParentCall", BindingFlags.NonPublic | BindingFlags.Instance);
    /// <summary>İşlev bildirimi: kendi kapsamında okunur, anahtarı döner.</summary>
    string IslevOku(FunctionDeclNode f, Kapsam ust)
    {
        bool genel = f.Name != null && ust.Islev == null && ust.Kod.Name.Content.StartsWith("gml_GlobalScript_"); var anahtar = genel ? Sade(f.Name) : Sade(f.FragmentContext?.CodeEntryName ?? "anon" + ++_yontemSay); if (genel) _islevler.Add(anahtar); if (f.Name != null) Yontem(Sade(f.Name), anahtar);
        var k = new Kapsam { Kod = ust.Kod, Yerel = f.FragmentContext?.CodeEntryName ?? anahtar, Islev = anahtar, Tur = f.IsConstructor ? "S:" + anahtar : genel ? "?T:" + anahtar : ust.Tur, Donus = No("R:" + anahtar) };
        if (f.IsConstructor && f.FragmentContext != null && _ustCagri?.GetValue(f.FragmentContext) is IExpressionNode uc) { Ifade(uc, k); if (uc is FunctionCallNode uf) _ust.TryAdd(k.Tur, "S:" + Sade(uf.Function.Name.Content)); }
        int od = _donus, oy = _yontemNo; _donus = k.Donus; _yontemNo = ++_yontemSay; Govde(f.Body, k); _donus = od; _yontemNo = oy; return anahtar;
    }

    // ================= türler =================
    // "O:nesne" ve "S:yapı" bilinen türlerdir (alt türleriyle birlikte). "?..." sonradan çözülen tür: ?G:değişken, ?Y:yerel, ?A:işlev:parametre, ?R:işlevin sonucu,
    // ?T:işlevi çağıran nesne, ?V:sahibi:değişken, ?E:kabın öğesi. Hangi türler atandıysa onların birleşimidir; biri bile bilinmiyorsa bilinmez.
    readonly Dictionary<string, HashSet<string>> _tur = new(StringComparer.Ordinal); readonly Dictionary<string, HashSet<string>> _turCozulen = new(StringComparer.Ordinal); readonly List<(string sahip, string ad, string tip)> _turGec = new(); int[] _sinif;
    void TurYaz(string anahtar, object tip) { if (tip is not string t || t == anahtar) return; if (anahtar.StartsWith("?V:?")) { int i = anahtar.LastIndexOf(':'); _turGec.Add((anahtar[3..i], anahtar[(i + 1)..], t)); return; } (_tur.TryGetValue(anahtar, out var l) ? l : _tur[anahtar] = new(StringComparer.Ordinal)).Add(t); }
    string DegTur(string sahip, string ad) => sahip == Bilinmez ? Bilinmez : "?V:" + (sahip[0] == '?' ? sahip : Kok(sahip)) + ":" + ad;
    int SinifKok(int n) { if (_sinif == null || n >= _sinif.Length) return n; while (_sinif[n] != n) n = _sinif[n] = _sinif[_sinif[n]]; return n; }
    /// <summary>Kap içeriği türleri: birbirine kopyalanan diziler/listeler aynı öğe türlerini taşır.</summary>
    void TurSiniflari()
    {
        _sinif = Enumerable.Range(0, _d.Count).ToArray(); foreach (var (a, b, _, _) in _kopya) { int x = SinifKok(a), y = SinifKok(b); if (x != y) _sinif[Math.Max(x, y)] = Math.Min(x, y); }
        foreach (var k in _tur.Keys.Where(k => k.StartsWith("?E:")).ToList()) { int n = int.Parse(k.AsSpan(3)), s = SinifKok(n); if (s != n) { var l = _tur[k]; (_tur.TryGetValue("?E:" + s, out var h) ? h : _tur["?E:" + s] = new(StringComparer.Ordinal)).UnionWith(l); } }
        for (int tur = 0; tur < 2; tur++) { _turCozulen.Clear(); foreach (var (sahip, ad, tip) in _turGec) { var s = TurCoz(sahip); if (s == null) continue; foreach (var x in s) (_tur.TryGetValue("?V:" + Kok(x) + ":" + ad, out var h) ? h : _tur["?V:" + Kok(x) + ":" + ad] = new(StringComparer.Ordinal)).Add(tip); } }
        _turCozulen.Clear();
    }
    HashSet<string> TurCoz(string k, int derin = 0)
    {
        if (k == null || k == Bilinmez || derin > 8) return null; if (k[0] != '?') return new() { k }; if (_turCozulen.TryGetValue(k, out var hazir)) return hazir; _turCozulen[k] = null; HashSet<string> r = new(StringComparer.Ordinal), g = new(StringComparer.Ordinal) { k }; var q = new Queue<string>(); q.Enqueue(k);
        while (q.Count > 0)
        {
            var x = q.Dequeue(); if (x == Bilinmez) return null; if (x[0] != '?') { r.Add(x); if (r.Count > 400) return null; continue; } IEnumerable<string> l = null;
            if (x.StartsWith("?V:")) { int i = x.LastIndexOf(':'); var ad = x[(i + 1)..]; var sahip = TurCoz(x[3..i], derin + 1); if (sahip == null) return null; l = sahip.Select(Kok).Distinct().SelectMany(s => _tur.GetValueOrDefault("?V:" + s + ":" + ad) ?? Enumerable.Empty<string>()).ToList(); }
            else l = _tur.GetValueOrDefault(x.StartsWith("?E:") ? "?E:" + SinifKok(int.Parse(x.AsSpan(3))) : x); if (l != null) foreach (var y in l) if (g.Add(y)) q.Enqueue(y);
        }
        return _turCozulen[k] = r.Count == 0 ? null : r;
    }
    string TipBirlestir(IEnumerable<string> l) { var t = l.Where(x => x != null).Distinct().ToList(); if (t.Count == 0) return null; if (t.Count == 1) return t[0]; if (t.Contains(Bilinmez)) return Bilinmez; var k = "?U:" + string.Join("|", t.Order(StringComparer.Ordinal)); foreach (var x in t) TurYaz(k, x); return k; }

    // ================= değişken erişimi =================
    readonly Dictionary<string, List<(string tip, bool yaz, int n)>> _erisim = new(StringComparer.Ordinal); readonly HashSet<string> _kayitTurleri = new(StringComparer.Ordinal);
    int Erisim(string tip, string ad, bool yaz) { tip ??= Bilinmez; var k = (yaz ? "w:" : "r:") + tip + ":" + ad; if (_ad.TryGetValue(k, out var n)) return n; n = No(k); (_erisim.TryGetValue(ad, out var l) ? l : _erisim[ad] = new()).Add((tip, yaz, n)); return n; }
    /// <summary>Okuma ve yazmaları türlerine göre bağlar: üst nesnenin kodu bütün alt nesnelere yazar ve onlardan okur.</summary>
    void ErisimleriBagla(bool son)
    {
        foreach (var (ad, l) in _erisim)
        {
            var c = new List<(HashSet<string> t, bool yaz, int n)>(); var temsil = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var (tip, yaz, n) in l) { var t = tip == Bilinmez || tip[0] == '?' && !son ? null : TurCoz(tip); if (t == null && !son) continue; c.Add((t, yaz, n)); if (t != null) temsil.UnionWith(t); }
            var alt = new Dictionary<string, List<int>>(StringComparer.Ordinal); var hepsi = new List<int>(); foreach (var b in temsil) { int v = No("V:" + b + ":" + ad); hepsi.Add(v); var a = b; for (int i = 0; i < 64; i++) { (alt.TryGetValue(a, out var al) ? al : alt[a] = new()).Add(v); if (!_ust.TryGetValue(a, out a)) break; } }
            foreach (var (t, yaz, n) in c)
            {
                if (t != null) { foreach (var a in t) foreach (var v in alt[a]) if (yaz) Kopya(n, v); else Kopya(v, n); continue; }
                int bos = No("V:!:" + ad); if (yaz) Kopya(n, bos); else Kopya(bos, n); foreach (var v in hepsi) if (yaz) Kopya(n, v, 0, hepsi.Count > 1); else Kopya(v, n, 0, hepsi.Count > 1);
            }
        }
        // json_parse ile dosyadan okunan yapıların alanları: hiçbir kod yazmıyorsa dosyadan gelmiştir
        if (son && _jsonVar) foreach (var (ad, l) in _erisim) if (!l.Any(x => x.yaz) && _ad.TryGetValue("V:!:" + ad, out var bos)) Bagla(_dosya, bos);
    }
    bool _jsonVar;
    void KayitTurleri() { foreach (var t in _kayitTurleri.Order(StringComparer.Ordinal)) if (TurCoz(t) is { } l) foreach (var x in l) if (x.StartsWith("S:")) foreach (var ad in _erisim.Keys) if (_ad.TryGetValue("V:" + x + ":" + ad, out var n)) { _d[n].Damga |= Kullanim.Anahtar; _d[n].Sert = true; _d[n].Neden ??= "json_stringify"; } }

    // ================= öğeler =================
    // anahtar: derinlik + "#sıra" | "?ad" | "w" (sırası bilinmeyen yazma) | "*" (sırası bilinmeyen okuma) | "k" (sözlüğün anahtarları); "s**": s'den derindeki her şey
    readonly Dictionary<(int, string), int> _oge = new(); readonly Dictionary<int, List<string>> _ogeAd = new(); readonly HashSet<int> _ogeYazilan = new(); readonly HashSet<(int a, int b, int s, bool z)> _kopya = new(); const int EnDerin = 5;
    int Oge(int taban, string k) { if (_oge.TryGetValue((taban, k), out var n)) return n; n = Yeni(); _oge[(taban, k)] = n; (_ogeAd.TryGetValue(taban, out var l) ? l : _ogeAd[taban] = new()).Add(k); return n; }
    void Kopya(int a, int b, int s = 0, bool zayif = false) { if (a == b) return; if (s == 0) Bagla(a, b, zayif); _kopya.Add((a, b, s, zayif)); }
    static string Sira(Deger d) => d == null ? null : d.Sayi is { } n ? "#" + n : d.Sabit != null ? "?" + d.Sabit : null;

    Deger OgeOku(Deger kap, Deger sira, string anahtar = null)
    {
        var k = anahtar ?? Sira(sira); Deger r; if (kap.Dizi != null) { if (sira?.Sayi is { } si && kap.Dizi.TryGetValue(si, out var tam)) return tam; r = kap.Dizi.Values.Aggregate(new Deger(), (a, b) => new Deger { No = Birlestir(a.No, b.No), Kap = a.Kap == null ? b.Kap : b.Kap == null ? a.Kap : a.Kap.Concat(b.Kap).ToArray(), Tip = a.Tip ?? b.Tip }); }
        else if (kap.Kap == null) r = kap.No?.Contains(_dosya) == true ? kap : new Deger { Tip = kap.Tip == null ? null : Bilinmez };
        else
        {
            var no = new List<int>(); var kp = new List<(int, int)>(); foreach (var (t, s) in kap.Kap) { if (t == _dosya) no.Add(t); if (s >= EnDerin) continue; if (k != null) { no.Add(Oge(t, s + 1 + k)); no.Add(Oge(t, s + 1 + "w")); } else no.Add(Oge(t, s + 1 + "*")); kp.Add((t, s + 1)); }
            r = new Deger { No = no.Count == 0 ? null : no.ToArray(), Kap = kp.Count == 0 ? null : kp.ToArray(), Tip = TipBirlestir(kap.Kap.Select(x => "?E:" + x.t)) };
        }
        r = new Deger { No = sira?.Harfler != null ? Birlestir(r.No, sira.No) : r.No, Kap = r.Kap, Tip = r.Tip, Dizi = r.Dizi, Ad = sira?.Sabit is { Length: < 40 } sa ? sa : kap.Ad }; return r;
    }
    void OgeKoy(Deger kap, Deger sira, Deger v, string anahtar = null)
    {
        if (kap.Kap == null || v == null) return; var k = anahtar ?? Sira(sira) ?? "w"; foreach (var (t, s) in kap.Kap) { if (s >= EnDerin) continue; KoyDerin(v, t, s + 1, Oge(t, s + 1 + k)); if (v.Tip is string tip) TurYaz("?E:" + t, tip); }
    }
    void KoyDerin(Deger v, int taban, int derin, int o)
    {
        _ogeYazilan.Add(o); if (v.No != null) foreach (var n in v.No) Bagla(n, o); if (v.Kap != null) foreach (var (t, s) in v.Kap) _kopya.Add((t, taban, s - derin, false)); if (v.Tip is string tip && v.Dizi == null) TurYaz("?E:" + taban, tip);
        if (v.Dizi != null && derin < EnDerin) foreach (var (i, e) in v.Dizi) KoyDerin(e, taban, derin + 1, Oge(taban, derin + 1 + "#" + i)); IslevDegeri(v, null);
    }
    /// <summary>Değeri değişken düğümüne koyar.</summary>
    void Koy(Deger v, int b, string ad)
    {
        if (v == null) return; if (v.No != null) foreach (var n in v.No) Bagla(n, b); if (v.Kap != null) foreach (var (t, s) in v.Kap) if (t != b) _kopya.Add((t, b, s, false)); if (v.Dizi != null) foreach (var (i, e) in v.Dizi) KoyDerin(e, b, 1, Oge(b, "1#" + i)); IslevDegeri(v, ad);
    }
    void IslevDegeri(Deger v, string ad) { if (v.Islev is string f) { if (ad != null) Yontem(ad, f); if (_islevler.Contains(f)) TurYaz("?T:" + f, Bilinmez); } }
    /// <summary>Değerin kendisi ve içindeki her şey (json_stringify, ds_map_write ...).</summary>
    int[] Derin(Deger v) { if (v == null) return null; var r = v.No; if (v.Dizi != null) foreach (var e in v.Dizi.Values) r = Birlestir(r, Derin(e)); if (v.Kap != null) r = Birlestir(r, v.Kap.Select(x => Oge(x.t, x.s + "**")).ToArray()); return r; }

    /// <summary>
    /// Dizi/sözlük bir değişkenden ötekine geçince öğeleri de geçer (kayma: arada kaç kat dizi açıldığı). İçine yazılan öğe, aynı diziyi paylaşan kaynağa da
    /// yansır (diziler ve ds_* başvurudur). Çok sayıda sıralı öğesi olan dizi tek küme sayılır.
    /// </summary>
    void OgeleriYay()
    {
        var ileri = new Dictionary<int, List<(int h, int s, bool z)>>(); var geri = new Dictionary<int, List<(int h, int s, bool z)>>(); foreach (var (a, b, s, z) in _kopya) { (ileri.TryGetValue(a, out var l) ? l : ileri[a] = new()).Add((b, s, z)); (geri.TryGetValue(b, out var g) ? g : geri[b] = new()).Add((a, s, z)); }
        // dosyadan okunan verinin öğeleri de dosyadandır
        var disi = new HashSet<int> { _dosya }; var dq = new Queue<int>(disi); while (dq.Count > 0) { int x = dq.Dequeue(); if (ileri.TryGetValue(x, out var l)) foreach (var (h, _, _) in l) if (disi.Add(h)) dq.Enqueue(h); }
        const int Cok = 48; var toplu = new HashSet<(int, char)>(); void ToplaBak(int t) { foreach (var g in _ogeAd[t].Where(x => x.Length > 1 && x[1] == '#').GroupBy(x => x[0]).Where(g => g.Count() > Cok).ToList()) { if (!toplu.Add((t, g.Key))) continue; int w = Oge(t, g.Key + "w"); foreach (var k in g) { int o = _oge[(t, k)]; Bagla(o, w); Bagla(w, o); if (_ogeYazilan.Contains(o)) _ogeYazilan.Add(w); } } }
        foreach (var t in _ogeAd.Keys.ToList()) ToplaBak(t); var kuyruk = new Queue<int>(_ogeAd.Keys); var icinde = new HashSet<int>(kuyruk); int adim = 0;
        while (kuyruk.Count > 0 && adim++ < 3_000_000)
        {
            int t = kuyruk.Dequeue(); icinde.Remove(t); ToplaBak(t); var l = _ogeAd[t];
            void Ver(int h, int kayma, bool zayif, bool yalnizYazilan)
            {
                bool yeni = false; for (int i = 0; i < l.Count; i++)
                {
                    var k = l[i]; if (k[1] == '*' || k[1] == '#' && toplu.Contains((t, k[0]))) continue; int o = _oge[(t, k)]; bool yazili = _ogeYazilan.Contains(o); if (yalnizYazilan && !yazili) continue; int d = k[0] - '0' - kayma; if (d < 1 || d > EnDerin) continue;
                    var hk = k[1] == '#' && toplu.Contains((h, (char)('0' + d))) ? d + "w" : d + k[1..]; bool vardi = _oge.ContainsKey((h, hk)); int ho = Oge(h, hk); int once = _d[o].Hedef?.Count ?? 0; if (yalnizYazilan) Bagla(o, ho, zayif); else Bagla(o, ho, zayif); if (!vardi || (_d[o].Hedef?.Count ?? 0) > once) yeni = true; if (yazili && _ogeYazilan.Add(ho)) yeni = true;
                }
                if (yeni && icinde.Add(h)) kuyruk.Enqueue(h);
            }
            if (ileri.TryGetValue(t, out var il)) foreach (var (h, s, z) in il) Ver(h, s, z, false); if (geri.TryGetValue(t, out var gl)) foreach (var (h, s, z) in gl) Ver(h, -s, z, true);
        }
        foreach (var (t, l) in _ogeAd)
        {
            foreach (var y in l.Where(k => k.Length == 2 && k[1] == '*')) foreach (var k in l) if (k[0] == y[0] && k[1] is '#' or '?' or 'w' && k[0] == y[0]) Bagla(_oge[(t, k)], _oge[(t, y)]);
            foreach (var y in l.Where(k => k.EndsWith("**"))) foreach (var k in l) if (k[1] is '#' or '?' or 'w' && k[0] > y[0]) Bagla(_oge[(t, k)], _oge[(t, y)]);
            if (disi.Contains(t)) foreach (var k in l) if (k[1] != 'k') Bagla(_dosya, _oge[(t, k)]);
        }
    }

    // ================= işlev değişkenleri =================
    readonly Dictionary<string, HashSet<string>> _yontem = new(StringComparer.Ordinal); readonly List<(string ad, Deger[] arg, int donus)> _gec = new();
    void Yontem(string ad, string anahtar) { (_yontem.TryGetValue(ad, out var l) ? l : _yontem[ad] = new(StringComparer.Ordinal)).Add(anahtar); }
    void YontemleriBagla()
    {
        foreach (var (ad, arg, donus) in _gec) { IEnumerable<string> l = _yontem.TryGetValue(ad, out var y) ? y : _islevler.Contains(ad) ? new[] { ad } : null; if (l == null) { foreach (var a in arg) Damgala(Derin(a), Kullanim.Yok); continue; } foreach (var f in l) { ArgKoy(f, arg, 0); Kopya(No("R:" + f), donus); } }
    }
    void ArgKoy(string f, Deger[] arg, int bas) { for (int i = bas; i < arg.Length; i++) { Koy(arg[i], No($"A:{f}:{i - bas}"), null); Koy(arg[i], No($"A:{f}:*"), null); TurYaz($"?A:{f}:{i - bas}", arg[i].Tip); if (arg[i].Islev is string g) Yontem($"A:{f}:{i - bas}", g); } }

    // ================= ipuçları =================
    static IEnumerable<Sabit> Sabitleri(Deger v)
    {
        if (v == null) yield break; if (v.Kaynak is Sabit s) yield return s; else if (v.Kaynak is List<Sabit> l) foreach (var x in l) yield return x; if (v.Dizi != null) foreach (var e in v.Dizi.Values) foreach (var x in Sabitleri(e)) yield return x;
    }
    static object SabitBirlestir(params Deger[] v) { var l = v.SelectMany(Sabitleri).Distinct().ToList(); return l.Count == 0 ? null : l.Count == 1 ? l[0] : l; }
    static void Ipucu(Deger v, string hedef, string alan)
    {
        if (v == null) return; if (v.Dizi != null) { foreach (var (i, e) in v.Dizi) Ipucu(e, hedef, alan == null ? null : alan + "#" + (v.Dizi.Count <= 12 ? i : "")); return; } foreach (var s in Sabitleri(v)) { s.Hedef ??= hedef; s.Alan ??= alan; }
    }
    /// <summary>Aynı çağrıda ya da satırda bir ad ve bir cümle varsa ad konuşan kişidir: dialogue_add("Bob", "Hello there!").</summary>
    static void KonusanBul(IEnumerable<Deger> arg)
    {
        Sabit ad = null, cumle = null; foreach (var a in arg) if (a.Kaynak is Sabit s && a.Sabit != null) { if (s.Metin.Length is > 1 and < 28 && Regex.IsMatch(s.Metin, @"^\p{Lu}[\p{L}'.]*(?: \p{Lu}[\p{L}'.]*){0,2}$")) ad ??= s; else if (s.Metin.Length > 12 && s.Metin.Contains(' ')) cumle ??= s; } if (ad != null && cumle != null) cumle.Konusan ??= ad.Metin;
    }

    // ================= komutlar =================
    void Govde(IBaseASTNode n, Kapsam k)
    {
        switch (n)
        {
            case null: return;
            case BlockNode b: BlokOku(b.Children, k, null); return;
            case AssignNode a: Atama(a, k); return;
            case SwitchNode s: { var e = Ifade(s.Expression, k); BlokOku(s.Body.Children, k, e); return; }
            case ReturnNode r: { var v = Ifade(r.Value, k); if (k.Donus >= 0) { Koy(v, k.Donus, null); TurYaz("?R:" + k.Islev, v.Tip); Ipucu(v, k.Islev, "F:" + k.Islev); } return; }
            case WithLoopNode w: { var h = NesneTuru(w.Target, k); Govde(w.Body, k.Icinde(h)); return; }
            case FunctionDeclNode f: IslevOku(f, k); return;
            case StaticInitNode si: Govde(si.Body, k); return;
            case IExpressionNode x: Ifade(x, k); return;
            default: foreach (var c in n.EnumerateChildren()) Govde(c, k); return;
        }
    }
    void BlokOku(IEnumerable<IStatementNode> l, Kapsam k, Deger secilen)
    {
        foreach (var c in l) if (c is SwitchCaseNode sc) { if (sc.Expression != null) { var d = Ifade(sc.Expression, k); if (secilen != null) { _neden = "switch " + (secilen.Ad ?? "") + " (" + k.Yerel + ")"; Kiyasla(secilen, d); } } } else Govde(c, k);
    }
    void Atama(AssignNode a, Kapsam k)
    {
        var v = a.Value == null ? Hic : Ifade(a.Value, k); if (a.AssignKind is AssignNode.AssignType.Prefix or AssignNode.AssignType.Postfix) return; if (v.Tip as string == Bilinmez) TurYaz("?bos", Bilinmez);
        if (a.Variable is not VariableNode vn) { if (a.Variable is StringNode sn) { if (_bul.TryGetValue((UndertaleString)sn.Value, out var alanS)) alanS.Karanlik = false; var f = sn.Value.Content; Koy(v, Erisim(k.Tur, f, true), f); TurYaz(DegTur(k.Tur, f), v.Tip); Ipucu(v, f, "V:" + AlanSahibi(k.Tur) + ":" + f); } else if (a.Variable != null) Ifade(a.Variable, k); return; }
        var ad = vn.Variable.Name.Content; int derin = vn.ArrayIndices?.Count ?? 0; var (kap, alan) = Degisken(vn, k, true); Deger sira = null; for (int i = 0; i < derin; i++) { if (i > 0) kap = OgeOku(kap, sira); sira = Ifade(vn.ArrayIndices[i], k); } if (kap.No == null && kap.Kap == null) return;
        Ipucu(v, sira?.Sabit is { Length: < 40 } anahtarAdi ? anahtarAdi : ad, alan + (derin > 0 ? Sira(sira) is { Length: < 40 } sk ? sk : "[]" : "")); if (a.AssignKind == AssignNode.AssignType.Compound) { foreach (var se in Sabitleri(v)) se.Ekli = true; if (v.No == null) return; v = new Deger { No = Akit(v.No), Kaynak = v.Kaynak }; }
        if (derin > 0) { if (derin > 1 && Tamsayi(vn.ArrayIndices[^2]) is { } sat && sira?.Sayi is { } sut) SatiraKoy((alan ?? ad) + "[" + sat, sut, v); OgeKoy(kap, sira, v); return; } foreach (var t in kap.No) Koy(v, t, ad); TurYaz(kap.Tip as string ?? "?bos", v.Tip ?? (v == Hic && a.Value is VariableCallNode or FunctionCallNode ? Bilinmez : null));
    }
    // aynı kodda arka arkaya doldurulan satırlar: liste[3][0] = "Bob"; liste[3][1] = "Hello!"; liste[3][2] = 5
    readonly Dictionary<string, Dictionary<int, Deger>> _satir = new(StringComparer.Ordinal);
    void SatiraKoy(string satir, int sutun, Deger v) { if (!_satir.TryGetValue(satir, out var l)) _satir[satir] = l = new(); if (l.ContainsKey(sutun)) { SatirBitir(l); l.Clear(); } l[sutun] = v; }
    static void SatirBitir(Dictionary<int, Deger> l)
    {
        if (l.Count < 2) return; KonusanBul(l.Values); var sayi = l.Where(x => x.Value.Sayi != null).ToDictionary(x => x.Key, x => x.Value.Sayi.Value); if (sayi.Count > 0) foreach (var v in l.Values) foreach (var s in Sabitleri(v)) s.Satir ??= sayi;
    }
    void SatirlariBitir() { foreach (var l in _satir.Values) SatirBitir(l); _satir.Clear(); }
    /// <summary>Oylamada kullanılan ad: aynı işi gören değişkenler bir araya gelsin diye nesnenin kök üst türü.</summary>
    string AlanSahibi(string tur) => tur[0] == '?' ? tur[3..] : Kok(tur);

    static int? ArgNo(string ad) => ad.Length is 9 or 10 && ad.StartsWith("argument") && int.TryParse(ad.AsSpan(8), out var n) ? n : null;
    static int? Tamsayi(IExpressionNode e) => e switch { Int16Node i => i.Value, Int32Node i => i.Value, Int64Node { Value: > int.MinValue and < int.MaxValue } i => (int)i.Value, EnumValueNode { EnumValue: > int.MinValue and < int.MaxValue } i => (int)i.EnumValue, DoubleNode d when d.Value == Math.Floor(d.Value) && Math.Abs(d.Value) < 1e9 => (int)d.Value, _ => null };

    static Deger Dugumden(int n, string ad, string tip) => new() { No = new[] { n }, Kap = new[] { (n, 0) }, Ad = ad, Tip = tip };
    /// <summary>Değişkenin kendisi (dizi sırası uygulanmadan) ve oylamadaki adı.</summary>
    (Deger, string alan) Degisken(VariableNode vn, Kapsam k, bool yaz)
    {
        var ad = vn.Variable.Name.Content; Deger Arg(int i) => Dugumden(No($"A:{k.Islev}:{i}"), ad, $"?A:{k.Islev}:{i}"); var it = vn.Left as InstanceTypeNode; string sahip;
        if (it?.InstanceType != IGMInstruction.InstanceType.Local && k.Islev != null) { if (ArgNo(ad) is { } an) return (Arg(an), "A:" + k.Islev); if (ad == "argument") { var ilk = vn.ArrayIndices is { Count: > 0 } ai ? Tamsayi(ai[0]) : null; return (Dugumden(No($"A:{k.Islev}:{(ilk?.ToString() ?? "*")}"), ad, Bilinmez), "A:" + k.Islev); } }
        switch (it?.InstanceType)
        {
            case IGMInstruction.InstanceType.Local: { var y = k.Yerel + ":" + ad; return (Dugumden(No("Y:" + y), ad, "?Y:" + y), "Y:" + y); }
            case IGMInstruction.InstanceType.Global: return (Dugumden(No("G:" + ad), ad, "?G:" + ad), "G:" + ad);
            case IGMInstruction.InstanceType.Other: sahip = k.Diger ?? Bilinmez; break;
            case null: sahip = NesneTuru(vn.Left, k); break;
            default: sahip = k.Tur ?? Bilinmez; break;
        }
        if (_yerlesikDeg.Contains(ad)) return (Hic, null); return (Dugumden(Erisim(sahip, ad, yaz), ad, DegTur(sahip, ad)), "V:" + AlanSahibi(sahip == Bilinmez ? "S:?" : sahip) + ":" + ad);
    }
    /// <summary>"obj_shop.name" ya da "with (hedef)" yazımındaki hedefin türü.</summary>
    string NesneTuru(IExpressionNode e, Kapsam k)
    {
        if (e is InstanceTypeNode it) return it.InstanceType switch { IGMInstruction.InstanceType.Self => k.Tur, IGMInstruction.InstanceType.Other => k.Diger ?? Bilinmez, _ => Bilinmez }; int? n = e switch { Int16Node i => i.Value, Int32Node i => i.Value, _ => null }; if (n is -1) return k.Tur; if (n is -2) return k.Diger ?? Bilinmez;
        if (n is { } x) return x >= 0 && x < _v.GameObjects.Count && _v.GameObjects[x]?.Name != null ? Nesne(_v.GameObjects[x]) : Bilinmez; return Ifade(e, k).Tip as string ?? Bilinmez;
    }

    // ================= ifadeler =================
    Deger Ifade(IExpressionNode n, Kapsam k)
    {
        switch (n)
        {
            case null: return Hic;
            case StringNode s: { if (!_bul.TryGetValue((UndertaleString)s.Value, out var sb)) return new Deger { Sabit = s.Value.Content }; sb.Islev ??= k.Islev; return SabitDeger(sb); }
            case Int16Node or Int32Node or Int64Node or DoubleNode or EnumValueNode: return new Deger { Sayi = Tamsayi(n) };
            case AssetReferenceNode a: return a.AssetType == AssetType.Object && a.AssetId >= 0 && a.AssetId < _v.GameObjects.Count && _v.GameObjects[a.AssetId]?.Name != null ? new Deger { Tip = Nesne(_v.GameObjects[a.AssetId]), Ad = _v.GameObjects[a.AssetId].Name.Content } : a.AssetType == AssetType.Script && a.AssetId >= 0 && a.AssetId < _v.Scripts.Count && _v.Scripts[a.AssetId]?.Name != null ? new Deger { Islev = Sade(_v.Scripts[a.AssetId].Name.Content) } : new Deger { Sayi = a.AssetId };
            case MacroValueNode m: return new Deger { Ad = m.ValueName, Tip = _nesne.GetValueOrDefault(m.ValueName) };
            case InstanceTypeNode: return new Deger { Tip = NesneTuru(n, k) };
            case VariableNode vn: { if (vn.Variable.Name.Content == "undefined") return Hic; var (d, _) = Degisken(vn, k, false); if (vn.ArrayIndices != null) foreach (var i in vn.ArrayIndices) d = OgeOku(d, Ifade(i, k)); return d; }
            case BinaryNode b: return Ikili(b, k);
            case ConditionalNode c: { Ifade(c.Condition, k); return IkisiBirden(Ifade(c.True, k), Ifade(c.False, k)); }
            case NullishCoalesceNode c: return IkisiBirden(Ifade(c.Left, k), Ifade(c.Right, k));
            case ShortCircuitNode sc: foreach (var x in sc.Conditions) Ifade(x, k); return Hic;
            case ArrayInitNode ai: { var r = new Dictionary<int, Deger>(); for (int i = 0; i < ai.Elements.Count; i++) r[i] = Ifade(ai.Elements[i], k); if (r.Count <= 8) KonusanBul(r.Values); return new Deger { Dizi = r }; }
            case StructNode st:
                {
                    var alanlar = st.Body.Children.OfType<AssignNode>().Select(a => a.Variable switch { VariableNode v => v.Variable.Name.Content, StringNode s => s.Value.Content, _ => null }).Where(x => x != null).Order(StringComparer.Ordinal).ToList(); var tur = "S:{" + string.Join(",", alanlar.Take(16)).Replace(':', '.') + "}"; var ic = k.Icinde(tur); ic.Diger = k.Diger;
                    foreach (var c in st.Body.Children) if (c is AssignNode { Value: { } dv } sa && dv is not FunctionDeclNode) YapiAlani(sa, Ifade(dv, k), tur, ic); else Govde(c, ic); return new Deger { Tip = tur };
                }
            case FunctionDeclNode f: return new Deger { Islev = IslevOku(f, k) };
            case FunctionReferenceNode fr: return new Deger { Islev = Sade(fr.Function.Name.Content), Ad = Sade(fr.Function.Name.Content) };
            case NewObjectNode no:
                {
                    var arg = no.Arguments.Select(a => Ifade(a, k)).ToArray(); var ad = no.Function switch { FunctionReferenceNode f => Sade(f.Function.Name.Content), VariableNode v => Sade(v.Variable.Name.Content), AssetReferenceNode { AssetType: AssetType.Script } a when a.AssetId < _v.Scripts.Count => Sade(_v.Scripts[a.AssetId]?.Name?.Content ?? ""), MacroValueNode m => Sade(m.ValueName), _ => null }; if (ad == null) return new Deger { Tip = Bilinmez };
                    KonusanBul(arg); ArgKoy(ad, arg, 0); for (int i = 0; i < arg.Length; i++) Ipucu(arg[i], ad, $"A:{ad}:{i}"); return new Deger { Tip = "S:" + ad };
                }
            case FunctionCallNode c: return Cagri(c, k);
            case VariableCallNode vc:
                {
                    var arg = vc.Arguments.Select(a => Ifade(a, k)).ToArray(); if (vc.Instance != null && vc.Instance is not InstanceTypeNode) Ifade(vc.Instance, k); var ad = (vc.Function as VariableNode)?.Variable.Name.Content; int d = Yeni();
                    if (ad == null) { var f = Ifade(vc.Function, k); if (f.Islev is not string fa) return new Deger { Tip = Bilinmez }; ArgKoy(fa, arg, 0); Kopya(No("R:" + fa), d); return Dugumden(d, fa, "?R:" + fa); }
                    if (GorunurYontem.IsMatch(ad)) _gorunurAday.Add((ad, arg)); KonusanBul(arg); for (int i = 0; i < arg.Length; i++) Ipucu(arg[i], ad, $"A:{ad}:{i}"); _gec.Add((ad, arg, d)); return Dugumden(d, ad, Bilinmez);
                }
            case TemplateStringNode ts: { var f = _bul.TryGetValue((UndertaleString)ts.Format, out var fs) ? SabitDeger(fs) : null; return new Deger { No = Akit(ts.Fields.Select(x => Ifade(x, k).No).Append(f?.No).ToArray()), Kaynak = f?.Kaynak }; }
            case AssignNode a: Atama(a, k); return a.Variable is VariableNode av ? Ifade(av, k) : Hic;
            default: foreach (var c in n.EnumerateChildren()) Govde(c, k); return Hic;
        }
    }
    void YapiAlani(AssignNode a, Deger v, string tur, Kapsam k)
    {
        var f = a.Variable switch { VariableNode vn => vn.Variable.Name.Content, StringNode s => s.Value.Content, _ => null }; if (f == null) return; if (a.Variable is StringNode sn && _bul.TryGetValue((UndertaleString)sn.Value, out var alan)) alan.Karanlik = false; Koy(v, Erisim(tur, f, true), f); TurYaz(DegTur(tur, f), v.Tip); Ipucu(v, f, "V:" + tur + ":" + f);
    }
    Deger SabitDeger(Sabit sb) { if (sb.No < 0) { sb.No = Yeni(); _d[sb.No].Sabit = sb.Metin; } sb.Karanlik = false; return new Deger { No = new[] { sb.No }, Sabit = sb.Metin, Kaynak = sb }; }
    Deger IkisiBirden(Deger a, Deger b) { if (a.Dizi != null || b.Dizi != null) { int n = Yeni(); Koy(a, n, null); Koy(b, n, null); return Dugumden(n, a.Ad ?? b.Ad, null); } return new Deger { No = Birlestir(a.No, b.No), Kap = a.Kap == null ? b.Kap : b.Kap == null ? a.Kap : a.Kap.Concat(b.Kap).ToArray(), Ad = a.Ad ?? b.Ad, Kaynak = SabitBirlestir(a, b), Tip = TipBirlestir(new[] { a.Tip as string, b.Tip as string }) }; }
    static readonly Regex GorunurYontem = new(@"^(?:draw_?text|set_?text|show_?text|show_?message|say|speak|print_?text)$", RegexOptions.IgnoreCase | RegexOptions.Compiled); readonly List<(string ad, Deger[] arg)> _gorunurAday = new();

    /// <summary>Eşitlik denetimi. Sayıyla karşılaştırma metni bağlamaz; 33-126 arası sayı ord() ile okunmuş bir harfin kodu olabilir.</summary>
    void Kiyasla(Deger x, Deger y)
    {
        if (x.No == null && x.Sabit == null) (x, y) = (y, x); if (x.No == null) return; if (y.Sayi is > 32 and < 127) { Kisitla(x.No, KisitTur.Esit, ((char)y.Sayi).ToString()); return; }
        if (y.No == null && y.Sabit == null) { if (x.Sabit != null && y.Sayi == null) Damgala(x.No, Kullanim.Anahtar); return; } Karsilastir(x, y, true);
    }
    Deger Ikili(BinaryNode b, Kapsam k)
    {
        var l = Ifade(b.Left, k); var r = Ifade(b.Right, k);
        if (b.Instruction.Kind == IGMInstruction.Opcode.Compare) { if (b.Instruction.ComparisonKind is IGMInstruction.ComparisonType.EqualTo or IGMInstruction.ComparisonType.NotEqualTo) { _neden = "== (" + k.Yerel + ")"; Kiyasla(l, r); } return Hic; }
        if (b.Instruction.Kind != IGMInstruction.Opcode.Add || l.Harfler != null && r.No == null || r.Harfler != null && l.No == null || l.No == null && r.No == null) return l.Harfler != null ? l : r.Harfler != null ? r : Hic;      // ord(harf) - 32
        var bl = new Birlesik { Kod = k.Kod, Toplam = b.Instruction as UndertaleInstruction }; void Ekle(Deger d) { if (d.Uretici is Birlesik ic) { ic.Ic = true; bl.Parcalar.AddRange(ic.Parcalar); } else if (d.Kaynak is Sabit s && d.Sabit != null) bl.Parcalar.Add((s, null, d.No)); else bl.Parcalar.Add((null, Ozne(d.Ad), d.No)); }
        Ekle(l); Ekle(r); if (bl.Parcalar.Any(p => p.sabit != null)) Birlesikler.Add(bl); var no = Akit(l.No, r.No); bl.No = no[0]; return new Deger { No = no, Kaynak = SabitBirlestir(l, r), Uretici = bl };
    }

    // ================= GameMaker işlevlerinin anlamı =================
    /// <summary>Ekrana yazı çizen işlevler ve metnin kaçıncı parametre olduğu.</summary>
    internal static readonly Dictionary<string, int> Cizen = new(StringComparer.Ordinal)
    {
        ["draw_text"] = 2, ["draw_text_ext"] = 2, ["draw_text_transformed"] = 2, ["draw_text_ext_transformed"] = 2, ["draw_text_colour"] = 2, ["draw_text_color"] = 2, ["draw_text_ext_colour"] = 2, ["draw_text_ext_color"] = 2,
        ["draw_text_transformed_colour"] = 2, ["draw_text_transformed_color"] = 2, ["draw_text_ext_transformed_colour"] = 2, ["draw_text_ext_transformed_color"] = 2, ["show_message"] = 0, ["show_message_async"] = 0, ["show_question"] = 0, ["show_question_async"] = 0,
        ["get_string"] = 0, ["get_string_async"] = 0, ["get_integer"] = 0, ["get_integer_async"] = 0, ["action_message"] = 0, ["action_draw_text"] = 0, ["action_draw_text_transformed"] = 0, ["action_draw_score"] = 2, ["action_draw_life"] = 2, ["layer_text_text"] = 1, ["layer_text_create"] = 4,
        ["draw_text_scribble"] = 2, ["draw_text_scribble_ext"] = 2, ["scribble"] = 0, ["scribble_draw"] = 2, ["draw_text_jujutext"] = 2,
    };
    /// <summary>Ölçen işlevler: çizerken çevrilen metin burada da çevrilmezse ortalama kayar.</summary>
    internal static readonly Dictionary<string, int> Olcen = new(StringComparer.Ordinal) { ["string_width"] = 0, ["string_height"] = 0, ["string_width_ext"] = 0, ["string_height_ext"] = 0 };
    internal static readonly string[] YaziTipiKur = { "font_add", "font_add_sprite", "font_add_sprite_ext", "font_replace_sprite", "font_replace_sprite_ext" };
    static HashSet<string> Kume(string s) => new(s.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
    static readonly HashSet<string> Saydam = Kume("string string_upper string_lower string_delete string_insert string_trim string_trim_start string_trim_end string_repeat string_concat string_concat_ext string_join string_join_ext string_letters string_lettersdigits string_ext string_set_byte_at string_format choose ansi_char string_foreach @@string@@");
    /// <summary>Metni okuyan ama sonucu metnin içeriğine bağlı olmayan işlevler.</summary>
    static readonly HashSet<string> Zararsiz = Kume("show_debug_message show_debug_message_ext string_length string_byte_length real int64 bool chr is_string is_real is_undefined is_array is_struct is_bool is_numeric is_nan is_method is_callable is_int32 is_int64 is_ptr typeof array_length array_length_1d array_length_2d array_height_2d window_set_caption clipboard_set_text show_error string_digits steam_set_rich_presence np_setpresence np_setpresence_more discord_set_presence gml_pragma instanceof is_instanceof keyboard_check keyboard_check_pressed keyboard_check_released keyboard_check_direct");
    /// <summary>Ağ, kayıt, mağaza: buraya giden metin asla değiştirilmez.</summary>
    static readonly Regex Dis = new(@"^(?:network_|buffer_write|buffer_poke|buffer_save|http_|url_|file_text_write|file_bin|ini_write|steam_|psn_|xboxone_|xboxlive_|switch_|gamespark|firebase|achievement_|analytics|gxc_|epic_|eos_|ds_map_secure_save|ds_map_write|ds_list_write|ds_grid_write|ds_queue_write|ds_stack_write|game_save|json_encode|json_stringify|zip_|cloud_|push_|iap_)", RegexOptions.Compiled);
    /// <summary>Kaynak, dosya, katman ya da değişken adı alan yerleşik işlevler. Gerisi (draw_sprite, instance_destroy ...) metin almaz.</summary>
    static readonly Regex AdAlan = new(@"^(?:asset_|file_|directory_|filename_|ini_|environment_|parameter_|buffer_(?:load|async|string|md5|sha1|crc)|layer_|shader_get_|tag_|variable_|struct_|external_|texturegroup_|audio_(?:create_stream|group_|get_name|play_sound_ext|bus)|sprite_(?:add|save|replace)|background_(?:add|replace|save)|font_|base64_|md5_|sha1_|surface_save|screen_save|load_|save_|game_(?:load|change)|animcurve_|sequence_|extension_|script_|date_|os_|gamepad_(?:get_mapping|test_mapping)|skeleton_|fx_|time_source|handle_parse|ref_create|static_|array_equals|ds_map_read|ds_list_read|ds_grid_read|event_perform)", RegexOptions.Compiled);
    static readonly HashSet<string> DosyaOkuyan = Kume("file_text_read_string file_text_readln ini_read_string ini_key_read buffer_read buffer_peek load_csv json_parse json_decode environment_get_variable ds_map_secure_load ds_map_secure_load_buffer buffer_base64_decode base64_decode");
    static readonly Regex ResimCizen = new(@"^draw_sprite(?:$|_ext$|_part|_stretched|_general|_pos|_tiled)", RegexOptions.Compiled);

    void Hepsi(Deger[] deg, Kullanim kk, bool sert = false) { foreach (var d in deg) { var t = Derin(d); Damgala(t, kk); if (sert && t != null) foreach (var x in t) _d[x].Sert = true; if (sert && d.Tip is string tip) _kayitTurleri.Add(tip); } }

    Deger Cagri(FunctionCallNode n, Kapsam k)
    {
        var ad = Sade(n.Function.Name.Content); var deg = n.Arguments.Select(a => Ifade(a, k)).ToArray(); int c = deg.Length; _neden = ad + "() (" + k.Yerel + ")"; Deger D(int i) => i < c ? deg[i] : Hic; UndertaleInstruction komut = n.Function is UndertaleFunction uf && _cagri.TryGetValue(uf, out var km) ? km : null;
        if (_islevler.Contains(ad) && !Cizen.ContainsKey(ad))                     // oyunun kendi işlevi
        {
            KonusanBul(deg); ArgKoy(ad, deg, 0); for (int i = 0; i < c; i++) Ipucu(deg[i], ad, $"A:{ad}:{i}"); TurYaz("?T:" + ad, k.Tur); return Dugumden(No("R:" + ad), ad, "?R:" + ad);
        }
        if (Cizen.TryGetValue(ad, out var ci) && ci < c)
        {
            var no = deg[ci].No; Damgala(no, Kullanim.Gorunur); foreach (var s in Sabitleri(deg[ci])) s.Hedef ??= ad; if (Gms1 && ad.StartsWith("draw_text")) Kisitla(no, KisitTur.Satir, "#"); if (komut != null && no != null) Cizimler.Add(new Cizim { Kod = k.Kod, Komut = komut, Islev = ad, Arg = ci, Sayi = c, No = no });
            if (ad.StartsWith("get_string")) Damgala(D(1).No, Kullanim.Gorunur); return Hic;
        }
        if (Olcen.ContainsKey(ad) && c > 0) { if (komut != null && deg[0].No != null) Cizimler.Add(new Cizim { Kod = k.Kod, Komut = komut, Islev = ad, Arg = 0, Sayi = c, No = deg[0].No }); return Hic; }
        if (Array.IndexOf(YaziTipiKur, ad) >= 0) { if (komut != null) YaziTipiKuran.Add(new Cizim { Kod = k.Kod, Komut = komut, Islev = ad, Sayi = c, No = D(1).No, S0 = D(0).Sayi, S1 = D(1).Sayi }); Hepsi(deg, Kullanim.Anahtar, true); return Hic; }
        if (ResimCizen.IsMatch(ad)) { Damgala(D(1).No, Kullanim.Gorunur); return Hic; }       // resim numarasına ulaşan metin: harfleri tek tek resimle çiziliyor
        if (ad is "show_debug_message" or "show_debug_message_ext" or "show_error") foreach (var x in deg) foreach (var s in Sabitleri(x)) s.Hedef ??= ad;      // oyuncu görmez, çevrilmez
        if (Zararsiz.Contains(ad)) return Hic;
        if (Saydam.Contains(ad))
        {
            if (ad == "string" && c == 1) return deg[0].Dizi != null ? Hic : deg[0]; if (ad is "string_upper" or "string_lower") { var bn = Akit(deg[0].No); if (bn != null && ad == "string_upper") _buyuten.Add(bn[0]); return new Deger { No = bn, Kaynak = deg[0].Kaynak, Ad = deg[0].Ad }; } var ic = ad.Contains("_ext") || ad.StartsWith("string_join") ? deg.Select(Derin).ToArray() : deg.Select(x => x.No).ToArray();
            return new Deger { No = Akit(ic), Kaynak = SabitBirlestir(deg), Ad = D(0).Ad, Tip = ad == "choose" ? TipBirlestir(deg.Select(x => x.Tip as string)) : null, Kap = ad == "choose" ? deg.Where(x => x.Kap != null).SelectMany(x => x.Kap).ToArray() is { Length: > 0 } ck ? ck : null : null };
        }
        switch (ad)
        {
            case "string_hash_to_newline": Kisitla(D(0).No, KisitTur.Satir, "#"); return new Deger { No = Akit(D(0).No), Kaynak = D(0).Kaynak, Ad = D(0).Ad };
            case "string_char_at": case "string_ord_at": case "string_byte_at": case "ord": return Harf(D(0));
            case "string_copy": return D(2).Sayi is > 0 and <= 4 ? Harf(D(0)) : new Deger { No = Akit(D(0).No), Kaynak = D(0).Kaynak, Ad = D(0).Ad };
            case "string_pos": case "string_pos_ext": case "string_last_pos": case "string_last_pos_ext": case "string_count": Karsilastir(D(1), D(0), false); return Hic;
            case "string_starts_with": case "string_ends_with": Karsilastir(D(0), D(1), false); return Hic;
            case "string_replace": case "string_replace_all": if (D(1).Sabit != null) Kisitla(D(0).No, KisitTur.Koru, D(1).Sabit); Damgala(D(1).No, Kullanim.Anahtar); return new Deger { No = Akit(D(0).No, D(2).No), Kaynak = SabitBirlestir(D(0), D(2)), Ad = D(0).Ad };
            case "string_split": case "string_split_ext": { if (D(1).Sabit != null) Kisitla(D(0).No, KisitTur.Bol, D(1).Sabit); Damgala(Derin(D(1)), Kullanim.Anahtar); int s = Yeni(); if (D(0).No != null) { _ogeYazilan.Add(Oge(s, "1w")); Bagla(D(0).No, Oge(s, "1w")); } return Dugumden(s, D(0).Ad, null); }
            // ---- diziler
            case "array_push": case "array_insert": for (int i = ad == "array_push" ? 1 : 2; i < c; i++) { OgeKoy(D(0), null, deg[i]); Ipucu(deg[i], D(0).Ad, "D:" + D(0).Ad); } return Hic;
            case "array_set": case "array_set_post": case "array_set_pre": OgeKoy(D(0), D(1), D(2)); return Hic; case "array_get": return OgeOku(D(0), D(1)); case "array_create": { int s = Yeni(); var d = Dugumden(s, null, null); if (c > 1) OgeKoy(d, null, D(1)); return d; }
            case "array_copy": KapKopyala(D(2), D(0)); return Hic; case "array_pop": case "array_shift": case "array_first": case "array_last": case "array_find_index": return OgeOku(D(0), null); case "array_concat": case "array_reverse": case "array_shuffle": case "array_unique": case "array_filter": case "array_map": { int s = Yeni(); foreach (var x in deg) Koy(x, s, null); return Dugumden(s, D(0).Ad, null); }
            case "array_contains": case "array_get_index": KumeAra(D(1), OgeOku(D(0), null).No); return Hic; case "array_foreach": case "array_sort": case "array_any": case "array_all": case "array_reduce": if (D(1).Islev is string cb) { var o = OgeOku(D(0), null); Koy(o, No($"A:{cb}:0"), null); TurYaz($"?A:{cb}:0", o.Tip); Koy(o, No($"A:{cb}:1"), null); } return Hic;
            // ---- ds_*
            case "ds_list_add": case "ds_queue_enqueue": case "ds_stack_push": for (int i = 1; i < c; i++) { OgeKoy(D(0), null, deg[i]); Ipucu(deg[i], D(0).Ad, "D:" + D(0).Ad); } return Hic; case "ds_list_insert": case "ds_list_set": case "ds_list_replace": case "ds_list_set_post": case "ds_list_set_pre": OgeKoy(D(0), D(1), D(2)); Ipucu(D(2), D(0).Ad, "D:" + D(0).Ad); return Hic; case "ds_priority_add": OgeKoy(D(0), null, D(1)); return Hic;
            case "ds_list_find_value": return OgeOku(D(0), D(1)); case "ds_list_find_index": KumeAra(D(1), OgeOku(D(0), null).No); return Hic; case "ds_queue_dequeue": case "ds_queue_head": case "ds_queue_tail": case "ds_stack_pop": case "ds_stack_top": case "ds_priority_find_min": case "ds_priority_find_max": case "ds_priority_delete_min": case "ds_priority_delete_max": return OgeOku(D(0), null);
            case "ds_list_copy": case "ds_map_copy": case "ds_grid_copy": case "ds_queue_copy": case "ds_stack_copy": case "ds_priority_copy": KapKopyala(D(1), D(0)); return Hic;
            case "ds_map_add": case "ds_map_set": case "ds_map_replace": case "ds_map_set_post": case "ds_map_set_pre": case "ds_map_add_list": case "ds_map_add_map": case "ds_map_replace_list": case "ds_map_replace_map":
                Anahtarla(D(0), D(1), true); OgeKoy(D(0), D(1), D(2)); Ipucu(D(2), D(1).Sabit is { Length: < 40 } ks ? ks : D(0).Ad, "D:" + D(0).Ad + (D(1).Sabit is { Length: < 24 } kx ? "?" + kx : "")); return Hic;
            case "ds_map_find_value": Anahtarla(D(0), D(1), false); return OgeOku(D(0), D(1)); case "ds_map_exists": case "ds_map_delete": Anahtarla(D(0), D(1), false); return Hic; case "ds_map_find_first": case "ds_map_find_next": case "ds_map_find_previous": case "ds_map_find_last": return new Deger { No = AnahtarDugum(D(0)), Ad = "key" }; case "ds_map_keys_to_array": return AnahtarDizisi(D(0)); case "ds_map_values_to_array": { int s = Yeni(); var d = Dugumden(s, D(0).Ad, null); OgeKoy(d, null, OgeOku(D(0), null)); return d; }
            case "ds_grid_set": case "ds_grid_add": case "ds_grid_set_post": case "ds_grid_set_pre": OgeKoy(D(0), null, D(3), Izgara(D(1), D(2)) ?? "w"); Ipucu(D(3), D(0).Ad, "D:" + D(0).Ad + Izgara(D(1), D(2))); return Hic; case "ds_grid_set_region": OgeKoy(D(0), null, D(5)); return Hic;
            case "ds_grid_get": return OgeOku(D(0), null, Izgara(D(1), D(2))); case "ds_grid_value_exists": case "ds_grid_value_x": case "ds_grid_value_y": KumeAra(D(5), OgeOku(D(0), null).No); return Hic;
            // ---- adla değişken erişimi
            case "variable_global_get": Damgala(D(0).No, Kullanim.Anahtar); return D(0).Sabit is { } gs ? Dugumden(No("G:" + gs), gs, "?G:" + gs) : new Deger { Tip = Bilinmez }; case "variable_global_set": Damgala(D(0).No, Kullanim.Anahtar); if (D(0).Sabit is { } gy) { Koy(D(1), No("G:" + gy), gy); TurYaz("?G:" + gy, D(1).Tip); Ipucu(D(1), gy, "G:" + gy); } return Hic;
            case "variable_instance_get": case "variable_struct_get": case "struct_get": case "struct_get_from_hash": Damgala(D(1).No, Kullanim.Anahtar); if (D(1).Sabit is { } sg) return Dugumden(Erisim(D(0).Tip as string, sg, false), sg, DegTur(D(0).Tip as string ?? Bilinmez, sg)); return OgeOku(D(0), null);
            case "variable_instance_set": case "variable_struct_set": case "struct_set": case "struct_set_from_hash": Damgala(D(1).No, Kullanim.Anahtar); if (D(1).Sabit is { } ss) { Koy(D(2), Erisim(D(0).Tip as string, ss, true), ss); Ipucu(D(2), ss, "V:?:" + ss); } else OgeKoy(D(0), null, D(2)); return Hic;
            // ---- işlev çağırma ve nesne kurma
            case "script_execute": case "script_execute_ext": case "method_call": { var f = D(0).Islev as string ?? (D(0).Sayi is { } sn and >= 0 && sn < _v.Scripts.Count && _v.Scripts[sn]?.Name != null ? Sade(_v.Scripts[sn].Name.Content) : null); if (f == null) return new Deger { Tip = Bilinmez }; if (ad == "script_execute") ArgKoy(f, deg, 1); else Koy(OgeOku(D(1), null), No($"A:{f}:*"), null); TurYaz("?T:" + f, k.Tur); for (int i = 1; i < c; i++) Ipucu(deg[i], f, $"A:{f}:{i - 1}"); return Dugumden(No("R:" + f), f, "?R:" + f); }
            case "method": if (D(1).Islev is string mf) TurYaz("?T:" + mf, D(0).Tip ?? Bilinmez); return D(1);
            case "instance_create_layer": case "instance_create_depth": case "instance_create": { int oi = ad == "instance_create" ? 2 : 3; if (ad == "instance_create_layer") Damgala(D(2).No, Kullanim.Anahtar); var tip = D(oi).Tip as string ?? Bilinmez; if (D(oi + 1).Tip is string yt && yt.StartsWith("S:{")) foreach (var alan in yt[3..^1].Split(',')) if (alan.Length > 0) Kopya(Erisim(yt, alan, false), Erisim(tip, alan, true)); return new Deger { Tip = tip }; }
            case "instance_find": case "instance_nearest": case "instance_furthest": case "instance_place": case "instance_position": case "collision_point": case "collision_rectangle": case "collision_circle": case "collision_line": case "collision_ellipse": case "instance_copy": case "instance_id_get": return new Deger { Tip = ad == "instance_copy" ? k.Tur : deg.Select(x => x.Tip as string).FirstOrDefault(x => x != null) ?? Bilinmez };
            case "variable_clone": case "ds_list_create": case "ds_map_create": case "ds_grid_create": case "ds_queue_create": case "ds_stack_create": case "ds_priority_create": return c > 0 && ad == "variable_clone" ? D(0) : Hic;
        }
        if (DosyaOkuyan.Contains(ad)) { if (ad is "json_parse" or "json_decode") _jsonVar = true; else Hepsi(deg.Take(ad == "ini_read_string" ? 2 : c).ToArray(), Kullanim.Anahtar); var r = new Deger { No = new[] { _dosya }, Kap = new[] { (_dosya, 0) }, Tip = Bilinmez, Ad = D(1).Sabit }; return ad == "ini_read_string" ? new Deger { No = Birlestir(D(2).No, r.No), Kaynak = D(2).Kaynak, Ad = r.Ad } : r; }
        bool eklenti = _eklenti.Contains(ad); if (eklenti && Regex.IsMatch(ad, @"^(?:draw|show|display)_.*(?:text|string|message)|_draw_text|^text_draw", RegexOptions.IgnoreCase)) { foreach (var x in deg) Damgala(x.No, Kullanim.Gorunur); return Hic; }
        bool dis = eklenti || Dis.IsMatch(ad); if (dis || AdAlan.IsMatch(ad) || !_yerlesik.Functions.ContainsKey(ad)) Hepsi(deg, Kullanim.Anahtar, dis); return eklenti ? new Deger { Tip = Bilinmez } : Hic;
    }
    static string Izgara(Deger x, Deger y) => x.Sayi is { } a ? "?x" + a : y.Sayi is { } b ? "?y" + b : null;
    /// <summary>Metnin tek harfi (ya da birkaç harflik parçası): bununla yapılan işlem metnin bütününü bağlamaz, yalnız "bu harf özel" bilgisini taşır.</summary>
    Deger Harf(Deger s) { if (s.No == null) return Hic; if (s.Harfler != null) return s; int h = Yeni(); _d[h].Harf = true; Bagla(s.No, h); return new Deger { No = new[] { h }, Harfler = new(), Ad = s.Ad }; }
    void KapKopyala(Deger kaynak, Deger hedef) { if (kaynak.Kap == null || hedef.Kap == null) return; foreach (var (a, s) in kaynak.Kap) foreach (var (b, t) in hedef.Kap) if (a != b) _kopya.Add((a, b, s - t, false)); }
    int[] AnahtarDugum(Deger harita) => harita.Kap?.Where(x => x.s < EnDerin).Select(x => Oge(x.t, x.s + 1 + "k")).ToArray();
    Deger AnahtarDizisi(Deger harita) { var a = AnahtarDugum(harita); if (a == null) return Hic; int s = Yeni(); int o = Oge(s, "1w"); _ogeYazilan.Add(o); Bagla(a, o); return Dugumden(s, "key", null); }
    void KumeAra(Deger aranan, int[] kume) { if (aranan.No == null) return; if (kume == null) { Damgala(aranan.No, Kullanim.Anahtar); return; } foreach (var b in kume) _aramalar.Add((aranan.No, b, _donus, _yontemNo, _neden)); }
    /// <summary>ds_map anahtarı. Sabit anahtar yalnız kendini bağlar; metnin kendisi anahtar olarak aranıyorsa sözlük mantığı (varsa karşılığı, yoksa kendisi) çözülür.</summary>
    void Anahtarla(Deger harita, Deger anahtar, bool koy)
    {
        if (anahtar.No == null) return; var kk = AnahtarDugum(harita); if (kk == null || anahtar.Sabit != null) Damgala(anahtar.No, Kullanim.Anahtar); if (kk == null) return;
        foreach (var x in kk) if (koy) { _ogeYazilan.Add(x); Bagla(anahtar.No, x); _konan.Add((x, _yontemNo)); } else if (anahtar.Sabit == null) _aramalar.Add((anahtar.No, x, _donus, _yontemNo, _neden));
    }

    // ================= sorgular =================
    HashSet<int> _yol;
    /// <summary>Bu düğümlerden geçen sözlük metinleri ekrana giderken çevrilebilir mi (İngilizce kalması gereken bir metin buraya ulaşıyor ve buradan yalnız ekrana gidiyor).</summary>
    public bool CizerkenCevrilir(int[] no) { _yol ??= EkranYolu(); return no != null && no.Any(_yol.Contains); }
    /// <summary>Dosyadan okunan metinlerin kullanımı ve kısıtları (özel harfler, ayırıcılar).</summary>
    public (Kullanim, IReadOnlyCollection<Kisit>) DosyaMetni() => (_d[_dosya].Sonuc, KisitlarNo(_dosya));
    public override AlanBilgi Alan(string tip, string alan) => _ad.TryGetValue($"V:{tip}:{alan}", out var n) ? new AlanBilgi { Kullanim = _d[n].Sonuc, Kisitlar = KisitlarNo(n) } : null;
    public override Kullanim? Parametre(string tip, string yontem) => _ad.TryGetValue($"A:{yontem}:0", out var n) ? _d[n].Sonuc : null;
    public override string Neden(string tip, string alan) => _ad.TryGetValue($"V:{tip}:{alan}", out var n) ? _d[n].Neden : null;
    public int DugumSayisi => _d.Count;
    readonly HashSet<int> _buyuten = new();
    /// <summary>string_upper'dan geçmeden ekrana ulaşan düğümler.</summary>
    HashSet<int> DuzGorunen() { GelenKur(); var g = new HashSet<int>(); var q = new Queue<int>(); for (int i = 0; i < _d.Count; i++) if (_d[i].Damga.HasFlag(Kullanim.Gorunur) && !_buyuten.Contains(i) && g.Add(i)) q.Enqueue(i); while (q.Count > 0) if (_gelen[q.Dequeue()] is { } l) foreach (var x in l) if (!_buyuten.Contains(x) && g.Add(x)) q.Enqueue(x); return g; }
    HashSet<int> _cizimeGiden; List<int>[] _gelen;
    void GelenKur() { if (_gelen != null) return; _gelen = new List<int>[_d.Count]; for (int i = 0; i < _d.Count; i++) if (_d[i].Hedef != null) foreach (var h in _d[i].Hedef) (_gelen[h] ??= new()).Add(i); }
    /// <summary>Metin, sarmalanabilecek bir çizim çağrısına ulaşıyor mu.</summary>
    public bool CizimeUlasir(Sabit s) { if (_cizimeGiden == null) { GelenKur(); _cizimeGiden = new(Cizimler.SelectMany(c => c.No)); var q = new Queue<int>(_cizimeGiden); while (q.Count > 0) if (_gelen[q.Dequeue()] is { } l) foreach (var x in l) if (_cizimeGiden.Add(x)) q.Enqueue(x); } return s.No >= 0 && _cizimeGiden.Contains(s.No); }
    /// <summary>Bu düğümlere akan metin sabitleri.</summary>
    public List<Sabit> KaynakSabitler(int[] no)
    {
        if (no == null) return new(); GelenKur(); var bul = Sabitler.Where(s => s.No >= 0).ToDictionary(s => s.No); var g = new HashSet<int>(no); var q = new Queue<int>(no); var r = new List<Sabit>(); while (q.Count > 0) { int x = q.Dequeue(); if (bul.TryGetValue(x, out var s)) r.Add(s); if (_gelen[x] is { } l) foreach (var y in l) if (g.Add(y)) q.Enqueue(y); } return r.OrderBy(s => s.No).ToList();
    }
    /// <summary>Metinden ilk damgaya giden yol (geliştirme için). "~": kesin olmayan bağlantı.</summary>
    public string SabitYolu(Sabit s, Kullanim aranan)
    {
        if (s.No < 0) return "(kod çözülemedi)"; var adlar = _ad.ToDictionary(x => x.Value, x => x.Key); var ogeAd = _oge.ToDictionary(x => x.Value, x => (adlar.GetValueOrDefault(x.Key.Item1) ?? "·") + "[" + x.Key.Item2 + "]"); var once = new Dictionary<int, int> { [s.No] = -1 }; var q = new Queue<int>(); q.Enqueue(s.No); int son = -1;
        while (q.Count > 0) { int x = q.Dequeue(); if (_d[x].Damga.HasFlag(aranan)) { son = x; break; } if (_d[x].Hedef != null) foreach (var h in _d[x].Hedef) if (!(aranan == Kullanim.Anahtar && _d[h].Harf) && once.TryAdd(h, x)) q.Enqueue(h); }
        if (son < 0) return "yol yok"; var y = new List<string>(); for (int x = son; x >= 0; x = once[x]) y.Add((once[x] >= 0 && _d[once[x]].Zayif?.Contains(x) == true ? "~" : "") + (adlar.GetValueOrDefault(x) ?? ogeAd.GetValueOrDefault(x) ?? "·")); y.Reverse(); return string.Join(" > ", y) + "  [" + _d[son].Neden + "]";
    }
}
