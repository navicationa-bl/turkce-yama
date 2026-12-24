using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TurkceYama.Ceviri;
using TurkceYama.YaziTipi;

namespace TurkceYama.Motorlar.RpgMaker;

/// <summary>RPG Maker MV ve MZ (NW.js). Veritabanı, haritalar, ortak olaylar, eklenti ayarları, yazı tipleri ve (şifreli olanlar dahil) resimler.</summary>
public sealed class RpgMvMotor : Motor
{
    public override string Ad => "RPG Maker MV/MZ";
    static string Kok(Oyun o) => new[] { Path.Combine(o.Kok, "www"), o.Kok }.FirstOrDefault(d => File.Exists(Path.Combine(d, "data", "System.json")) && Directory.Exists(Path.Combine(d, "js")));
    public override int Tani(Oyun o) => Kok(o) != null ? 97 : 0;
    static readonly JsonSerializerOptions Yaz_ = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    Baglam _b; string _kok; int _en; static readonly JsonDocumentOptions Esnek = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 256 };

    public override string ResmiTurkce(Oyun o) { var k = Kok(o); var sb = new StringBuilder(); foreach (var f in Directory.GetFiles(Path.Combine(k, "data"), "Map*.json").Take(12)) sb.Append(File.ReadAllText(new Yedek(o.Kok).Asil(f) ?? f)); return Suzgec.Turkce(sb.ToString()) ? "oyunun metinleri zaten Türkçe" : null; }

    public override void Gez(Baglam b)
    {
        _b = b; _kok = Kok(b.Oyun) ?? throw new DirectoryNotFoundException("data klasörü bulunamadı"); var veri = Directory.GetFiles(Path.Combine(_kok, "data"), "*.json").Order(StringComparer.OrdinalIgnoreCase).ToList(); _en = 0;
        var agac = new List<(string yol, string ad, JsonNode n)>(); foreach (var f in veri) { b.Iptal.ThrowIfCancellationRequested(); var ad = Path.GetFileNameWithoutExtension(f); if (ad is "Animations" or "Tilesets") continue; try { agac.Add((f, ad, JsonNode.Parse(b.Oku(f), null, Esnek))); } catch (JsonException e) { b.G?.Ayrinti($"{ad}.json okunamadı: {e.Message}"); } }
        if (agac.Count == 0) throw new NotSupportedException("Oyunun veri dosyaları okunamadı (şifreli olabilir)."); foreach (var (_, _, n) in agac) Olc(n); _en = Math.Clamp(_en, 40, 70);
        foreach (var (yol, ad, n) in agac) { b.Iptal.ThrowIfCancellationRequested(); _degisti = false; Veri(ad, n); if (_degisti && b.Yaz) b.Koy(yol, Encoding.UTF8.GetBytes(n.ToJsonString(Yaz_)), "metin"); } Eklentiler(); if (b.YaziTipleri) Fontlar(); if (b.Resimler != null) Resimler(agac.FirstOrDefault(x => x.ad == "System").n);
    }
    bool _degisti;
    static string S(JsonNode n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null; static int I(JsonNode n) => n is JsonValue v && v.TryGetValue<int>(out var i) ? i : 0;
    static readonly Regex KodR = new(@"\\[A-Za-z]{1,12}(?:\[[^\]]*\]|<[^>]*>)|\\[.|!><^{}$\\]|\\[A-Za-z]", RegexOptions.Compiled);
    /// <summary>Oyunun kendi satırlarının uzunluğu: çeviri de aynı kutuya sığmalı.</summary>
    void Olc(JsonNode n) { if (n is JsonArray a) foreach (var x in a) Olc(x); else if (n is JsonObject o) { if (o["code"] is { } c && I(c) == 401 && o["parameters"] is JsonArray { Count: > 0 } p && S(p[0]) is { } s) _en = Math.Max(_en, Math.Min(70, KodR.Replace(s, "").Length)); else foreach (var (_, v) in o) if (v is JsonArray or JsonObject) Olc(v); } }

    void Alan_(JsonObject o, string alan, string kimlik, string yer, MetinTuru tur, string anahtar = null, string not = null) { if (S(o[alan]) is not { } s || !Suzgec.Metin(s, true) || Dil.Yabanci(s)) return; if (_b.Al(new Metin { Kimlik = kimlik + "|" + alan, Kaynak = s, Yer = yer, Tur = tur, Anahtar = anahtar ?? yer + "." + alan, Not = not }) is string t && _b.Yaz) { o[alan] = t; _degisti = true; } }
    void Dizi(JsonNode n, string kimlik, string yer, MetinTuru tur) { if (n is JsonArray a) for (int i = 0; i < a.Count; i++) if (S(a[i]) is { } s && Suzgec.Metin(s, true)) { if (_b.Al(new Metin { Kimlik = $"{kimlik}|{i}", Kaynak = s, Yer = yer, Tur = tur, Anahtar = yer }) is string t && _b.Yaz) { a[i] = t; _degisti = true; } } }
    void Veri(string ad, JsonNode n)
    {
        if (n is JsonObject o)
        {
            if (ad == "System") { Alan_(o, "currencyUnit", "System", "System", MetinTuru.Ad); foreach (var x in new[] { "armorTypes", "elements", "equipTypes", "skillTypes", "weaponTypes" }) Dizi(o[x], "System|" + x, "System:" + x, MetinTuru.Ad); if (o["terms"] is JsonObject t) { foreach (var x in new[] { "basic", "commands", "params" }) Dizi(t[x], "System|" + x, "System:" + x, MetinTuru.Arayuz); if (t["messages"] is JsonObject m) foreach (var x in m.Select(x => x.Key).ToList()) Alan_(m, x, "System|messages", "System:messages", MetinTuru.Sistem, x); } return; }
            if (Regex.IsMatch(ad, @"^Map\d+$")) { Alan_(o, "displayName", ad, ad, MetinTuru.Ad); if (o["events"] is JsonArray ev) foreach (var e in ev) if (e is JsonObject eo) Olay(eo, ad, $"{ad}|{I(eo["id"])}"); return; }
        }
        if (n is JsonArray l) foreach (var x in l) if (x is JsonObject y)
                {
                    var k = $"{ad}|{I(y["id"])}"; switch (ad) { case "Actors": Alan_(y, "name", k, ad, MetinTuru.Ad); Alan_(y, "nickname", k, ad, MetinTuru.Ad); Alan_(y, "profile", k, ad, MetinTuru.Aciklama); break; case "Classes": case "Enemies": Alan_(y, "name", k, ad, MetinTuru.Ad); break; case "Skills": case "Items": case "Weapons": case "Armors": Alan_(y, "name", k, ad, MetinTuru.Ad); Alan_(y, "description", k, ad, MetinTuru.Aciklama, S(y["name"])); foreach (var m in new[] { "message1", "message2" }) Alan_(y, m, k, ad, MetinTuru.Sistem, null, Yonerge.OnekNotu); break;
                        case "States": Alan_(y, "name", k, ad, MetinTuru.Ad); foreach (var m in new[] { "message1", "message2", "message3", "message4" }) Alan_(y, m, k, ad, MetinTuru.Sistem, null, Yonerge.OnekNotu); break; case "CommonEvents": Komutlar(y["list"], ad + ":" + S(y["name"]), k); break; case "Troops": Olay(y, ad, k); break; }
                }
        if (!Regex.IsMatch(ad, @"^(?:Map\d+|Actors|Classes|Enemies|Skills|Items|Weapons|Armors|States|CommonEvents|Troops|System|MapInfos)$")) { var ham = n.ToJsonString(Yaz_); var md = new MetinDosyasi { Dosya = "data/" + ad + ".json", Al = m => { if (m.Yer.Length == 0) m.Yer = ad; return _b.Al(m); } }; if (md.GezYazi(ham) is { } y && _b.Yaz) { _degisti = true; if (n is JsonObject a && JsonNode.Parse(y) is JsonObject b) { a.Clear(); foreach (var (q, v) in b.ToList()) { b.Remove(q); a[q] = v; } } else if (n is JsonArray c && JsonNode.Parse(y) is JsonArray d) { c.Clear(); foreach (var v in d.ToList()) { d.Remove(v); c.Add(v); } } } }
    }
    void Olay(JsonObject o, string ad, string kimlik) { if (o["pages"] is JsonArray p) for (int i = 0; i < p.Count; i++) if (p[i] is JsonObject s) Komutlar(s["list"], ad + ":" + (S(o["name"]) is { } n && !Regex.IsMatch(n, @"^EV\d+$") ? n : I(o["id"]).ToString()), $"{kimlik}|{i}"); }

    /// <summary>Olay komutları: 101+401 ileti kutusu, 102 seçenekler, 105+405 kayan yazı, 320/324/325 ad değiştirme, 357 eklenti komutu, 355 betik.</summary>
    void Komutlar(JsonNode n, string yer, string kimlik)
    {
        if (n is not JsonArray l) return; string kim = null; for (int i = 0; i < l.Count; i++)
        {
            if (l[i] is not JsonObject c || c["parameters"] is not JsonArray p) continue; int kod = I(c["code"]); switch (kod)
            {
                case 101: kim = p.Count > 4 ? S(p[4]) : null; if (kim is { Length: > 0 } && Suzgec.Metin(kim, true) && !kim.Contains('\\') && _b.Al(new Metin { Kimlik = "konusan|" + kim, Kaynak = kim, Yer = "konuşanlar", Tur = MetinTuru.Ad, Anahtar = "speaker name" }) is string kt && _b.Yaz) { p[4] = kt; _degisti = true; } break;
                case 401: case 405:
                    {
                        int b = i; var s = new List<string>(); while (i < l.Count && l[i] is JsonObject d && I(d["code"]) == kod && d["parameters"] is JsonArray { Count: > 0 } q) { s.Add(S(q[0]) ?? ""); i++; } i--; var tam = string.Join("\n", s); if (!Suzgec.Metin(tam, true) || Dil.Yabanci(tam)) break; var ic = Regex.Match(tam, @"^\\n[clr]?<([^>]+)>", RegexOptions.IgnoreCase);
                        var m = new Metin { Kimlik = $"{kimlik}|{b}", Kaynak = tam, Yer = yer, Konusan = kim is { Length: > 0 } ? kim : ic.Success ? ic.Groups[1].Value : null, Tur = kod == 401 ? MetinTuru.Diyalog : MetinTuru.Anlati, SatirGenisligi = _en, SatirSayisi = kod == 401 ? 4 : 0 }; if (_b.Al(m) is not string t || !_b.Yaz) break; var y = (t.Contains('\n') || KodR.Replace(t, "").Length <= _en ? t : Etiket.SatirlaraBol(t, _en)).Split('\n'); var ornek = (JsonObject)l[b]; for (int k = 0; k < s.Count; k++) l.RemoveAt(b); for (int k = 0; k < y.Length; k++) l.Insert(b + k, new JsonObject { ["code"] = kod, ["indent"] = ornek["indent"]?.DeepClone(), ["parameters"] = new JsonArray(y[k]) }); i = b + y.Length - 1; _degisti = true; break;
                    }
                case 102: Dizi(p.Count > 0 ? p[0] : null, $"{kimlik}|{i}", yer, MetinTuru.Secenek); break; case 320: case 324: case 325: if (p.Count > 1 && S(p[1]) is { } ns && Suzgec.Metin(ns, true) && _b.Al(new Metin { Kimlik = $"{kimlik}|{i}", Kaynak = ns, Yer = yer, Tur = kod == 325 ? MetinTuru.Aciklama : MetinTuru.Ad }) is string nt && _b.Yaz) { p[1] = nt; _degisti = true; } break;
                case 357: if (p.Count > 3 && p[3] is JsonObject arg) Ayarlar(arg, $"{kimlik}|{i}", "eklenti:" + S(p[0]), ref _degisti); break;
                case 355: { if (S(p.Count > 0 ? p[0] : null) is not { } js || !js.Contains("$gameMessage.")) break; var yj = Regex.Replace(js, @"(\$gameMessage\.(?:add|addText)\()(""(?:[^""\\]|\\.)*""|'(?:[^'\\]|\\.)*')", m => { var h = m.Groups[2].Value; var s = MetinDosyasi.JCoz(h[1..^1]); return Suzgec.Metin(s, true) && _b.Al(new Metin { Kimlik = $"{kimlik}|{i}|{m.Index}", Kaynak = s, Yer = yer, Tur = MetinTuru.Diyalog }) is string t && _b.Yaz ? m.Groups[1].Value + MetinDosyasi.JKac(t) : m.Value; }); if (yj != js) { p[0] = yj; _degisti = true; } break; }
            }
        }
    }

    // ================= eklentiler =================
    static readonly Regex KodMu = new(@"[;{}]\s*$|\breturn\b|\bfunction\b|=>|\$game|\$data|\bthis\.|\bMath\.|===|&&|\|\|", RegexOptions.Compiled);
    /// <summary>Eklenti parametreleri: "Help Text": "…"; değerin kendisi JSON metni olabilir.</summary>
    void Ayarlar(JsonObject o, string kimlik, string yer, ref bool degisti)
    {
        foreach (var k in o.Select(x => x.Key).ToList())
        {
            if (S(o[k]) is not { } s) { if (o[k] is JsonObject ic) Ayarlar(ic, kimlik + "|" + k, yer, ref degisti); continue; } if (s.Length > 1 && s[0] is '{' or '[' && s[^1] is '}' or ']') { try { var n = JsonNode.Parse(s, null, Esnek); bool d = false; if (n is JsonObject io) Ayarlar(io, kimlik + "|" + k, yer, ref d); else if (n is JsonArray ia) for (int i = 0; i < ia.Count; i++) { if (S(ia[i]) is { } e) { var sar = new JsonObject { [k] = e }; bool de = false; Ayarlar(sar, $"{kimlik}|{k}|{i}", yer, ref de); if (de) { ia[i] = S(sar[k]); d = true; } } else if (ia[i] is JsonObject io2) Ayarlar(io2, $"{kimlik}|{k}|{i}", yer, ref d); } if (d) { o[k] = n.ToJsonString(Yaz_); degisti = true; } } catch (JsonException) { } continue; }
            if (KodMu.IsMatch(s) || !Suzgec.Metin(s) || !Suzgec.Ingilizce(s) || !(Alan.Guclu(Regex.Replace(k, @"[^A-Za-z ]", " ").Trim().Replace(' ', '_')) || Suzgec.Cumle(s, 4)) || Regex.IsMatch(k, @"(?i)\b(?:font|file|image|sound|se|bgm|switch|variable|command|code|eval|formula|key|symbol|class|script)\b")) continue; if (_b.Al(new Metin { Kimlik = kimlik + "|" + k, Kaynak = s, Yer = yer, Anahtar = k, Tur = s.Length > 50 ? MetinTuru.Aciklama : MetinTuru.Arayuz }) is string t && _b.Yaz) { o[k] = t; degisti = true; }
        }
    }
    void Eklentiler()
    {
        var f = Path.Combine(_kok, "js", "plugins.js"); if (!File.Exists(f)) return; var s = Encoding.UTF8.GetString(_b.Oku(f)); int a = s.IndexOf('['), z = s.LastIndexOf(']'); if (a < 0 || z < a) return; try { if (JsonNode.Parse(s[a..(z + 1)], null, Esnek) is not JsonArray l) return; bool d = false; foreach (var x in l) if (x is JsonObject { } o && o["status"] is JsonValue sv && sv.TryGetValue<bool>(out var acik) && acik && o["parameters"] is JsonObject p) Ayarlar(p, "plugins|" + S(o["name"]), "eklenti:" + S(o["name"]), ref d); if (d && _b.Yaz) _b.Koy(f, Encoding.UTF8.GetBytes(s[..a] + "\n" + string.Join(",\n", l.Select(x => x.ToJsonString(Yaz_))).Insert(0, "[\n") + "\n]" + s[(z + 1)..]), "metin"); } catch (JsonException e) { _b.G?.Ayrinti("plugins.js okunamadı: " + e.Message); }
    }

    // ================= yazı tipleri ve resimler =================
    void Fontlar() { var d = Path.Combine(_kok, "fonts"); if (!Directory.Exists(d)) return; foreach (var f in Directory.GetFiles(d).Where(f => Regex.IsMatch(f, @"\.(?:ttf|otf|woff)$", RegexOptions.IgnoreCase))) try { if (Ttf.Turkcelestir(Ttf.WoffAc(_b.Oku(f)), out var rapor) is { } y) { _b.Say("yazı tipi"); _b.G?.Ayrinti($"{Path.GetFileName(f)}: {rapor}"); if (_b.Yaz) _b.Koy(f, y, "yazıtipi"); } } catch (Exception e) when (e is InvalidDataException or IndexOutOfRangeException or ArgumentException) { _b.G?.Ayrinti($"{Path.GetFileName(f)}: yazı tipi okunamadı ({e.Message})"); } }
    void Resimler(JsonNode sistem)
    {
        var d = Path.Combine(_kok, "img"); if (!Directory.Exists(d)) return; byte[] a = null; if (S(sistem?["encryptionKey"]) is { Length: 32 } h) a = Convert.FromHexString(h);
        foreach (var f in Directory.EnumerateFiles(d, "*", SearchOption.AllDirectories).Where(f => Regex.IsMatch(f, @"\.(?:png|rpgmvp|png_)$", RegexOptions.IgnoreCase) && !Regex.IsMatch(f, @"[\\/](?:characters|faces|tilesets|sv_actors|sv_enemies|enemies|animations|parallaxes|battlebacks\d)[\\/]", RegexOptions.IgnoreCase))) { _b.Iptal.ThrowIfCancellationRequested(); bool sifre = !f.EndsWith(".png", StringComparison.OrdinalIgnoreCase); if (sifre && a == null) continue; var v = _b.Oku(f); if (sifre) v = Cevir(v[16..], a); if (Gorsel.ResimDosyasi.Olcu(v) is not (int en, int boy)) continue; var ad = Path.GetRelativePath(_kok, f).Replace('\\', '/'); if (!_b.Resimler.Ilgili(ad, en, boy)) continue; if (_b.Resimler.Al(new Resim { Kimlik = ad, Ad = Path.GetFileNameWithoutExtension(f), En = en, Boy = boy, Piksel = () => Gorsel.ResimDosyasi.Coz(v) }) is not { } y || !_b.Yaz) continue; var p = Gorsel.ResimDosyasi.Kodla(y, en, boy, ".png"); if (sifre) p = _b.Oku(f)[..16].Concat(Cevir(p, a)).ToArray(); _b.Koy(f, p, "görsel"); _b.Say("görsel"); }
    }
    static byte[] Cevir(byte[] v, byte[] a) { var r = (byte[])v.Clone(); for (int i = 0; i < 16 && i < r.Length; i++) r[i] ^= a[i]; return r; }
}
