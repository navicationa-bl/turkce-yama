using System.Text;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;

namespace TurkceYama.Motorlar.Kod;

/// <summary>
/// .NET oyun kodunu (Unity Mono, MonoGame/XNA/FNA) okuyup metin akışını çıkarır ve kodu yeniden yazar:
///   - "Press " + tuş + " to jump" gibi parçalı cümleler tek cümle hâlinde çevrilir, Türkçesinin söz dizimine göre yeniden kurulur;
///   - hem ekranda görünen hem anahtar olarak kullanılan adlar (eşya, görev, karakter) yalnız ekrana giderken çevrilir (Kanca).
/// </summary>
public sealed class KodAnaliz : MetinAkisi, IDisposable
{
    public sealed class KodMetni { public string Metin; public MethodDefinition Yontem; public Instruction Komut; public Kullanim Kullanim; public IReadOnlyCollection<Kisit> Kisitlar; public Birlesik Parcasi; internal int No; public int Ofset; }
    /// <summary>String.Concat ile kurulan cümle.</summary>
    public sealed class Birlesik
    {
        public MethodDefinition Yontem; public Instruction Cagri; public bool Dizi, Islendi; public int Ofset;
        public readonly List<(KodMetni sabit, string ad, bool dizgi)> Parcalar = new();
    }
    /// <summary>Ekrana giden değerin yakalanabileceği yer.</summary>
    sealed class Uc { public MethodDefinition Yontem; public Instruction Uretici, Tuketici; public bool Son; public int[] Kaynak; public int Hedef = -1; public string Etiket; public int[] Ekran; }

    readonly Dictionary<string, TypeDefinition> _tipler = new(StringComparer.Ordinal); readonly Dictionary<string, List<TypeDefinition>> _kisaTip = new(StringComparer.Ordinal);
    readonly List<ModuleDefinition> _moduller = new(); readonly DefaultAssemblyResolver _cozucu = new(); readonly List<Uc> _uclar = new();
    public readonly List<KodMetni> Metinler = new(); public readonly List<Birlesik> Birlesikler = new();
    public IReadOnlyList<ModuleDefinition> Moduller => _moduller;
    /// <summary>Modülün oyundaki dosya yolu.</summary>
    public readonly Dictionary<ModuleDefinition, string> Dosya = new();

    static readonly string[] Sistem = { "System", "Mono.", "mscorlib", "netstandard", "UnityEngine", "Unity.", "Newtonsoft", "Sirenix", "DOTween", "Photon", "Mirror", "FishNet", "Facepunch", "com.rlabrecque", "BouncyCastle", "Microsoft", "Cinemachine", "0Harmony", "BepInEx", "TurkceYama", "Heathen", "FMOD", "Wwise", "AK.Wwise", "Discord", "Steamworks", "kcp2k", "Telepathy", "Rewired", "UniTask", "Concentus", "I18N", "MonoGame", "FNA", "SDL2", "NAudio", "NVorbis", "Lidgren", "LiteNetLib", "SharpDX", "ICSharpCode", "protobuf", "MessagePack", "Sentry", "K4os", "Ionic", "GalaxyCSharp", "Mono.Posix", "PlayFab", "EOS", "Epic." };
    public static bool SistemMi(string dll) { var n = Path.GetFileNameWithoutExtension(dll); return Sistem.Any(o => n.StartsWith(o, StringComparison.OrdinalIgnoreCase)); }

    /// <param name="dosyalar">(okunacak dosya, oyundaki yeri)</param>
    public KodAnaliz(IEnumerable<(string oku, string yer)> dosyalar, params string[] klasorler)
    {
        foreach (var k in klasorler) _cozucu.AddSearchDirectory(k);
        foreach (var (oku, yer) in dosyalar)
            try { var m = ModuleDefinition.ReadModule(oku, new ReaderParameters { AssemblyResolver = _cozucu, InMemory = true, ReadingMode = ReadingMode.Deferred }); _moduller.Add(m); Dosya[m] = yer; } catch (BadImageFormatException) { }
        foreach (var t in _moduller.SelectMany(m => HepTip(m.Types))) { _tipler[t.FullName] = t; if (!_kisaTip.TryGetValue(t.Name, out var l)) _kisaTip[t.Name] = l = new(); l.Add(t); }
        OverrideBagla();
        foreach (var y in _moduller.SelectMany(m => HepTip(m.Types)).SelectMany(t => t.Methods).Where(y => y.HasBody)) try { Yontem(y); } catch (Exception e) when (e is AssemblyResolutionException or InvalidOperationException or ArgumentException or NullReferenceException or IndexOutOfRangeException) { }
        KayitCoz(); foreach (var t in _kayitTip.ToList()) KayitTipi((TypeReference)t, 0); Yay(); foreach (var k in Metinler) { k.Kullanim = _d[k.No].Sonuc; k.Kisitlar = KisitlarNo(k.No); }
    }
    static IEnumerable<TypeDefinition> HepTip(IEnumerable<TypeDefinition> l) { foreach (var t in l) { yield return t; foreach (var a in HepTip(t.NestedTypes)) yield return a; } }

    // ---------------- adlar ----------------
    static string TipAdi(TypeReference t) => t is GenericInstanceType g ? g.ElementType.FullName : t.FullName;
    static string AlanAdi(FieldReference f) => "F:" + TipAdi(f.DeclaringType) + "::" + f.Name;
    static string YontemAdi(MethodReference m) { var e = m is GenericInstanceMethod gm ? gm.ElementMethod : m; return TipAdi(e.DeclaringType) + "::" + e.Name + "/" + e.Parameters.Count + (e.Parameters.Count > 0 ? ":" + string.Join(",", e.Parameters.Select(p => p.ParameterType.Name)) : ""); }
    int P(MethodReference m, int i) => No("P:" + YontemAdi(m) + "#" + i);
    int R(MethodReference m) => No("R:" + YontemAdi(m));

    /// <summary>string, string[], List&lt;string&gt;, Dictionary&lt;..,string&gt;, StringBuilder, object, T gibi metin taşıyabilen türler.</summary>
    static bool MetinTasir(TypeReference t)
    {
        if (t == null) return false; if (t is ByReferenceType br) t = br.ElementType; if (t is ArrayType at) t = at.ElementType; if (t.IsGenericParameter) return true;
        if (t is GenericInstanceType g) return g.GenericArguments.Any(MetinTasir); return t.FullName is "System.String" or "System.Object" or "System.Text.StringBuilder" or "System.Char" or "System.IComparable";
    }
    static string Uzay(TypeReference tip) { while (string.IsNullOrEmpty(tip.Namespace) && tip.DeclaringType != null) tip = tip.DeclaringType; return tip.Namespace ?? ""; }
    void OverrideBagla()
    {
        foreach (var t in _tipler.Values)
            foreach (var y in t.Methods.Where(y => y.IsVirtual && !y.IsNewSlot || y.IsVirtual && t.HasInterfaces))
            {
                var ust = new List<TypeDefinition>(); var b = UstTip(t); while (b != null) { ust.Add(b); b = UstTip(b); } foreach (var ar in t.Interfaces) if (Bul(ar.InterfaceType) is TypeDefinition ad) ust.Add(ad);
                foreach (var uy in ust.SelectMany(u => u.Methods).Where(x => x.Name == y.Name && x.Parameters.Count == y.Parameters.Count))
                { for (int i = 0; i < y.Parameters.Count; i++) if (MetinTasir(y.Parameters[i].ParameterType)) Bagla(P(uy, i), P(y, i)); if (MetinTasir(y.ReturnType)) Bagla(R(y), R(uy)); }
            }
    }
    TypeDefinition Bul(TypeReference r) => r == null ? null : _tipler.GetValueOrDefault(TipAdi(r));
    TypeDefinition UstTip(TypeDefinition t) => Bul(t.BaseType);
    static Deger Birlestir(Deger a, Deger b) => ReferenceEquals(a, b) ? a : new Deger { No = Birlestir(a.No, b.No), Etiket = a.Etiket == b.Etiket ? a.Etiket : null };

    // ---------------- yöntem gövdesi: soyut yığın ----------------
    void Yontem(MethodDefinition m)
    {
        if (m.Name is "Equals" or "GetHashCode" or "CompareTo") return;      // kayıt türlerinin otomatik karşılaştırmaları
        string ad = YontemAdi(m); bool ag = m.CustomAttributes.Any(a => a.AttributeType.Name.Contains("Rpc", StringComparison.OrdinalIgnoreCase) || a.AttributeType.Name is "CommandAttribute");
        _donus = MetinTasir(m.ReturnType) ? R(m) : -1; _yontemNo++;
        if (ag) for (int i = 0; i < m.Parameters.Count; i++) if (MetinTasir(m.Parameters[i].ParameterType)) { _d[P(m, i)].Damga |= Kullanim.Anahtar; _d[P(m, i)].Neden ??= "ağ çağrısı " + m.Name; }
        int[] Yerel(int i) => new[] { No("V:" + ad + "#" + i) }; int fark = m.HasThis ? 1 : 0; var yigin = new Stack<Deger>(); var bekleyen = new Dictionary<Instruction, Deger[]>(); Deger Al() => yigin.Count > 0 ? yigin.Pop() : Hic;
        foreach (var eh in m.Body.ExceptionHandlers) if (eh.HandlerStart != null && eh.HandlerType is ExceptionHandlerType.Catch or ExceptionHandlerType.Filter) { bekleyen[eh.HandlerStart] = new[] { Hic }; if (eh.FilterStart != null) bekleyen[eh.FilterStart] = new[] { Hic }; }
        bool kesik = false; string Etk(TypeReference t, string a) => EtiketTuru(t.Namespace, t.FullName) || Bul(t) is TypeDefinition bt && bt.Methods.Any(y => KendiEtiketi(bt.Name, y.Name)) ? a : null;
        foreach (var k in m.Body.Instructions)
        {
            if (bekleyen.TryGetValue(k, out var by))
            {
                if (kesik || yigin.Count == 0) { yigin.Clear(); foreach (var x in by.Reverse()) yigin.Push(x); }
                else if (yigin.Count == by.Length) { var s = yigin.ToArray(); yigin.Clear(); for (int i = by.Length - 1; i >= 0; i--) yigin.Push(Birlestir(s[i], by[i])); }
            }
            else if (kesik) yigin.Clear();
            kesik = false;
            void Hedefle(Instruction h) { if (yigin.Count > 0) bekleyen[h] = bekleyen.TryGetValue(h, out var o) && o.Length == yigin.Count ? o.Zip(yigin.ToArray(), Birlestir).ToArray() : yigin.ToArray(); }
            void AlanYukle(FieldReference f) => yigin.Push(new Deger { Tip = f.FieldType, No = MetinTasir(f.FieldType) ? new[] { No(AlanAdi(f)) } : null, Ad = f.Name, Uretici = k, Etiket = Etk(f.FieldType, AlanAdi(f)), Bos = f.Name == "Empty" && f.DeclaringType.FullName == "System.String" });
            void ArgYukle(int i) { if (m.HasThis && i == 0) { yigin.Push(new Deger { Tip = m.DeclaringType, Bu = true }); return; } int p = i - fark; yigin.Push(p >= 0 && p < m.Parameters.Count ? new Deger { Tip = m.Parameters[p].ParameterType, Par = ParNo(ad, p), No = MetinTasir(m.Parameters[p].ParameterType) ? new[] { P(m, p) } : null, Ad = m.Parameters[p].Name, Uretici = k, Etiket = Etk(m.Parameters[p].ParameterType, "P:" + ad + "#" + p) } : Hic); }
            void YerelYukle(int i) => yigin.Push(i < m.Body.Variables.Count && MetinTasir(m.Body.Variables[i].VariableType) ? new Deger { No = Yerel(i), Uretici = k, Tip = m.Body.Variables[i].VariableType } : i < m.Body.Variables.Count ? new Deger { Etiket = Etk(m.Body.Variables[i].VariableType, "V:" + ad + "#" + i), Tip = m.Body.Variables[i].VariableType } : Hic);
            switch (k.OpCode.Code)
            {
                case Code.Ldstr:
                    { int n = Yeni(); var s = (string)k.Operand; _d[n].Sabit = s; var km = new KodMetni { Metin = s, Yontem = m, Komut = k, No = n, Ofset = k.Offset }; if (s.Length > 0) Metinler.Add(km); yigin.Push(new Deger { No = new[] { n }, Sabit = s, Kaynak = km, Uretici = k }); break; }
                case Code.Ldnull: yigin.Push(new Deger { Bos = true }); break;
                case Code.Ldarg_0: case Code.Ldarg_1: case Code.Ldarg_2: case Code.Ldarg_3: ArgYukle(k.OpCode.Code - Code.Ldarg_0); break;
                case Code.Ldarg_S: case Code.Ldarg: case Code.Ldarga_S: case Code.Ldarga: { var p = (ParameterDefinition)k.Operand; ArgYukle(p == m.Body.ThisParameter ? 0 : p.Index + fark); if (k.OpCode.Code is Code.Ldarga_S or Code.Ldarga && yigin.Peek() != Hic) yigin.Peek().Uretici = null; break; }
                case Code.Starg_S: case Code.Starg: { var v = Al(); var p = (ParameterDefinition)k.Operand; if (p != m.Body.ThisParameter) Bagla(v.No, P(m, p.Index)); break; }
                case Code.Ldloc_0: case Code.Ldloc_1: case Code.Ldloc_2: case Code.Ldloc_3: YerelYukle(k.OpCode.Code - Code.Ldloc_0); break;
                case Code.Ldloc_S: case Code.Ldloc: YerelYukle(((VariableDefinition)k.Operand).Index); break;
                case Code.Ldloca_S: case Code.Ldloca: YerelYukle(((VariableDefinition)k.Operand).Index); if (yigin.Peek() != Hic) yigin.Peek().Uretici = null; break;
                case Code.Stloc_0: case Code.Stloc_1: case Code.Stloc_2: case Code.Stloc_3: Bagla(Al().No, Yerel(k.OpCode.Code - Code.Stloc_0)[0]); break;
                case Code.Stloc_S: case Code.Stloc: Bagla(Al().No, Yerel(((VariableDefinition)k.Operand).Index)[0]); break;
                case Code.Ldfld: case Code.Ldflda: { Al(); var f = (FieldReference)k.Operand; if (!YalnizKendine(k)) _okunan.Add(TipAdi(f.DeclaringType) + "::" + f.Name); AlanYukle(f); if (k.OpCode.Code == Code.Ldflda) yigin.Peek().Uretici = null; break; }
                case Code.Ldsfld: case Code.Ldsflda: { var f = (FieldReference)k.Operand; _okunan.Add(TipAdi(f.DeclaringType) + "::" + f.Name); An(f.DeclaringType, m); AlanYukle(f); if (MetinTasir(f.FieldType)) NoDuragan(AlanAdi(f)); break; }
                case Code.Ldtoken: if (k.Operand is TypeReference tt) An(tt, m); yigin.Push(Hic); break;
                case Code.Stfld: { var v = Al(); Al(); var f = (FieldReference)k.Operand; if (MetinTasir(f.FieldType)) Bagla(v.No, No(AlanAdi(f))); break; }
                case Code.Stsfld: { var v = Al(); var f = (FieldReference)k.Operand; if (MetinTasir(f.FieldType)) Bagla(v.No, No(AlanAdi(f))); break; }
                case Code.Ldelem_Ref: case Code.Ldelem_Any: case Code.Ldelema: { Al(); var dz = Al(); yigin.Push(new Deger { No = dz.No, Ad = dz.Ad, Etiket = dz.Etiket, Uretici = k.OpCode.Code == Code.Ldelema ? null : k }); break; }
                case Code.Stelem_Ref: case Code.Stelem_Any: { var v = Al(); var i = Al(); var dz = Al(); if (dz.No != null) foreach (var h in dz.No) Bagla(v.No, h); if (dz.Dizi != null && i.Sayi is int sira) dz.Dizi[sira] = v; break; }
                case Code.Stelem_I2: { var v = Al(); Al(); var dz = Al(); if (dz.Harfler != null && v.Sayi is int c and > 0) dz.Harfler.Add((char)c); break; }
                case Code.Newarr: { var n = Al(); var t = (TypeReference)k.Operand; yigin.Push(t.FullName == "System.Char" ? new Deger { No = new[] { Yeni() }, Harfler = new() } : MetinTasir(t) ? new Deger { No = new[] { Yeni() }, Dizi = t.FullName is "System.String" or "System.Object" ? new() : null, Sayi = n.Sayi } : Hic); break; }
                case Code.Ldc_I4_0: case Code.Ldc_I4_1: case Code.Ldc_I4_2: case Code.Ldc_I4_3: case Code.Ldc_I4_4: case Code.Ldc_I4_5: case Code.Ldc_I4_6: case Code.Ldc_I4_7: case Code.Ldc_I4_8: yigin.Push(new Deger { Sayi = k.OpCode.Code - Code.Ldc_I4_0 }); break;
                case Code.Ldc_I4_S: yigin.Push(new Deger { Sayi = (sbyte)k.Operand }); break; case Code.Ldc_I4: yigin.Push(new Deger { Sayi = (int)k.Operand }); break;
                case Code.Ldftn: yigin.Push(new Deger { Islev = (MethodReference)k.Operand }); break; case Code.Ldvirtftn: Al(); yigin.Push(new Deger { Islev = (MethodReference)k.Operand }); break;
                case Code.Dup: { var v = Al(); if (v.Uretici != null) v = new Deger { Tip = v.Tip, Par = v.Par, No = v.No, Sabit = v.Sabit, Ad = v.Ad, Sayi = v.Sayi, Bos = v.Bos, Etiket = v.Etiket, Dizi = v.Dizi, Harfler = v.Harfler, Islev = v.Islev, Kaynak = v.Kaynak }; yigin.Push(v); yigin.Push(v); break; }
                case Code.Castclass: case Code.Isinst: case Code.Box: case Code.Unbox_Any: case Code.Ldind_Ref: case Code.Ldobj: if (yigin.Count > 0 && yigin.Peek() is { } ust && ust != Hic) { if (k.OpCode.Code is Code.Castclass or Code.Ldind_Ref or Code.Ldobj) ust.Uretici = k; else ust.Uretici = null; if (k.Operand is TypeReference ct) ust.Tip = ct; } break;
                case Code.Stind_Ref: case Code.Stobj: { var v = Al(); var a = Al(); if (a.No != null) foreach (var h in a.No) Bagla(v.No, h); break; }
                case Code.Ret: if (m.ReturnType.FullName != "System.Void") { var v = Al(); if (MetinTasir(m.ReturnType)) Bagla(v.No, R(m)); } kesik = true; break;
                case Code.Call: case Code.Callvirt: case Code.Newobj: Cagri(m, k, yigin); break;
                case Code.Br: case Code.Br_S: Hedefle((Instruction)k.Operand); kesik = true; break;
                case Code.Leave: case Code.Leave_S: case Code.Throw: case Code.Rethrow: case Code.Endfinally: case Code.Endfilter: yigin.Clear(); kesik = true; break;
                default:
                    { int al = Cikar(k.OpCode.StackBehaviourPop), koy = Ekle(k.OpCode.StackBehaviourPush); for (int i = 0; i < al; i++) Al(); for (int i = 0; i < koy; i++) yigin.Push(Hic); if (k.Operand is Instruction h) Hedefle(h); else if (k.Operand is Instruction[] hs) foreach (var x in hs) Hedefle(x); break; }
            }
        }
    }
    /// <summary>"alan = alan" gibi yalnız kopyalama (kopya kurucular): okuma sayılmaz.</summary>
    static bool YalnizKendine(Instruction k) => k.Next?.OpCode.Code == Code.Stfld && ((FieldReference)k.Next.Operand).FullName == ((FieldReference)k.Operand).FullName;
    static int Cikar(StackBehaviour b) => b switch
    {
        StackBehaviour.Pop0 => 0, StackBehaviour.Pop1 or StackBehaviour.Popi or StackBehaviour.Popref => 1,
        StackBehaviour.Pop1_pop1 or StackBehaviour.Popi_pop1 or StackBehaviour.Popi_popi or StackBehaviour.Popi_popi8 or StackBehaviour.Popi_popr4 or StackBehaviour.Popi_popr8 or StackBehaviour.Popref_pop1 or StackBehaviour.Popref_popi => 2,
        StackBehaviour.Popi_popi_popi or StackBehaviour.Popref_popi_popi or StackBehaviour.Popref_popi_popi8 or StackBehaviour.Popref_popi_popr4 or StackBehaviour.Popref_popi_popr8 or StackBehaviour.Popref_popi_popref => 3, _ => 0,
    };
    static int Ekle(StackBehaviour b) => b switch { StackBehaviour.Push0 => 0, StackBehaviour.Push1_push1 => 2, StackBehaviour.Varpush => 0, _ => 1 };

    void Cagri(MethodDefinition m, Instruction k, Stack<Deger> yigin)
    {
        var h = (MethodReference)k.Operand; bool yeni = k.OpCode.Code == Code.Newobj; int n = h.Parameters.Count; var deg = new Deger[n]; for (int i = n - 1; i >= 0; i--) deg[i] = yigin.Count > 0 ? yigin.Pop() : Hic;
        if (h is GenericInstanceMethod gm) foreach (var ga in gm.GenericArguments) An(ga, m); if (yeni || !h.HasThis) An(h.DeclaringType, m);
        var buD = h.HasThis && !yeni && yigin.Count > 0 ? yigin.Pop() : Hic; bool doner = yeni || h.ReturnType.FullName != "System.Void"; var tip = h.DeclaringType is GenericInstanceType gi ? gi.ElementType : h.DeclaringType; string ad = h.Name; int[] sonuc = null; string etiket = null;
        _neden = m.DeclaringType.Name + "." + m.Name + " -> " + tip.Name + "." + ad;
        if (KaydediciMi(Uzay(tip), tip.Name, ad)) { foreach (var a in deg) { if (a.Tip != null) _kayitTip.Add(a.Tip); if (a.Par >= 0) _kayitPar.Add(a.Par); } if (h is GenericInstanceMethod kg) foreach (var a in kg.GenericArguments) _kayitTip.Add(a); }
        void UcEkle(int i, int hedef, string et, int[] ekran = null) { var a = deg[i]; if (a.No == null || a.Sabit != null) return; _uclar.Add(new Uc { Yontem = m, Uretici = (Instruction)a.Uretici, Tuketici = k, Son = i == n - 1, Kaynak = a.No, Hedef = hedef, Etiket = et, Ekran = ekran }); }

        if (Bul(tip) is TypeDefinition td)
        {
            if (td.BaseType?.FullName == "System.MulticastDelegate")
            {
                // oyunun kendi temsilci türü: Invoke edilen metin, bağlanan yöntemlere akar
                string tn = tip.FullName; if (ad == "Invoke") { for (int i = 0; i < n; i++) Bagla(deg[i].No, No("D:" + tn + "#" + i)); if (MetinTasir(h.ReturnType)) sonuc = new[] { No("DR:" + tn) }; }
                else if (yeni && n == 2 && deg[1].Islev is MethodReference f) { for (int i = 0; i < f.Parameters.Count; i++) if (MetinTasir(f.Parameters[i].ParameterType)) Bagla(No("D:" + tn + "#" + i), P(f, i)); if (MetinTasir(f.ReturnType)) Bagla(R(f), No("DR:" + tn)); }
            }
            else if (BulYontem(td, h) is MethodDefinition y)
            {
                for (int i = 0; i < n; i++) if ((deg[i].Tip != null || deg[i].Par >= 0) && NesneOlabilir(y.Parameters[i].ParameterType)) _nesneArg.Add((ParNo(YontemAdi(y), i), deg[i].Tip, deg[i].Par));
                for (int i = 0; i < n; i++) if (deg[i].No != null) { Bagla(deg[i].No, P(y, i)); if (y.Parameters[i].ParameterType.IsByReference) foreach (var x in deg[i].No) Bagla(P(y, i), x); }      // out/ref: değer geri de akar
                if (!yeni && (MetinTasir(h.ReturnType) || MetinTasir(y.ReturnType))) sonuc = new[] { R(y) };
                if (n > 0 && KendiEtiketi(tip.Name, ad) && h.Parameters[0].ParameterType.FullName == "System.String") { Damgala(deg[0].No, Kullanim.Gorunur); UcEkle(0, -1, buD.Etiket); }
            }
        }
        else
        {
            var im = new Imza { Tip = tip.FullName, Uzay = Uzay(tip), Kisa = tip.Name, Ad = ad, Param = h.Parameters.Select(p => p.ParameterType.FullName).ToArray(), Statik = !h.HasThis, Kurucu = yeni, Doner = doner, DonerTasir = MetinTasir(h.ReturnType), TipTasir = MetinTasir(h.DeclaringType), DegerMetin = h.DeclaringType is GenericInstanceType { GenericArguments: { Count: 2 } ga2 } && MetinTasir(ga2[1]) }; sonuc = CagriAnlami(im, buD, deg);
            bool ekran = EtiketTuru(im.Uzay, im.Tip) && ad is "set_text" or "SetText" || im.Tip is "UnityEngine.GUI" or "UnityEngine.GUILayout" or "UnityEngine.GUIContent" || ad == "DrawString";
            if (ekran) { for (int i = 0; i < n; i++) if (h.Parameters[i].ParameterType.FullName == "System.String") UcEkle(i, -1, buD.Etiket); }
            else if (im.Tip == "System.String" && sonuc is { Length: 1 } && ad is "Concat" or "Format" or "Join" or "Replace") { for (int i = ad == "Replace" ? 1 : 0; i < n; i++) if (deg[i].Dizi == null) UcEkle(i, sonuc[0], null); else foreach (var a in deg[i].Dizi.Values) if (a.No != null && a.Sabit == null && a.Uretici != null) _uclar.Add(new Uc { Yontem = m, Uretici = (Instruction)a.Uretici, Tuketici = k, Kaynak = a.No, Hedef = sonuc[0] }); }
            else if (im.Tip == "System.String" && ad is "op_Equality" or "op_Inequality" or "Equals" && n > 0) { if (im.Statik && n > 1) { UcEkle(0, -1, null, deg[1].No); UcEkle(1, -1, null, deg[0].No); } else if (!im.Statik) UcEkle(0, -1, null, buD.No); }
            if (ad == "Concat" && im.Tip == "System.String")
            {
                bool dizi = n == 1 && deg[0].Dizi != null; var par = dizi ? (deg[0].Sayi is int uz && deg[0].Dizi.Count == uz ? Enumerable.Range(0, uz).Select(i => deg[0].Dizi.GetValueOrDefault(i, Hic)).ToArray() : null) : n >= 2 ? deg : null;
                if (par != null && par.Any(x => x.Sabit != null) && par.Any(x => x.Sabit == null))
                {
                    var b = new Birlesik { Yontem = m, Cagri = k, Dizi = dizi, Ofset = k.Offset }; for (int i = 0; i < par.Length; i++) { b.Parcalar.Add(((KodMetni)par[i].Kaynak, Ozne(par[i].Ad), dizi ? deg[0].No != null && ((ArrayType)h.Parameters[0].ParameterType).ElementType.FullName == "System.String" : h.Parameters[i].ParameterType.FullName == "System.String")); if (par[i].Kaynak is KodMetni km) km.Parcasi = b; }
                    Birlesikler.Add(b);
                }
            }
        }
        if (doner && ad.StartsWith("get_") && buD != Hic && !buD.Bu && (EtiketTuru(h.ReturnType.Namespace, h.ReturnType.FullName))) etiket = "R:" + YontemAdi(h);
        if (doner) yigin.Push(new Deger { Tip = yeni ? h.DeclaringType : h.ReturnType is GenericParameter { Type: GenericParameterType.Method } gp && h is GenericInstanceMethod gi2 && gp.Position < gi2.GenericArguments.Count ? gi2.GenericArguments[gp.Position] : h.ReturnType, No = sonuc, Etiket = etiket, Uretici = k, Ad = ad is "ToString" or "ToUpper" or "ToLower" or "Trim" ? buD.Ad : ad is "GetString" or "Format" or "get_Item" ? buD.Ad ?? ad : yeni ? null : ad });
    }
    readonly Dictionary<string, int> _parNo = new(StringComparer.Ordinal);
    long ParNo(string yontem, int i) { if (!_parNo.TryGetValue(yontem, out var n)) _parNo[yontem] = n = _parNo.Count; return n * 64L + i; }
    bool NesneOlabilir(TypeReference t) => t.IsGenericParameter || t.FullName == "System.Object" || !t.IsValueType && t.FullName != "System.String" && Bul(t) is { } d && !BetikMi(d);
    /// <summary>Kaydedilen türün (ve içindeki türlerin) metin alanları dokunulmazdır.</summary>
    void KayitTipi(TypeReference t, int derin)
    {
        if (t == null || derin > 12) return; if (t is GenericInstanceType g) { foreach (var a in g.GenericArguments) KayitTipi(a, derin + 1); t = g.ElementType; } if (t is TypeSpecification s) { KayitTipi(s.ElementType, derin); return; } if (Bul(t) is not { } d || d.IsEnum || derin > 0 && BetikMi(d) || !_kayitli.Add(d.FullName)) return;
        for (var x = d; x != null; x = UstTip(x)) foreach (var f in x.Fields) { if (f.IsStatic || f.IsNotSerialized) continue; if (MetinTasir(f.FieldType) && f.FieldType.FullName != "System.Object") KayitAlani(AlanAdi(f)); KayitTipi(f.FieldType, derin + 1); }
    }
    readonly HashSet<string> _kayitli = new(StringComparer.Ordinal);
    MethodDefinition BulYontem(TypeDefinition t, MethodReference r)
    {
        for (var x = t; x != null; x = UstTip(x)) foreach (var y in x.Methods) if (y.Name == r.Name && y.Parameters.Count == r.Parameters.Count && !y.Parameters.Where((p, i) => p.ParameterType.Name != r.Parameters[i].ParameterType.Name).Any()) return y;
        return null;
    }

    // ---------------- sorular ----------------
    IEnumerable<TypeDefinition> Adaylar(string tip) => _tipler.TryGetValue(tip, out var tam) ? new[] { tam } : _kisaTip.TryGetValue(tip, out var l) ? l : Enumerable.Empty<TypeDefinition>();
    public override AlanBilgi Alan(string tip, string alan)
    {
        AlanBilgi b = null; bool oku = false; HashSet<Kisit> k = null;
        foreach (var a in Adaylar(tip)) for (var t = a; t != null; t = UstTip(t)) if (t.Fields.Any(f => f.Name == alan)) { b ??= new(); oku |= _okunan.Contains(t.FullName + "::" + alan); if (_ad.TryGetValue("F:" + t.FullName + "::" + alan, out var n)) { b.Kullanim |= _d[n].Sonuc; b.GeriOkunuyor |= GeriOkunuyor(n); (k ??= new()).UnionWith(KisitlarNo(n)); } break; }
        if (b != null) { b.Okunmuyor = !oku; if (k != null) b.Kisitlar = k; } return b;
    }
    public override Kullanim? Parametre(string tip, string yontem)
    {
        foreach (var a in Adaylar(tip)) for (var t = a; t != null; t = UstTip(t)) foreach (var y in t.Methods) if (y.Name == yontem && y.Parameters.Count == 1 && y.Parameters[0].ParameterType.FullName == "System.String") return _ad.TryGetValue("P:" + YontemAdi(y) + "#0", out var n) ? _d[n].Sonuc : Kullanim.Yok; return null;
    }
    public override string Neden(string tip, string alan) { foreach (var (k, v) in _ad) if (k.StartsWith("F:") && k.EndsWith("::" + alan) && Regex.IsMatch(k, @"[.:/]" + Regex.Escape(tip) + "::") && _d[v].Neden != null) return _d[v].Neden; return null; }

    // ---------------- hiç çalışmayan betikler ----------------
    readonly HashSet<string> _okunan = new(StringComparer.Ordinal), _anilan = new(StringComparer.Ordinal); readonly Dictionary<string, bool> _betikMi = new(StringComparer.Ordinal); HashSet<string> _canli;
    static TypeDefinition DisTip(TypeDefinition t) { while (t.DeclaringType != null) t = t.DeclaringType; return t; }
    bool BetikMi(TypeDefinition t)
    {
        if (_betikMi.TryGetValue(t.FullName, out var r)) return r; TypeReference u = t.BaseType; for (int i = 0; i < 20 && u != null; i++) { if (u.FullName is "UnityEngine.MonoBehaviour" or "UnityEngine.ScriptableObject") return _betikMi[t.FullName] = true; if (u.FullName == "System.Object") break; try { u = (Bul(u) ?? u.Resolve())?.BaseType; } catch (AssemblyResolutionException) { break; } } return _betikMi[t.FullName] = false;
    }
    /// <summary>
    /// Bu türün kodu oyunda çalışabilir mi. Bir Unity betiği hiçbir sahnede/prefabda yoksa ve başka hiçbir kod onu anmıyorsa (hazır paketlerin demo betikleri) çalışmaz.
    /// </summary>
    public bool Calisir(TypeDefinition t, IReadOnlySet<string> sahnede)
    {
        if (_canli == null) { _canli = new(StringComparer.Ordinal); foreach (var x in _tipler.Values) if (sahnede.Contains(x.FullName) || _anilan.Contains(x.FullName)) for (var u = x; u != null && _canli.Add(u.FullName); u = UstTip(u)) { } }
        t = DisTip(t); return !BetikMi(t) || _canli.Contains(t.FullName) || t.NestedTypes.Any(n => _canli.Contains(n.FullName));
    }
    void An(TypeReference r, MethodDefinition m)
    {
        if (r is GenericInstanceType g) { foreach (var a in g.GenericArguments) An(a, m); r = g.ElementType; } if (r is TypeSpecification s) { An(s.ElementType, m); return; } if (r == null || r.IsGenericParameter) return;
        if (Bul(r) is TypeDefinition t && DisTip(t) != DisTip(m.DeclaringType)) _anilan.Add(t.FullName);
    }

    // ---------------- Kanca: yalnız ekrana giden değeri çevirme ----------------
    /// <summary>
    /// Anahtar olarak da kullanılan metinlerin ekrana gittiği (ya da ekrana giden bir cümleye katıldığı) yerlere sözlükten çeviren küçük bir çağrı ekler.
    /// Verinin kendisi, kayıtlar ve ağ iletileri değişmez. Dönen: değişen modüller ve eklenen yer sayısı.
    /// </summary>
    public (HashSet<ModuleDefinition> degisen, int yer) KancaTak(IReadOnlyDictionary<string, string> sozluk)
    {
        var deg = new HashSet<ModuleDefinition>(); int say = 0; if (sozluk.Count == 0) return (deg, 0);
        // anahtar olarak da kullanılan ya da kısıtlı görünür düğümler ve onların aktığı her yer
        var ulas = EkranYolu();
        int ekranNo = _ad["X:ekran-oku"]; var ekran = new HashSet<int> { ekranNo }; foreach (var (a, n) in _ad) if (a.StartsWith("E:")) ekran.Add(n); foreach (var e in ekran.ToList()) if (_d[e].Hedef != null) foreach (var x in _d[e].Hedef) ekran.Add(x);
        foreach (var g in _uclar.Where(u => u.Kaynak.Any(ulas.Contains)).GroupBy(u => u.Yontem))
        {
            var ekle = new List<(Instruction yer, bool sonra)>();
            foreach (var u in g)
            {
                if (u.Ekran != null) { if (!u.Ekran.Any(ekran.Contains) || u.Kaynak.Any(ekran.Contains)) continue; }                                 // ekrandaki yazıyla karşılaştırma: iki taraf da çevrilmiş olmalı
                else if (u.Hedef >= 0) { if (_d[u.Hedef].Sonuc != Kullanim.Gorunur) continue; }                                                   // cümle yalnız ekrana gidiyorsa
                else if (u.Etiket != null && _ad.TryGetValue("E:" + u.Etiket, out var en) && _d[en].Sonuc.HasFlag(Kullanim.Anahtar)) continue;       // bu etiketten okunan yazı anahtar olarak kullanılıyor
                if (u.Son) ekle.Add((u.Tuketici, false)); else if (u.Uretici != null) ekle.Add((u.Uretici, true));
            }
            if (ekle.Count == 0) continue; var mod = g.Key.Module; var cev = KancaSinifi(mod); var govde = g.Key.Body; govde.SimplifyMacros();
            foreach (var (yer, sonra) in ekle.Distinct()) { var c = Instruction.Create(OpCodes.Call, cev); int i = govde.Instructions.IndexOf(yer); if (i < 0) continue; if (sonra) govde.Instructions.Insert(i + 1, c); else { govde.Instructions.Insert(i, c); Yonlendir(govde, yer, c); } say++; }
            govde.OptimizeMacros(); deg.Add(mod);
        }
        // metni yalnız ekrana götüren yöntemler (biçimleyen, daktilo gibi yazan ...): işlenmeden önce girişte ya da dönüşte çevrilir
        bool Uygun(string ad) => _ad.TryGetValue(ad, out var n) && Cevrilebilir(n, ulas, sozluk.Keys);
        foreach (var m in _tipler.Values.SelectMany(t => t.Methods).Where(y => y.HasBody).ToList())
        {
            var ad = YontemAdi(m); var par = m.Parameters.Where(p => p.ParameterType.FullName == "System.String" && Uygun("P:" + ad + "#" + p.Index)).ToList(); bool donus = m.ReturnType.FullName == "System.String" && Uygun("R:" + ad); if (par.Count == 0 && !donus) continue; var govde = m.Body; var cev = KancaSinifi(m.Module); govde.SimplifyMacros(); int i = 0;
            foreach (var p in par) { govde.Instructions.Insert(i++, Instruction.Create(OpCodes.Ldarg, p)); govde.Instructions.Insert(i++, Instruction.Create(OpCodes.Call, cev)); govde.Instructions.Insert(i++, Instruction.Create(OpCodes.Starg, p)); say++; }
            if (donus) foreach (var son in govde.Instructions.Where(x => x.OpCode.Code == Code.Ret).ToList()) { var c = Instruction.Create(OpCodes.Call, cev); govde.Instructions.Insert(govde.Instructions.IndexOf(son), c); Yonlendir(govde, son, c); say++; }
            govde.OptimizeMacros(); deg.Add(m.Module);
        }
        foreach (var m in deg) { var b = new MemoryStream(); using (var y = new BinaryWriter(b, new UTF8Encoding(false), true)) { y.Write(sozluk.Count); foreach (var (en, tr) in sozluk) { y.Write(en); y.Write(tr); } } m.Resources.Add(new EmbeddedResource(KancaAdi, ManifestResourceAttributes.Private, b.ToArray())); }
        return (deg, say);
    }
    const string KancaAdi = "TurkceYama.Sozluk";
    /// <summary>Yamalı modülün içindeki ekran sözlüğü (doğrulama için).</summary>
    public IEnumerable<string> KancaSozlugu() { foreach (var r in _moduller.SelectMany(m => m.Resources).OfType<EmbeddedResource>().Where(r => r.Name == KancaAdi)) { using var o = new BinaryReader(new MemoryStream(r.GetResourceData())); int n = o.ReadInt32(); while (n-- > 0) { o.ReadString(); yield return o.ReadString(); } } }

    readonly Dictionary<ModuleDefinition, MethodDefinition> _kanca = new();
    MethodDefinition KancaSinifi(ModuleDefinition m)
    {
        if (_kanca.TryGetValue(m, out var var)) return var; var ts = m.TypeSystem; var baslar = m.GetTypeReferences().GroupBy(x => x.FullName).ToDictionary(x => x.Key, x => x.First().Scope);
        TypeReference T(string uz, string ad, bool deger = false) => new(uz, ad, m, baslar.GetValueOrDefault(uz + "." + ad) ?? ts.CoreLibrary, deger);
        MethodReference Y(TypeReference tip, string ad, TypeReference doner, bool bu, params TypeReference[] p) { var r = new MethodReference(ad, doner, tip) { HasThis = bu }; foreach (var x in p) r.Parameters.Add(new ParameterDefinition(x)); return r; }
        var acik = T("System.Collections.Generic", "Dictionary`2"); acik.GenericParameters.Add(new GenericParameter("TKey", acik)); acik.GenericParameters.Add(new GenericParameter("TValue", acik)); var soz = new GenericInstanceType(acik); soz.GenericArguments.Add(ts.String); soz.GenericArguments.Add(ts.String);
        TypeReference tk = acik.GenericParameters[0], tv = acik.GenericParameters[1]; var akis = T("System.IO", "Stream"); var oku = T("System.IO", "BinaryReader"); var tur = T("System", "Type"); var asm = T("System.Reflection", "Assembly");
        var s = new TypeDefinition("TurkceYama", "Kanca", TypeAttributes.NotPublic | TypeAttributes.Abstract | TypeAttributes.Sealed | TypeAttributes.BeforeFieldInit, ts.Object); m.Types.Add(s); var d = new FieldDefinition("_s", FieldAttributes.Private | FieldAttributes.Static, soz); s.Fields.Add(d);
        var yuk = new MethodDefinition("Yukle", MethodAttributes.Private | MethodAttributes.Static | MethodAttributes.HideBySig, ts.Void); s.Methods.Add(yuk);
        {
            var g = yuk.Body; g.InitLocals = true; var vs = new VariableDefinition(soz); var va = new VariableDefinition(akis); var vo = new VariableDefinition(oku); var vn = new VariableDefinition(ts.Int32); g.Variables.Add(vs); g.Variables.Add(va); g.Variables.Add(vo); g.Variables.Add(vn); var il = g.GetILProcessor();
            var bitir = il.Create(OpCodes.Ldloc, vs); var kosul = il.Create(OpCodes.Ldloc, vn); var dongu = il.Create(OpCodes.Ldloc, vs);
            il.Emit(OpCodes.Newobj, Y(soz, ".ctor", ts.Void, true)); il.Emit(OpCodes.Stloc, vs);
            il.Emit(OpCodes.Ldtoken, s); il.Emit(OpCodes.Call, Y(tur, "GetTypeFromHandle", tur, false, T("System", "RuntimeTypeHandle", true))); il.Emit(OpCodes.Callvirt, Y(tur, "get_Assembly", asm, true)); il.Emit(OpCodes.Ldstr, KancaAdi); il.Emit(OpCodes.Callvirt, Y(asm, "GetManifestResourceStream", akis, true, ts.String)); il.Emit(OpCodes.Stloc, va);
            il.Emit(OpCodes.Ldloc, va); il.Emit(OpCodes.Brfalse, bitir); il.Emit(OpCodes.Ldloc, va); il.Emit(OpCodes.Newobj, Y(oku, ".ctor", ts.Void, true, akis)); il.Emit(OpCodes.Stloc, vo); il.Emit(OpCodes.Ldloc, vo); il.Emit(OpCodes.Callvirt, Y(oku, "ReadInt32", ts.Int32, true)); il.Emit(OpCodes.Stloc, vn); il.Emit(OpCodes.Br, kosul);
            il.Append(dongu); il.Emit(OpCodes.Ldloc, vo); il.Emit(OpCodes.Callvirt, Y(oku, "ReadString", ts.String, true)); il.Emit(OpCodes.Ldloc, vo); il.Emit(OpCodes.Callvirt, Y(oku, "ReadString", ts.String, true)); il.Emit(OpCodes.Callvirt, Y(soz, "set_Item", ts.Void, true, tk, tv)); il.Emit(OpCodes.Ldloc, vn); il.Emit(OpCodes.Ldc_I4_1); il.Emit(OpCodes.Sub); il.Emit(OpCodes.Stloc, vn);
            il.Append(kosul); il.Emit(OpCodes.Ldc_I4_0); il.Emit(OpCodes.Bgt, dongu); il.Append(bitir); il.Emit(OpCodes.Stsfld, d); il.Emit(OpCodes.Ret);
        }
        var c = new MethodDefinition("Cevir", MethodAttributes.Public | MethodAttributes.Static | MethodAttributes.HideBySig, ts.String); c.Parameters.Add(new ParameterDefinition("s", ParameterAttributes.None, ts.String)); s.Methods.Add(c);
        {
            var g = c.Body; g.InitLocals = true; var vr = new VariableDefinition(ts.String); g.Variables.Add(vr); var il = g.GetILProcessor(); var aynen = il.Create(OpCodes.Ldarg_0); var bak = il.Create(OpCodes.Ldsfld, d);
            il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Brfalse, aynen); il.Emit(OpCodes.Ldsfld, d); il.Emit(OpCodes.Brtrue, bak); il.Emit(OpCodes.Call, yuk); il.Append(bak); il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Ldloca, vr); il.Emit(OpCodes.Callvirt, Y(soz, "TryGetValue", ts.Boolean, true, tk, new ByReferenceType(tv))); il.Emit(OpCodes.Brfalse, aynen); il.Emit(OpCodes.Ldloc, vr); il.Emit(OpCodes.Ret); il.Append(aynen); il.Emit(OpCodes.Ret);
        }
        return _kanca[m] = c;
    }
    /// <summary>eski komuta atlayan dallar ve koruma blokları yeni başlangıca yönlenir.</summary>
    static void Yonlendir(MethodBody g, Instruction eski, Instruction bas)
    {
        foreach (var x in g.Instructions) { if (x == bas) continue; if (x.Operand == eski) x.Operand = bas; else if (x.Operand is Instruction[] l) for (int i = 0; i < l.Length; i++) if (l[i] == eski) l[i] = bas; }
        foreach (var e in g.ExceptionHandlers) { if (e.TryStart == eski) e.TryStart = bas; if (e.TryEnd == eski) e.TryEnd = bas; if (e.HandlerStart == eski) e.HandlerStart = bas; if (e.HandlerEnd == eski) e.HandlerEnd = bas; if (e.FilterStart == eski) e.FilterStart = bas; }
    }

    // ---------------- parçalı cümleler ----------------
    static readonly Regex Isaret = new(@"\{([A-Za-z_]\w*)\}", RegexOptions.Compiled);

    /// <summary>Parçalı cümlenin çeviriciye giden hâli: "Press {key} to jump". Değişkenler kaynak adlarıyla gösterilir.</summary>
    public static string BirlesikMetin(Birlesik b, out List<string> adlar)
    {
        adlar = new(); var sb = new StringBuilder(); var hep = string.Concat(b.Parcalar.Where(p => p.sabit != null).Select(p => p.sabit.Metin));
        foreach (var (sabit, ad, _) in b.Parcalar)
        {
            if (sabit != null) { sb.Append(sabit.Metin); adlar.Add(null); continue; }
            var a = ad ?? "value"; a = char.ToLowerInvariant(a[0]) + a[1..]; var t = a; for (int i = 2; adlar.Contains(t) || hep.Contains("{" + t + "}"); i++) t = a + i; adlar.Add(t); sb.Append('{').Append(t).Append('}');
        }
        return sb.ToString();
    }

    /// <summary>Çevrilmiş cümleyi koda yazar: parçalar yerel değişkenlere alınır, Türkçe sırayla yeniden birleştirilir.</summary>
    public static bool BirlesikYaz(Birlesik b, string ceviri, List<string> adlar)
    {
        var y = b.Yontem; var g = y.Body; var mod = y.Module; var ts = mod.TypeSystem; var par = new List<(string metin, int no)>(); int k = 0;
        foreach (Match m in Isaret.Matches(ceviri)) { int no = adlar.IndexOf(m.Groups[1].Value); if (no < 0) continue; if (m.Index > k) par.Add((ceviri[k..m.Index], -1)); par.Add((null, no)); k = m.Index + m.Length; }
        if (k < ceviri.Length) par.Add((ceviri[k..], -1)); if (par.Count(p => p.no >= 0) != adlar.Count(a => a != null)) return false;
        // yalnız parçalar yer değiştirmediyse sabitleri yerinde değiştirmek yeter; en güvenli ve en küçük değişiklik budur
        if (par.Count == b.Parcalar.Count && par.Select((p, i) => p.no >= 0 ? p.no == i : b.Parcalar[i].sabit != null).All(x => x)) { for (int i = 0; i < par.Count; i++) if (par[i].metin != null) b.Parcalar[i].sabit.Komut.Operand = par[i].metin; return true; }
        g.SimplifyMacros(); g.InitLocals = true; var il = new List<Instruction>(); MethodReference Birles(bool dizgi) { var t = dizgi ? ts.String : ts.Object; var r = new MethodReference("Concat", ts.String, ts.String) { HasThis = false }; r.Parameters.Add(new ParameterDefinition(t)); r.Parameters.Add(new ParameterDefinition(t)); return r; }
        VariableDefinition Yerel(TypeReference t) { var v = new VariableDefinition(t); g.Variables.Add(v); return v; }
        var yer = new Dictionary<int, VariableDefinition>(); VariableDefinition dizi = null;
        if (b.Dizi) { dizi = Yerel(new ArrayType(b.Parcalar[0].dizgi ? ts.String : ts.Object)); il.Add(Instruction.Create(OpCodes.Stloc, dizi)); }
        else for (int i = b.Parcalar.Count - 1; i >= 0; i--) { yer[i] = Yerel(b.Parcalar[i].dizgi ? ts.String : ts.Object); il.Add(Instruction.Create(OpCodes.Stloc, yer[i])); }
        bool ilk = true, oncekiDizgi = true;
        foreach (var (metin, no) in par)
        {
            bool dizgi = true; if (metin != null) il.Add(Instruction.Create(OpCodes.Ldstr, metin)); else { dizgi = b.Parcalar[no].dizgi; if (dizi != null) { il.Add(Instruction.Create(OpCodes.Ldloc, dizi)); il.Add(Instruction.Create(OpCodes.Ldc_I4, no)); il.Add(Instruction.Create(OpCodes.Ldelem_Ref)); } else il.Add(Instruction.Create(OpCodes.Ldloc, yer[no])); }
            if (!ilk) { il.Add(Instruction.Create(OpCodes.Call, Birles(dizgi && oncekiDizgi))); oncekiDizgi = true; } else oncekiDizgi = dizgi; ilk = false;
        }
        int yr = g.Instructions.IndexOf(b.Cagri); if (yr < 0 || par.Count == 1 && !oncekiDizgi) { g.OptimizeMacros(); return false; } var bas = il[0]; g.Instructions.RemoveAt(yr); for (int i = 0; i < il.Count; i++) g.Instructions.Insert(yr + i, il[i]);
        Yonlendir(g, b.Cagri, bas); g.OptimizeMacros(); return true;
    }

    public void Dispose() { foreach (var m in _moduller) m.Dispose(); _cozucu.Dispose(); }
}
