using System.Text.RegularExpressions;

namespace TurkceYama.Motorlar.Kod;

/// <summary>Belki: yalnız kesin olmayan bir bağlantı üzerinden (hangi nesnenin değişkeni olduğu bilinmeyen erişim) anahtara ulaşıyor.</summary>
[Flags] public enum Kullanim { Yok = 0, Gorunur = 1, Anahtar = 2, Belki = 4 }

public enum KisitTur
{
    /// <summary>Kod metni bu sabitle karşılaştırıyor: yalnız buna eşit değer dokunulmazdır.</summary>
    Esit,
    /// <summary>Kod metnin içinde bunu arıyor.</summary>
    Iceren,
    /// <summary>Kod metindeki bu parçanın yerine değer koyuyor: çeviride aynen kalmalı.</summary>
    Koru,
    /// <summary>Kod metni bu ayırıcıdan bölüyor: çeviride aynı sayıda olmalı.</summary>
    Bol,
    /// <summary>Kod metni harf harf okurken bu harfte başka bir iş yapıyor (bekleme, renk, satır sonu).</summary>
    Harf,
    /// <summary>Bu harf ekranda satır sonu olarak çiziliyor.</summary>
    Satir,
}
public readonly record struct Kisit(KisitTur Tur, string Deger);

/// <summary>Çağrılan yöntemin imzası (IL'den ya da makine kodundan okunmuş olabilir).</summary>
public sealed class Imza
{
    public string Tip = "", Uzay = "", Kisa = "", Ad = ""; public string[] Param = Array.Empty<string>();
    public bool Statik, Kurucu, Doner;
    /// <summary>Dönüş türü / bildiren tür metin taşıyabilir mi.</summary>
    public bool DonerTasir, TipTasir;
    /// <summary>Sözlüğün değerleri metin mi (Dictionary&lt;string,string&gt;).</summary>
    public bool DegerMetin;
}

/// <summary>
/// Oyun kodunda metinlerin NEREYE aktığını izleyen çizge. Her metin alanı, kod içi metin, parametre ve ara değişken bir düğümdür; atama,
/// parametre geçişi, string.Concat/Format gibi işlemler düğümleri bağlar. Sonunda her düğüm için:
///   Görünür : ekrana yazılıyor mu (Text.text, TMP_Text.SetText, GUI.Label, SpriteBatch.DrawString ...)
///   Anahtar : kodun işleyişinde kullanılıyor mu (sözlük anahtarı, sahne/kaynak adı, AĞ iletisi, kayıt dosyası ...)
///   Kısıt   : yalnız belli değerleri ilgilendiren kullanımlar (== "Boss", Replace("NAME", ad), Split(';') ...)
/// "Görünür VE anahtar değil" olan metinler doğrudan çevrilir; ağdan giden ya da anahtar olan metin değişmediği için oyun mantığı ve
/// çevrimiçi hizmetler etkilenmez.
/// </summary>
public abstract class MetinAkisi
{
    protected sealed class Dugum { public Kullanim Damga, Sonuc; public HashSet<int> Hedef, Kisit; /** Hedef'in kesin olmayan bölümü */ public HashSet<int> Zayif; public string Neden, Sabit; /** içine koddan başka yerden (sahne, dosya, ağ) veri gelebilir */ public bool Dis; /** ağa, dosyaya, sahne/kaynak yükleyiciye gidiyor: yanlış değer oyunu bozar (yalnız arama yapan sözlükler değil) */ public bool Sert; /** metnin tek bir harfi: harfle yapılan arama ve karşılaştırma metnin bütününü bağlamaz */ public bool Harf; }
    /// <summary>Yığındaki/yazmaçtaki değer: düğümleri ve (biliniyorsa) nereden geldiği.</summary>
    protected sealed class Deger
    {
        public int[] No; public string Sabit, Ad; public int? Sayi; public bool Bos;
        /// <summary>Metin bileşeni tutan alanın adı ("F:Menu::titleLabel"): o etikete yazılan ile ondan okunan birbirine bağlanır.</summary>
        public string Etiket;
        public Dictionary<int, Deger> Dizi; public List<char> Harfler; public object Islev, Kaynak, Uretici;
        /// <summary>Durağan türü ve (doğrudan bir parametreyse) hangi parametre olduğu.</summary>
        public object Tip; public long Par = -1; /** "this" */ public bool Bu;
        /// <summary>Değer bir dizi/sözlük olabilir: hangi düğümün kaçıncı derinliğindeki öğeleri (GameMaker).</summary>
        public (int t, int s)[] Kap;
    }
    protected static readonly Deger Hic = new();

    protected readonly List<Dugum> _d = new(); protected readonly Dictionary<string, int> _ad = new(StringComparer.Ordinal); protected string _neden;
    readonly HashSet<string> _karsilastirilan = new(StringComparer.Ordinal); readonly List<(string sabit, int[] diger)> _ciftler = new(); readonly List<(int[] a, int[] b, bool esit, string neden)> _ikili = new();
    readonly List<Kisit> _kisitlar = new(); readonly Dictionary<Kisit, int> _kisitNo = new(); readonly int _ekranOku, _girdiOku;
    protected MetinAkisi() { _ekranOku = No("X:ekran-oku"); _girdiOku = No("X:girdi-oku"); }

    // ---------------- düğümler ----------------
    protected int No(string ad) { if (_ad.TryGetValue(ad, out var n)) return n; _d.Add(new Dugum { Dis = ad[0] is 'F' or 'X' or 'E' or 'D' }); return _ad[ad] = _d.Count - 1; }
    /// <summary>Kodda kurulan durağan alan: sahneden/dosyadan veri almaz.</summary>
    protected int NoDuragan(string ad) { int n = No(ad); _d[n].Dis = false; return n; }
    protected int Yeni() { _d.Add(new Dugum()); return _d.Count - 1; }
    protected void Bagla(int a, int b) { if (a == b) return; var d = _d[a]; if (!(d.Hedef ??= new()).Add(b)) d.Zayif?.Remove(b); }
    /// <summary>Kesin olmayan bağlantı: görünürlük geçer, "anahtar" yalnız "belki" olarak geçer.</summary>
    protected void Bagla(int a, int b, bool zayif) { if (!zayif) Bagla(a, b); else if (a != b && (_d[a].Hedef ??= new()).Add(b)) (_d[a].Zayif ??= new()).Add(b); }
    protected void Bagla(int[] a, int b) { if (a != null) foreach (var x in a) Bagla(x, b); }
    protected void Damgala(int[] a, Kullanim k) { if (a != null) foreach (var x in a) { _d[x].Damga |= k; if (k == Kullanim.Anahtar) _d[x].Neden ??= _neden; } }
    protected void Kisitla(int[] a, KisitTur t, string s) { if (a == null || string.IsNullOrEmpty(s)) return; var k = new Kisit(t, s); if (!_kisitNo.TryGetValue(k, out var n)) { _kisitlar.Add(k); _kisitNo[k] = n = _kisitlar.Count - 1; } foreach (var x in a) (_d[x].Kisit ??= new()).Add(n); }
    /// <summary>Metnin tek harfine (ya da birkaç harflik parçasına) konan "== '^'" kısıtı, metnin bütünü için "içinde ^ varsa kod onu özel okuyor" demektir.</summary>
    HashSet<int> HarfKisitlari(HashSet<int> k)
    {
        var r = new HashSet<int>(); foreach (var i in k) { var x = _kisitlar[i]; if (x.Tur == KisitTur.Harf) r.Add(i); if (x.Tur is not (KisitTur.Esit or KisitTur.Iceren) || x.Deger.Length is 0 or > 4) continue; var y = new Kisit(x.Deger.Length > 1 && x.Deger.All(char.IsLetter) ? KisitTur.Iceren : KisitTur.Harf, x.Deger); if (!_kisitNo.TryGetValue(y, out var n)) { _kisitlar.Add(y); _kisitNo[y] = n = _kisitlar.Count - 1; } r.Add(n); } return r;
    }
    protected static int[] Birlestir(int[] a, int[] b) => a == null ? b : b == null ? a : a.Union(b).ToArray();
    protected static int[] Topla(Deger[] arg, int[] bu) { var s = bu; foreach (var a in arg) s = Birlestir(s, a.No); return s; }
    /// <summary>Girdilerin aktığı yeni bir ara düğüm (birleştirme, biçimleme): sonucun kullanımı girdilerden ayrı bilinir.</summary>
    protected int[] Akit(params int[][] girdi) { if (girdi.All(g => g == null)) return null; int n = Yeni(); foreach (var g in girdi) Bagla(g, n); return new[] { n }; }

    // ---------------- çağrıların anlamı ----------------
    static readonly HashSet<string> Aktaran = new(StringComparer.Ordinal)
    {
        "Concat", "Format", "Join", "Replace", "ToUpper", "ToUpperInvariant", "ToLower", "ToLowerInvariant", "Trim", "TrimEnd", "TrimStart", "Substring", "Insert", "Remove", "PadLeft", "PadRight", "ToString", "Copy", "Intern", "get_Chars", "ToCharArray", "Clone",
        "AppendFormat", "AppendLine", "Append", "AppendJoin", "get_Item", "ToArray", "ToList", "GetEnumerator", "get_Current", "First", "FirstOrDefault", "Last", "LastOrDefault", "ElementAt", "Where", "Select", "Reverse", "Dequeue", "Pop", "Peek", "get_Value", "get_Values", "GetValueOrDefault", "AsEnumerable", "OrderBy", "Skip", "Take", "op_Implicit", "get_Result", "GetValue",
    };
    static readonly string[] AgUzayi = { "Photon", "Mirror", "FishNet", "Unity.Netcode", "Fusion", "Steamworks", "Facepunch", "Heathen", "Unity.Services", "Unity.Networking", "UnityEngine.Networking", "PlayFab", "Epic.OnlineServices", "System.Net", "LiteNetLib", "Lidgren", "Firebase", "Nakama", "Colyseus", "SocketIO", "WebSocket" };
    protected static string Ozne(string ad) { ad = Regex.Replace(ad ?? "", @"^(?:get_|Get|get|<)|>k__BackingField$|^m_|^_+", ""); return Regex.IsMatch(ad, @"^[A-Za-z]\w*$") ? ad : null; }
    /// <summary>Metin gösteren bileşen türü mü (TextMeshPro, uGUI, UI Toolkit, TextMesh).</summary>
    protected static bool EtiketTuru(string uzay, string tip) => uzay is "TMPro" or "UnityEngine.UI" or "UnityEngine.UIElements" || tip is "UnityEngine.TextMesh" or "UnityEngine.GUIText";
    /// <summary>Oyunun kendi içindeki metin bileşenleri (NGUI UILabel, tk2dTextMesh, SuperTextMesh, TextAnimator ...).</summary>
    protected static bool KendiEtiketi(string tip, string ad) => ad is "set_text" or "set_Text" or "SetText" or "ShowText" && Regex.IsMatch(tip, "Label|Text|Typewriter");

    // ---------------- kayıt dosyaları ----------------
    static readonly string[] KayitUzayi = { "Newtonsoft", "System.Text.Json", "System.Runtime.Serialization", "System.Xml", "Sirenix", "OdinSerializer", "MessagePack", "MemoryPack", "ProtoBuf", "FullSerializer", "LitJson", "BayatGames", "Unity.Serialization" };
    /// <summary>
    /// Verilen nesneyi dosyaya/ağa yazılacak biçime çeviren yöntem mi (JsonUtility.ToJson, BinaryFormatter.Serialize, ES3.Save ...). Böyle yazılan türlerdeki
    /// metinler oyuncunun eski kayıtlarında İngilizce durur; veri değişirse kayıt oyunla uyuşmaz.
    /// </summary>
    protected static bool KaydediciMi(string uzay, string tip, string ad) =>
        ad.StartsWith("ToJson", StringComparison.OrdinalIgnoreCase) || ad.StartsWith("Serialize") && KayitUzayi.Any(u => uzay.StartsWith(u, StringComparison.Ordinal)) || ad is "WriteObject" or "FromObject" && KayitUzayi.Any(u => uzay.StartsWith(u, StringComparison.Ordinal))
        || ad is "Save" or "SaveRaw" or "Write" && tip.StartsWith("ES3") || ad == "Save" && tip is "SaveGame" or "QuickSave" or "BinarySaver";
    /// <summary>Kaydedilen nesnenin geçtiği parametreler ve oyunun kendi yöntemlerine verilen nesne türleri: SaveSystem.Save(object veri) gibi sarmalayıcılar da izlenir.</summary>
    protected readonly HashSet<long> _kayitPar = new(); protected readonly List<(long hedef, object tip, long kaynak)> _nesneArg = new(); protected readonly HashSet<object> _kayitTip = new();
    protected void KayitCoz()
    {
        for (bool d = true; d;) { d = false; foreach (var (h, t, k) in _nesneArg) if (_kayitPar.Contains(h)) { if (t != null) _kayitTip.Add(t); if (k >= 0 && _kayitPar.Add(k)) d = true; } } _nesneArg.Clear();
    }
    protected void KayitAlani(string dugum) { int n = No(dugum); _d[n].Damga |= Kullanim.Anahtar; _d[n].Sert = true; _d[n].Neden ??= "kayıt dosyasına yazılıyor"; }

    static bool BosMu(Deger d) => d.Bos || d.Sabit != null && d.Sabit.Trim().Length == 0;
    /// <summary>
    /// İki metnin karşılaştırılması. Sabitle karşılaştırma yalnız o değeri bağlar; iki değişkenin karşılaştırılması çizge tamamlanınca değerlendirilir
    /// (biri ötekinin kopyasıysa ya da ekrandaki yazı kaynağıyla karşılaştırılıyorsa zararsızdır).
    /// </summary>
    protected void Karsilastir(Deger x, Deger y, bool esit)
    {
        if (BosMu(x) || BosMu(y) || x.Sabit != null && y.Sabit != null) return;
        if (x.Sabit != null || y.Sabit != null)
        {
            var d = y.Sabit != null ? x : y; var s = y.Sabit ?? x.Sabit; Damgala((y.Sabit != null ? y : x).No, Kullanim.Anahtar);
            if (x.Sabit != null && !esit) Damgala(d.No, Kullanim.Anahtar); else Kisitla(d.No, esit ? KisitTur.Esit : KisitTur.Iceren, s); if (d.No != null) _ciftler.Add((s, d.No));
        }
        else if (x.No != null && y.No != null) _ikili.Add((x.No, y.No, esit, _neden)); else Damgala(x.No ?? y.No, Kullanim.Anahtar);
    }

    /// <summary>Sistem/Unity/üçüncü taraf yönteminin çağrılması: girdileri damgalar, sonucun düğümlerini döndürür. Oyunun kendi yöntemleri okuyucuda bağlanır.</summary>
    protected int[] CagriAnlami(Imza h, Deger buD, Deger[] deg)
    {
        int n = deg.Length; int[] bu = buD.No, sonuc = null; string tn = h.Tip, uzay = h.Uzay, ad = h.Ad; void Hepsi(Kullanim kk, bool sert = false) { foreach (var a in deg) { Damgala(a.No, kk); if (sert && a.No != null) foreach (var x in a.No) _d[x].Sert = true; } }
        if (ad == "ToString" && n > 0) return bu;                                // "N0", "mm\\:ss" gibi biçim dizgileri metin değildir
        if (ad == "SetRichPresence" || uzay.StartsWith("Discord")) return null;   // arkadaş listesinde görünen durum yazısı: işleyişi etkilemez
        if (AgUzayi.Any(a => uzay.StartsWith(a, StringComparison.Ordinal))) { Hepsi(Kullanim.Anahtar, true); return null; }
        if (EtiketTuru(uzay, tn))
        {
            bool girdi = h.Kisa.Contains("InputField");
            if (ad is "set_text" or "SetText" or "set_tooltip" or "AddOptions" or "SetTextWithoutNotify" or "set_label" || h.Kurucu && h.Kisa is "OptionData" or "Label" or "Button" or "Toggle") { Hepsi(Kullanim.Gorunur); if (buD.Etiket != null) foreach (var a in deg) Bagla(a.No, No("E:" + buD.Etiket)); return null; }
            if (ad is "get_text" or "GetParsedText") return buD.Etiket != null ? new[] { No("E:" + buD.Etiket), girdi ? _girdiOku : _ekranOku } : new[] { girdi ? _girdiOku : _ekranOku };
            return h.Doner && h.DonerTasir ? Topla(deg, bu) : null;
        }
        if (tn is "UnityEngine.GUI" or "UnityEngine.GUILayout" or "UnityEngine.GUIContent" || ad == "DrawString" && uzay.StartsWith("Microsoft.Xna.Framework")) { Hepsi(Kullanim.Gorunur); return null; }
        if (ad == "MeasureString" && uzay.StartsWith("Microsoft.Xna.Framework")) return null;
        if (tn is "UnityEngine.Debug" or "System.Console" or "System.Diagnostics.Debug" or "System.Diagnostics.Trace" || tn.EndsWith("Exception")) return null;
        if (tn == "System.String" && ad is "op_Equality" or "op_Inequality" or "Equals" or "Compare" or "CompareTo" or "CompareOrdinal" or "Contains" or "StartsWith" or "EndsWith" or "IndexOf" or "LastIndexOf")
        {
            bool esit = ad is "op_Equality" or "op_Inequality" or "Equals" or "Compare" or "CompareTo" or "CompareOrdinal"; var x = h.Statik ? n > 0 ? deg[0] : Hic : buD; int yi = h.Statik ? 1 : 0; if (yi >= n) return null;
            if (h.Param[yi] == "System.Char") return null;                        // tek harf aramak (etiket başı '<' gibi) çeviriyi bağlamaz
            Karsilastir(x, deg[yi], esit); return null;
        }
        if (tn == "System.String" && ad is "GetHashCode" or "IndexOfAny" || ad == "ComputeStringHash") return null;     // switch: ardından gelen == zaten değerleri bağlar
        if (tn == "System.String" && ad == "Split")
        {
            if (n > 0 && deg[0].Sayi is int c and > 0 and < 65536) Kisitla(bu, KisitTur.Bol, ((char)c).ToString()); else if (n > 0 && deg[0].Harfler != null) foreach (var c2 in deg[0].Harfler) Kisitla(bu, KisitTur.Bol, c2.ToString());
            else if (n > 0 && deg[0].Sabit != null) Kisitla(bu, KisitTur.Bol, deg[0].Sabit); else if (n > 0 && deg[0].Dizi != null) foreach (var x in deg[0].Dizi.Values) if (x.Sabit != null) { Kisitla(bu, KisitTur.Bol, x.Sabit); Damgala(x.No, Kullanim.Anahtar); }
            if (n > 0) Damgala(deg[0].No, Kullanim.Anahtar); return bu;
        }
        if (tn.StartsWith("System.Text.RegularExpressions.Regex"))
        {
            // metinde kalıp arayıp değiştirmek (etiket ayıklama, değişken doldurma) zararsızdır; kalıbın kendisi ve kelime arayan kalıplar değil
            var kalip = h.Statik ? n > 1 ? deg[1] : Hic : h.Kurucu ? n > 0 ? deg[0] : Hic : Hic; Damgala(kalip.No, Kullanim.Anahtar); if (h.Kurucu || n == 0) return null; if (ad == "Replace") return Akit(deg[0].No, deg[^1].No == kalip.No ? null : deg[^1].No);
            if (ad is "IsMatch" or "Match" or "Matches" && kalip.Sabit != null && Regex.IsMatch(Regex.Replace(kalip.Sabit, @"\\.|\[[^\]]*\]|\(\?[^)]*>?", " "), "[A-Za-z]{3,}")) Damgala(deg[0].No, Kullanim.Anahtar); return h.Doner ? deg[0].No : null;
        }
        if (ad is "Parse" or "TryParse" && tn != "System.Enum") return null;      // sayı okuma: sayı olmayan metin zaten okunamaz
        if (ad is "Equals" or "op_Equality" or "Parse" or "TryParse") { Hepsi(Kullanim.Anahtar, ad == "Parse"); Damgala(bu, ad == "Equals" ? Kullanim.Anahtar : Kullanim.Yok); return null; }
        if (uzay.StartsWith("System.Collections") || tn.StartsWith("System.Linq"))
        {
            bool sozluk = h.Kisa.Contains("Dictionary") || h.Kisa.Contains("Hashtable") || h.Kisa.Contains("SortedList");
            if (sozluk && n > 0 && ad is "get_Item" or "set_Item" or "Add" or "TryAdd" or "TryGetValue" or "ContainsKey" or "Remove" or "GetValueOrDefault")
            {
                bool koy = ad is "Add" or "set_Item" or "TryAdd"; if (bu == null || deg[0].No == null) Damgala(deg[0].No, Kullanim.Anahtar);
                else foreach (var b in bu) { int kk = No("K:" + b); if (koy) { Bagla(deg[0].No, kk); _konan.Add((kk, _yontemNo)); if (ad == "Add") _d[kk].Neden ??= _neden; if (ad == "Add") _kesinEkle.Add(kk); } else _aramalar.Add((deg[0].No, kk, _donus, _yontemNo, _neden)); }
                if (n > 1 && bu != null) foreach (var b in bu) { if (ad == "TryGetValue") { if (deg[1].No != null) foreach (var o in deg[1].No) Bagla(b, o); } else Bagla(deg[1].No, b); }
                return bu;
            }
            if (n >= 1 && bu is { Length: > 0 } && deg[0].No != null && ad is "Contains" or "IndexOf" or "Remove") { foreach (var b in bu) _aramalar.Add((deg[0].No, b, _donus, _yontemNo, _neden)); return null; }
            if (ad is "Contains" or "IndexOf" or "Remove" or "Distinct" or "GroupBy" or "Any" && n > 1 || tn.StartsWith("System.Linq") && ad == "Contains") { Hepsi(Kullanim.Anahtar); return h.Doner ? bu : null; }
            if (bu != null && ad is "Add" or "AddRange" or "Insert" or "Enqueue" or "Push" or "set_Item" or "AddFirst" or "AddLast") foreach (var a in deg) foreach (var b in bu ?? Array.Empty<int>()) Bagla(a.No, b);
            if (h.Kurucu) { if (!h.TipTasir) return null; sonuc = new[] { Yeni() }; foreach (var a in deg) Bagla(a.No, sonuc[0]); return sonuc; } return !h.Doner ? null : tn.StartsWith("System.Linq") ? Topla(deg, bu) : bu;
        }
        if (tn == "System.Text.StringBuilder" || tn.Contains("InterpolatedStringHandler"))
        {
            if (h.Kurucu) { sonuc = new[] { Yeni() }; foreach (var a in deg) Bagla(a.No, sonuc[0]); return sonuc; } if (ad == "Replace" && n >= 2) { if (deg[0].Sabit != null) Kisitla(bu, KisitTur.Koru, deg[0].Sabit); Damgala(deg[0].No, Kullanim.Anahtar); if (bu != null) foreach (var b in bu) Bagla(deg[1].No, b); return bu; }
            if (bu != null && ad != "Equals") foreach (var a in deg) foreach (var b in bu) Bagla(a.No, b); return bu;
        }
        if (tn == "System.String" || tn.StartsWith("System.Nullable") || tn.StartsWith("System.Runtime.CompilerServices") && ad is "GetResult" or "GetAwaiter")
        {
            if (ad == "Replace" && n >= 2) { if (h.Param[0] == "System.String") { if (deg[0].Sabit != null) Kisitla(bu, KisitTur.Koru, deg[0].Sabit); Damgala(deg[0].No, Kullanim.Anahtar); return Akit(bu, deg[1].No); } return bu; }
            if (ad is "IsNullOrEmpty" or "IsNullOrWhiteSpace" or "get_Length") return null;
            if (ad is "Concat" or "Format" or "Join" or "Insert") return Akit(deg.Select(x => x.No).Append(bu).ToArray()); return Aktaran.Contains(ad) || h.Kurucu ? Topla(deg, bu) : null;
        }
        if (uzay.StartsWith("UnityEngine.Localization") || uzay.StartsWith("I2.")) { Hepsi(Kullanim.Anahtar); return null; }
        if (uzay.StartsWith("UnityEngine") || uzay.StartsWith("System.IO") || uzay.StartsWith("Newtonsoft") || uzay.StartsWith("System.Xml") || uzay.StartsWith("System.Text.Json") || uzay.StartsWith("System.Reflection") || uzay.StartsWith("System.Security") || uzay.StartsWith("FMOD") || uzay.StartsWith("Microsoft.Xna.Framework") || tn is "System.Enum" or "System.Type" or "System.Activator" or "System.Uri" or "System.Environment")
        {
            // Resources.Load, SceneManager, Animator, PlayerPrefs, GameObject.Find, StartCoroutine(ad), Content.Load, dosya/JSON ... ; nesne adı vermek zararsızdır
            if (!(ad == "set_name" || tn == "UnityEngine.Object" || tn == "UnityEngine.ScriptableObject" || uzay.StartsWith("UnityEngine.Events"))) Hepsi(Kullanim.Anahtar, true); return null;
        }
        return h.Doner && Aktaran.Contains(ad) ? Topla(deg, bu) : null;
    }

    /// <summary>İşlenmekte olan yöntemin dönüş düğümü (metin döndürmüyorsa -1) ve numarası.</summary>
    protected int _donus = -1, _yontemNo; protected readonly List<(int[] aranan, int kume, int donus, int yontem, string neden)> _aramalar = new(); protected readonly HashSet<(int kume, int yontem)> _konan = new(); readonly HashSet<int> _kesinEkle = new();
    List<int>[] _ters;
    void TersKur() { _ters = new List<int>[_d.Count]; for (int i = 0; i < _d.Count; i++) if (_d[i].Hedef != null) foreach (var h in _d[i].Hedef) (_ters[h] ??= new()).Add(i); }
    /// <summary>Düğüme akan bütün kaynaklar kod içindeki sabitler mi; öyleyse listesi, değilse null.</summary>
    List<string> YalnizSabit(IEnumerable<int> a)
    {
        var g = new HashSet<int>(a); var q = new Queue<int>(g); var r = new HashSet<string>(StringComparer.Ordinal); while (q.Count > 0) { int x = q.Dequeue(); var d = _d[x]; if (d.Sabit != null) { r.Add(d.Sabit); continue; } var t = x < _ters.Length ? _ters[x] : null; if (d.Dis || t == null || g.Count > 600) return null; foreach (var o in t) if (g.Add(o)) q.Enqueue(o); } return r.Count is > 0 and < 300 ? r.ToList() : null;
    }
    /// <summary>
    /// Sözlük ve küme aramaları. Zararsız olanlar: oyunun kendi çeviri sözlüğü ("varsa karşılığını, yoksa metnin kendisini döndür": metin Türkçe olunca bulunmaz ve
    /// olduğu gibi gösterilir), "yoksa ekle" denetimi. Aranan ya da kümedekiler yalnız koddaki sabitlerse öbür taraf yalnız o değerler için bağlıdır.
    /// Gerisinde hem aranan metin hem sözlüğe anahtar olarak konan metinler dokunulmazdır.
    /// </summary>
    void AramalariCoz()
    {
        TersKur(); var geri = new Dictionary<int, HashSet<int>>(); bool Donuyor(int[] k, int d)
        {
            if (d < 0) return false; if (!geri.TryGetValue(d, out var g)) { g = new HashSet<int> { d }; var son = new List<int> { d }; for (int t = 0; t < 8 && son.Count > 0; t++) { var y = new List<int>(); foreach (var x in son) if (_ters[x] != null) foreach (var o in _ters[x]) if (g.Add(o)) y.Add(o); son = y; } geri[d] = g; } return k.Any(g.Contains);
        }
        foreach (var k in _kesinEkle) if (YalnizSabit(new[] { k }) == null) _d[k].Damga |= Kullanim.Anahtar;                                    // Add aynı anahtarı ikinci kez kabul etmez: iki ad aynı Türkçeyi alırsa oyun çöker
        foreach (var (a, kume, donus, yontem, neden) in _aramalar)
        {
            if (Donuyor(a, donus) || _konan.Contains((kume, yontem)) && _ters[kume] is { } kt && kt.Any(a.Contains)) continue; _neden = neden;
            if (YalnizSabit(new[] { kume }) is { } ks) { foreach (var s in ks) Kisitla(a, KisitTur.Esit, s); Damgala(new[] { kume }, Kullanim.Anahtar); } else if (YalnizSabit(a) is { } sa) { foreach (var s in sa) Kisitla(new[] { kume }, KisitTur.Esit, s); Damgala(a, Kullanim.Anahtar); }
            else { Damgala(a, Kullanim.Anahtar); Damgala(new[] { kume }, Kullanim.Anahtar); }
        }
    }

    // ---------------- damgaları akışın tersine yayma ----------------
    bool Ulasir(int[] a, int[] b) { var h = new HashSet<int>(b); var g = new HashSet<int>(a); var q = new Queue<int>(a); while (q.Count > 0 && g.Count < 4000) { int x = q.Dequeue(); if (h.Contains(x)) return true; if (_d[x].Hedef != null) foreach (var y in _d[x].Hedef) if (g.Add(y)) q.Enqueue(y); } return false; }
    HashSet<int> Menzil(int bas, int derin) { var g = new HashSet<int> { bas }; var son = new List<int> { bas }; for (int i = 0; i < derin && son.Count > 0; i++) { var y = new List<int>(); foreach (var x in son) if (_d[x].Hedef != null) foreach (var h in _d[x].Hedef) if (g.Add(h)) y.Add(h); son = y; } return g; }

    protected void Yay()
    {
        AramalariCoz(); var ters = _ters;
        void Yayil(Kullanim bayrak)
        {
            var kuyruk = new Queue<int>(); for (int i = 0; i < _d.Count; i++) if (_d[i].Damga.HasFlag(bayrak)) { _d[i].Sonuc |= bayrak; kuyruk.Enqueue(i); }
            while (kuyruk.Count > 0) { int s = kuyruk.Dequeue(); if (ters[s] == null || bayrak == Kullanim.Anahtar && _d[s].Harf) continue; foreach (var o in ters[s]) if (!_d[o].Sonuc.HasFlag(bayrak) && !(bayrak == Kullanim.Anahtar && _d[o].Zayif?.Contains(s) == true)) { _d[o].Sonuc |= bayrak; if (bayrak == Kullanim.Anahtar) _d[o].Neden ??= _d[s].Neden; kuyruk.Enqueue(o); } }
        }
        void Belki()
        {
            var kuyruk = new Queue<int>(); for (int i = 0; i < _d.Count; i++) if (_d[i].Zayif is { } z && !_d[i].Sonuc.HasFlag(Kullanim.Anahtar) && z.Any(h => _d[h].Sonuc.HasFlag(Kullanim.Anahtar) && !_d[h].Harf)) { _d[i].Sonuc |= Kullanim.Belki; kuyruk.Enqueue(i); }
            while (kuyruk.Count > 0) { int s = kuyruk.Dequeue(); if (ters[s] == null || _d[s].Harf) continue; foreach (var o in ters[s]) if ((_d[o].Sonuc & (Kullanim.Anahtar | Kullanim.Belki)) == 0) { _d[o].Sonuc |= Kullanim.Belki; _d[o].Neden ??= _d[s].Neden; kuyruk.Enqueue(o); } }
        }
        Yayil(Kullanim.Gorunur); var ekran = Menzil(_ekranOku, 5); var girdi = Menzil(_girdiOku, 5);
        foreach (var (a, b, esit, n) in _ikili)
        {
            bool gor(int[] x) => x.Any(i => _d[i].Sonuc.HasFlag(Kullanim.Gorunur));
            // "yazma bitti mi" (label.text == cümle) ve "yazı değişti mi" denetimleri; arama kutusu (ad.Contains(aranan))
            if (a.Any(ekran.Contains) && gor(b) || b.Any(ekran.Contains) && gor(a) || !esit && (a.Any(girdi.Contains) || b.Any(girdi.Contains)) || Ulasir(a, b) || Ulasir(b, a)) continue; _neden = n;
            // bir taraf yalnız koddaki birkaç sabitse öbür taraf yalnız o değerler için bağlıdır
            if (YalnizSabit(b) is { } sb) { foreach (var s in sb) Kisitla(a, esit ? KisitTur.Esit : KisitTur.Iceren, s); Damgala(b, Kullanim.Anahtar); } else if (esit && YalnizSabit(a) is { } sa) { foreach (var s in sa) Kisitla(b, KisitTur.Esit, s); Damgala(a, Kullanim.Anahtar); }
            else { Damgala(a, Kullanim.Anahtar); Damgala(b, Kullanim.Anahtar); }
        }
        Yayil(Kullanim.Anahtar); Belki();
        // kısıtlar yalnız görünür metinlere doğru yayılır
        var kk = new Queue<int>(); var icinde = new HashSet<int>(); for (int i = 0; i < _d.Count; i++) if (_d[i].Kisit != null) { kk.Enqueue(i); icinde.Add(i); }
        while (kk.Count > 0) { int s = kk.Dequeue(); icinde.Remove(s); if (ters[s] == null) continue; var kg = _d[s].Harf ? HarfKisitlari(_d[s].Kisit) : _d[s].Kisit; if (kg.Count == 0) continue; foreach (var o in ters[s]) { if (!_d[o].Sonuc.HasFlag(Kullanim.Gorunur)) continue; var h = _d[o].Kisit ??= new(); int once = h.Count; if (once < 400) h.UnionWith(kg); if (h.Count > once && icinde.Add(o)) kk.Enqueue(o); } }
        // ekrandan okunan yazının ulaştığı bütün düğümler: sahnedeki yazılardan yalnız bunlarla karşılaştırılan sabitler dokunulmazdır
        var ulas = Menzil(_ekranOku, 1000); foreach (var (s, dg) in _ciftler) if (dg.Any(ulas.Contains)) _karsilastirilan.Add(s);
    }

    /// <summary>
    /// İngilizce kalması gereken (anahtar ya da kısıtlı) görünür metinlerin ekrana giderken geçtiği düğümler. Bunlardan yalnız ekrana gidenlerde metin
    /// güvenle Türkçesiyle değiştirilebilir.
    /// </summary>
    protected HashSet<int> EkranYolu()
    {
        var ulas = new HashSet<int>(); var q = new Queue<int>(); for (int i = 0; i < _d.Count; i++) if (_d[i].Sonuc.HasFlag(Kullanim.Gorunur) && (_d[i].Sonuc.HasFlag(Kullanim.Anahtar) || _d[i].Kisit != null)) { ulas.Add(i); q.Enqueue(i); }
        while (q.Count > 0) if (_d[q.Dequeue()].Hedef is { } hd) foreach (var x in hd) if (_d[x].Sonuc.HasFlag(Kullanim.Gorunur) && ulas.Add(x)) q.Enqueue(x); return ulas;
    }
    /// <summary>Bu düğümden geçen her sözlük metni Türkçesiyle değiştirilebilir mi: yalnız ekrana gidiyor ve kod orada sözlükteki bir değeri aramıyor.</summary>
    protected bool Cevrilebilir(int n, HashSet<int> yol, IEnumerable<string> sozluk) { if (!yol.Contains(n) || _d[n].Sonuc != Kullanim.Gorunur) return false; if (_d[n].Kisit == null) return true; var k = KisitlarNo(n).Where(x => x.Tur is KisitTur.Esit or KisitTur.Iceren).ToList(); return k.Count == 0 || !sozluk.Any(s => Engelli(s, k, out _)); }

    /// <summary>Düğümden ulaşılan etiketlerden birinin yazısı kodca geri okunup anahtar olarak kullanılıyor: ekranda bile çevrilemez.</summary>
    protected bool GeriOkunuyor(int n)
    {
        if (_geriOkunan == null)
        {
            HashSet<int> Geri(IEnumerable<int> bas) { var g = new HashSet<int>(bas); var q = new Queue<int>(g); if (_ters != null) while (q.Count > 0) { int x = q.Dequeue(); if (x < _ters.Length && _ters[x] != null) foreach (var o in _ters[x]) if (g.Add(o)) q.Enqueue(o); } return g; }
            var sert = Geri(Enumerable.Range(0, _d.Count).Where(i => _d[i].Sert)); _geriOkunan = Geri(_ad.Where(x => x.Key.StartsWith("E:") && sert.Contains(x.Value)).Select(x => x.Value));
        }
        return _geriOkunan.Contains(n);
    }
    HashSet<int> _geriOkunan;
    public sealed class AlanBilgi { /** gösterildiği etiketten geri okunuyor */ public bool GeriOkunuyor; public Kullanim Kullanim; /** hiçbir kod okumuyor */ public bool Okunmuyor; public IReadOnlyCollection<Kisit> Kisitlar = Array.Empty<Kisit>(); }
    /// <summary>Serileştirilmiş alanın kullanımı; tür ya da alan çözümlenen kodda bulunamıyorsa null.</summary>
    public abstract AlanBilgi Alan(string tip, string alan);
    /// <summary>Yöntemin tek metin parametresinin kullanımı (Unity olaylarına bağlı çağrılar için); bulunamazsa null.</summary>
    public abstract Kullanim? Parametre(string tip, string yontem);
    /// <summary>Alanın neden "anahtar" sayıldığı (geliştirme/rapor için).</summary>
    public abstract string Neden(string tip, string alan);

    /// <summary>Alandan ilk "anahtar" damgasına giden yol (geliştirme için).</summary>
    public string Yol(string alanSonu, Kullanim aranan = Kullanim.Anahtar)
    {
        var ters = _ad.ToDictionary(x => x.Value, x => x.Key); var sb = new System.Text.StringBuilder();
        foreach (var (ad, n) in _ad.Where(x => x.Key.StartsWith("F:") && x.Key.EndsWith(alanSonu)))
        {
            var once = new Dictionary<int, int> { [n] = -1 }; var q = new Queue<int>(); q.Enqueue(n); int son = -1; while (q.Count > 0) { int x = q.Dequeue(); if (_d[x].Damga.HasFlag(aranan)) { son = x; break; } if (_d[x].Hedef != null) foreach (var h in _d[x].Hedef) if (once.TryAdd(h, x)) q.Enqueue(h); }
            var y = new List<string>(); for (int x = son; x >= 0; x = once[x]) y.Add((ters.TryGetValue(x, out var a) ? a : _d[x].Sabit != null ? "\"" + _d[x].Sabit + "\"" : "·") + (_d[x].Sonuc.HasFlag(Kullanim.Anahtar) ? "" : "°")); y.Reverse(); sb.AppendLine($"  yol {ad}: {(son < 0 ? "yok" : string.Join(" > ", y) + "  [" + _d[son].Neden + "]")}");
        }
        return sb.ToString();
    }
    /// <summary>Kod ekrandaki yazıyı okuyup bu sabitle karşılaştırıyor (label.text == "Ready" ya da switch).</summary>
    public bool Karsilastiriliyor(string s) => _karsilastirilan.Contains(s);
    protected IReadOnlyCollection<Kisit> KisitlarNo(int n) => _d[n].Kisit == null ? Array.Empty<Kisit>() : _d[n].Kisit.Select(i => _kisitlar[i]).ToList();

    /// <summary>
    /// Bu değer kısıtlardan birine takılıyor mu (çevrilirse kodun kararı değişir). koru: çeviride aynı sayıda ve aynen kalması gereken parçalar.
    /// </summary>
    public static bool Engelli(string s, IReadOnlyCollection<Kisit> kisitlar, out List<string> koru)
    {
        koru = null; if (kisitlar == null || kisitlar.Count == 0) return false; var t = s.Trim();
        foreach (var k in kisitlar)
            switch (k.Tur)
            {
                case KisitTur.Esit: if (t.Equals(k.Deger.Trim(), StringComparison.OrdinalIgnoreCase)) return true; break;
                case KisitTur.Iceren:
                    {
                        int y = s.IndexOf(k.Deger, StringComparison.OrdinalIgnoreCase); if (y < 0 || k.Deger.Trim().Length < 2 && !k.Deger.Any(char.IsPunctuation)) break; var gec = s.Substring(y, k.Deger.Length);
                        if (gec.All(c => char.IsLetter(c) || c == ' ')) return true; (koru ??= new()).Add(gec); break;             // kelime arıyor: veri değişmesin
                    }
                case KisitTur.Koru: if (k.Deger.Trim().Length > 0 && s.Contains(k.Deger) && (k.Deger.Length > 1 || !char.IsLetterOrDigit(k.Deger[0])) && !k.Deger.All(char.IsLower)) (koru ??= new()).Add(k.Deger); break;
                case KisitTur.Bol: if (k.Deger != " " && s.Contains(k.Deger)) (koru ??= new()).Add(k.Deger); break;
            }
        if (koru != null) koru = koru.Distinct().ToList(); return false;
    }
}
