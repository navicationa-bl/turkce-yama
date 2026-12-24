using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TurkceYama.Motorlar.Web;

/// <summary>Electron arşivi (app.asar). Değişen dosyalar sona eklenir; başlık eski yerine sığıyorsa arşiv yerinde, sığmıyorsa yeniden yazılır.</summary>
public sealed class AsarPaket : Paket
{
    sealed class G { public JsonObject N; public long Yer, Boy; public bool Disarida; }
    readonly string _hedef; readonly Stream _f; readonly JsonObject _bas; readonly long _taban; readonly int _basBoy; readonly Dictionary<string, G> _d = new(StringComparer.Ordinal); readonly Baglam _b; List<string> _adlar;
    static readonly JsonSerializerOptions Duz = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    public AsarPaket(Baglam b, string yol)
    {
        _b = b; _hedef = yol; _f = b.AsilAc(yol); var h = new byte[16]; _f.ReadExactly(h); int U(int i) => BinaryPrimitives.ReadInt32LittleEndian(h.AsSpan(i)); if (U(0) != 4) throw new InvalidDataException("asar değil"); _basBoy = U(4); int js = U(12); if (js <= 0 || js > _basBoy || js > 256 << 20) throw new InvalidDataException("asar başlığı"); var j = new byte[js]; _f.ReadExactly(j); _taban = 8 + _basBoy; _bas = JsonNode.Parse(j) as JsonObject ?? throw new InvalidDataException("asar başlığı"); Gez(_bas["files"] as JsonObject, "");
        void Gez(JsonObject k, string on) { if (k == null) return; foreach (var (ad, n) in k) { if (n is not JsonObject o) continue; if (o["files"] is JsonObject alt) { Gez(alt, on + ad + "/"); continue; } if (o["link"] != null) continue; _d[on + ad] = new G { N = o, Boy = (long?)o["size"] ?? 0, Yer = o["offset"] is { } of ? long.Parse((string)of) : -1, Disarida = (bool?)o["unpacked"] == true }; } }
    }
    public static bool Mi(string f) { try { using var s = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); var h = new byte[20]; return s.ReadAtLeast(h, 20, false) == 20 && BitConverter.ToInt32(h, 0) == 4 && h[16] == '{'; } catch (IOException) { return false; } }
    string Dis(string ad) => Path.Combine(_hedef + ".unpacked", ad.Replace('/', Path.DirectorySeparatorChar));
    public override IReadOnlyList<string> Adlar => _adlar ??= _d.Keys.ToList();
    public override byte[] Oku(string ad) { var g = _d[ad]; if (g.Disarida) return _b.Oku(Dis(ad)); var v = new byte[g.Boy]; lock (_f) { _f.Position = _taban + g.Yer; _f.ReadExactly(v); } return v; }

    /// <summary>
    /// Electron'un arşiv bütünlük denetimi açık mı (derleme anahtarı). Açıksa değişen arşiv yüklenmez; bu denetim aşılmaz, yama kurulmaz.
    /// </summary>
    public static bool ButunlukDenetimli(string exe) { try { var v = File.ReadAllBytes(exe); int i = v.AsSpan().IndexOf("dL7pKGdnNz796PbbjQWNKmHXBZaB9tsX"u8); if (i < 0) return false; int k = i + 32; return v[k + 1] > 4 && v[k + 2 + 4] == '1'; } catch (IOException) { return false; } }

    public override void Kaydet(Baglam b)
    {
        if (!Degisti) return; var ek = new List<byte[]>(); long son = _f.Length - _taban; foreach (var (ad, (v, tur)) in Yeni) { var g = _d[ad]; if (g.Disarida) { b.Koy(Dis(ad), v, tur); g.N["size"] = v.Length; continue; } g.N["size"] = v.Length; g.N["offset"] = son.ToString(); if (g.N["integrity"] is JsonObject it) { int blok = (int?)it["blockSize"] ?? 4 << 20; var l = new JsonArray(); for (int i = 0; i == 0 || i < v.Length; i += blok) l.Add(Convert.ToHexStringLower(SHA256.HashData(v.AsSpan(i, Math.Min(blok, v.Length - i))))); it["hash"] = Convert.ToHexStringLower(SHA256.HashData(v)); it["blocks"] = l; } ek.Add(v); son += v.Length; }
        var tr = string.Join("+", Yeni.Values.Select(x => x.tur).Distinct()); var js = Encoding.UTF8.GetBytes(_bas.ToJsonString(Duz)); int eskiJs = _basBoy - 8; if (js.Length <= eskiJs)
        {
            // başlık aynı boyda kalır: JSON'un sonuna boşluk eklenir
            var h = new byte[_basBoy]; BinaryPrimitives.WriteInt32LittleEndian(h, _basBoy - 4); BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(4), eskiJs - (eskiJs % 4)); int boy = BinaryPrimitives.ReadInt32LittleEndian(h.AsSpan(4)); if (js.Length <= boy) { js.CopyTo(h, 8); for (int i = 8 + js.Length; i < 8 + boy; i++) h[i] = (byte)' '; _f.Dispose(); b.KoyYerinde(_hedef, new[] { (8L, h) }, ek, tr); Yeni.Clear(); return; }
        }
        var ara = Path.Combine(Yollar.Gecici, "asar_" + Guid.NewGuid().ToString("N")); using (var y = new FileStream(ara, FileMode.Create)) { int dolgu = (4 - js.Length % 4) % 4, yb = 8 + js.Length + dolgu; var h = new byte[16]; BinaryPrimitives.WriteInt32LittleEndian(h, 4); BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(4), yb); BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(8), yb - 4); BinaryPrimitives.WriteInt32LittleEndian(h.AsSpan(12), js.Length); y.Write(h); y.Write(js); y.Write(new byte[dolgu]); _f.Position = _taban; _f.CopyTo(y); foreach (var v in ek) y.Write(v); } _f.Dispose(); b.Koy(_hedef, ara, tr); Yeni.Clear();
    }
    public override void Dispose() => _f.Dispose();
}
