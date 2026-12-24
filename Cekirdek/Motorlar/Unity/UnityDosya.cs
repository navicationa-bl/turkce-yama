using System.Text;
using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Cpp2IL;
using AssetsTools.NET.Extra;

namespace TurkceYama.Motorlar.Unity;

/// <summary>
/// Unity oyun dosyalarını (level*, *.assets, data.unity3d, AssetBundle/Addressables) tür bilgisiyle açar ve değişenleri geri yazar.
/// Her nesne değiştirilmeden önce "oku → aynen yaz" denemesinden geçer: baytlar birebir aynı çıkmıyorsa o nesneye dokunulmaz
/// (yanlış tür bilgisiyle oyunu bozmak imkânsız olsun diye).
/// </summary>
public sealed class UnityDosya : IDisposable
{
    public readonly string Kok, Veri; public readonly bool Il2Cpp; public string UnitySurumu; public readonly List<string> Kaynaklar = new(); public int Bozuk;
    readonly string _gecici, _tpk; readonly Dictionary<(string, long), (string ad, string uzay)> _betikler = new(); IMonoBehaviourTemplateGenerator _uretec; readonly Baglam _b;

    public sealed class Dosya
    {
        public string Yol, Ad; public AssetsManager Am; public BundleFileInstance Paket; public readonly List<AssetsFileInstance> Varliklar = new(); public readonly Dictionary<AssetsFileInstance, int> Sira = new();
        public string GeciciPaket; public readonly HashSet<AssetsFileInstance> Degisen = new(); public int DegisenNesne; public readonly HashSet<string> Turler = new();
    }

    public static bool Paketli(string yol) { try { using var f = File.OpenRead(yol); var b = new byte[8]; return f.ReadAtLeast(b, 8, false) == 8 && Encoding.ASCII.GetString(b, 0, 7) == "UnityFS"; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } }
    public static string VeriKlasoru(string kok) { try { return Directory.GetDirectories(kok, "*_Data").FirstOrDefault(d => File.Exists(Path.Combine(d, "globalgamemanagers")) || File.Exists(Path.Combine(d, "data.unity3d")) || File.Exists(Path.Combine(d, "mainData")) || Directory.Exists(Path.Combine(d, "Managed")) || Directory.Exists(Path.Combine(d, "il2cpp_data"))); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } }

    public UnityDosya(Baglam b)
    {
        _b = b; Kok = b.Oyun.Kok; _gecici = Path.Combine(Yollar.Gecici, "unity_" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(_gecici);
        Veri = VeriKlasoru(Kok) ?? throw new InvalidOperationException("*_Data klasörü yok; Unity oyunu değil."); Il2Cpp = File.Exists(Path.Combine(Kok, "GameAssembly.dll")); _tpk = AracKutusu.HazirlaBekle("unity-siniflar", b.G, b.Iptal);
        foreach (var f in Directory.GetFiles(Veri).OrderBy(x => x)) { var ad = Path.GetFileName(f).ToLowerInvariant(); if (ad.EndsWith(".assets") || Regex.IsMatch(ad, @"^level\d+$") || ad is "maindata" or "data.unity3d" or "globalgamemanagers") Kaynaklar.Add(f); }
        foreach (var f in PaketAra()) if (!Kaynaklar.Contains(f)) Kaynaklar.Add(f);
        // betik alanları oyunun kodundan okunur (oyuncu dosyalarında tür ağacı yoktur)
        var managed = Path.Combine(Veri, "Managed");
        if (Directory.Exists(managed) && !Il2Cpp) _uretec = new MonoCecilTempGenerator(managed);
        else if (Il2Cpp)
        {
            var meta = Path.Combine(Veri, "il2cpp_data", "Metadata", "global-metadata.dat"); LibCpp2IL.Logging.LibLogger.ShowVerbose = false; LibCpp2IL.Logging.LibLogger.Writer = new Sessiz();
            if (File.Exists(meta)) _uretec = new Cpp2IlTempGenerator(b.Asil(meta), b.Orijinal(Path.Combine(Kok, "GameAssembly.dll")));
        }
    }
    /// <summary>Oyunun Unity sürümü ("2022.3.10f1"); veri dosyasının başlığından.</summary>
    public string Surum => _surum ??= SurumOku(); string _surum;
    string SurumOku()
    {
        foreach (var ad in new[] { "globalgamemanagers", "data.unity3d", "mainData", "level0" }) { var y = Path.Combine(Veri, ad); if (!File.Exists(y)) continue; using var f = File.OpenRead(_b.Asil(y)); var t = new byte[256]; int n = f.Read(t); var m = Regex.Matches(System.Text.Encoding.Latin1.GetString(t, 0, n), @"\d{1,4}\.\d+\.\d+[abfpc]\d+").LastOrDefault(); if (m != null) return m.Value; } return "";
    }
    /// <summary>IL2CPP oyunun derlenmiş kodunu ve üst verisini belleğe alır (alan şablonları ve kod çözümlemesi için).</summary>
    public bool Il2CppYukle()
    {
        if (_uretec is not Cpp2IlTempGenerator g || Surum == "") return false; if (_yuklendi) return true;
        try { var m = Regex.Match(Surum, @"^(\d+)\.(\d+)\.(\d+)"); g.SetUnityVersion(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)); g.InitializeCpp2IL(); return _yuklendi = true; }
        catch (Exception e) when (e is not OutOfMemoryException) { _b.G.Ayrinti("Oyunun derlenmiş kodu okunamadı (" + e.Message + "); alanlar adlarına göre seçilecek."); return false; }
    }
    bool _yuklendi;
    /// <summary>Unity'nin özel sakladığı yapılar (RectInt, Hash128 ...): alanları kodda gizli olduğu için şablonda boş görünürler ve ardından gelen metinler okunamaz.</summary>
    public static string SablonSure => $"{YerlesikTurler.Adet} tür şablonu {YerlesikTurler.Sure.Elapsed.TotalSeconds:0.0} sn";
    sealed class YerlesikTurler(IMonoBehaviourTemplateGenerator ic) : IMonoBehaviourTemplateGenerator
    {
        public static readonly System.Diagnostics.Stopwatch Sure = new(); public static int Adet;
        public AssetTypeTemplateField GetTemplateField(AssetTypeTemplateField t, string dll, string uzay, string ad, UnityVersion s) { Sure.Start(); Adet++; try { return Al(t, dll, uzay, ad, s); } finally { Sure.Stop(); } }
        AssetTypeTemplateField Al(AssetTypeTemplateField t, string dll, string uzay, string ad, UnityVersion s) { var r = ic.GetTemplateField(t, dll, uzay, ad, s); if (r != null) Doldur(r, 0); return r; }
        public void Dispose() { }
        /// <summary>Kütüphanenin "özel tür" listesinde bu yapılar yoktur; listede olmayan tür alanı bütünüyle atlar ve sonrası kayar. Liste kapalı olduğu için yerine genişletilmişi konur.</summary>
        static YerlesikTurler()
        {
            var t = typeof(CommonMonoTemplateHelper); System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(t.TypeHandle); if (t.GetField("specialUnityTypes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static) is not { } f || f.GetValue(null) is not string[] eski) return;
            var koy = new System.Reflection.Emit.DynamicMethod("koy", null, new[] { typeof(string[]) }, t.Module, true); var il = koy.GetILGenerator(); il.Emit(System.Reflection.Emit.OpCodes.Ldarg_0); il.Emit(System.Reflection.Emit.OpCodes.Stsfld, f); il.Emit(System.Reflection.Emit.OpCodes.Ret);
            koy.CreateDelegate<Action<string[]>>()(eski.Union(new[] { "UnityEngine.RectInt", "UnityEngine.Hash128", "UnityEngine.Rendering.SphericalHarmonicsL2", "UnityEngine.RenderingLayerMask" }).ToArray());
        }
        static void Doldur(AssetTypeTemplateField t, int derin)
        {
            if (derin > 40 || t.Children == null) return;
            foreach (var c in t.Children)
            {
                if (c.Children is { Count: > 0 }) { Doldur(c, derin + 1); continue; } if (c.HasValue) continue;
                switch (c.Type) { case "RectInt": c.Children = Alan("int", AssetValueType.Int32, "x", "y", "width", "height"); break; case "Hash128": c.Children = Alan("UInt64", AssetValueType.UInt64, "a", "b"); break; case "SphericalHarmonicsL2": c.Children = Alan("float", AssetValueType.Float, Enumerable.Range(0, 27).Select(i => "sh" + i).ToArray()); break; case "RenderingLayerMask": c.Children = Alan("unsigned int", AssetValueType.UInt32, "m_Bits"); break; }
            }
        }
        static List<AssetTypeTemplateField> Alan(string tur, AssetValueType v, params string[] ad) => ad.Select(a => new AssetTypeTemplateField { Name = a, Type = tur, ValueType = v, HasValue = true, Children = new List<AssetTypeTemplateField>(0) }).ToList();
    }
    sealed class Sessiz : LibCpp2IL.Logging.LogWriter { public override void Info(string m) { } public override void Warn(string m) { } public override void Error(string m) { } public override void Verbose(string m) { } }

    IEnumerable<string> PaketAra()
    {
        var bak = new List<string>(); var sa = Path.Combine(Veri, "StreamingAssets"); if (Directory.Exists(sa)) bak.Add(sa);
        foreach (var d in Directory.GetDirectories(Kok)) { var n = Path.GetFileName(d); if (d != Veri && !n.StartsWith("BepInEx", StringComparison.OrdinalIgnoreCase) && !n.StartsWith("TurkceYama") && !n.StartsWith("Mono") && n is not ("D3D12" or "MelonLoader")) bak.Add(d); }
        foreach (var k in bak) foreach (var f in Directory.EnumerateFiles(k, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })) if (new FileInfo(f).Length > 64 && Paketli(f)) yield return f;
    }

    AssetsManager _ortak; string _ortakSurum;
    AssetsManager YeniYonetici() { var am = new AssetsManager { UseTemplateFieldCache = true, UseMonoTemplateFieldCache = true, UseRefTypeManagerCache = true, UseQuickLookup = true }; Koy(am, "ClassPackage", _sinifPaketi ??= am.LoadClassPackage(_tpk)); if (_uretec != null) am.MonoTempGenerator = _uretec == null ? null : new YerlesikTurler(_uretec); return am; }

    // sınıf veritabanı büyüktür ve değişmez: her paket için yeniden okunmaz, yöneticiler paylaşır (kütüphanenin alanları dışarıya kapalı olduğundan yansıma ile konur)
    ClassPackageFile _sinifPaketi; readonly Dictionary<string, ClassDatabaseFile> _siniflar = new();
    static void Koy(AssetsManager am, string alan, object d) => typeof(AssetsManager).GetProperty(alan)!.SetValue(am, d);
    void SiniflariYukle(AssetsManager am, string surum) { if (_siniflar.TryGetValue(surum, out var v)) Koy(am, "ClassDatabase", v); else _siniflar[surum] = am.LoadClassDatabaseFromPackage(surum); }

    /// <summary>yer: dosyanın oyundaki yolu. Yama kuruluysa orijinali yedekten okunur, dış başvurular yine oyunun klasöründen çözülür.</summary>
    public Dosya Ac(string yer)
    {
        var olc = System.Diagnostics.Stopwatch.StartNew(); try { return Ac2(yer); } finally { AcSure += olc.Elapsed; }
    }
    public TimeSpan AcSure;
    Dosya Ac2(string yer)
    {
        var yol = _b.Asil(yer); bool paket = Paketli(yol);
        var d = new Dosya { Yol = yer, Ad = Path.GetRelativePath(Veri, yer).Replace('\\', '/'), Am = paket ? YeniYonetici() : _ortak ??= YeniYonetici() };      // düz dosyalar tek yöneticiyi paylaşır: betik şablonları (yavaş) bir kez üretilir
        try
        {
            if (paket)
            {
                var b = d.Am.LoadBundleFile(yol, false);
                if (b.file.DataIsCompressed)
                {
                    d.GeciciPaket = Path.Combine(_gecici, "p_" + Guid.NewGuid().ToString("N")); using (var y = new AssetsFileWriter(d.GeciciPaket)) b.file.Unpack(y);       // GB'lık paketler belleğe değil diske açılır
                    d.Am.UnloadAllBundleFiles(); b = d.Am.LoadBundleFile(d.GeciciPaket, false);
                }
                d.Paket = b; var adlar = b.file.GetAllFileNames(); for (int i = 0; i < adlar.Count; i++) if (b.file.IsAssetsFile(i)) { var v = d.Am.LoadAssetsFileFromBundle(b, i, false); d.Varliklar.Add(v); d.Sira[v] = i; }
            }
            else d.Varliklar.Add(d.Am.LoadAssetsFile(File.OpenRead(yol), yer, true, null));
            foreach (var v in d.Varliklar)
            {
                var s = v.file.Metadata.UnityVersion; if (!string.IsNullOrEmpty(s) && s != "0.0.0") UnitySurumu = s; if (v.file.Metadata.TypeTreeEnabled) continue;
                var sr = s == "0.0.0" ? UnitySurumu : s; if (d.Am != _ortak || _ortakSurum != sr) { SiniflariYukle(d.Am, sr); if (d.Am == _ortak) _ortakSurum = sr; } break;
            }
            return d;
        }
        catch { Kapat(d); throw; }
    }
    public void Kapat(Dosya d) { try { if (d.Am == _ortak) d.Am.UnloadAllAssetsFiles(false); else d.Am.UnloadAll(true); } catch (Exception e) when (e is IOException or ObjectDisposedException or NullReferenceException) { } if (d.GeciciPaket != null) try { File.Delete(d.GeciciPaket); } catch (IOException) { } }

    /// <summary>Paketlerdeki betikler başka paketteki MonoScript'e işaret eder: önce hepsinin adı toplanır.</summary>
    public void BetikleriTopla(Dosya d)
    {
        foreach (var v in d.Varliklar)
        {
            foreach (var i in v.file.GetAssetsOfType(AssetClassID.MonoScript)) if (Oku(d, v, i, false) is { } b) _betikler[(v.name.ToLowerInvariant(), i.PathId)] = (b["m_ClassName"].AsString, b["m_Namespace"].AsString);
            foreach (var bn in v.file.GetAssetsOfType(AssetClassID.MonoBehaviour).Select(i => i.GetScriptIndex(v.file)).Distinct()) if (bn != 0xFFFF && bn < v.file.Metadata.ScriptTypes.Count) { var p = v.file.Metadata.ScriptTypes[bn]; if (Hedef(v, p.FileId) is { } h) _sahnede.Add((h.ToLowerInvariant(), p.PathId)); }
        }
    }
    readonly HashSet<(string, long)> _sahnede = new();
    /// <summary>En az bir nesnesi (sahnede, prefabda ya da varlık olarak) bulunan betik türleri. BetikleriTopla bütün dosyalarda çağrıldıktan sonra anlamlıdır.</summary>
    public HashSet<string> SahnedekiBetikler() => _sahnede.Where(_betikler.ContainsKey).Select(k => _betikler[k]).Select(b => string.IsNullOrEmpty(b.uzay) ? b.ad : b.uzay + "." + b.ad).ToHashSet(StringComparer.Ordinal);
    internal static string Hedef(AssetsFileInstance v, int dosya) { if (dosya == 0) return v.name; if (dosya > v.file.Metadata.Externals.Count) return null; var h = v.file.Metadata.Externals[dosya - 1].PathName; return h[(h.LastIndexOfAny(new[] { '/', '\\' }) + 1)..]; }
    public string BetikAdi(AssetsFileInstance v, AssetTypeValueField b)
    {
        var s = b["m_Script"]; if (s.IsDummy || Hedef(v, s["m_FileID"].AsInt) is not { } hedef || !_betikler.TryGetValue((hedef.ToLowerInvariant(), s["m_PathID"].AsLong), out var r)) return null; return string.IsNullOrEmpty(r.uzay) ? r.ad : r.uzay + "." + r.ad;
    }

    /// <summary>Betik türünün adı, nesnesi okunmadan (dosyanın tür tablosundan).</summary>
    public string BetikAdi(AssetsFileInstance v, ushort bn)
    {
        if (bn == 0xFFFF || bn >= v.file.Metadata.ScriptTypes.Count) return null; var p = v.file.Metadata.ScriptTypes[bn]; if (Hedef(v, p.FileId) is not { } h || !_betikler.TryGetValue((h.ToLowerInvariant(), p.PathId), out var r)) return null; return string.IsNullOrEmpty(r.uzay) ? r.ad : r.uzay + "." + r.ad;
    }
    /// <summary>Nesnenin alan şablonu; veri okunmaz. Şablonu çıkarılamayan (kodu oyundan atılmış) türde null.</summary>
    public AssetTypeTemplateField Sablon(Dosya d, AssetsFileInstance v, AssetFileInfo i)
    {
        try { return d.Am.GetTemplateBaseField(v, i); } catch (Exception e) when (e is not OutOfMemoryException) { ushort bn = i.GetScriptIndex(v.file); Bozuk += v.file.GetAssetsOfType(AssetClassID.MonoBehaviour).Count(x => x.GetScriptIndex(v.file) == bn); return null; }
    }

    /// <summary>Nesneyi okur; denetle ise "oku → yaz" denemesi birebir tutmayan nesne null döner.</summary>
    public AssetTypeValueField Oku(Dosya d, AssetsFileInstance v, AssetFileInfo i, bool denetle)
    {
        AssetTypeValueField b; try { b = d.Am.GetBaseField(v, i); } catch (Exception) { Bozuk++; return null; }       // bilinmeyen sınıf: dokunulmaz
        if (b == null || b.IsDummy) return null; if (denetle && !AyniMi(v, i, b)) { Bozuk++; return null; } return b;
    }
    /// <summary>Adı başta duran varlıkların (TextAsset, Texture2D, Font ...) adı; nesnenin tamamı okunmaz.</summary>
    public string VarlikAdi(Dosya d, AssetsFileInstance v, AssetFileInfo i)
    {
        lock (v.LockReader) { var r = v.file.Reader; r.Position = i.GetAbsoluteByteOffset(v.file); int n = r.ReadInt32(); return n is <= 0 or > 300 || n + 4 > i.ByteSize ? null : Encoding.UTF8.GetString(r.ReadBytes(n)); }
    }
    static bool AyniMi(AssetsFileInstance v, AssetFileInfo i, AssetTypeValueField b)
    {
        var y = b.WriteToByteArray(false); if (y.Length > i.ByteSize || i.ByteSize - y.Length > 3 && y.Length != i.ByteSize) return false; var r = v.file.Reader; byte[] o;
        lock (v.LockReader) { r.Position = i.GetAbsoluteByteOffset(v.file); o = r.ReadBytes((int)i.ByteSize); } for (int k = 0; k < o.Length; k++) if (o[k] != (k < y.Length ? y[k] : 0)) return false; return true;
    }
    public static void Degistir(Dosya d, AssetsFileInstance v, AssetFileInfo i, AssetTypeValueField b, string tur) { i.SetNewData(b); d.Degisen.Add(v); d.DegisenNesne++; d.Turler.Add(tur); }

    /// <summary>Dokunun ya da başka bir varlığın yanındaki ham veri (.resS).</summary>
    public byte[] AkisOku(Dosya d, AssetTypeValueField sd)
    {
        if (sd.IsDummy || sd["size"].AsLong <= 0) return null; var yol = sd["path"].AsString; long ofs = sd["offset"].AsLong; int boy = (int)sd["size"].AsLong; var ad = yol[(yol.LastIndexOf('/') + 1)..];
        if (d.Paket != null) { int s = d.Paket.file.GetFileIndex(ad); if (s < 0) return null; d.Paket.file.GetFileRange(s, out long bas, out _); var r = d.Paket.file.DataReader; lock (r) { r.Position = bas + ofs; return r.ReadBytes(boy); } }
        var f = Path.Combine(Path.GetDirectoryName(d.Yol), ad); if (!File.Exists(f)) f = Path.Combine(Veri, ad); if (!File.Exists(f)) return null; using var fs = File.OpenRead(_b.Asil(f)); fs.Position = ofs; var h = new byte[boy]; fs.ReadExactly(h); return h;
    }

    /// <summary>Değişen dosyayı geçici klasöre yazar; paketlerde sıkıştırma LZ4 ile yenilenir. Dönen: hazır dosya.</summary>
    public string Yaz(Dosya d)
    {
        var hedef = Path.Combine(_gecici, "yeni_" + Guid.NewGuid().ToString("N")); if (d.Paket == null) { using var y0 = new AssetsFileWriter(hedef); d.Varliklar[0].file.Write(y0, 0); return hedef; }
        foreach (var v in d.Degisen) d.Paket.file.BlockAndDirInfo.DirectoryInfos[d.Sira[v]].SetNewData(v.file); var ham = Path.Combine(_gecici, "h_" + Guid.NewGuid().ToString("N")); using (var y = new AssetsFileWriter(ham)) d.Paket.file.Write(y, 0);
        if (new FileInfo(ham).Length > 400L << 20) { File.Move(ham, hedef, true); return hedef; }                       // çok büyük paket: sıkıştırmadan bırak
        var f = new AssetBundleFile(); using (var o = new AssetsFileReader(File.OpenRead(ham))) { f.Read(o); using var y = new AssetsFileWriter(hedef); f.Pack(y, AssetBundleCompressionType.LZ4, true, null); } File.Delete(ham); return hedef;
    }
    public string GeciciDosya(byte[] v) { var h = Path.Combine(_gecici, "yeni_" + Guid.NewGuid().ToString("N")); File.WriteAllBytes(h, v); return h; }

    /// <summary>Paketin açılmış içeriğinin CRC32'si (Unity'nin Addressables denetiminde kullandığı değer).</summary>
    public static uint PaketCrc(Dosya d)
    {
        var r = d.Paket.file.DataReader; long son = d.Paket.file.BlockAndDirInfo.DirectoryInfos.Max(i => i.Offset + i.DecompressedSize); var c = new System.IO.Hashing.Crc32(); r.Position = 0; var t = new byte[1 << 20];
        while (son > 0) { int n = r.BaseStream.Read(t, 0, (int)Math.Min(t.Length, son)); if (n <= 0) break; c.Append(t.AsSpan(0, n)); son -= n; } return c.GetCurrentHashAsUInt32();
    }
    /// <summary>Oyun dosyalarındaki bütün okuma tutamaçlarını bırakır (dosyalar taşınabilsin); geçici klasör kalır.</summary>
    public void Birak() { try { _uretec?.Dispose(); } catch (Exception e) when (e is IOException or ObjectDisposedException) { } _uretec = null; try { _ortak?.UnloadAll(true); } catch (Exception e) when (e is IOException or ObjectDisposedException or NullReferenceException) { } _ortak = null; GC.Collect(); GC.WaitForPendingFinalizers(); }
    public void Dispose() { Birak(); try { Directory.Delete(_gecici, true); } catch (IOException) { } }
}
