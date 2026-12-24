using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace TurkceYama.Ceviri;

/// <summary>Bir çevirinin nereden geldiği ve ne kadar güvenildiği.</summary>
public sealed class CeviriKaydi
{
    public string Hedef;
    /// <summary>"elle", "sozluk", "gemini", "claude", "yerel"…</summary>
    public string Kaynakci;
    /// <summary>0-100. Elle 100, yapay zekâ editörü 80-95, yerel model 60, klasik makine 50.</summary>
    public int Kalite;
    /// <summary>Denetimden kalan not (kutuya sığmıyor gibi); null: sorunsuz.</summary>
    public string Sorun;
}

/// <summary>
/// Bir oyunun bütün çeviri bilgisi: tek dosyalık SQLite veritabanı (Projeler\&lt;oyun&gt;\proje.db).
/// Yarıda kesilen iş kaldığı yerden sürer; oyun güncellenince yalnız yeni metinler çevrilir.
/// </summary>
public sealed class Proje : IDisposable
{
    readonly SqliteConnection _b; readonly object _kilit = new();
    public readonly string Klasor, Ad;

    public static string KlasorYolu(string oyunAdi) => Path.Combine(Yollar.Projeler, Yollar.Guvenli(oyunAdi));

    public Proje(string oyunAdi)
    {
        Ad = oyunAdi; Klasor = KlasorYolu(oyunAdi); Directory.CreateDirectory(Klasor);
        _b = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(Klasor, "proje.db"), Pooling = false }.ToString()); _b.Open();
        Calistir("""
            PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL;
            CREATE TABLE IF NOT EXISTS metin(kimlik TEXT PRIMARY KEY, kaynak TEXT NOT NULL, tur INT, konusan TEXT, anahtar TEXT, yer TEXT, notu TEXT, genislik INT, satir INT, birlesik INT, sira INT, etkin INT DEFAULT 1) WITHOUT ROWID;
            CREATE INDEX IF NOT EXISTS metin_kaynak ON metin(kaynak);
            CREATE TABLE IF NOT EXISTS ceviri(kaynak TEXT, sinif INT, hedef TEXT NOT NULL, kaynakci TEXT, kalite INT, sorun TEXT, zaman INT, PRIMARY KEY(kaynak, sinif)) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS ozel(kimlik TEXT PRIMARY KEY, hedef TEXT NOT NULL) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS bilgi(ad TEXT PRIMARY KEY, deger TEXT) WITHOUT ROWID;
            CREATE TABLE IF NOT EXISTS gorsel(ad TEXT PRIMARY KEY, ozet TEXT, durum TEXT, kaynak TEXT, hedef TEXT, dosya TEXT) WITHOUT ROWID;
            """);
        try { Calistir("ALTER TABLE metin ADD COLUMN koru TEXT"); } catch (SqliteException) { }      // var olan projede sütun zaten vardır
    }

    void Calistir(string sql, params (string, object)[] p) { lock (_kilit) { using var k = Komut(sql, p); k.ExecuteNonQuery(); } }
    SqliteCommand Komut(string sql, params (string ad, object d)[] p)
    {
        var k = _b.CreateCommand(); k.CommandText = sql;
        foreach (var (ad, d) in p) k.Parameters.AddWithValue(ad, d ?? DBNull.Value);
        return k;
    }

    /// <summary>
    /// Çeviri sınıfı: aynı İngilizce söz arayüzde ve konuşmada farklı çevrilebilir ("Fine." düğmede "Tamam", konuşmada "İyi.").
    /// </summary>
    public static int Sinif(MetinTuru t) => t switch { MetinTuru.Diyalog or MetinTuru.Secenek or MetinTuru.Anlati => 1, _ => 0 };

    // ---------------- metinler ----------------
    /// <summary>Çıkarma sonucu bütün metin listesini yeniler (eski çeviriler durur; oyundan kalkan metinler silinir).</summary>
    public void MetinleriYaz(IReadOnlyList<Metin> l)
    {
        lock (_kilit)
        {
            using var t = _b.BeginTransaction();
            using (var s = Komut("DELETE FROM metin")) { s.Transaction = t; s.ExecuteNonQuery(); }
            using var k = Komut("INSERT OR REPLACE INTO metin VALUES($k,$m,$t,$ko,$a,$y,$n,$g,$s,$b,$i,1,$kr)"); k.Transaction = t;
            var p = new[] { "$k", "$m", "$t", "$ko", "$a", "$y", "$n", "$g", "$s", "$b", "$i", "$kr" }.ToDictionary(x => x, x => k.Parameters.AddWithValue(x, ""));
            int i = 0;
            foreach (var m in l)
            {
                p["$k"].Value = m.Kimlik; p["$m"].Value = m.Kaynak; p["$t"].Value = (int)m.Tur; p["$ko"].Value = (object)m.Konusan ?? DBNull.Value; p["$a"].Value = (object)m.Anahtar ?? DBNull.Value;
                p["$y"].Value = m.Yer ?? ""; p["$n"].Value = (object)m.Not ?? DBNull.Value; p["$g"].Value = m.SatirGenisligi; p["$s"].Value = m.SatirSayisi; p["$b"].Value = (m.Birlesik ? 1 : 0) | (m.Sarili ? 2 : 0); p["$i"].Value = i++; p["$kr"].Value = m.Koru is { Count: > 0 } ? string.Join('\u0001', m.Koru) : DBNull.Value;
                k.ExecuteNonQuery();
            }
            t.Commit();
        }
    }

    public List<Metin> Metinler()
    {
        lock (_kilit)
        {
            using var k = Komut("SELECT kimlik,kaynak,tur,konusan,anahtar,yer,notu,genislik,satir,birlesik,koru FROM metin ORDER BY sira"); using var o = k.ExecuteReader();
            var l = new List<Metin>();
            while (o.Read())
                l.Add(new Metin
                {
                    Kimlik = o.GetString(0), Kaynak = o.GetString(1), Tur = (MetinTuru)o.GetInt32(2), Konusan = o.IsDBNull(3) ? null : o.GetString(3), Anahtar = o.IsDBNull(4) ? null : o.GetString(4),
                    Yer = o.GetString(5), Not = o.IsDBNull(6) ? null : o.GetString(6), SatirGenisligi = o.GetInt32(7), SatirSayisi = o.GetInt32(8), Birlesik = (o.GetInt32(9) & 1) != 0, Sarili = (o.GetInt32(9) & 2) != 0, Koru = o.IsDBNull(10) ? null : o.GetString(10).Split('\u0001').ToList(),
                });
            return l;
        }
    }

    // ---------------- çeviriler ----------------
    public Dictionary<(string, int), CeviriKaydi> Ceviriler()
    {
        lock (_kilit)
        {
            using var k = Komut("SELECT kaynak,sinif,hedef,kaynakci,kalite,sorun FROM ceviri"); using var o = k.ExecuteReader();
            var r = new Dictionary<(string, int), CeviriKaydi>();
            while (o.Read()) r[(o.GetString(0), o.GetInt32(1))] = new CeviriKaydi { Hedef = o.GetString(2), Kaynakci = o.GetString(3), Kalite = o.GetInt32(4), Sorun = o.IsDBNull(5) ? null : o.GetString(5) };
            return r;
        }
    }

    /// <summary>Çevirileri yazar; daha iyi bir kaynağın (ya da elle yapılmış) çevirisinin üstüne yazmaz.</summary>
    public void CeviriYaz(IEnumerable<(string kaynak, int sinif, CeviriKaydi c)> l)
    {
        lock (_kilit)
        {
            using var t = _b.BeginTransaction(); long z = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var (kay, sin, c) in l)
            {
                using var k = Komut("INSERT INTO ceviri VALUES($k,$s,$h,$y,$q,$o,$z) ON CONFLICT(kaynak,sinif) DO UPDATE SET hedef=excluded.hedef,kaynakci=excluded.kaynakci,kalite=excluded.kalite,sorun=excluded.sorun,zaman=excluded.zaman WHERE excluded.kalite>=ceviri.kalite",
                    ("$k", kay), ("$s", sin), ("$h", c.Hedef), ("$y", c.Kaynakci), ("$q", c.Kalite), ("$o", c.Sorun), ("$z", z));
                k.Transaction = t; k.ExecuteNonQuery();
            }
            t.Commit();
        }
    }

    /// <summary>Kullanıcının elle yazdığı çeviri; boş verilirse elle çeviri kaldırılır.</summary>
    public void ElleYaz(string kaynak, int sinif, string hedef)
    {
        if (string.IsNullOrEmpty(hedef)) Calistir("DELETE FROM ceviri WHERE kaynak=$k AND sinif=$s", ("$k", kaynak), ("$s", sinif));
        else CeviriYaz(new[] { (kaynak, sinif, new CeviriKaydi { Hedef = hedef, Kaynakci = "elle", Kalite = 100 }) });
    }

    /// <summary>Verilen kalitenin altındaki makine çevirilerini siler ("yeniden çevir").</summary>
    /// <summary>Elle düzeltilenler dışındaki bütün çevirileri ve künyeyi siler (baştan çevirmek için).</summary>
    public void Sifirla() { Calistir("DELETE FROM ceviri WHERE kaynakci<>'elle'"); Calistir("DELETE FROM bilgi WHERE ad='kunye'"); }
    /// <summary>Tek bir yere özel (kimliğe bağlı) çeviriler.</summary>
    public Dictionary<string, string> Ozeller() { lock (_kilit) { using var k = Komut("SELECT kimlik,hedef FROM ozel"); using var o = k.ExecuteReader(); var d = new Dictionary<string, string>(); while (o.Read()) d[o.GetString(0)] = o.GetString(1); return d; } }
    public void OzelYaz(string kimlik, string hedef) => Calistir("INSERT OR REPLACE INTO ozel VALUES($k,$h)", ("$k", kimlik), ("$h", hedef));
    public void ZayiflariSil(int altinda) => Calistir("DELETE FROM ceviri WHERE kalite<$q", ("$q", altinda));

    // ---------------- bilgiler ----------------
    public string Bilgi(string ad) { lock (_kilit) { using var k = Komut("SELECT deger FROM bilgi WHERE ad=$a", ("$a", ad)); return k.ExecuteScalar() as string; } }
    public void BilgiYaz(string ad, string deger) => Calistir("INSERT INTO bilgi VALUES($a,$d) ON CONFLICT(ad) DO UPDATE SET deger=excluded.deger", ("$a", ad), ("$d", deger));
    public T Bilgi<T>(string ad) where T : class { var s = Bilgi(ad); try { return s == null ? null : JsonSerializer.Deserialize<T>(s); } catch { return null; } }
    public void BilgiYaz<T>(string ad, T deger) where T : class => BilgiYaz(ad, JsonSerializer.Serialize(deger));

    // ---------------- görseller ----------------
    public sealed record GorselKaydi(string Ad, string Ozet, string Durum, string Kaynak, string Hedef, string Dosya);
    public Dictionary<string, GorselKaydi> Gorseller()
    {
        lock (_kilit)
        {
            using var k = Komut("SELECT ad,ozet,durum,kaynak,hedef,dosya FROM gorsel"); using var o = k.ExecuteReader(); var r = new Dictionary<string, GorselKaydi>();
            string S(int i) => o.IsDBNull(i) ? null : o.GetString(i);
            while (o.Read()) r[o.GetString(0)] = new(o.GetString(0), S(1), S(2), S(3), S(4), S(5));
            return r;
        }
    }
    public void GorselYaz(GorselKaydi g) => Calistir("INSERT OR REPLACE INTO gorsel VALUES($a,$o,$d,$k,$h,$f)", ("$a", g.Ad), ("$o", g.Ozet), ("$d", g.Durum), ("$k", g.Kaynak), ("$h", g.Hedef), ("$f", g.Dosya));

    // ---------------- sözlük dosyası (elle çeviri alışverişi) ----------------
    static string Kac(string s) => s.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t").Replace("=", "\\=");
    static string Ac(string s)
    {
        var b = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] != '\\' || i + 1 >= s.Length) { b.Append(s[i]); continue; }
            b.Append(s[++i] switch { 'n' => "\n", 'r' => "\r", 't' => "\t", '=' => "=", '\\' => "\\", char c => "\\" + c });
        }
        return b.ToString();
    }

    /// <summary>1.x paketlerinin "English=Türkçe" sözlük dosyalarını okur.</summary>
    public static List<(string en, string tr)> SozlukOku(string dosya)
    {
        var r = new List<(string, string)>();
        foreach (var ham in File.ReadLines(dosya, Encoding.UTF8))
        {
            if (ham.Length == 0 || ham.StartsWith("//") || ham.StartsWith("r:")) continue;
            int i = -1; for (int j = 0; j < ham.Length; j++) { if (ham[j] == '\\') { j++; continue; } if (ham[j] == '=') { i = j; break; } }
            if (i <= 0 || i == ham.Length - 1) continue;
            r.Add((Ac(ham[..i]), Ac(ham[(i + 1)..])));
        }
        return r;
    }
    public static void SozlukYaz(string dosya, IEnumerable<(string en, string tr)> l) => File.WriteAllLines(dosya, l.Select(x => Kac(x.en) + "=" + Kac(x.tr)), new UTF8Encoding(false));

    public void Dispose() { lock (_kilit) { try { using var k = Komut("PRAGMA wal_checkpoint(TRUNCATE)"); k.ExecuteNonQuery(); } catch { } _b.Dispose(); } }
}
