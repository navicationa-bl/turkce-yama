using System.Text;
using UndertaleModLib;
using UndertaleModLib.Compiler;
using UndertaleModLib.Models;
using Komut = UndertaleModLib.Models.UndertaleInstruction;

namespace TurkceYama.Motorlar.GameMaker;

/// <summary>
/// Oyunun derlenmiş koduna yazar. Kurallar:
///  - Paylaşılan metin tablosundaki hiçbir metin değiştirilmez; yalnız ilgili komut yeni bir metne yönlendirilir. Aynı sözcük başka yerde anahtar olarak duruyorsa etkilenmez.
///  - Parçalı cümle ("Press " + tuş + " to jump") tek kalıp olur: değerler araya konan ayraçlarla taşınır, ty_bicim kalıba yerleştirir. Türkçede sıra serbesttir.
///  - Araya komut eklenince bütün atlamalar ve alt işlevlerin başlangıçları yeniden hesaplanır.
/// </summary>
sealed class GmYazar
{
    readonly UndertaleData _d; readonly Dictionary<string, UndertaleString> _yeni = new(StringComparer.Ordinal); readonly Dictionary<UndertaleCode, List<(Komut sonra, Komut[] ekle)>> _ekle = new();
    public const char Ayrac = '\uE000'; public bool Islevler { get; private set; } public string Hata { get; private set; } readonly Dictionary<string, UndertaleFunction> _islev = new(StringComparer.Ordinal);
    public GmYazar(UndertaleData d) { _d = d; }
    bool Yeni23 => _d.IsVersionAtLeast(2, 3);

    UndertaleString Metin(string s) { if (_yeni.TryGetValue(s, out var u)) return u; u = new UndertaleString(s); _d.Strings.Add(u); return _yeni[s] = u; }
    /// <summary>Komutun koyduğu metni değiştirir.</summary>
    public void Degistir(Komut k, string s) => k.ValueString = new UndertaleResourceById<UndertaleString, UndertaleChunkSTRG>(Metin(s));

    // ================= yardımcı işlevler =================
    /// <summary>
    /// ty_cevir / ty_bicim ve çizim sarmalayıcılarını oyuna derler. Derlenemezse Islevler false kalır; o zaman yalnız doğrudan değiştirilebilen metinler yazılır.
    /// </summary>
    /// <param name="sozluk">Ekrana giderken çevrilecek değerler.</param>
    /// <param name="sarmal">Sarmalanacak çizim işlevleri: ad, metnin sırası, parametre sayısı.</param>
    public bool IslevleriKur(IReadOnlyDictionary<string, string> sozluk, IEnumerable<(string islev, int arg, int sayi)> sarmal)
    {
        if (_d.GeneralInfo.BytecodeVersion < 15) { Hata = "bytecode " + _d.GeneralInfo.BytecodeVersion; return false; }
        var l = sarmal.Distinct().OrderBy(x => x.islev, StringComparer.Ordinal).ThenBy(x => x.sayi).ToList(); var p = new List<(string ad, int arg, string govde)>(); string A(int i) => "argument" + i;
        var s = new StringBuilder("var _m = ds_map_create();\nglobal.ty_sozluk_harita = _m;\n"); int n = 0; foreach (var _ in sozluk) { s.Append($"ds_map_add(_m, \"@tyk{n}@\", \"@tyd{n}@\");\n"); n++; } p.Add(("ty_sozluk", 0, s.ToString()));
        p.Add(("ty_cevir", 1, $"if (!is_string({A(0)})) return {A(0)};\nif (!variable_global_exists(\"ty_sozluk_harita\")) ty_sozluk();\nif (!ds_exists(global.ty_sozluk_harita, 1)) ty_sozluk();\nif (ds_map_exists(global.ty_sozluk_harita, {A(0)})) return ds_map_find_value(global.ty_sozluk_harita, {A(0)});\nreturn {A(0)};\n"));
        // kalıptaki U+E001, U+E002 … yerlerine değerleri koyar; değerin kendisi de sözlükteyse Türkçesi
        p.Add(("ty_bicim", 2, $"var _k, _h, _i, _p, _v;\n_k = {A(0)};\n_h = string({A(1)}) + chr(57344);\n_i = 0;\nwhile (string_length(_h) > 0)\n{{\n    _p = string_pos(chr(57344), _h);\n    _v = ty_cevir(string_copy(_h, 1, _p - 1));\n    _h = string_delete(_h, 1, _p);\n    _k = string_replace_all(_k, chr(57345 + _i), _v);\n    _i += 1;\n}}\nreturn _k;\n"));
        foreach (var (islev, arg, sayi) in l) { var ar = string.Join(", ", Enumerable.Range(0, sayi).Select(i => i == arg ? $"ty_cevir({A(i)})" : A(i))); p.Add(($"ty_{sayi}_{islev}", sayi, $"return {islev}({ar});\n")); }
        int eskiMetin = _d.Strings.Count, kn = _d.Code.Count, sn = _d.Scripts.Count, gn = _d.GlobalInitScripts?.Count ?? 0, ln = _d.CodeLocals?.Count ?? 0, fn = _d.Functions.Count, vn = _d.Variables.Count;
        // derleme yarıda kalırsa eklenen boş girdiler oyunda bırakılmaz
        bool Vazgec(string h) { Hata = h; void Kis<T>(IList<T> l, int n) { if (l != null) while (l.Count > n) l.RemoveAt(l.Count - 1); } Kis(_d.Code, kn); Kis(_d.Scripts, sn); Kis(_d.GlobalInitScripts, gn); Kis(_d.CodeLocals, ln); Kis(_d.Functions, fn); Kis(_d.Variables, vn); return false; }
        try
        {
            var g = new CodeImportGroup(_d);
            if (Yeni23) g.QueueReplace("gml_GlobalScript_ty_turkce", string.Join("\n", p.Select(x => $"function {x.ad}({string.Join(", ", Enumerable.Range(0, x.arg).Select(i => "a" + i))})\n{{\n{System.Text.RegularExpressions.Regex.Replace(x.govde, @"argument(\d+)", "a$1")}}}\n")));
            else foreach (var (ad, _, govde) in p) { g.QueueReplace("gml_Script_" + ad, govde); }
            var r = g.Import(false); if (!r.Successful) return Vazgec(r.PrintAllErrors(true));
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return Vazgec(e.Message); }
        // yer tutucular: metinler GML kaçış kurallarından geçmeden doğrudan tabloya yazılır
        var yer = new Dictionary<string, string>(StringComparer.Ordinal); n = 0; foreach (var (e, t) in sozluk) { yer[$"@tyk{n}@"] = e; yer[$"@tyd{n}@"] = t; n++; } for (int i = eskiMetin; i < _d.Strings.Count; i++) if (yer.TryGetValue(_d.Strings[i].Content, out var y)) _d.Strings[i].Content = y;
        if (Yeni23) { var gi = _d.GlobalInitScripts; var bizim = gi.FirstOrDefault(x => x.Code?.Name?.Content == "gml_GlobalScript_ty_turkce"); if (bizim != null && gi.IndexOf(bizim) > 0) { gi.Remove(bizim); gi.Insert(0, bizim); } }
        foreach (var (ad, _, _) in p) { var f = _d.Functions.ByName((Yeni23 ? "gml_Script_" : "") + ad) ?? _d.Functions.EnsureDefined((Yeni23 ? "gml_Script_" : "") + ad, _d.Strings); _islev[ad] = f; }
        return Islevler = true;
    }
    /// <summary>Çizim çağrısını Türkçeleyen sarmalayıcıya yönlendirir.</summary>
    public bool Sarmala(Komut k, string islev, int sayi) { if (!Islevler || !_islev.TryGetValue($"ty_{sayi}_{islev}", out var f)) return false; k.ValueFunction = f; return true; }

    // ================= parçalı cümleler =================
    /// <summary>Kodda korumalı bölge (try/catch) varsa komut adresleri veri olarak durur: araya komut eklenmez.</summary>
    public static bool AraEklenir(UndertaleCode c) => !c.Instructions.Any(k => k.Kind == Komut.Opcode.Call && k.ValueFunction?.Name?.Content?.StartsWith("@@try") == true);

    /// <summary>
    /// Zinciri kalıba çevirir. dilim: zincirin parçaları sırasıyla (metin sabiti ya da değer). kalip: içinde U+E001… yer tutucuları olan Türkçe cümle.
    /// </summary>
    public bool Birlestir(GmlAnaliz.Birlesik b, string kalip)
    {
        if (!Islevler || b.Toplam == null) return false; int deger = 0, kalan = b.Parcalar.Count(p => p.sabit == null); bool ayracVar = true;
        foreach (var (sabit, _, _) in b.Parcalar) { if (sabit == null) { deger++; kalan--; ayracVar = false; continue; } bool ara = deger > 0 && kalan > 0 && !ayracVar; Degistir(sabit.Komut, ara ? Ayrac.ToString() : ""); if (ara) ayracVar = true; }
        bool degisken = b.Toplam.Type1 == Komut.DataType.Variable || b.Toplam.Type2 == Komut.DataType.Variable; var k = new List<Komut>(); Komut Conv(Komut.DataType a, Komut.DataType c) => new() { Kind = Komut.Opcode.Conv, Type1 = a, Type2 = c };
        if (!degisken) k.Add(Conv(Komut.DataType.String, Komut.DataType.Variable)); k.Add(new Komut { Kind = Komut.Opcode.Push, Type1 = Komut.DataType.String, ValueString = new UndertaleResourceById<UndertaleString, UndertaleChunkSTRG>(Metin(kalip)) }); k.Add(Conv(Komut.DataType.String, Komut.DataType.Variable));
        k.Add(new Komut { Kind = Komut.Opcode.Call, Type1 = Komut.DataType.Int32, ValueFunction = _islev["ty_bicim"], ArgumentsCount = 2 }); if (!degisken) k.Add(Conv(Komut.DataType.Variable, Komut.DataType.String)); SonrasinaEkle(b.Kod, b.Toplam, k.ToArray()); return true;
    }
    /// <summary>Arada sabit bulunmayan ardışık değerler tek yer tutucudur.</summary>
    public static int YerTutucuSayisi(GmlAnaliz.Birlesik b) { int n = 0; bool once = false; foreach (var p in b.Parcalar) { if (p.sabit == null) { if (!once) n++; once = true; } else once = false; } return n; }

    public void SonrasinaEkle(UndertaleCode c, Komut sonra, params Komut[] ekle) => (_ekle.TryGetValue(c, out var l) ? l : _ekle[c] = new()).Add((sonra, ekle));

    static bool Atlar(Komut k) => k.Kind is Komut.Opcode.B or Komut.Opcode.Bt or Komut.Opcode.Bf or Komut.Opcode.PushEnv || k.Kind == Komut.Opcode.PopEnv && !k.JumpOffsetPopenvExitMagic;
    /// <summary>Bekleyen eklemeleri yapar; atlamalar hedef komutlarını, alt işlevler başlangıç komutlarını korur.</summary>
    public void Uygula()
    {
        foreach (var (c, l) in _ekle)
        {
            var eski = c.Instructions.ToList(); var adres = new int[eski.Count + 1]; var sira = new Dictionary<int, int>(eski.Count + 1); for (int i = 0; i < eski.Count; i++) { sira[adres[i]] = i; adres[i + 1] = adres[i] + (int)eski[i].CalculateInstructionSize(); } sira[adres[^1]] = eski.Count;
            var hedef = new List<(int kaynak, int hedef)>(); for (int i = 0; i < eski.Count; i++) if (Atlar(eski[i])) hedef.Add((i, sira.TryGetValue(adres[i] + eski[i].JumpOffset, out var h) ? h : throw new InvalidDataException($"{c.Name.Content}: atlama komut ortasına düşüyor")));
            var alt = c.ChildEntries.Select(x => (x, sira.TryGetValue((int)x.Offset / 4, out var h) ? h : throw new InvalidDataException($"{c.Name.Content}: alt işlev komut ortasında başlıyor"))).ToList();
            var ek = l.ToLookup(x => x.sonra, x => x.ekle, ReferenceEqualityComparer.Instance as IEqualityComparer<Komut>); var yeni = new List<Komut>(eski.Count + l.Sum(x => x.ekle.Length)); var yeniSira = new int[eski.Count + 1]; for (int i = 0; i < eski.Count; i++) { yeniSira[i] = yeni.Count; yeni.Add(eski[i]); foreach (var e in ek[eski[i]]) yeni.AddRange(e); } yeniSira[eski.Count] = yeni.Count;
            var ya = new int[yeni.Count + 1]; for (int i = 0; i < yeni.Count; i++) ya[i + 1] = ya[i] + (int)yeni[i].CalculateInstructionSize();
            foreach (var (k, h) in hedef) eski[k].JumpOffset = ya[yeniSira[h]] - ya[yeniSira[k]]; foreach (var (x, h) in alt) x.Offset = (uint)ya[yeniSira[h]] * 4; c.Instructions.Clear(); c.Instructions.AddRange(yeni); c.UpdateLength();
        }
        _ekle.Clear();
    }
}
