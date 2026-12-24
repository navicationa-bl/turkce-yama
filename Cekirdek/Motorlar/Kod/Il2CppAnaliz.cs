using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Iced.Intel;
using LibCpp2IL;
using LibCpp2IL.BinaryStructures;
using LibCpp2IL.Metadata;

namespace TurkceYama.Motorlar.Kod;

/// <summary>
/// IL2CPP oyunlarda C# kodu makine koduna (x64) çevrilmiştir. Bu okuyucu komutları sırayla izler, yazmaçlarda hangi türden nesnenin ve hangi
/// alanın bulunduğunu takip eder ve <see cref="MetinAkisi"/> çizgesini kurar: alan okuma/yazma, yöntem çağrıları, sanal çağrılar, kod içi metinler.
/// Kod DEĞİŞTİRİLMEZ; yalnız hangi yazının ekrana gittiği, hangisinin anahtar olduğu öğrenilir.
/// </summary>
public sealed class Il2CppAnaliz : MetinAkisi
{
    // ---------------- türler ----------------
    sealed class Tip
    {
        public Il2CppTypeEnum T; public TipTanimi Tan; public Tip[] Arg = Array.Empty<Tip>(); public Tip Eleman; public int GenNo = -1; public bool? Tasir;
        public bool DegerTuru => Tan != null && Tan.Td.IsValueType && !Tan.Td.IsEnumType; public bool Dizi => T is Il2CppTypeEnum.IL2CPP_TYPE_SZARRAY; public bool Metin => T == Il2CppTypeEnum.IL2CPP_TYPE_STRING;
    }
    sealed class AlanTanimi { public string Ad; public int Yer; public Il2CppType Ham; public bool Statik; public TipTanimi Sahip; }
    sealed class TipTanimi
    {
        public Il2CppTypeDefinition Td; public int No; public string Ad, Uzay, Kisa; public bool Oyun; public AlanTanimi[] Alanlar; public TipTanimi Ust; public Tip UstTip; public bool UstBakildi; public int Boyut = -1; public Il2CppMethodDefinition[] Yontemler; public bool? Temsilci;
    }
    /// <summary>Yazmaç ya da yığın gözündeki değer. K: o nesne/değer, k sınıf göstergesi, s durağan alanlar, a adres, m yöntem bilgisi, v sanal çağrı hedefi, y yığın adresi, g genel adres, n sayı.</summary>
    sealed class Yz { public Deger D = Hic; public Tip T; public char K = 'o'; public long N; public object M; public Yz Ic; public bool Canli; public long Par = -1; }
    static readonly Yz Bilinmez = new();
    sealed class Durum { public Yz[] R = new Yz[16]; public Dictionary<int, Yz> Y = new(); public Durum Kopya() => new() { R = (Yz[])R.Clone(), Y = new(Y) }; }
    sealed record Cagrilan(Il2CppMethodDefinition Y, Tip[] SinifArg, Tip[] YontemArg);

    readonly Il2CppBinary _b; readonly Il2CppMetadata _m; readonly byte[] _ham; readonly Dictionary<Il2CppTypeDefinition, TipTanimi> _tan = new(); readonly Dictionary<Il2CppType, Tip> _tipler = new();
    readonly Dictionary<string, TipTanimi> _adla = new(StringComparer.Ordinal); readonly Dictionary<string, List<TipTanimi>> _kisaAd = new(StringComparer.Ordinal); readonly Dictionary<Il2CppMethodDefinition, int> _yNo = new();
    readonly HashSet<string> _okunan = new(StringComparer.Ordinal); readonly Dictionary<ulong, Yz> _genel = new(); ulong[] _baslar; int _sanalBas = 0x138; const int StatikYer = 0xB8;
    public int Yontemler, CozulenAlan, CozulmeyenAlan, CozulenCagri, CozulmeyenCagri;

    /// <summary>Koddaki metin sabiti (global-metadata.dat dizgi tablosunun bir satırı; aynı metin oyunun her yerinde aynı satırdır).</summary>
    public sealed class Sabit { /** kodda kaç kez yükleniyor */ public int Sayi; public int No; public string Metin; public Kullanim Kullanim; public IReadOnlyCollection<Kisit> Kisitlar; /** başka (çözümlenmeyen) kod da kullanıyor */ public bool Baska; public List<string> Yerler = new(); public List<Birlesik> Parcasi; internal int Dugum; }
    /// <summary>String.Concat ile kurulan cümle; parçaların sırası değiştirilemez.</summary>
    public sealed class Birlesik { public string Yer; public List<(Sabit sabit, string ad)> Parcalar = new(); }
    public readonly SortedDictionary<int, Sabit> Sabitler = new(); public readonly List<Birlesik> Birlesikler = new();

    /// <summary>LibCpp2IL oyunun dosyalarını önceden yüklemiş olmalı (alan şablonu üreteci yükler). Desteklenmeyen işlemci/biçimde null.</summary>
    public static Il2CppAnaliz Oku(Action<string> gunluk, CancellationToken iptal)
    {
        if (LibCpp2IlMain.Binary is not { } b || LibCpp2IlMain.TheMetadata is not { } m || b.is32Bit || b.InstructionSetId.ToString() is not ("X86_64" or "x86_64" or "InstructionSetId { Name = X86_64 }") && !b.InstructionSetId.ToString().Contains("64")) return null;
        if (b.InstructionSetId.ToString().Contains("ARM", StringComparison.OrdinalIgnoreCase)) return null;
        var a = new Il2CppAnaliz(b, m); a.Calis(iptal); gunluk?.Invoke($"IL2CPP {m.MetadataVersion}: {a.Yontemler:N0} yöntem okundu; alan %{100L * a.CozulenAlan / Math.Max(1, a.CozulenAlan + a.CozulmeyenAlan)}, çağrı %{100L * a.CozulenCagri / Math.Max(1, a.CozulenCagri + a.CozulmeyenCagri)} çözüldü, {a.Sabitler.Count:N0} metin sabiti"); return a;
    }
    Il2CppAnaliz(Il2CppBinary b, Il2CppMetadata m)
    {
        _b = b; _m = m; _ham = b.GetRawBinaryContent(); for (int i = 0; i < m.methodDefs.Length; i++) _yNo[m.methodDefs[i]] = i;
        for (int i = 0; i < m.typeDefs.Length; i++) _tan[m.typeDefs[i]] = new TipTanimi { Td = m.typeDefs[i], No = i };
        foreach (var t in _tan.Values)
        {
            var d = t.Td; t.Kisa = d.Name; var dis = d; while (dis.DeclaringType != null) dis = dis.DeclaringType; t.Uzay = dis.Namespace ?? ""; t.Ad = TamAd(d); t.Oyun = d.DeclaringAssembly?.Name is string dll && !KodAnaliz.SistemMi(dll); _adla.TryAdd(t.Ad, t); if (!_kisaAd.TryGetValue(t.Kisa, out var l)) _kisaAd[t.Kisa] = l = new(); l.Add(t);
        }
    }
    static string TamAd(Il2CppTypeDefinition d) => d.DeclaringType != null ? TamAd(d.DeclaringType) + "/" + d.Name : string.IsNullOrEmpty(d.Namespace) ? d.Name : d.Namespace + "." + d.Name;

    Tip TipYap(Il2CppType t)
    {
        if (t == null) return null; if (_tipler.TryGetValue(t, out var v)) return v; v = new Tip { T = t.Type }; _tipler[t] = v;
        try
        {
            switch (t.Type)
            {
                case Il2CppTypeEnum.IL2CPP_TYPE_CLASS: case Il2CppTypeEnum.IL2CPP_TYPE_VALUETYPE: v.Tan = _tan.GetValueOrDefault(t.AsClass()); break;
                case Il2CppTypeEnum.IL2CPP_TYPE_SZARRAY: case Il2CppTypeEnum.IL2CPP_TYPE_PTR: v.Eleman = TipYap(t.GetEncapsulatedType()); break;
                case Il2CppTypeEnum.IL2CPP_TYPE_ARRAY: v.Eleman = TipYap(t.GetArrayElementType()); break;
                case Il2CppTypeEnum.IL2CPP_TYPE_VAR: v.GenNo = t.GetGenericParameterDef().genericParameterIndexInOwner; break;
                case Il2CppTypeEnum.IL2CPP_TYPE_MVAR: v.GenNo = 1000 + t.GetGenericParameterDef().genericParameterIndexInOwner; break;
                case Il2CppTypeEnum.IL2CPP_TYPE_GENERICINST: { var g = t.GetGenericClass(); v.Tan = _tan.GetValueOrDefault(g.TypeDefinition); var ci = g.Context.ClassInst; if (ci != null) v.Arg = ci.Types.Select(TipYap).ToArray(); break; }
                case Il2CppTypeEnum.IL2CPP_TYPE_STRING: v.Tan = _adla.GetValueOrDefault("System.String"); break;
                case Il2CppTypeEnum.IL2CPP_TYPE_OBJECT: v.Tan = _adla.GetValueOrDefault("System.Object"); break;
            }
        }
        catch (Exception e) when (e is not OperationCanceledException) { }
        return v;
    }
    /// <summary>T, K gibi tür parametrelerini gerçek türleriyle değiştirir.</summary>
    static Tip Yerlestir(Tip t, Tip[] sinif, Tip[] yontem)
    {
        if (t == null) return null; if (t.GenNo >= 1000) return yontem != null && t.GenNo - 1000 < yontem.Length ? yontem[t.GenNo - 1000] : t; if (t.GenNo >= 0) return sinif != null && t.GenNo < sinif.Length ? sinif[t.GenNo] : t;
        if (t.Eleman != null) { var e = Yerlestir(t.Eleman, sinif, yontem); return e == t.Eleman ? t : new Tip { T = t.T, Eleman = e }; } if (t.Arg.Length > 0) { var a = t.Arg.Select(x => Yerlestir(x, sinif, yontem)).ToArray(); return a.SequenceEqual(t.Arg) ? t : new Tip { T = t.T, Tan = t.Tan, Arg = a }; } return t;
    }
    static bool MetinTasir(Tip t)
    {
        if (t == null) return false; if (t.Tasir is bool b) return b; if (t.T is Il2CppTypeEnum.IL2CPP_TYPE_STRING or Il2CppTypeEnum.IL2CPP_TYPE_OBJECT or Il2CppTypeEnum.IL2CPP_TYPE_CHAR || t.GenNo >= 0) b = true;
        else if (t.Eleman != null) b = MetinTasir(t.Eleman); else if (t.Arg.Length > 0) { t.Tasir = false; b = t.Arg.Any(MetinTasir); } else b = t.Tan?.Ad is "System.Text.StringBuilder" or "System.String" or "System.Object" or "System.IComparable"; t.Tasir = b; return b;
    }
    TipTanimi Ust(TipTanimi t) { if (!t.UstBakildi) { t.UstBakildi = true; if (t.Td.ParentIndex.IsNull) return null; t.UstTip = TipYap(t.Td.RawBaseType); t.Ust = t.UstTip?.Tan; if (t.Ust == t) t.Ust = null; } return t.Ust; }
    bool Temsilci(TipTanimi t) => t.Temsilci ??= Ust(t)?.Ad is "System.MulticastDelegate";
    static int Temel(Il2CppTypeEnum t) => t switch { Il2CppTypeEnum.IL2CPP_TYPE_BOOLEAN or Il2CppTypeEnum.IL2CPP_TYPE_I1 or Il2CppTypeEnum.IL2CPP_TYPE_U1 => 1, Il2CppTypeEnum.IL2CPP_TYPE_CHAR or Il2CppTypeEnum.IL2CPP_TYPE_I2 or Il2CppTypeEnum.IL2CPP_TYPE_U2 => 2, Il2CppTypeEnum.IL2CPP_TYPE_I4 or Il2CppTypeEnum.IL2CPP_TYPE_U4 or Il2CppTypeEnum.IL2CPP_TYPE_R4 => 4, _ => 8 };
    int Boyut(Tip t)
    {
        if (t == null) return 8; if (t.Tan == null || !t.Tan.Td.IsValueType) return Temel(t.T); var d = t.Tan; if (d.Boyut >= 0 && t.Arg.Length == 0) return d.Boyut;
        if (d.Td.IsEnumType) { int e = 4; try { e = Temel(d.Td.EnumUnderlyingType.Type); } catch (Exception) { } return d.Boyut = e; } int b = 0; try { b = (int)d.Td.RawSizes.instance_size - 16; } catch (Exception) { }
        if (b <= 0) { d.Boyut = 8; b = 0; int hiza = 1; foreach (var a in Alanlar(d)) if (!a.Statik) { int s = Boyut(Yerlestir(TipYap(a.Ham), t.Arg, null)), h = Math.Min(8, Math.Max(1, s)); if (h is not (1 or 2 or 4 or 8)) h = 8; b = (b + h - 1) / h * h + s; hiza = Math.Max(hiza, h); } b = Math.Max(1, (b + hiza - 1) / hiza * hiza); }
        return t.Arg.Length == 0 ? d.Boyut = b : b;
    }
    AlanTanimi[] Alanlar(TipTanimi t)
    {
        if (t.Alanlar != null) return t.Alanlar; t.Alanlar = Array.Empty<AlanTanimi>(); var fs = t.Td.Fields; if (fs == null || fs.Length == 0) return t.Alanlar; var l = new List<AlanTanimi>(); bool eksik = false;
        for (int i = 0; i < fs.Length; i++)
        {
            var ham = fs[i].RawFieldType; if (ham == null || (ham.Attrs & 0x40) != 0) continue; bool st = (ham.Attrs & 0x10) != 0; int yer = _b.GetFieldOffsetFromIndex(t.Td.TypeIndex, i, fs[i].FieldIndex, t.Td.IsValueType, st);
            l.Add(new AlanTanimi { Ad = fs[i].Name, Ham = ham, Statik = st, Yer = yer, Sahip = t }); if (!st && yer <= 0 && !(t.Td.IsValueType && l.Count(x => !x.Statik) == 1)) eksik = true;
        }
        if (eksik)
        {
            // genel (generic) türlerin yerleşimi dosyada yoktur; alanlar bildirildiği sırayla ve doğal hizasıyla dizilir
            int b = t.Td.IsValueType ? 0 : 16; if (!t.Td.IsValueType && Ust(t) is { } u && u.Ad != "System.Object") foreach (var a in Alanlar(u)) if (!a.Statik) b = Math.Max(b, a.Yer + Boyut(TipYap(a.Ham)));
            foreach (var a in l.Where(x => !x.Statik)) { int s = Boyut(TipYap(a.Ham)), h = s is 1 or 2 or 4 ? s : 8; b = (b + h - 1) / h * h; a.Yer = b; b += s; }
        }
        return t.Alanlar = l.ToArray();
    }
    /// <summary>Türün (ve atalarının) bu uzaklıktaki alanı; değer türü alanın içine düşerse iç uzaklık da döner.</summary>
    (AlanTanimi alan, Tip tip, int ic) AlanBul(Tip t, int yer, bool statik)
    {
        for (var (d, arg) = (t?.Tan, t?.Arg); d != null;)
        {
            AlanTanimi en = null; foreach (var a in Alanlar(d)) if (a.Statik == statik && a.Yer <= yer && a.Yer >= 0 && (en == null || a.Yer > en.Yer)) en = a;
            if (en != null) { var tt = Yerlestir(TipYap(en.Ham), arg, null); int ic = yer - en.Yer; if (ic == 0 || tt is { DegerTuru: true } && ic < Boyut(tt)) return (en, tt, ic); if (!statik && Ust(d) == null || d.Td.IsValueType) return default; }
            if (statik || d.Td.IsValueType) return default; var u = Ust(d); arg = u == null ? null : Yerlestir(d.UstTip, arg, null).Arg; d = u;
        }
        return default;
    }
    Il2CppMethodDefinition[] YontemleriAl(TipTanimi t) => t.Yontemler ??= t.Td.Methods ?? Array.Empty<Il2CppMethodDefinition>();

    // ---------------- adlar ----------------
    int P(int y, int i) => No("P:" + y + "#" + i); int R(int y) => No("R:" + y);
    string Etk(Tip t, string ad) { var d = t?.Tan; if (d == null) return null; return EtiketTuru(d.Uzay, d.Ad) || d.Oyun && YontemleriAl(d).Any(y => KendiEtiketi(d.Kisa, y.Name)) ? ad : null; }
    Yz Deg(Tip t, int[] no, string ad = null, string etiket = null) => new() { T = t, D = no == null && etiket == null && ad == null ? Hic : new Deger { No = no, Ad = ad, Etiket = etiket } };
    static string FAd(AlanTanimi a) => "F:" + a.Sahip.Ad + "::" + a.Ad;
    int FNo(AlanTanimi a) => a.Statik ? NoDuragan(FAd(a)) : No(FAd(a));
    Yz AlanDegeri(AlanTanimi a, Tip tt) => Deg(tt, MetinTasir(tt) ? new[] { FNo(a) } : null, a.Ad, Etk(tt, FAd(a)));

    // ---------------- yürütme ----------------
    void Calis(CancellationToken iptal)
    {
        var bas = new HashSet<ulong>(LibCpp2IlMain.MethodsByPtr.Keys); bas.UnionWith(_b.ConcreteGenericImplementationsByAddress.Keys); bas.Remove(0); _baslar = bas.OrderBy(x => x).ToArray(); OverrideBagla(); SanalBasiBul();
        var oyunBas = new HashSet<ulong>();
        foreach (var (adr, l) in LibCpp2IlMain.MethodsByPtr)
        {
            iptal.ThrowIfCancellationRequested(); if (adr == 0) continue; int n = 0; foreach (var y in l) { var t = _tan.GetValueOrDefault(y.DeclaringType); if (t is not { Oyun: true } || y.Name is "Equals" or "GetHashCode" or "CompareTo") continue; oyunBas.Add(adr); if (++n > 40) break; Yontem(adr, y, t, null, null); }
        }
        // genel türlerin/yöntemlerin somut sürümleri (UIList<T>.Show gibi): paylaşılan gövde bir kez okunur
        foreach (var (adr, l) in _b.ConcreteGenericImplementationsByAddress) { if (adr == 0 || oyunBas.Contains(adr)) continue; var r = l.FirstOrDefault(x => _tan.GetValueOrDefault(x.BaseMethod.DeclaringType) is { Oyun: true }); if (r == null) continue; oyunBas.Add(adr); var c = Coz(r); Yontem(adr, c.Y, _tan[c.Y.DeclaringType], c.SinifArg, c.YontemArg); }
        BaskaKullananlar(oyunBas); KayitCoz(); foreach (var t in _kayitTip.ToList()) KayitTipi((Tip)t, 0); Yay(); foreach (var s in Sabitler.Values) { s.Kullanim = _d[s.Dugum].Sonuc; s.Kisitlar = KisitlarNo(s.Dugum); }
    }
    Cagrilan Coz(Cpp2IlMethodRef r)
    {
        Tip[] Al(LibCpp2IL.Reflection.Il2CppTypeReflectionData[] a) => a?.Select(TipYansi).ToArray(); return new(r.BaseMethod, Al(r.TypeGenericParams), Al(r.MethodGenericParams));
    }
    Tip TipYansi(LibCpp2IL.Reflection.Il2CppTypeReflectionData r)
    {
        if (r == null) return null; if (r.isArray) return new Tip { T = Il2CppTypeEnum.IL2CPP_TYPE_SZARRAY, Eleman = TipYansi(r.arrayType) }; if (r.baseType == null) return new Tip { T = Il2CppTypeEnum.IL2CPP_TYPE_OBJECT, Tan = _adla.GetValueOrDefault("System.Object") };
        var d = _tan.GetValueOrDefault(r.baseType); var t = d?.Ad == "System.String" ? Il2CppTypeEnum.IL2CPP_TYPE_STRING : d?.Ad == "System.Object" ? Il2CppTypeEnum.IL2CPP_TYPE_OBJECT : r.isGenericType ? Il2CppTypeEnum.IL2CPP_TYPE_GENERICINST : r.baseType.IsValueType ? Il2CppTypeEnum.IL2CPP_TYPE_VALUETYPE : Il2CppTypeEnum.IL2CPP_TYPE_CLASS;
        return new Tip { T = t, Tan = d, Arg = r.isGenericType ? r.genericParams.Select(TipYansi).ToArray() : Array.Empty<Tip>() };
    }
    void OverrideBagla()
    {
        // aynı sanal göz: ata yönteminin çağrılması alt sınıfın yöntemine de gidebilir
        foreach (var t in _tan.Values)
        {
            if (!t.Oyun) continue;
            foreach (var y in YontemleriAl(t))
            {
                if ((y.flags & 0x40) == 0) continue; var pt = y.InternalParameterTypes ?? Array.Empty<Il2CppType>(); if (!pt.Any(p => MetinTasir(TipYap(p))) && !MetinTasir(TipYap(y.RawReturnType))) continue; var ustler = new List<TipTanimi>(); for (var u = Ust(t); u != null; u = Ust(u)) ustler.Add(u); foreach (var ar in t.Td.RawInterfaces ?? Array.Empty<Il2CppType>()) if (TipYap(ar)?.Tan is { } ad) ustler.Add(ad);
                foreach (var u in ustler) foreach (var uy in YontemleriAl(u)) if (uy.Name == y.Name && uy.parameterCount == y.parameterCount) { int a = _yNo[y], b = _yNo[uy]; for (int i = 0; i < pt.Length; i++) if (MetinTasir(TipYap(pt[i]))) Bagla(P(b, i), P(a, i)); if (MetinTasir(TipYap(y.RawReturnType))) Bagla(R(a), R(b)); }
            }
        }
    }

    // ---------------- makine kodu ----------------
    Decoder Cozucu(ulong adr, int uzun) { if (!_b.TryMapVirtualAddressToRaw(adr, out var ham) || ham <= 0 || ham >= _ham.Length) return null; return Decoder.Create(64, new ByteArrayCodeReader(_ham, (int)ham, (int)Math.Min(uzun, _ham.Length - ham)), adr); }
    ulong Son(ulong adr) { int i = Array.BinarySearch(_baslar, adr); i = i < 0 ? ~i : i + 1; return i < _baslar.Length ? Math.Min(_baslar[i], adr + 400_000) : adr + 60_000; }

    /// <summary>Sınıf yapısındaki sanal yöntem tablosunun yeri Unity sürümüne göre değişir; en çok tutan yer seçilir.</summary>
    void SanalBasiBul()
    {
        // text.set_text gibi sanal çağrılar "call [rax+yer]" biçimindedir; yöntem bilgisi hemen sonraki gözden, parametre sırasındaki yazmaca yüklenir. Bunu üç yer adayıyla dener
        var aday = new[] { 0x138, 0x130, 0x140, 0x128, 0x148 }; var puan = new int[aday.Length]; int bak = 0;
        foreach (var (adr, l) in LibCpp2IlMain.MethodsByPtr)
        {
            if (adr == 0 || bak > 6000 || !l.Any(y => _tan.GetValueOrDefault(y.DeclaringType) is { Oyun: true })) continue; bak++; var dc = Cozucu(adr, (int)Math.Min(4000, Son(adr) - adr)); if (dc == null) continue; int once = -1; ulong son = adr + (ulong)Math.Min(4000, Son(adr) - adr);
            while (dc.IP < son) { dc.Decode(out var k); if (k.IsInvalid) break; if (k.Mnemonic == Mnemonic.Mov && k.Op0Kind == OpKind.Register && k.Op1Kind == OpKind.Memory && k.MemoryBase != Register.None && k.MemoryBase != Register.RIP && k.MemoryDisplacement64 is >= 0x130 and < 0x2000) once = (int)k.MemoryDisplacement64; else if (k.Mnemonic == Mnemonic.Call && k.Op0Kind == OpKind.Memory && k.MemoryBase != Register.RIP && k.MemoryDisplacement64 is >= 0x120 and < 0x2000) { int y = (int)k.MemoryDisplacement64; if (once == y + 8) for (int i = 0; i < aday.Length; i++) if ((y - aday[i]) % 16 == 0 && y >= aday[i]) puan[i] += aday[i] == 0x138 ? 2 : 1; } }
        }
        int en = Array.IndexOf(puan, puan.Max()); if (puan[en] > 20) _sanalBas = aday[en];
    }

    Il2CppMethodDefinition _su; string _yer; Tip[] _suSinif, _suYontem;
    void Yontem(ulong adr, Il2CppMethodDefinition y, TipTanimi t, Tip[] sinif, Tip[] yontem)
    {
        var son = Son(adr); var dc = Cozucu(adr, (int)(son - adr)); if (dc == null) return; Yontemler++; _su = y; _suSinif = sinif; _suYontem = yontem; _yer = t.Kisa + "." + y.Name; int no = _yNo[y]; var d = new Durum(); Array.Fill(d.R, Bilinmez);
        d.R[4] = new Yz { K = 'y' }; int p = 0; var donus = Yerlestir(TipYap(y.RawReturnType), sinif, yontem); bool gizli = GizliDonus(donus); var donusGoz = gizli ? new Yz { K = 'a', T = donus, Ic = Deg(donus, MetinTasir(donus) ? new[] { R(no) } : null) } : null;
        void Koy(int sira, Yz v) { if (sira < 4) d.R[sira switch { 0 => 1, 1 => 2, 2 => 8, _ => 9 }] = v; else d.Y[8 + 8 * sira] = v; }
        if (gizli) Koy(p++, donusGoz); if (!y.IsStatic) Koy(p++, new Yz { T = SuTip(t, sinif), K = t.Td.IsValueType ? 'a' : 'o' });
        var pt = y.InternalParameterTypes ?? Array.Empty<Il2CppType>(); var pd = y.InternalParameterData; bool ag = y.Name.StartsWith("UserCode_") || y.Name.EndsWith("Rpc") || y.Name.StartsWith("Rpc") || y.Name.StartsWith("Cmd") && t.Uzay != "";
        for (int i = 0; i < pt.Length; i++)
        {
            var tt = Yerlestir(TipYap(pt[i]), sinif, yontem); var pad = pd != null && i < pd.Length ? _m.GetStringFromIndex(pd[i].nameIndex) : null; int[] n = MetinTasir(tt) ? new[] { P(no, i) } : null; if (ag && n != null) { _d[n[0]].Damga |= Kullanim.Anahtar; _d[n[0]].Neden ??= "ağ çağrısı " + y.Name; }
            var v = Deg(tt, n, pad, Etk(tt, "P:" + no + "#" + i)); v.Par = no * 64L + i; if (pt[i].Byref == 1 || tt is { DegerTuru: true } && Boyut(tt) is not (1 or 2 or 4 or 8)) v = new Yz { K = 'a', T = tt, Ic = v }; Koy(p++, v);
        }
        _donus = MetinTasir(donus) ? R(no) : -1; _yontemNo = no; Yurut(dc, adr, son, d, no, donus, gizli ? donusGoz : null);
    }
    Tip SuTip(TipTanimi t, Tip[] sinif) => new() { T = t.Td.IsValueType ? Il2CppTypeEnum.IL2CPP_TYPE_VALUETYPE : Il2CppTypeEnum.IL2CPP_TYPE_CLASS, Tan = t, Arg = sinif ?? Array.Empty<Tip>() };
    bool GizliDonus(Tip t) => t is { DegerTuru: true } && Boyut(t) is not (1 or 2 or 4 or 8);

    static Yz Birles(Yz a, Yz b)
    {
        if (ReferenceEquals(a, b) || b == Bilinmez) return a; if (a == Bilinmez) return b; if (a.K != b.K) return a.K == 'n' ? b : b.K == 'n' ? a : a.D.No != null ? a : b; if (a.K is not 'o') return a;
        if (a.D == b.D) return a.T != null ? a : b; return new Yz { T = a.T ?? b.T, D = new Deger { No = Birlestir(a.D.No, b.D.No), Etiket = a.D.Etiket ?? b.D.Etiket, Ad = a.D.Ad ?? b.D.Ad } };
    }
    static int Rg(Register r) { var f = r.GetFullRegister(); return f is >= Register.RAX and <= Register.R15 ? f - Register.RAX : -1; }

    void Yurut(Decoder dc, ulong bas, ulong son, Durum d, int yNo, Tip donus, Yz donusGoz)
    {
        var bekleyen = new Dictionary<ulong, Durum>(); ulong enUzak = 0; bool kesik = false; var xmm = new Yz[16][];
        void Bekle(ulong h) { if (h <= dc.IP && h >= bas || h < bas || h >= son) return; if (h > enUzak) enUzak = h; if (!bekleyen.TryGetValue(h, out var o)) bekleyen[h] = d.Kopya(); else { for (int i = 0; i < 16; i++) o.R[i] = Birles(o.R[i], d.R[i]); foreach (var (k, v) in d.Y) o.Y[k] = o.Y.TryGetValue(k, out var e) ? Birles(e, v) : v; } }
        while (dc.IP < son)
        {
            ulong ip = dc.IP; if (kesik && ip > enUzak) break; dc.Decode(out var k); if (k.IsInvalid) break;
            if (bekleyen.Remove(ip, out var b)) { if (kesik) d = b; else { for (int i = 0; i < 16; i++) d.R[i] = Birles(d.R[i], b.R[i]); foreach (var (kk, v) in b.Y) d.Y[kk] = d.Y.TryGetValue(kk, out var e) ? Birles(e, v) : v; } }
            kesik = false; Yz Al(Register r) { int i = Rg(r); return i < 0 ? Bilinmez : d.R[i]; } void Koy(Register r, Yz v) { int i = Rg(r); if (i >= 0) d.R[i] = v; }
            switch (k.Mnemonic)
            {
                case Mnemonic.Int3: kesik = true; break;
                case Mnemonic.Nop: case Mnemonic.Cmp: case Mnemonic.Test: case Mnemonic.Ucomiss: case Mnemonic.Comiss: case Mnemonic.Ucomisd: case Mnemonic.Comisd: case Mnemonic.Bt: break;
                case Mnemonic.Push: { var sp = d.R[4]; if (sp.K == 'y') { d.R[4] = new Yz { K = 'y', N = sp.N - 8 }; if (k.Op0Kind == OpKind.Register) d.Y[(int)sp.N - 8] = Al(k.Op0Register); } break; }
                case Mnemonic.Pop: { var sp = d.R[4]; if (sp.K == 'y') { if (k.Op0Kind == OpKind.Register) Koy(k.Op0Register, d.Y.GetValueOrDefault((int)sp.N, Bilinmez)); d.R[4] = new Yz { K = 'y', N = sp.N + 8 }; } break; }
                case Mnemonic.Mov:
                    if (k.Op0Kind == OpKind.Register)
                    {
                        if (k.Op1Kind == OpKind.Register) Koy(k.Op0Register, Al(k.Op1Register)); else if (k.Op1Kind == OpKind.Memory) Koy(k.Op0Register, Yukle(d, k, 0)); else Koy(k.Op0Register, new Yz { K = 'n', N = (long)k.GetImmediate(1), D = new Deger { Sayi = (int)k.GetImmediate(1), Bos = k.GetImmediate(1) == 0 } });
                    }
                    else if (k.Op0Kind == OpKind.Memory) Sakla(d, k, 0, k.Op1Kind == OpKind.Register ? Al(k.Op1Register) : new Yz { K = 'n', N = (long)k.GetImmediate(1), D = new Deger { Sayi = (int)k.GetImmediate(1), Bos = k.GetImmediate(1) == 0 } });
                    break;
                case Mnemonic.Lea: Koy(k.Op0Register, Adres(d, k)); break;
                case Mnemonic.Xor: if (k.Op0Kind == OpKind.Register && k.Op1Kind == OpKind.Register && k.Op0Register == k.Op1Register) Koy(k.Op0Register, new Yz { K = 'n', D = new Deger { Sayi = 0, Bos = true } }); else if (k.Op0Kind == OpKind.Register) Koy(k.Op0Register, Bilinmez); break;
                case Mnemonic.Add: case Mnemonic.Sub:
                    if (k.Op0Kind == OpKind.Register)
                    {
                        var v = Al(k.Op0Register); if (k.Op1Kind is OpKind.Register or OpKind.Memory) Koy(k.Op0Register, v.K == 'y' ? v : Bilinmez);
                        else { long s = (long)k.GetImmediate(1); if (k.Mnemonic == Mnemonic.Sub) s = -s; Koy(k.Op0Register, v.K is 'y' or 'n' ? new Yz { K = v.K, N = v.N + s } : v.K is 'o' or 'a' or 's' or 'k' && s > 0 ? AdresYap(v, s, false) : Bilinmez); }
                    }
                    break;
                case Mnemonic.Movups: case Mnemonic.Movaps: case Mnemonic.Movdqu: case Mnemonic.Movdqa: case Mnemonic.Movupd: case Mnemonic.Movapd: case Mnemonic.Vmovups: case Mnemonic.Vmovdqu: case Mnemonic.Movsd: case Mnemonic.Movq: case Mnemonic.Lddqu:
                    {
                        int adet = k.Mnemonic is Mnemonic.Movsd or Mnemonic.Movq ? 1 : 2, x0 = k.Op0Kind == OpKind.Register ? k.Op0Register.GetFullRegister() - Register.ZMM0 : -1, x1 = k.OpCount > 1 && k.Op1Kind == OpKind.Register ? k.Op1Register.GetFullRegister() - Register.ZMM0 : -1;
                        if (x0 is >= 0 and < 16) { if (k.Op1Kind == OpKind.Memory) xmm[x0] = Enumerable.Range(0, adet).Select(i => Yukle(d, k, i * 8)).ToArray(); else xmm[x0] = x1 is >= 0 and < 16 ? xmm[x1] : null; }
                        else if (k.Op0Kind == OpKind.Memory && x1 is >= 0 and < 16) for (int i = 0; i < adet; i++) Sakla(d, k, i * 8, xmm[x1] is { } xv && i < xv.Length ? xv[i] : Bilinmez);
                        else if (k.Op0Kind == OpKind.Register) Koy(k.Op0Register, Bilinmez); break;
                    }
                case Mnemonic.Call: case Mnemonic.Jmp:
                    {
                        bool atla = k.Mnemonic == Mnemonic.Jmp; if (atla && k.Op0Kind == OpKind.NearBranch64 && k.NearBranch64 >= bas && k.NearBranch64 < son) { Bekle(k.NearBranch64); kesik = true; break; }
                        _ip = !atla && k.Op0Kind == OpKind.NearBranch64 && k.Length == 5 ? k.IP : 0; _hedef = k.NearBranch64; Yz s = k.Op0Kind == OpKind.NearBranch64 ? Cagir(d, k.NearBranch64, atla) : k.Op0Kind == OpKind.Memory ? CagirDolayli(d, Yukle(d, k, 0), atla) : k.Op0Kind == OpKind.Register ? CagirDolayli(d, Al(k.Op0Register), atla) : Bilinmez;
                        if (atla) { if (k.Op0Kind == OpKind.Register && s == Bilinmez) { kesik = false; break; } DonusBagla(s); kesik = true; break; }                         // jmp yazmaç: switch tablosu; dallar şimdiki durumla sürer
                        foreach (var r in Ucucu) d.R[r] = Bilinmez; Array.Clear(xmm, 0, 6); d.R[0] = s; break;
                    }
                case Mnemonic.Ret: DonusBagla(d.R[0]); kesik = true; break;
                default:
                    if (k.IsJccShortOrNear) { Bekle(k.NearBranch64); break; }
                    if (k.Mnemonic >= Mnemonic.Cmova && k.Mnemonic <= Mnemonic.Cmovs && k.Op0Kind == OpKind.Register) { Koy(k.Op0Register, Birles(Al(k.Op0Register), k.Op1Kind == OpKind.Register ? Al(k.Op1Register) : Yukle(d, k, 0))); break; }
                    if (k.OpCount > 0 && k.Op0Kind == OpKind.Register) { if (k.OpCount > 1 && k.Op1Kind == OpKind.Memory) Yukle(d, k, 0); Koy(k.Op0Register, Bilinmez); } if (k.Mnemonic is Mnemonic.Cdq or Mnemonic.Cqo or Mnemonic.Idiv or Mnemonic.Div or Mnemonic.Mul) { d.R[0] = Bilinmez; d.R[2] = Bilinmez; } break;
            }
        }
        void DonusBagla(Yz v) { if (donusGoz == null && MetinTasir(donus)) Bagla(v.D.No, R(yNo)); }
    }
    static readonly int[] Ucucu = { 0, 1, 2, 8, 9, 10, 11 };

    // ---------------- bellek ----------------
    Yz Yukle(Durum d, in Instruction k, int ek)
    {
        if (k.IsIPRelativeMemoryOperand) return Genel(k.IPRelativeMemoryAddress + (ulong)ek); if (k.SegmentPrefix is Register.GS or Register.FS || k.MemoryBase == Register.None) return Bilinmez; int bi = Rg(k.MemoryBase); if (bi < 0) return Bilinmez;
        long yer = (long)k.MemoryDisplacement64 + ek; bool sirali = k.MemoryIndex != Register.None; var t = d.R[bi]; if (sirali && t.K is not ('o' or 'a') && Rg(k.MemoryIndex) is >= 0 and var ii && d.R[ii].T is { Dizi: true } && k.MemoryIndexScale == 1) t = d.R[ii];
        switch (t.K)
        {
            case 'y': return sirali ? Bilinmez : d.Y.GetValueOrDefault((int)(t.N + yer), Bilinmez);
            case 'k': return !sirali && yer == StatikYer ? new Yz { K = 's', T = t.T } : !sirali && yer >= _sanalBas && (yer - _sanalBas) % 16 == 0 && SanalYontem(t.T, (int)(yer - _sanalBas) / 16) is { } sy ? new Yz { K = 'v', M = sy } : Bilinmez;
            case 's': return sirali ? Bilinmez : Alandan(t, (int)yer, true);
            case 'v': return yer == 0 ? t : Bilinmez;
            case 'a': if (t.Ic != null && yer == 0 && !sirali && t.T is not { DegerTuru: true }) return t.Ic; return t.T is { DegerTuru: true } && !sirali ? Alandan(t, (int)yer, false) : Bilinmez;
            case 'o':
                {
                    if (t.T == null) { if (yer is >= 0x10 and < 0x4000 && t != Bilinmez || t == Bilinmez && yer is >= 0x18 and < 0x1000 && k.MemorySize is MemorySize.UInt64) CozulmeyenAlan++; return Bilinmez; }
                    if (t.T.Dizi) { if (yer < 0x20 && !sirali) return Bilinmez; var e = t.T.Eleman; if (e is { DegerTuru: true }) { int b = Boyut(e); var (a, at, _) = AlanBul(e, (int)((yer - 0x20) % Math.Max(1, b)), false); if (a == null) return Bilinmez; Okundu(a); return AlanDegeri(a, at); } return Eleman(t, sirali ? null : (int)(yer - 0x20) / 8); }
                    if (sirali) return Bilinmez; if (yer == 0) return new Yz { K = 'k', T = t.T, Canli = true }; if (t.T.Tan is { } td && Temsilci(td) && yer == 0x18) return new Yz { K = 'v', M = t }; return Alandan(t, (int)yer, false);
                }
        }
        return Bilinmez;
    }
    Yz Eleman(Yz dizi, int? sira) => new() { T = dizi.T.Eleman, D = sira is int s && dizi.D.Dizi != null && dizi.D.Dizi.TryGetValue(s, out var v) ? v : new Deger { No = dizi.D.No, Ad = dizi.D.Ad, Etiket = dizi.D.Etiket } };
    void Okundu(AlanTanimi a) => _okunan.Add(a.Sahip.Ad + "::" + a.Ad);
    Yz Alandan(Yz t, int yer, bool statik)
    {
        var (a, tt, ic) = AlanBul(t.T, yer, statik); if (a == null) { if (t.T?.Tan is { Oyun: true }) CozulmeyenAlan++; return Bilinmez; } CozulenAlan++; Okundu(a); if (ic == 0 && tt is not { DegerTuru: true }) return AlanDegeri(a, tt);
        while (tt is { DegerTuru: true }) { var (a2, t2, ic2) = AlanBul(tt, ic, false); if (a2 == null) return Bilinmez; Okundu(a2); if (t2 is not { DegerTuru: true }) return ic2 == 0 ? AlanDegeri(a2, t2) : Bilinmez; if (t2 == tt) return Bilinmez; tt = t2; ic = ic2; } return Bilinmez;
    }
    void Sakla(Durum d, in Instruction k, int ek, Yz v)
    {
        if (k.IsIPRelativeMemoryOperand || k.MemoryBase == Register.None) return; int bi = Rg(k.MemoryBase); if (bi < 0) return; long yer = (long)k.MemoryDisplacement64 + ek; bool sirali = k.MemoryIndex != Register.None; var t = d.R[bi];
        if (t.K == 'y') { if (!sirali) d.Y[(int)(t.N + yer)] = v; return; } if (v.D.No == null) return;
        if (t.K == 'o' && t.T is { Dizi: true } && t.T.Eleman is not { DegerTuru: true }) { if (t.D.No != null) foreach (var h in t.D.No) Bagla(v.D.No, h); if (!sirali && t.D.Dizi != null && yer >= 0x20) t.D.Dizi[(int)(yer - 0x20) / 8] = v.D; return; }
        if (t.K == 'a' && t.Ic != null && yer == 0 && !sirali && t.T is not { DegerTuru: true }) { if (t.Ic.D.No != null) foreach (var h in t.Ic.D.No) Bagla(v.D.No, h); if (t.M is Deger dz && dz.Dizi != null) dz.Dizi[(int)t.N] = v.D; return; }
        AlanTanimi a = null; Tip tt = null; int ic = 0;
        if (t.K == 'o' && t.T is { Dizi: true }) (a, tt, ic) = AlanBul(t.T.Eleman, (int)(yer - 0x20) % Math.Max(1, Boyut(t.T.Eleman)), false); else if (!sirali && t.K is 'o' or 's' || t.K == 'a' && t.T is { DegerTuru: true } && !sirali) (a, tt, ic) = AlanBul(t.T, (int)yer, t.K == 's');
        while (a != null && tt is { DegerTuru: true }) { var o = tt; (a, tt, ic) = AlanBul(tt, ic, false); if (tt == o) return; } if (a != null && ic == 0 && MetinTasir(tt)) Bagla(v.D.No, FNo(a));
    }
    Yz Adres(Durum d, in Instruction k)
    {
        if (k.IsIPRelativeMemoryOperand) return new Yz { K = 'g', N = (long)k.IPRelativeMemoryAddress }; int bi = Rg(k.MemoryBase); if (bi < 0) return Bilinmez; var t = d.R[bi]; bool sirali = k.MemoryIndex != Register.None; long yer = (long)k.MemoryDisplacement64;
        if (t.K == 'n' && !sirali) return new Yz { K = 'n', N = t.N + yer, D = new Deger { Sayi = (int)(t.N + yer) } }; return AdresYap(t, yer, sirali);
    }
    Yz AdresYap(Yz t, long yer, bool sirali)
    {
        if (t.K == 'y') return sirali ? Bilinmez : new Yz { K = 'y', N = t.N + yer }; if (t.T == null || t.K is not ('o' or 's' or 'a')) return Bilinmez;
        if (t.K == 'o' && t.T.Dizi) { if (yer < 0x20) return Bilinmez; if (t.T.Eleman is { DegerTuru: true } se) { int o = (int)(yer - 0x20) % Math.Max(1, Boyut(se)); if (o == 0) return new Yz { K = 'a', T = se }; var (a1, t1, i1) = AlanBul(se, o, false); return a1 == null || i1 != 0 ? Bilinmez : new Yz { K = 'a', T = t1, Ic = AlanDegeri(a1, t1) }; } return new Yz { K = 'a', T = t.T.Eleman, Ic = Eleman(t, sirali ? null : (int)(yer - 0x20) / 8), M = sirali ? null : t.D, N = (yer - 0x20) / 8 }; }
        if (sirali) return Bilinmez; var (a, tt, ic) = AlanBul(t.T, (int)yer, t.K == 's'); while (a != null && ic > 0 && tt is { DegerTuru: true }) (a, tt, ic) = AlanBul(tt, ic, false); return a == null || ic != 0 ? Bilinmez : new Yz { K = 'a', T = tt, Ic = AlanDegeri(a, tt) };
    }
    /// <summary>Genel (global) gözler: metin sabiti, sınıf göstergesi, yöntem bilgisi.</summary>
    Yz Genel(ulong adr)
    {
        if (_genel.TryGetValue(adr, out var v)) { if (v.D.Kaynak is Sabit sb) { sb.Sayi++; if (!sb.Yerler.Contains(_yer) && sb.Yerler.Count < 6) sb.Yerler.Add(_yer); } return v; } v = Bilinmez;
        try
        {
            var u = (adr & 7) == 0 ? LibCpp2IlMain.GetAnyGlobalByAddress(adr) : null;
            if (u != null) switch (u.Type)
                {
                    case MetadataUsageType.StringLiteral:
                        { int no = (int)u.RawValue; if (!Sabitler.TryGetValue(no, out var s)) { s = new Sabit { No = no, Metin = u.AsLiteral(), Dugum = No("S:" + no) }; _d[s.Dugum].Sabit = s.Metin; s.Yerler.Add(_yer); Sabitler[no] = s; } s.Sayi++; v = new Yz { T = new Tip { T = Il2CppTypeEnum.IL2CPP_TYPE_STRING, Tan = _adla.GetValueOrDefault("System.String") }, D = new Deger { No = new[] { s.Dugum }, Sabit = s.Metin, Kaynak = s, Bos = s.Metin.Length == 0 } }; break; }
                    case MetadataUsageType.TypeInfo: v = new Yz { K = 'k', T = TipYap(_b.AllTypes[(int)u.RawValue]) }; break;
                    case MetadataUsageType.MethodDef: v = new Yz { K = 'm', M = new Cagrilan(u.AsMethod(), null, null) }; break;
                    case MetadataUsageType.MethodRef: v = new Yz { K = 'm', M = Coz(u.AsGenericMethodRef()) }; break;
                }
        }
        catch (Exception e) when (e is not OperationCanceledException) { v = Bilinmez; }
        return _genel[adr] = v;
    }

    // ---------------- çağrılar ----------------
    static Yz Arg(Durum d, int i, bool kuyruk) => i < 4 ? d.R[i switch { 0 => 1, 1 => 2, 2 => 8, _ => 9 }] : d.R[4].K == 'y' ? d.Y.GetValueOrDefault((int)d.R[4].N + (kuyruk ? 8 : 0) + 8 * i, Bilinmez) : Bilinmez;
    Cagrilan SanalYontem(Tip t, int goz)
    {
        for (var (d, arg) = (t?.Tan, t?.Arg); d != null;) { foreach (var y in YontemleriAl(d)) if (y.slot == goz && (y.flags & 0x40) != 0) return new(y, arg, null); var u = Ust(d); arg = u == null ? null : Yerlestir(d.UstTip, arg, null).Arg; d = u; } return null;
    }
    /// <summary>a, b'nin kendisi ya da atası mı.</summary>
    bool AtaMi(TipTanimi a, TipTanimi b) { for (; b != null; b = Ust(b)) if (a == b) return true; return false; }

    readonly Dictionary<ulong, List<Cagrilan>> _cagrilar = new();
    Yz Cagir(Durum d, ulong adr, bool kuyruk)
    {
        if (!_cagrilar.TryGetValue(adr, out var aday))
        {
            if (LibCpp2IlMain.MethodsByPtr.TryGetValue(adr, out var l)) aday = l.Take(400).Select(y => new Cagrilan(y, null, null)).ToList();
            if (_b.ConcreteGenericImplementationsByAddress.TryGetValue(adr, out var g)) (aday ??= new()).AddRange(g.Take(200).Select(Coz)); _cagrilar[adr] = aday;
        }
        if (aday == null) return Yardimci(d, kuyruk);
        Cagrilan sec = aday[0];
        // yöntem bilgisi (son parametre) hangi somut sürümün çağrıldığını söyler
        for (int i = 0; i < 6; i++) if (Arg(d, i, kuyruk) is { K: 'm', M: Cagrilan mc } && aday.Any(a => a.Y == mc.Y)) { sec = mc; CozulenCagri++; return Bagla(d, sec, kuyruk); }
        if (aday.Count > 1)
        {
            // birleştirilmiş (aynı gövdeli) yöntemler: "bu" nesnesinin türüne ve parametre türlerine en çok uyan
            int en = int.MinValue; foreach (var a in aday) { int p = 0, s = 0; var td = _tan.GetValueOrDefault(a.Y.DeclaringType); if (GizliDonus(TipYap(a.Y.RawReturnType))) s = 1; if (!a.Y.IsStatic) { var bu = Arg(d, s++, kuyruk); if (bu.T?.Tan != null) p += bu.T.Tan == td ? 12 : AtaMi(td, bu.T.Tan) ? 9 : -10; } var pt = a.Y.InternalParameterTypes ?? Array.Empty<Il2CppType>(); for (int i = 0; i < pt.Length && i < 5; i++) { var v = Arg(d, s + i, kuyruk); var tt = TipYap(pt[i]); if (v.K == 'n') p += tt?.Tan == null || tt.Tan.Td.IsValueType ? 1 : v.D.Bos ? 0 : -3; else if (v.T != null && tt != null) p += v.T.Metin && tt.Metin ? 4 : v.T.Tan != null && tt.Tan != null ? AtaMi(tt.Tan, v.T.Tan) ? 3 : -4 : 0; } if (p > en) { en = p; sec = a; } }
            if (en <= 0 && aday.Count > 3) { CozulmeyenCagri++; return Bilinmez; }
        }
        CozulenCagri++; return Bagla(d, sec, kuyruk);
    }
    Yz CagirDolayli(Durum d, Yz h, bool kuyruk)
    {
        if (h.K == 'v' && h.M is Cagrilan c) { CozulenCagri++; return Bagla(d, c, kuyruk); }
        if (h.K == 'v' && h.M is Yz tem && tem.T?.Tan is { } td) { var inv = YontemleriAl(td).FirstOrDefault(y => y.Name == "Invoke"); if (inv != null) { CozulenCagri++; return Bagla(d, new(inv, tem.T.Arg, null), kuyruk, true); } }
        if (h == Bilinmez) CozulmeyenCagri++; return Bilinmez;
    }
    /// <summary>Unity'nin çalışma zamanı yardımcıları (adları dosyada yoktur): ne yaptıkları verilen değerlerden anlaşılır.</summary>
    Yz Yardimci(Durum d, bool kuyruk)
    {
        var a = Arg(d, 0, kuyruk); var b = Arg(d, 1, kuyruk); var c = Arg(d, 2, kuyruk);
        if (a.K == 'k' && a.T != null)
        {
            if (a.T.Dizi) return new Yz { T = a.T, D = new Deger { No = MetinTasir(a.T) ? new[] { Yeni() } : null, Dizi = new(), Harfler = a.T.Eleman?.T == Il2CppTypeEnum.IL2CPP_TYPE_CHAR ? new() : null, Sayi = b.K == 'n' ? (int)b.N : null } };           // yeni dizi
            if (b.K is 'y' or 'a' && a.T.Tan?.Td.IsValueType == true) return new Yz { T = a.T, D = b.K == 'a' && b.Ic != null ? b.Ic.D : Hic };                                                                                          // kutulama
            return new Yz { T = a.T, D = MetinTasir(a.T) ? new Deger { No = new[] { Yeni() } } : Hic };                                                                                                                              // yeni nesne
        }
        if (b.K == 'k' && b.T != null && a.K == 'o') { if (c.K == 'n' && b.T.Tan?.Td.IsInterface == true && YontemleriAl(b.T.Tan).FirstOrDefault(y => y.slot == c.N) is { } iy) return new Yz { K = 'v', M = new Cagrilan(iy, b.T.Arg, null) }; return new Yz { T = b.T, D = a.D }; }            // arayüz çağrısı / tür dönüşümü
        if (a.K == 'n' && (b.K == 'k' ? b : c.K == 'k' ? c : null) is { T.Tan: { } it } ak && it.Td.IsInterface && YontemleriAl(it).FirstOrDefault(y => y.slot == a.N) is { } iy2) return new Yz { K = 'v', M = new Cagrilan(iy2, ak.T.Arg, null) };
        return Bilinmez;
    }

    Yz Bagla(Durum d, Cagrilan c, bool kuyruk, bool temsilci = false)
    {
        var y = c.Y; var td = _tan[y.DeclaringType]; int no = _yNo[y]; int s = 0; var ham = TipYap(y.RawReturnType); Yz donusGoz = null; Tip[] sinif = c.SinifArg; Yz bu = Bilinmez;
        if (sinif == null && !y.IsStatic && td.Td.GenericContainerIndex.IsNonNull) { var olasi = Arg(d, GizliDonus(ham) ? 1 : 0, kuyruk); for (var (x, arg) = (olasi.T?.Tan, olasi.T?.Arg); x != null;) { if (x == td) { sinif = arg; break; } var u = Ust(x); arg = u == null ? null : Yerlestir(x.UstTip, arg, null).Arg; x = u; } }
        var donus = Yerlestir(ham, sinif, c.YontemArg); bool doner = donus?.T != Il2CppTypeEnum.IL2CPP_TYPE_VOID; if (doner && GizliDonus(donus)) donusGoz = Arg(d, s++, kuyruk); if (!y.IsStatic) bu = Arg(d, s++, kuyruk);
        var pt = (y.InternalParameterTypes ?? Array.Empty<Il2CppType>()).Select(p => Yerlestir(TipYap(p), sinif, c.YontemArg)).ToArray(); var arg0 = new Yz[pt.Length]; for (int i = 0; i < pt.Length; i++)
        {
            var v = Arg(d, s + i, kuyruk);
            if (y.InternalParameterTypes[i].Byref == 1 && v.K == 'y' && MetinTasir(pt[i])) { var eski = d.Y.GetValueOrDefault((int)v.N, Bilinmez); var yg2 = Deg(pt[i], new[] { Yeni() }); Bagla(eski.D.No, yg2.D.No[0]); d.Y[(int)v.N] = yg2; if (td.Oyun) Bagla(P(no, i), yg2.D.No[0]); arg0[i] = yg2; continue; }      // out/ref yerel değişken
            if (v.K == 'a' && v.Ic != null) v = v.Ic; else if (v.K == 'y' && d.Y.TryGetValue((int)v.N, out var yg)) v = yg; arg0[i] = v; }
        var deg = arg0.Select(v => v.D).ToArray(); var buD = bu.K == 'a' && bu.Ic != null ? bu.Ic.D : bu.K == 'y' ? d.Y.GetValueOrDefault((int)bu.N, Bilinmez).D : bu.D; string ad = y.Name; bool kurucu = ad == ".ctor"; _yaz?.Invoke($"   {td.Kisa}.{ad}({(y.IsStatic ? "" : Kisa(bu) + "; ")}{string.Join(", ", arg0.Select(Kisa))})"); int[] sonuc = null; string etiket = null; _neden = _yer + " -> " + td.Kisa + "." + ad; if (KaydediciMi(td.Uzay, td.Kisa, ad)) { foreach (var a in arg0) { if (a.T != null) _kayitTip.Add(a.T); if (a.Par >= 0) _kayitPar.Add(a.Par); } if (c.YontemArg != null) foreach (var a in c.YontemArg) if (a != null) _kayitTip.Add(a); }
        if (kurucu && pt.Length == 2 && Temsilci(td) && Arg(d, s + 1, kuyruk) is { K: 'm', M: Cagrilan f })
        {
            // temsilciye bağlanan yöntem: Invoke edilen metin ona akar (yalnız oyunun kendi temsilci türleri tek düğümde toplanabilir)
            if (td.Oyun) { var fp = f.Y.InternalParameterTypes ?? Array.Empty<Il2CppType>(); int fn = _yNo[f.Y]; for (int i = 0; i < fp.Length; i++) if (MetinTasir(TipYap(fp[i]))) Bagla(No("D:" + td.Ad + "#" + i), P(fn, i)); if (MetinTasir(TipYap(f.Y.RawReturnType))) Bagla(R(fn), No("DR:" + td.Ad)); } return Bilinmez;
        }
        if (td.Oyun)
        {
            if (temsilci || ad == "Invoke" && Temsilci(td)) { for (int i = 0; i < deg.Length; i++) Bagla(deg[i].No, No("D:" + td.Ad + "#" + i)); if (MetinTasir(donus)) sonuc = new[] { No("DR:" + td.Ad) }; }
            else { for (int i = 0; i < arg0.Length; i++) if (arg0[i].T?.Tan != null && NesneOlabilir(TipYap(y.InternalParameterTypes[i]))) _nesneArg.Add((no * 64L + i, arg0[i].T, arg0[i].Par)); for (int i = 0; i < deg.Length; i++) if (deg[i].No != null) Bagla(deg[i].No, P(no, i)); if (doner && MetinTasir(donus)) sonuc = new[] { R(no) }; if (pt.Length > 0 && pt[0]?.Metin == true && KendiEtiketi(td.Kisa, ad)) Damgala(deg[0].No, Kullanim.Gorunur); }
        }
        else
        {
            var im = new Imza { Tip = td.Ad, Uzay = td.Uzay, Kisa = td.Kisa, Ad = ad, Param = pt.Select(p => p?.Metin == true ? "System.String" : p?.T == Il2CppTypeEnum.IL2CPP_TYPE_CHAR ? "System.Char" : p?.Tan?.Ad ?? (p?.Eleman?.T == Il2CppTypeEnum.IL2CPP_TYPE_CHAR ? "System.Char[]" : "?")).ToArray(), Statik = y.IsStatic, Kurucu = kurucu, Doner = doner, DonerTasir = MetinTasir(donus), TipTasir = sinif?.Any(MetinTasir) == true || td.Ad is "System.String" or "System.Text.StringBuilder", DegerMetin = sinif is { Length: 2 } && MetinTasir(sinif[1]) };
            // Split(char, ...) sürümünde ayırıcı sayı olarak gelir
            sonuc = CagriAnlami(im, kurucu ? Hic : buD, deg); if (kurucu && sonuc != null && bu.D.No != null) foreach (var a in sonuc) foreach (var b in bu.D.No) Bagla(a, b);
            if (im.Tip == "System.String" && ad == "Concat") BirlesikEkle(pt, deg);
            if (im.Tip == "System.String" && ad is "Concat" or "Format" && sonuc is { Length: 1 } && _ip != 0 && !kuyruk) for (int i = 0; i < arg0.Length && s + i < 4; i++) if (deg[i].No != null && deg[i].Sabit == null && deg[i].Dizi == null && arg0[i].T?.Metin == true) _uclar.Add((_ip, _hedef, s + i, deg[i].No, sonuc[0]));
        }
        if (kurucu) return Bilinmez; if (!doner) return Bilinmez; if (ad.StartsWith("get_") && donus?.Tan is { } dt && EtiketTuru(dt.Uzay, dt.Ad)) etiket = "R:" + no;
        var son = Deg(donus, sonuc, ad is "ToString" or "ToUpper" or "ToLower" or "Trim" ? buD.Ad : ad is "GetString" or "Format" or "get_Item" ? buD.Ad ?? ad : ad, etiket);
        if (donusGoz != null) { if (donusGoz.K == 'y' && sonuc != null) for (int i = 0; i < Boyut(donus); i += 8) d.Y[(int)donusGoz.N + i] = son; return donusGoz; } return son;
    }
    ulong _ip, _hedef; readonly List<(ulong ip, ulong hedef, int sira, int[] kaynak, int sonuc)> _uclar = new();
    bool NesneOlabilir(Tip t) => t != null && (t.GenNo >= 0 || t.T == Il2CppTypeEnum.IL2CPP_TYPE_OBJECT || t.Tan is { Oyun: true } d && !d.Td.IsValueType && !BetikMi(d));
    readonly Dictionary<TipTanimi, bool> _betikMi = new(); bool BetikMi(TipTanimi t) { if (_betikMi.TryGetValue(t, out var r)) return r; for (var u = Ust(t); u != null; u = Ust(u)) if (u.Ad is "UnityEngine.MonoBehaviour" or "UnityEngine.ScriptableObject") return _betikMi[t] = true; return _betikMi[t] = false; }
    readonly HashSet<TipTanimi> _kayitli = new();
    void KayitTipi(Tip t, int derin)
    {
        if (t == null || derin > 12) return; foreach (var a in t.Arg) KayitTipi(a, derin + 1); if (t.Eleman != null) { KayitTipi(t.Eleman, derin); return; } if (t.Tan is not { Oyun: true } d || d.Td.IsEnumType || derin > 0 && BetikMi(d) || !_kayitli.Add(d)) return;
        for (var x = d; x is { Oyun: true }; x = Ust(x)) foreach (var f in Alanlar(x)) { if (f.Statik || (f.Ham.Attrs & 0x80) != 0) continue; var ft = TipYap(f.Ham); if (MetinTasir(ft) && ft.T != Il2CppTypeEnum.IL2CPP_TYPE_OBJECT) KayitAlani(FAd(f)); KayitTipi(ft, derin + 1); }
    }

    // ---------------- ekrana giderken çeviri (Il2CppKanca) ----------------
    /// <summary>Ekrana yazan yöntemlerin girişleri: TMP_Text.set_text/SetText, Text.set_text, TextMesh.set_text, UI Toolkit, IMGUI ve oyunun kendi etiket türleri.</summary>
    public List<Unity.Il2CppKanca.Giris> EkranGirisleri()
    {
        var r = new List<Unity.Il2CppKanca.Giris>(); var gorulen = new HashSet<ulong>();
        foreach (var t in _tan.Values)
        {
            bool birim = t.Ad is "TMPro.TMP_Text" or "UnityEngine.UI.Text" or "UnityEngine.TextMesh" or "UnityEngine.UIElements.TextElement", imgui = t.Ad == "UnityEngine.GUIContent"; if (!birim && !imgui && !t.Oyun || t.Kisa.Contains("Input")) continue;
            foreach (var y in YontemleriAl(t))
            {
                if (y.MethodPointer == 0 || !(birim ? y.Name is "set_text" or "SetText" : imgui ? y.Name is ".ctor" or "set_text" or "Temp" : KendiEtiketi(t.Kisa, y.Name))) continue; var pt = y.InternalParameterTypes; if (pt == null || pt.Length == 0 || TipYap(pt[0])?.Metin != true || GizliDonus(TipYap(y.RawReturnType))) continue;
                if (LibCpp2IlMain.MethodsByPtr.TryGetValue(y.MethodPointer, out var l) && l.Count > 1 || !gorulen.Add(y.MethodPointer)) continue; r.Add(new(y.MethodPointer, y.IsStatic ? 1 : 2, false, 0, t.Kisa + "." + y.Name));
            }
        }
        return r;
    }
    /// <summary>
    /// Oyunun, metni yalnız ekrana götüren kendi yöntemleri (altyazıyı biçimleyen, daktilo gibi yazan ...): metin işlenmeden önce burada çevrilir.
    /// </summary>
    public List<Unity.Il2CppKanca.Giris> YolGirisleri(IReadOnlyCollection<string> sozluk)
    {
        var yol = EkranYolu(); var r = new List<Unity.Il2CppKanca.Giris>(); bool Uygun(string ad) => _ad.TryGetValue(ad, out var n) && Cevrilebilir(n, yol, sozluk);
        foreach (var t in _tan.Values) if (t.Oyun) foreach (var y in YontemleriAl(t))
            {
                if (y.MethodPointer == 0 || KendiEtiketi(t.Kisa, y.Name) || LibCpp2IlMain.MethodsByPtr.TryGetValue(y.MethodPointer, out var l) && l.Count > 1) continue; int no = _yNo[y]; var pt = y.InternalParameterTypes ?? Array.Empty<Il2CppType>(); var dt = TipYap(y.RawReturnType); int ek = (y.IsStatic ? 0 : 1) + (GizliDonus(dt) ? 1 : 0), maske = 0;
                for (int i = 0; i < pt.Length && i + ek < 4; i++) if (pt[i].Byref != 1 && TipYap(pt[i])?.Metin == true && Uygun("P:" + no + "#" + i)) maske |= 1 << i + ek; bool donus = dt?.Metin == true && Uygun("R:" + no); if (maske != 0 || donus) r.Add(new(y.MethodPointer, maske, donus, pt.Length + ek + 1, t.Kisa + "." + y.Name));
            }
        return r;
    }
    /// <summary>Anahtar olarak da kullanılan bir metni yalnız ekrana giden bir cümleye katan çağrılar.</summary>
    public List<Unity.Il2CppKanca.Cagri> CumleCagrilari()
    {
        var ulas = EkranYolu(); return _uclar.Where(u => _d[u.sonuc].Sonuc == Kullanim.Gorunur && u.kaynak.Any(ulas.Contains)).GroupBy(u => (u.ip, u.hedef)).Select(g => new Unity.Il2CppKanca.Cagri(g.Key.ip, g.Key.hedef, g.Select(x => 1 << x.sira).Distinct().Sum())).ToList();
    }
    public ulong IslevSonu(ulong adr) => Son(adr);
    void BirlesikEkle(Tip[] pt, Deger[] deg)
    {
        var par = deg.Length == 1 && deg[0].Dizi != null ? deg[0].Sayi is int uz && deg[0].Dizi.Count == uz ? Enumerable.Range(0, uz).Select(i => deg[0].Dizi.GetValueOrDefault(i, Hic)).ToArray() : null : deg.Length >= 2 ? deg : null; if (par == null || !par.Any(x => x.Sabit != null) || !par.Any(x => x.Sabit == null)) return;
        var b = new Birlesik { Yer = _yer }; foreach (var x in par) { var s = x.Sabit != null ? x.Kaynak as Sabit : null; b.Parcalar.Add((s, Ozne(x.Ad))); } foreach (var (s, _) in b.Parcalar) if (s != null) (s.Parcasi ??= new()).Add(b); Birlesikler.Add(b);
    }

    /// <summary>Metin sabitini çözümlenmeyen kod da (Unity, .NET, eklentiler) kullanıyorsa değiştirilmemeli.</summary>
    void BaskaKullananlar(HashSet<ulong> oyunBas)
    {
        var goz = new Dictionary<ulong, Sabit>(); foreach (var (a, v) in _genel) if (v.D.Kaynak is Sabit s) goz[a] = s; if (goz.Count == 0) return; ulong en = goz.Keys.Min(), ust = goz.Keys.Max(); var kilit = new object();
        // sabitin başka gözleri de olabilir (her derleme biriminin kendi gözü vardır): bu yüzden adres değil sabit numarası karşılaştırılır
        Parallel.For(0, _baslar.Length, i =>
        {
            ulong bas = _baslar[i], son = i + 1 < _baslar.Length ? _baslar[i + 1] : bas; if (oyunBas.Contains(bas) || son - bas > 200_000 || !_b.TryMapVirtualAddressToRaw(bas, out var ham)) return; int uz = (int)Math.Min((long)(son - bas), _ham.Length - ham) - 4;
            for (int j = 0; j < uz; j++) { int r = BinaryPrimitives.ReadInt32LittleEndian(_ham.AsSpan((int)ham + j)); ulong h = bas + (ulong)j + 4 + (ulong)(long)r; if (h < en || h > ust || (h & 7) != 0) continue; if (goz.TryGetValue(h, out var s)) s.Baska = true; }
        });
    }

    Action<string> _yaz;
    static string Kisa(Yz v) => v == Bilinmez ? "?" : v.K + ":" + (v.D.Sabit != null ? "\"" + v.D.Sabit + "\"" : v.D.Ad ?? (v.K == 'n' ? v.N.ToString() : "")) + (v.T?.Tan != null ? "<" + v.T.Tan.Kisa + ">" : v.T?.Dizi == true ? "[]" : "");
    /// <summary>Yöntemin çözümlenmiş çağrılarını yazar (geliştirme için): "Tip.Yontem".</summary>
    public void Izle(string ad, Action<string> yaz)
    {
        int i = ad.LastIndexOf('.'); foreach (var t in Adaylar(ad[..i])) foreach (var y in YontemleriAl(t)) if (y.Name == ad[(i + 1)..] && y.MethodPointer != 0) { yaz($"== {t.Ad}.{y.Name}/{y.parameterCount} {y.MethodPointer:X}"); _yaz = yaz; try { Yontem(y.MethodPointer, y, t, null, null); } finally { _yaz = null; } }
    }
    /// <summary>"P:12#0" gibi düğüm adlarındaki yöntem numaralarını ada çevirir (geliştirme için).</summary>
    public string Adlandir(string s) => Regex.Replace(s, @"\b([PRV]):(\d+)", m => { var y = _m.methodDefs[int.Parse(m.Groups[2].Value)]; return m.Groups[1].Value + ":" + (y.DeclaringType?.Name ?? "?") + "." + y.Name; });
    /// <summary>Türün alanları ve yöntem imzaları (geliştirme için).</summary>
    public string Dok(string tip)
    {
        var sb = new System.Text.StringBuilder(); string A(Tip t) => t == null ? "?" : t.Eleman != null ? A(t.Eleman) + "[]" : t.Tan != null ? t.Tan.Kisa + (t.Arg.Length > 0 ? "<" + string.Join(",", t.Arg.Select(A)) + ">" : "") : t.GenNo >= 0 ? "T" + t.GenNo : t.T.ToString().Replace("IL2CPP_TYPE_", "").ToLowerInvariant();
        foreach (var t in Adaylar(tip)) { sb.AppendLine($"== {t.Ad} : {Ust(t)?.Ad}  boyut {t.Td.IsValueType}"); foreach (var a in Alanlar(t)) sb.AppendLine($"  {(a.Statik ? "static " : "")}{a.Yer:X} {A(TipYap(a.Ham))} {a.Ad}  {(_ad.TryGetValue(FAd(a), out var n) ? _d[n].Sonuc : "")}"); foreach (var y in YontemleriAl(t)) sb.AppendLine($"  {A(TipYap(y.RawReturnType))} {y.Name}({string.Join(", ", (y.InternalParameterTypes ?? Array.Empty<Il2CppType>()).Select((p, i) => A(TipYap(p)) + (p.Byref == 1 ? "&" : "") + (_ad.TryGetValue("P:" + _yNo[y] + "#" + i, out var pn) ? " [" + _d[pn].Sonuc + "]" : "")))}) {(_ad.TryGetValue("R:" + _yNo[y], out var rn) ? _d[rn].Sonuc : "")}"); }
        return sb.ToString();
    }

    // ---------------- sorular ----------------
    IEnumerable<TipTanimi> Adaylar(string tip) => _adla.TryGetValue(tip.Replace('+', '/'), out var t) ? new[] { t } : _kisaAd.TryGetValue(tip.Split('/', '+')[^1], out var l) ? l : Enumerable.Empty<TipTanimi>();
    public override AlanBilgi Alan(string tip, string alan)
    {
        AlanBilgi b = null; bool oku = false; HashSet<Kisit> k = null;
        foreach (var a in Adaylar(tip)) for (var t = a; t != null; t = Ust(t)) if (Alanlar(t).Any(f => f.Ad == alan && !f.Statik)) { b ??= new(); oku |= _okunan.Contains(t.Ad + "::" + alan); if (_ad.TryGetValue("F:" + t.Ad + "::" + alan, out var n)) { b.Kullanim |= _d[n].Sonuc; b.GeriOkunuyor |= GeriOkunuyor(n); (k ??= new()).UnionWith(KisitlarNo(n)); } break; }
        if (b != null) { b.Okunmuyor = !oku; if (k != null) b.Kisitlar = k; } return b;
    }
    public override Kullanim? Parametre(string tip, string yontem)
    {
        foreach (var a in Adaylar(tip)) for (var t = a; t != null; t = Ust(t)) foreach (var y in YontemleriAl(t)) if (y.Name == yontem && y.parameterCount == 1 && TipYap(y.InternalParameterTypes[0])?.Metin == true) return _ad.TryGetValue("P:" + _yNo[y] + "#0", out var n) ? _d[n].Sonuc : Kullanim.Yok; return null;
    }
    public override string Neden(string tip, string alan) { foreach (var a in Adaylar(tip)) for (var t = a; t != null; t = Ust(t)) if (_ad.TryGetValue("F:" + t.Ad + "::" + alan, out var n) && _d[n].Neden != null) return _d[n].Neden; return null; }
}
