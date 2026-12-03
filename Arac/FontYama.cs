using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace TurkceYamaArac
{
    /// <summary>
    /// TrueType (glyf tabanlı) yazı tiplerine eksik Türkçe harfleri ekler.
    /// Harfler fontun kendi parçalarından üretilir, böylece stil birebir korunur:
    ///   ğ/Ğ = g/G + breve (˘, yoksa й/ў'nin üst kısmı)    ş/Ş = s/S + çengel (¸, yoksa ç'nin alt kısmı)
    ///   İ  = I + nokta (˙, yoksa i'nin noktası)           ı   = i'nin noktasız hali
    /// Orijinal font dosyası değiştirilmez; yeni dosya yazılır.
    /// </summary>
    internal sealed class FontYama
    {
        sealed class Tablo { public string Etiket; public byte[] Veri; }
        sealed class Kontur { public List<(int x, int y, bool on)> N = new List<(int, int, bool)>(); }
        sealed class Glif { public List<Kontur> K = new List<Kontur>(); public int Ilerleme, Lsb; }

        readonly List<Tablo> _tablolar = new List<Tablo>();
        int _glifSay, _hMetrikSay, _locaUzun;
        readonly List<byte[]> _glifVeri = new List<byte[]>();
        readonly List<(int adv, int lsb)> _metrik = new List<(int, int)>();
        readonly Dictionary<int, int> _cmap = new Dictionary<int, int>();
        public readonly List<string> Rapor = new List<string>();

        byte[] T(string e) => _tablolar.FirstOrDefault(t => t.Etiket == e)?.Veri;
        static int U16(byte[] b, int o) => (b[o] << 8) | b[o + 1];
        static int S16(byte[] b, int o) => (short)((b[o] << 8) | b[o + 1]);
        static uint U32(byte[] b, int o) => (uint)((b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3]);

        /// <summary>Fontun (TrueType ya da CFF) içerdiği karakterler — yalnızca cmap okunur.</summary>
        public static HashSet<int> Karakterler(string yol)
        {
            var f = new FontYama();
            var b = File.ReadAllBytes(yol);
            int n = U16(b, 4);
            for (int i = 0; i < n; i++)
            {
                int o = 12 + i * 16;
                f._tablolar.Add(new Tablo { Etiket = Encoding.ASCII.GetString(b, o, 4), Veri = b.Skip((int)U32(b, o + 8)).Take((int)U32(b, o + 12)).ToArray() });
            }
            f.CmapOku();
            return new HashSet<int>(f._cmap.Keys);
        }

        public static FontYama Oku(string yol)
        {
            var f = new FontYama();
            var b = File.ReadAllBytes(yol);
            int n = U16(b, 4);
            for (int i = 0; i < n; i++)
            {
                int o = 12 + i * 16;
                var et = Encoding.ASCII.GetString(b, o, 4);
                int ofs = (int)U32(b, o + 8), boy = (int)U32(b, o + 12);
                f._tablolar.Add(new Tablo { Etiket = et, Veri = b.Skip(ofs).Take(boy).ToArray() });
            }
            if (f.T("glyf") == null) throw new Exception("Bu font glyf tabanlı değil (CFF/OTF desteklenmiyor).");
            var head = f.T("head"); f._locaUzun = S16(head, 50);
            f._glifSay = U16(f.T("maxp"), 4);
            f._hMetrikSay = U16(f.T("hhea"), 34);
            var loca = f.T("loca"); var glyf = f.T("glyf");
            for (int g = 0; g < f._glifSay; g++)
            {
                int a = f._locaUzun == 1 ? (int)U32(loca, g * 4) : U16(loca, g * 2) * 2;
                int z = f._locaUzun == 1 ? (int)U32(loca, g * 4 + 4) : U16(loca, g * 2 + 2) * 2;
                f._glifVeri.Add(glyf.Skip(a).Take(z - a).ToArray());
            }
            var hmtx = f.T("hmtx"); int sonAdv = 0;
            for (int g = 0; g < f._glifSay; g++)
            {
                if (g < f._hMetrikSay) { sonAdv = U16(hmtx, g * 4); f._metrik.Add((sonAdv, S16(hmtx, g * 4 + 2))); }
                else f._metrik.Add((sonAdv, S16(hmtx, f._hMetrikSay * 4 + (g - f._hMetrikSay) * 2)));
            }
            f.CmapOku();
            return f;
        }

        void CmapOku()
        {
            var c = T("cmap"); int n = U16(c, 2);
            int en = -1, enPuan = -1;
            for (int i = 0; i < n; i++)
            {
                int pid = U16(c, 4 + i * 8), eid = U16(c, 6 + i * 8); int ofs = (int)U32(c, 8 + i * 8);
                int fmt = U16(c, ofs);
                int puan = (pid == 3 && eid == 10 && fmt == 12) ? 3 : (pid == 3 && eid == 1 && fmt == 4) ? 2 : (pid == 0 && (fmt == 4 || fmt == 12)) ? 1 : -1;
                if (puan > enPuan) { enPuan = puan; en = ofs; }
            }
            if (en < 0) throw new Exception("Unicode cmap bulunamadı.");
            int format = U16(c, en);
            if (format == 4)
            {
                int segX2 = U16(c, en + 6);
                int endO = en + 14, startO = endO + segX2 + 2, deltaO = startO + segX2, rangeO = deltaO + segX2;
                for (int s = 0; s < segX2 / 2; s++)
                {
                    int bas = U16(c, startO + s * 2), son = U16(c, endO + s * 2), delta = S16(c, deltaO + s * 2), ro = U16(c, rangeO + s * 2);
                    for (int ch = bas; ch <= son && ch != 0xFFFF; ch++)
                    {
                        int gid;
                        if (ro == 0) gid = (ch + delta) & 0xFFFF;
                        else { int adr = rangeO + s * 2 + ro + (ch - bas) * 2; gid = U16(c, adr); if (gid != 0) gid = (gid + delta) & 0xFFFF; }
                        if (gid != 0) _cmap[ch] = gid;
                    }
                }
            }
            else
            {
                int ng = (int)U32(c, en + 12);
                for (int i = 0; i < ng; i++)
                {
                    int o = en + 16 + i * 12; uint s = U32(c, o), e = U32(c, o + 4), g = U32(c, o + 8);
                    for (uint ch = s; ch <= e; ch++) _cmap[(int)ch] = (int)(g + ch - s);
                }
            }
        }

        public bool Var(char c) => _cmap.ContainsKey(c);

        // ---------- glif çözme / kodlama ----------
        Glif Coz(int gid, int derinlik = 0)
        {
            var g = new Glif { Ilerleme = _metrik[gid].adv, Lsb = _metrik[gid].lsb };
            var b = _glifVeri[gid];
            if (b.Length == 0) return g;
            int nk = S16(b, 0);
            if (nk >= 0)
            {
                var sonlar = new int[nk]; for (int i = 0; i < nk; i++) sonlar[i] = U16(b, 10 + i * 2);
                int np = nk == 0 ? 0 : sonlar[nk - 1] + 1;
                int o = 10 + nk * 2; int il = U16(b, o); o += 2 + il;
                var fl = new byte[np];
                for (int i = 0; i < np;) { byte f = b[o++]; fl[i++] = f; if ((f & 8) != 0) { int r = b[o++]; while (r-- > 0) fl[i++] = f; } }
                var xs = new int[np]; int x = 0;
                for (int i = 0; i < np; i++) { if ((fl[i] & 2) != 0) { int d = b[o++]; x += (fl[i] & 16) != 0 ? d : -d; } else if ((fl[i] & 16) == 0) { x += S16(b, o); o += 2; } xs[i] = x; }
                var ys = new int[np]; int y = 0;
                for (int i = 0; i < np; i++) { if ((fl[i] & 4) != 0) { int d = b[o++]; y += (fl[i] & 32) != 0 ? d : -d; } else if ((fl[i] & 32) == 0) { y += S16(b, o); o += 2; } ys[i] = y; }
                int p = 0;
                for (int k = 0; k < nk; k++) { var kt = new Kontur(); for (; p <= sonlar[k]; p++) kt.N.Add((xs[p], ys[p], (fl[p] & 1) != 0)); g.K.Add(kt); }
            }
            else if (derinlik < 8)
            {
                int o = 10; int bayrak;
                do
                {
                    bayrak = U16(b, o); int alt = U16(b, o + 2); o += 4;
                    int dx, dy;
                    if ((bayrak & 1) != 0) { dx = S16(b, o); dy = S16(b, o + 2); o += 4; } else { dx = (sbyte)b[o]; dy = (sbyte)b[o + 1]; o += 2; }
                    double sx = 1, sy = 1, s01 = 0, s10 = 0;
                    if ((bayrak & 8) != 0) { sx = sy = S16(b, o) / 16384.0; o += 2; }
                    else if ((bayrak & 0x40) != 0) { sx = S16(b, o) / 16384.0; sy = S16(b, o + 2) / 16384.0; o += 4; }
                    else if ((bayrak & 0x80) != 0) { sx = S16(b, o) / 16384.0; s01 = S16(b, o + 2) / 16384.0; s10 = S16(b, o + 4) / 16384.0; sy = S16(b, o + 6) / 16384.0; o += 8; }
                    if ((bayrak & 2) == 0) { dx = 0; dy = 0; } // nokta eşleme desteklenmez
                    var ag = Coz(alt, derinlik + 1);
                    foreach (var k in ag.K)
                    {
                        var kt = new Kontur();
                        foreach (var n in k.N) kt.N.Add(((int)Math.Round(n.x * sx + n.y * s10) + dx, (int)Math.Round(n.x * s01 + n.y * sy) + dy, n.on));
                        g.K.Add(kt);
                    }
                    if ((bayrak & 0x200) != 0) { g.Ilerleme = ag.Ilerleme; }
                } while ((bayrak & 0x20) != 0);
            }
            return g;
        }

        static byte[] Kodla(Glif g)
        {
            var ms = new MemoryStream(); var w = new BinaryWriter(ms);
            void W16(int v) { w.Write((byte)(v >> 8)); w.Write((byte)v); }
            var tum = g.K.SelectMany(k => k.N).ToList();
            if (tum.Count == 0) return new byte[0];
            W16(g.K.Count);
            W16(tum.Min(n => n.x)); W16(tum.Min(n => n.y)); W16(tum.Max(n => n.x)); W16(tum.Max(n => n.y));
            int son = -1; foreach (var k in g.K) { son += k.N.Count; W16(son); }
            W16(0);
            foreach (var n in tum) w.Write((byte)(n.on ? 1 : 0));
            int px = 0; foreach (var n in tum) { W16(n.x - px); px = n.x; }
            int py = 0; foreach (var n in tum) { W16(n.y - py); py = n.y; }
            if (ms.Length % 2 == 1) w.Write((byte)0);
            return ms.ToArray();
        }

        static (int x0, int y0, int x1, int y1) Kutu(IEnumerable<Kontur> k)
        {
            var t = k.SelectMany(c => c.N).ToList();
            if (t.Count == 0) return (0, 0, 0, 0);
            return (t.Min(n => n.x), t.Min(n => n.y), t.Max(n => n.x), t.Max(n => n.y));
        }

        Glif GlifOf(char c) => _cmap.TryGetValue(c, out var g) ? Coz(g) : null;

        int YukseklikUst(char c) { var g = GlifOf(c); return g == null || g.K.Count == 0 ? 0 : Kutu(g.K).y1; }

        /// <summary>Kaynak glifin x-yüksekliği üstündeki (ust=true) ya da taban çizgisi altındaki konturlarını alır.</summary>
        List<Kontur> Parca(char kaynak, bool ust, int esik)
        {
            var g = GlifOf(kaynak); if (g == null) return null;
            var p = ust ? g.K.Where(k => Kutu(new[] { k }).y0 >= esik).ToList() : g.K.Where(k => Kutu(new[] { k }).y1 <= esik).ToList();
            return p.Count > 0 && p.Count < g.K.Count ? p : null;
        }

        List<Kontur> Isaret(char bagimsiz, IEnumerable<(char c, bool ust)> yedekler, int xH)
        {
            var g = GlifOf(bagimsiz);
            if (g != null && g.K.Count > 0) return g.K;
            foreach (var (c, ust) in yedekler)
            {
                var p = Parca(c, ust, ust ? xH : 0);
                if (p != null) return p;
            }
            return null;
        }

        void Ekle(char hedef, char taban, List<Kontur> isaret, int yKaydir, Glif hazir = null)
        {
            if (_cmap.ContainsKey(hedef)) return;
            Glif g;
            if (hazir != null) g = hazir;
            else
            {
                var b = GlifOf(taban);
                if (b == null || isaret == null) { Rapor.Add($"'{hedef}' üretilemedi (parça yok)"); return; }
                var kb = Kutu(b.K); var ki = Kutu(isaret);
                int dx = (kb.x0 + kb.x1) / 2 - (ki.x0 + ki.x1) / 2;
                g = new Glif { Ilerleme = b.Ilerleme, Lsb = b.Lsb };
                g.K.AddRange(b.K);
                foreach (var k in isaret) { var kt = new Kontur(); foreach (var n in k.N) kt.N.Add((n.x + dx, n.y + yKaydir, n.on)); g.K.Add(kt); }
            }
            var veri = Kodla(g);
            int yeni = _glifVeri.Count;
            _glifVeri.Add(veri);
            _metrik.Add((g.Ilerleme, g.K.Count > 0 ? Kutu(g.K).x0 : 0));
            _cmap[hedef] = yeni;
            Rapor.Add($"'{hedef}' eklendi (glif {yeni})");
        }

        /// <summary>Eksik Türkçe harfleri ekler. Dönüş: eklenen harf sayısı.</summary>
        public int TurkceTamamla()
        {
            int once = _cmap.Count;
            int xH = YukseklikUst('x'), capH = YukseklikUst('H');
            int yuk = Math.Max(0, capH - xH);
            var breve = Isaret('˘', new[] { ('й', true), ('ў', true), ('ă', true), ('ŭ', true), ('ĕ', true), ('ŏ', true), ('ĭ', true) }, xH)
                        ?? BreveCiz(xH);
            var nokta = Isaret('˙', new[] { ('i', true), ('j', true), ('і', true) }, xH);
            var cengel = Isaret('¸', new[] { ('ç', false), ('Ç', false) }, 0);
            Ekle('ğ', 'g', breve, 0);
            Ekle('Ğ', 'G', breve, yuk);
            Ekle('ş', 's', cengel, 0);
            Ekle('Ş', 'S', cengel, 0);
            Ekle('İ', 'I', nokta, yuk);
            if (!_cmap.ContainsKey('ı'))
            {
                var i = GlifOf('i');
                if (i != null)
                {
                    var govde = i.K.Where(k => Kutu(new[] { k }).y0 < xH).ToList();
                    if (govde.Count > 0 && govde.Count < i.K.Count) { var g = new Glif { Ilerleme = i.Ilerleme }; g.K.AddRange(govde); Ekle('ı', 'i', null, 0, g); }
                    else Rapor.Add("'ı' üretilemedi");
                }
            }
            // Yalnızca büyük harfli fontlarda (küçük harfler büyük harf olarak çizilir) Türkçe büyük harf kuralı:
            // i -> İ, ı -> I. Aksi halde "yeni" kelimesi "YENI" görünür.
            if (TumuBuyukHarf() && _cmap.TryGetValue('İ', out var gI) && _cmap.TryGetValue('I', out var gBuyukI))
            {
                _cmap['i'] = gI; _cmap['ı'] = gBuyukI;
                Rapor.Add("Büyük harfli font: i→İ, ı→I eşlendi");
                return _cmap.Count - once + 1;
            }
            return _cmap.Count - once;
        }

        /// <summary>
        /// Fontta hiçbir breve kaynağı yoksa breve'yi (ğ şapkası) çizer: kalınlık 'l' gövdesinden,
        /// genişlik 'o'dan, yükseklik ü noktalarından (yoksa x-yüksekliğinden) alınır.
        /// </summary>
        List<Kontur> BreveCiz(int xH)
        {
            var o = GlifOf('o'); var l = GlifOf('l');
            if (o == null || o.K.Count == 0 || xH <= 0) return null;
            var ko = Kutu(o.K);
            int t = l != null && l.K.Count > 0 ? Kutu(l.K).x1 - Kutu(l.K).x0 : xH / 7;
            t = Math.Clamp(t, Math.Max(2, xH / 12), xH / 4);
            int w = Math.Max(t * 3, (int)((ko.x1 - ko.x0) * 0.62));
            int yb = xH + Math.Max(t / 2, xH / 8);
            var u = Parca('ü', true, xH);
            if (u != null) yb = Kutu(u).y0;
            int h = Math.Max(t + 2, (int)(xH * 0.30));
            int yt = yb + h;
            int cx = (ko.x0 + ko.x1) / 2, x0 = cx - w / 2, x1 = cx + w / 2;
            var k = new Kontur();
            k.N.Add((x0, yt, true)); k.N.Add((x0, yb, false)); k.N.Add((cx, yb, true)); k.N.Add((x1, yb, false)); k.N.Add((x1, yt, true));
            k.N.Add((x1 - t, yt, true)); k.N.Add((x1 - t, yb + t, false)); k.N.Add((cx, yb + t, true)); k.N.Add((x0 + t, yb + t, false)); k.N.Add((x0 + t, yt, true));
            Rapor.Add("breve kaynağı yok; çizilerek üretildi");
            return new List<Kontur> { k };
        }

        bool TumuBuyukHarf()
        {
            int ayni = 0;
            foreach (var (k, b) in new[] { ('a', 'A'), ('e', 'E'), ('r', 'R'), ('n', 'N') })
            {
                if (!_cmap.TryGetValue(k, out var gk) || !_cmap.TryGetValue(b, out var gb)) return false;
                if (gk == gb || _glifVeri[gk].SequenceEqual(_glifVeri[gb])) ayni++;
            }
            return ayni == 4;
        }

        // ---------- yazma ----------
        public void Yaz(string yol)
        {
            int n = _glifVeri.Count;
            // glyf + loca (uzun biçim)
            var glyf = new MemoryStream(); var loca = new MemoryStream();
            void L32(MemoryStream m, uint v) { m.WriteByte((byte)(v >> 24)); m.WriteByte((byte)(v >> 16)); m.WriteByte((byte)(v >> 8)); m.WriteByte((byte)v); }
            for (int g = 0; g < n; g++) { L32(loca, (uint)glyf.Length); glyf.Write(_glifVeri[g]); while (glyf.Length % 4 != 0) glyf.WriteByte(0); }
            L32(loca, (uint)glyf.Length);
            // hmtx (hepsi tam metrik)
            var hmtx = new MemoryStream();
            foreach (var (adv, lsb) in _metrik) { hmtx.WriteByte((byte)(adv >> 8)); hmtx.WriteByte((byte)adv); hmtx.WriteByte((byte)(lsb >> 8)); hmtx.WriteByte((byte)lsb); }
            var head = (byte[])T("head").Clone(); head[50] = 0; head[51] = 1; // indexToLocFormat = uzun
            head[8] = head[9] = head[10] = head[11] = 0;
            var maxp = (byte[])T("maxp").Clone(); maxp[4] = (byte)(n >> 8); maxp[5] = (byte)n;
            if (maxp.Length >= 32)
            {
                int mp = U16(maxp, 6), mc = U16(maxp, 8);
                foreach (var v in _glifVeri) if (v.Length >= 10 && S16(v, 0) > 0) { int c = S16(v, 0); int p = U16(v, 10 + (c - 1) * 2) + 1; mp = Math.Max(mp, p); mc = Math.Max(mc, c); }
                maxp[6] = (byte)(mp >> 8); maxp[7] = (byte)mp; maxp[8] = (byte)(mc >> 8); maxp[9] = (byte)mc;
            }
            var hhea = (byte[])T("hhea").Clone(); hhea[34] = (byte)(n >> 8); hhea[35] = (byte)n;
            var yeni = new Dictionary<string, byte[]>();
            foreach (var t in _tablolar) yeni[t.Etiket] = t.Veri;
            yeni["glyf"] = glyf.ToArray(); yeni["loca"] = loca.ToArray(); yeni["hmtx"] = hmtx.ToArray();
            yeni["head"] = head; yeni["maxp"] = maxp; yeni["hhea"] = hhea;
            yeni["cmap"] = CmapYaz();
            // glif sayısına bağlı, yeniden üretmediğimiz tablolar
            foreach (var e in new[] { "hdmx", "LTSH", "VDMX", "DSIG" }) yeni.Remove(e);
            if (yeni.TryGetValue("post", out var post) && post.Length >= 32 && U32(post, 0) == 0x00020000)
            { var p = post.Take(32).ToArray(); p[0] = 0; p[1] = 3; p[2] = 0; p[3] = 0; yeni["post"] = p; }

            var etiketler = yeni.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();
            var ms = new MemoryStream();
            void W16(int v) { ms.WriteByte((byte)(v >> 8)); ms.WriteByte((byte)v); }
            void W32(uint v) { ms.WriteByte((byte)(v >> 24)); ms.WriteByte((byte)(v >> 16)); ms.WriteByte((byte)(v >> 8)); ms.WriteByte((byte)v); }
            int nt = etiketler.Count; int es = 1, ust = 0; while (es * 2 <= nt) { es *= 2; ust++; }
            W32(0x00010000); W16(nt); W16(es * 16); W16(ust); W16(nt * 16 - es * 16);
            long dizin = ms.Length; ms.Write(new byte[nt * 16]);
            var kayit = new List<(string e, uint sum, uint ofs, uint boy)>();
            foreach (var e in etiketler)
            {
                var v = yeni[e]; uint ofs = (uint)ms.Length; ms.Write(v); while (ms.Length % 4 != 0) ms.WriteByte(0);
                kayit.Add((e, Toplam(v), ofs, (uint)v.Length));
            }
            ms.Position = dizin;
            foreach (var k in kayit) { ms.Write(Encoding.ASCII.GetBytes(k.e)); W32(k.sum); W32(k.ofs); W32(k.boy); }
            var tum = ms.ToArray();
            uint ayar = 0xB1B0AFBA - Toplam(tum);
            var hk = kayit.First(k => k.e == "head");
            tum[hk.ofs + 8] = (byte)(ayar >> 24); tum[hk.ofs + 9] = (byte)(ayar >> 16); tum[hk.ofs + 10] = (byte)(ayar >> 8); tum[hk.ofs + 11] = (byte)ayar;
            File.WriteAllBytes(yol, tum);
        }

        static uint Toplam(byte[] v)
        {
            uint s = 0;
            for (int i = 0; i < v.Length; i += 4)
            {
                uint w = 0; for (int j = 0; j < 4; j++) w = (w << 8) | (i + j < v.Length ? v[i + j] : (byte)0);
                s += w;
            }
            return s;
        }

        /// <summary>Tüm eşlemeleri (3,1) format 4 + (3,10) format 12 olarak yazar.</summary>
        byte[] CmapYaz()
        {
            var bmp = _cmap.Where(k => k.Key < 0xFFFF).OrderBy(k => k.Key).ToList();
            // format 4: her ardışık aralık bir segment, glif kimlikleri idRangeOffset ile dizi olarak
            var seg = new List<(int s, int e, List<int> g)>();
            foreach (var kv in bmp)
            {
                if (seg.Count > 0 && seg[^1].e == kv.Key - 1) { var x = seg[^1]; x.g.Add(kv.Value); seg[^1] = (x.s, kv.Key, x.g); }
                else seg.Add((kv.Key, kv.Key, new List<int> { kv.Value }));
            }
            seg.Add((0xFFFF, 0xFFFF, new List<int> { 0 }));
            int ns = seg.Count;
            var f4 = new MemoryStream();
            void A(int v) { f4.WriteByte((byte)(v >> 8)); f4.WriteByte((byte)v); }
            int es = 1, ust = 0; while (es * 2 <= ns) { es *= 2; ust++; }
            int glifDizi = seg.Take(ns - 1).Sum(s => s.g.Count);
            int boy = 16 + ns * 8 + glifDizi * 2;
            A(4); A(boy); A(0); A(ns * 2); A(es * 2); A(ust); A(ns * 2 - es * 2);
            foreach (var s in seg) A(s.e); A(0);
            foreach (var s in seg) A(s.s);
            foreach (var s in seg) A(s.s == 0xFFFF ? 1 : 0);
            int kalan = 0;
            for (int i = 0; i < ns; i++)
            {
                if (seg[i].s == 0xFFFF) { A(0); continue; }
                int ofs = (ns - i) * 2 + kalan * 2; A(ofs); kalan += seg[i].g.Count;
            }
            foreach (var s in seg.Take(ns - 1)) foreach (var g in s.g) A(g);
            var b4 = f4.ToArray();
            // format 12
            var f12 = new MemoryStream();
            void B(uint v) { f12.WriteByte((byte)(v >> 24)); f12.WriteByte((byte)(v >> 16)); f12.WriteByte((byte)(v >> 8)); f12.WriteByte((byte)v); }
            var gr = new List<(int s, int e, int g)>();
            foreach (var kv in _cmap.OrderBy(k => k.Key))
            {
                if (gr.Count > 0 && gr[^1].e == kv.Key - 1 && gr[^1].g + (kv.Key - gr[^1].s) == kv.Value) gr[^1] = (gr[^1].s, kv.Key, gr[^1].g);
                else gr.Add((kv.Key, kv.Key, kv.Value));
            }
            f12.WriteByte(0); f12.WriteByte(12); f12.WriteByte(0); f12.WriteByte(0);
            B((uint)(16 + gr.Count * 12)); B(0); B((uint)gr.Count);
            foreach (var g in gr) { B((uint)g.s); B((uint)g.e); B((uint)g.g); }
            var b12 = f12.ToArray();
            var c = new MemoryStream();
            void C16(int v) { c.WriteByte((byte)(v >> 8)); c.WriteByte((byte)v); }
            void C32(uint v) { c.WriteByte((byte)(v >> 24)); c.WriteByte((byte)(v >> 16)); c.WriteByte((byte)(v >> 8)); c.WriteByte((byte)v); }
            C16(0); C16(3);
            uint o0 = 4 + 3 * 8;
            C16(0); C16(3); C32(o0);
            C16(3); C16(1); C32(o0);
            C16(3); C16(10); C32(o0 + (uint)b4.Length);
            c.Write(b4); c.Write(b12);
            return c.ToArray();
        }
    }
}
