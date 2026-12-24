using System.Buffers.Binary;
using System.Text;
using Iced.Intel;
using static Iced.Intel.AssemblerRegisters;
using Decoder = Iced.Intel.Decoder;

namespace TurkceYama.Motorlar.Unity;

/// <summary>
/// IL2CPP oyunlarda hem ekranda görünen hem kodun anahtar olarak kullandığı metinler veride değiştirilemez. Bunun yerine GameAssembly.dll'e küçük bir
/// bölüm eklenir: ekrana yazan yöntemlerin (TMP_Text.text = ..., Text.text = ...) girişinde metin sözlükte aranır, varsa Türkçesi gösterilir.
/// Oyunun verisi, kayıtları ve ağ iletileri değişmez; sözlükte olmayan metin aynen geçer.
/// </summary>
public static class Il2CppKanca
{
    /// <summary>
    /// Değeri yalnız ekrana giden yöntem: hangi yazmaçlardaki metinler girişte çevrilir (bit maskesi: rcx, rdx, r8, r9), dönen metin çevrilecek mi,
    /// yöntemin bütün parametre sayısı (gizli olanlar dâhil).
    /// </summary>
    public readonly record struct Giris(ulong Adres, int Maske, bool Donus, int Par, string Ad);
    /// <summary>Metni bir cümleye katan çağrı (String.Concat/Format): "call hedef" komutunun yeri ve çevrilecek parametreler (bit maskesi).</summary>
    public readonly record struct Cagri(ulong Ip, ulong Hedef, int Maske);
    const string BolumAdi = ".tykanca"; const uint Imza = 0x4B595431; const int EnUzun = 4000;

    // ---------------- PE ----------------
    sealed class Pe
    {
        public byte[] V; public int Bas, Ops, Tablo, Adet; public ulong Taban; public uint BolumHiza, DosyaHiza, BaslikBoy, Boy;
        public uint U(int y) => BinaryPrimitives.ReadUInt32LittleEndian(V.AsSpan(y)); public void Yaz(int y, uint d) => BinaryPrimitives.WriteUInt32LittleEndian(V.AsSpan(y), d); ushort S(int y) => BinaryPrimitives.ReadUInt16LittleEndian(V.AsSpan(y));
        public static Pe Oku(byte[] v)
        {
            if (v.Length < 1024 || v[0] != 'M' || v[1] != 'Z') return null; var p = new Pe { V = v }; p.Bas = (int)p.U(0x3C); if (p.Bas <= 0 || p.Bas > v.Length - 400 || p.U(p.Bas) != 0x4550 || p.S(p.Bas + 4) != 0x8664) return null; p.Adet = p.S(p.Bas + 6); p.Ops = p.Bas + 24; if (p.S(p.Ops) != 0x20B) return null;
            p.Tablo = p.Ops + p.S(p.Bas + 20); p.Taban = BinaryPrimitives.ReadUInt64LittleEndian(v.AsSpan(p.Ops + 24)); p.BolumHiza = p.U(p.Ops + 32); p.DosyaHiza = p.U(p.Ops + 36); p.Boy = p.U(p.Ops + 56); p.BaslikBoy = p.U(p.Ops + 60); return p;
        }
        public IEnumerable<(string ad, uint va, uint vs, uint raw, uint rs, int yer)> Bolumler() { for (int i = 0; i < Adet; i++) { int y = Tablo + 40 * i; yield return (Encoding.ASCII.GetString(V, y, 8).TrimEnd('\0'), U(y + 12), U(y + 8), U(y + 20), U(y + 16), y); } }
        public int Ham(ulong adr) { if (adr < Taban) return -1; uint r = (uint)(adr - Taban); foreach (var b in Bolumler()) if (r >= b.va && r < b.va + b.rs) return (int)(b.raw + (r - b.va)); return -1; }
        /// <summary>Dışa açılan işlevin adresi (il2cpp_string_new_utf16 gibi).</summary>
        public ulong Disa(string ad)
        {
            uint dr = U(Ops + 112); if (dr == 0) return 0; int d = Ham(Taban + dr); if (d < 0) return 0; int n = (int)U(d + 24), isl = Ham(Taban + U(d + 28)), adl = Ham(Taban + U(d + 32)), sir = Ham(Taban + U(d + 36)); if (isl < 0 || adl < 0 || sir < 0) return 0;
            for (int i = 0; i < n; i++) { int y = Ham(Taban + U(adl + 4 * i)); if (y >= 0 && y + ad.Length < V.Length && V[y + ad.Length] == 0 && Encoding.ASCII.GetString(V, y, ad.Length) == ad) return Taban + U(isl + 4 * S(sir + 2 * i)); } return 0;
        }
        /// <summary>Dosyanın sonuna çalıştırılabilir yeni bir bölüm ekler; bölüm başlığı için yer yoksa başlık alanı büyütülür.</summary>
        public byte[] BolumEkle(string ad, byte[] ic, uint va)
        {
            uint fark = 0; if (Tablo + 40 * (Adet + 1) > BaslikBoy) { fark = DosyaHiza; if (BaslikBoy + fark > Bolumler().Min(b => b.va)) return null; } int hamSon = 0; foreach (var b in Bolumler()) if (b.rs > 0) hamSon = Math.Max(hamSon, (int)(b.raw + b.rs));
            uint H(uint x, uint h) => (x + h - 1) / h * h; int yeniHam = (int)H((uint)hamSon + fark, DosyaHiza); int rs = (int)H((uint)ic.Length, DosyaHiza); var c = new byte[yeniHam + rs]; V.AsSpan(0, (int)BaslikBoy).CopyTo(c); V.AsSpan((int)BaslikBoy, hamSon - (int)BaslikBoy).CopyTo(c.AsSpan((int)(BaslikBoy + fark))); ic.CopyTo(c, yeniHam); var p = Oku(c);
            if (fark > 0)
            {
                for (int i = 0; i < Adet; i++) if (p.U(p.Tablo + 40 * i + 20) != 0) p.Yaz(p.Tablo + 40 * i + 20, p.U(p.Tablo + 40 * i + 20) + fark); p.Yaz(p.Ops + 60, BaslikBoy + fark);
                uint hr = p.U(p.Ops + 112 + 48), hb = p.U(p.Ops + 112 + 52); if (hr != 0 && p.Ham(Taban + hr) is > 0 and var hy) for (int i = 0; i + 28 <= hb; i += 28) if (p.U(hy + i + 24) != 0) p.Yaz(hy + i + 24, p.U(hy + i + 24) + fark);         // hata ayıklama dizini
            }
            int yb = p.Tablo + 40 * Adet; c.AsSpan(yb, 40).Clear(); Encoding.ASCII.GetBytes(ad).CopyTo(c, yb); p.Yaz(yb + 8, (uint)ic.Length); p.Yaz(yb + 12, va); p.Yaz(yb + 16, (uint)rs); p.Yaz(yb + 20, (uint)yeniHam); p.Yaz(yb + 36, 0x60000020);
            BinaryPrimitives.WriteUInt16LittleEndian(c.AsSpan(Bas + 6), (ushort)(Adet + 1)); p.Yaz(p.Ops + 56, H(va + (uint)ic.Length, BolumHiza)); p.Yaz(p.Ops + 64, 0); p.Yaz(p.Ops + 112 + 32, 0); p.Yaz(p.Ops + 112 + 36, 0); return c;        // boy, sağlama, (geçersizleşen) imza
        }
        /// <summary>İstisna tablosunu (.pdata) genişletir: yeni işlevlerin yığın düzeni de bilinsin; oyunun istisnaları kancanın içinden geçebilir.</summary>
        public (uint va, uint boy) Istisna => (U(Ops + 112 + 24), U(Ops + 112 + 28));
        public void IstisnaKoy(uint va, uint boy) { Yaz(Ops + 112 + 24, va); Yaz(Ops + 112 + 28, boy); }
        public uint YeniYer() { uint son = 0; foreach (var b in Bolumler()) son = Math.Max(son, b.va + Math.Max(b.vs, b.rs)); return (son + BolumHiza - 1) / BolumHiza * BolumHiza; }
    }

    // ---------------- sözlük ----------------
    static uint Ozet(string s) { uint h = 2166136261; foreach (var c in s) h = (h ^ c) * 16777619; return h; }
    /// <summary>Bellekte aranan açık adresli tablo: her satır (özet, İngilizcenin yeri, uzunluklar, Türkçenin yeri); ardından UTF-16 metinler.</summary>
    static byte[] Tablo(IReadOnlyDictionary<string, string> sozluk, out int maske, out int enUzun)
    {
        var l = sozluk.Where(x => x.Key.Length is > 0 and <= EnUzun && x.Value.Length is > 0 and < 60000 && x.Key != x.Value).ToList(); int n = 16; while (n < l.Count * 2) n *= 2; maske = n - 1; enUzun = l.Count == 0 ? 0 : l.Max(x => x.Key.Length); var satir = new byte[n * 16]; var metin = new MemoryStream();
        foreach (var (en, tr) in l)
        {
            uint h = Ozet(en); int i = (int)(h & (uint)maske); while (BinaryPrimitives.ReadUInt32LittleEndian(satir.AsSpan(i * 16 + 8)) != 0) i = (i + 1) & maske; var s = satir.AsSpan(i * 16); BinaryPrimitives.WriteUInt32LittleEndian(s, h);
            BinaryPrimitives.WriteUInt32LittleEndian(s[4..], (uint)(satir.Length + metin.Length)); metin.Write(Encoding.Unicode.GetBytes(en)); BinaryPrimitives.WriteUInt32LittleEndian(s[8..], (uint)(en.Length | tr.Length << 16)); BinaryPrimitives.WriteUInt32LittleEndian(s[12..], (uint)(satir.Length + metin.Length)); metin.Write(Encoding.Unicode.GetBytes(tr));
        }
        return satir.Concat(metin.ToArray()).ToArray();
    }

    /// <summary>Üretilen makine kodu ve değiştirilecek baytlar.</summary>
    internal sealed class Uretilen { public byte[] Kod; public readonly List<(ulong adr, byte[] bayt)> Yamalar = new(); public int Giris, Cagri; /** işlevlerin sınırları ve yığın düzeni (UNWIND_INFO) */ public readonly List<(ulong bas, ulong son, byte[] duzen)> Cerceveler = new(); }
    /// <summary>x64 yığın düzeni: önce itilen yazmaçlar, sonra ayrılan yer (komutların bittiği uzaklıklarla).</summary>
    static byte[] Duzen(IReadOnlyList<(int son, int yazmac)> itilen, int ayirSon, int ayir)
    {
        var k = new List<ushort>(); if (ayir <= 128) k.Add((ushort)(ayirSon | 2 << 8 | (ayir / 8 - 1) << 12)); else { k.Add((ushort)(ayirSon | 1 << 8)); k.Add((ushort)(ayir / 8)); } foreach (var (s, y) in itilen.Reverse()) k.Add((ushort)(s | y << 12));
        var b = new List<byte> { 1, (byte)ayirSon, (byte)k.Count, 0 }; if (k.Count % 2 == 1) k.Add(0); foreach (var x in k) { b.Add((byte)x); b.Add((byte)(x >> 8)); } return b.ToArray();
    }

    /// <summary>
    /// Bölümün içeriği: imza, sözlük, arama işlevi ve her yer için bir geçiş. Geçişler bütün parametre yazmaçlarını korur, yalnız metin parametresini
    /// (sözlükte varsa) Türkçesiyle değiştirir ve oyunun kendi koduna döner.
    /// </summary>
    internal static Uretilen Uret(ulong yer, ulong yeniMetin, IReadOnlyDictionary<string, string> sozluk, IEnumerable<Giris> girisler, IEnumerable<Cagri> cagrilar, Func<ulong, int, byte[]> oku, Func<ulong, ulong> islevSonu, Action<string> gunluk)
    {
        var u = new Uretilen(); var tablo = Tablo(sozluk, out int maske, out int enUzun); var basi = new byte[16]; BinaryPrimitives.WriteUInt32LittleEndian(basi, Imza); BinaryPrimitives.WriteInt32LittleEndian(basi.AsSpan(4), maske + 1); BinaryPrimitives.WriteInt32LittleEndian(basi.AsSpan(8), tablo.Length);
        ulong tabloAdr = yer + 16, kodAdr = (tabloAdr + (ulong)tablo.Length + 15) & ~15UL; var c = new Assembler(64); var ara = c.CreateLabel("ara"); var isaret = new List<(Label l, ulong adr, int boy, bool cagri)>(); var cerceve = new List<(Label bas, Label son, Label[] itme, int[] yazmac, Label ayirSon, int ayir)>(); Label Isaret() { var l = c.CreateLabel(); c.Label(ref l); c.nop(); return l; }
        // ---- ara: rcx = metin nesnesi → rax = aynı nesne ya da Türkçesi. Il2CppString: 0x10 uzunluk (int), 0x14 harfler (UTF-16)
        {
            var don = c.CreateLabel(); var ozet = c.CreateLabel(); var bak = c.CreateLabel(); var kars = c.CreateLabel(); var sonraki = c.CreateLabel(); var yok = c.CreateLabel(); var cik = c.CreateLabel(); var kisa = c.CreateLabel();
            c.Label(ref ara); c.mov(rax, rcx); c.test(rcx, rcx); c.je(kisa); c.mov(r8d, __dword_ptr[rcx + 0x10]); c.test(r8d, r8d); c.jle(kisa); c.cmp(r8d, enUzun); c.ja(kisa);
            var i1 = c.CreateLabel(); var i2 = c.CreateLabel(); var i3 = c.CreateLabel(); var i4 = c.CreateLabel(); c.push(rbx); c.Label(ref i1); c.push(rsi); c.Label(ref i2); c.push(rdi); c.Label(ref i3); c.sub(rsp, 0x20); c.Label(ref i4); c.mov(rbx, rcx); c.lea(r9, __[rcx + 0x14]); c.mov(r10d, unchecked((int)2166136261)); c.xor(r11d, r11d);
            c.Label(ref ozet); c.movzx(edx, __word_ptr[r9 + r11 * 2]); c.xor(r10d, edx); c.imul(r10d, r10d, 16777619); c.inc(r11d); c.cmp(r11d, r8d); c.jl(ozet);
            c.AddInstruction(Instruction.Create(Code.Lea_r64_m, Register.RSI, new MemoryOperand(Register.RIP, (long)tabloAdr))); c.mov(edx, r10d);
            c.Label(ref bak); c.and(edx, maske); c.mov(eax, edx); c.shl(rax, 4); c.lea(rdi, __[rsi + rax]); c.mov(eax, __dword_ptr[rdi + 8]); c.test(eax, eax); c.je(yok); c.cmp(__dword_ptr[rdi], r10d); c.jne(sonraki); c.movzx(ecx, ax); c.cmp(ecx, r8d); c.jne(sonraki);
            c.mov(eax, __dword_ptr[rdi + 4]); c.lea(r11, __[rsi + rax]); c.xor(ecx, ecx);
            c.Label(ref kars); c.movzx(eax, __word_ptr[r11 + rcx * 2]); c.cmp(ax, __word_ptr[r9 + rcx * 2]); c.jne(sonraki); c.inc(ecx); c.cmp(ecx, r8d); c.jl(kars);
            c.mov(eax, __dword_ptr[rdi + 12]); c.lea(rcx, __[rsi + rax]); c.movzx(edx, __word_ptr[rdi + 10]); c.call(yeniMetin); c.test(rax, rax); c.jne(cik);
            c.Label(ref yok); c.mov(rax, rbx); c.jmp(cik); c.Label(ref sonraki); c.inc(edx); c.jmp(bak);
            c.Label(ref cik); c.add(rsp, 0x20); c.pop(rdi); c.pop(rsi); c.pop(rbx); c.Label(ref kisa); c.ret(); cerceve.Add((ara, Isaret(), new[] { i1, i2, i3 }, new[] { 3, 6, 7 }, i4, 0x20));
        }
        void Cevir(int m)
        {
            // girişte rsp 16'nın katı + 8; 0x88 ayırınca çağrı için hizalı
            var c0 = Isaret(); var c1 = c.CreateLabel(); c.sub(rsp, 0x88); c.Label(ref c1); c.mov(__[rsp + 0x20], rcx); c.mov(__[rsp + 0x28], rdx); c.mov(__[rsp + 0x30], r8); c.mov(__[rsp + 0x38], r9); c.movups(__[rsp + 0x40], xmm0); c.movups(__[rsp + 0x50], xmm1); c.movups(__[rsp + 0x60], xmm2); c.movups(__[rsp + 0x70], xmm3);
            for (int i = 0; i < 4; i++) if ((m >> i & 1) != 0) { c.mov(rcx, __[rsp + 0x20 + 8 * i]); c.call(ara); c.mov(__[rsp + 0x20 + 8 * i], rax); }
            c.mov(rcx, __[rsp + 0x20]); c.mov(rdx, __[rsp + 0x28]); c.mov(r8, __[rsp + 0x30]); c.mov(r9, __[rsp + 0x38]); c.movups(xmm0, __[rsp + 0x40]); c.movups(xmm1, __[rsp + 0x50]); c.movups(xmm2, __[rsp + 0x60]); c.movups(xmm3, __[rsp + 0x70]); c.add(rsp, 0x88); cerceve.Add((c0, Isaret(), Array.Empty<Label>(), Array.Empty<int>(), c1, 0x88));
        }
        foreach (var g in girisler)
        {
            // girişteki en az 5 bayt "jmp geçiş" olur; oradaki komutlar geçişin sonuna taşınır
            var ham = oku(g.Adres, 48); if (ham == null) continue; var dc = Decoder.Create(64, ham, g.Adres); var l = new List<Instruction>(); int boy = 0; bool olur = true;
            while (boy < 5) { dc.Decode(out var k); if (k.IsInvalid || k.Mnemonic is Mnemonic.Int3 or Mnemonic.Ret || k.Code is Code.Mov_r64_imm64 /* yükleyici bu adresi düzeltir */ || boy + k.Length < 5 && k.FlowControl is FlowControl.UnconditionalBranch or FlowControl.IndirectBranch) { olur = false; break; } l.Add(k); boy += k.Length; if (k.FlowControl is FlowControl.UnconditionalBranch or FlowControl.IndirectBranch && boy < 5) { olur = false; break; } }
            if (!olur || Ortaya(g.Adres, boy, islevSonu(g.Adres), oku)) { gunluk?.Invoke($"{g.Ad}: girişi uygun değil, atlandı."); continue; }
            var et = c.CreateLabel(); c.Label(ref et); c.nop(); if (g.Maske != 0) Cevir(g.Maske); var govde = c.CreateLabel();
            if (g.Donus)
            {
                // asıl yöntem çağrılır (yığındaki parametreler kopyalanarak), dönen metin çevrilir
                int k = Math.Max(0, g.Par - 4), yer2 = 0x20 + 8 * k; if (yer2 % 16 == 0) yer2 += 8; var d0 = Isaret(); var d1 = c.CreateLabel(); c.sub(rsp, yer2); c.Label(ref d1); for (int j = 0; j < k; j++) { c.mov(rax, __[rsp + yer2 + 8 + 0x20 + 8 * j]); c.mov(__[rsp + 0x20 + 8 * j], rax); }
                c.call(govde); c.mov(rcx, rax); c.call(ara); c.add(rsp, yer2); c.ret(); cerceve.Add((d0, Isaret(), Array.Empty<Label>(), Array.Empty<int>(), d1, yer2));
            }
            c.Label(ref govde); foreach (var k in l) c.AddInstruction(k); if (l[^1].FlowControl is not (FlowControl.UnconditionalBranch or FlowControl.IndirectBranch)) c.jmp(g.Adres + (ulong)boy); isaret.Add((et, g.Adres, boy, false)); u.Giris++;
        }
        foreach (var g in cagrilar.GroupBy(x => (x.Hedef, x.Maske)))
        {
            var yerler = g.Where(x => oku(x.Ip, 5) is { } h && h[0] == 0xE8 && x.Ip + 5 + (ulong)(long)BinaryPrimitives.ReadInt32LittleEndian(h.AsSpan(1)) == x.Hedef).ToList(); if (yerler.Count == 0) continue;
            var et = c.CreateLabel(); c.Label(ref et); c.nop(); Cevir(g.Key.Maske); c.jmp(g.Key.Hedef); foreach (var y in yerler) { isaret.Add((et, y.Ip, 5, true)); u.Cagri++; }
        }
        var ms = new MemoryStream(); var r = c.Assemble(new StreamCodeWriter(ms), kodAdr, BlockEncoderOptions.ReturnNewInstructionOffsets); var kod = ms.ToArray(); var son = new byte[(int)(kodAdr - yer) + kod.Length]; basi.CopyTo(son, 0); tablo.CopyTo(son, 16); kod.CopyTo(son, (int)(kodAdr - yer)); u.Kod = son;
        foreach (var (l, adr, boy, cagri) in isaret) { long uzak = (long)r.GetLabelRIP(l) - (long)(adr + 5); if (uzak is > int.MaxValue or < int.MinValue) throw new InvalidOperationException("geçiş çok uzakta"); var by = new byte[boy]; Array.Fill(by, (byte)0x90); by[0] = cagri ? (byte)0xE8 : (byte)0xE9; BinaryPrimitives.WriteInt32LittleEndian(by.AsSpan(1), (int)uzak); u.Yamalar.Add((adr, by)); }
        foreach (var x in cerceve) { ulong a = r.GetLabelRIP(x.bas); u.Cerceveler.Add((a, r.GetLabelRIP(x.son), Duzen(x.itme.Select((l, i) => ((int)(r.GetLabelRIP(l) - a), x.yazmac[i])).ToList(), (int)(r.GetLabelRIP(x.ayirSon) - a), x.ayir))); }
        return u;
    }
    /// <summary>İşlevin içinden değiştirilecek baytların ortasına atlayan dal var mı.</summary>
    static bool Ortaya(ulong adr, int boy, ulong son, Func<ulong, int, byte[]> oku)
    {
        var v = oku(adr, (int)Math.Min(20_000, son - adr)); if (v == null) return false; var dc = Decoder.Create(64, v, adr); while (dc.IP < adr + (ulong)v.Length) { dc.Decode(out var k); if (k.IsInvalid) break; if (k.Op0Kind == OpKind.NearBranch64 && k.NearBranch64 > adr && k.NearBranch64 < adr + (ulong)boy) return true; } return false;
    }

    /// <summary>GameAssembly.dll'in çeviri bölümü eklenmiş hâli; uygun değilse null. Verilen dizi değiştirilir (dosya büyük olduğu için kopyalanmaz).</summary>
    public static byte[] Tak(byte[] dll, IReadOnlyDictionary<string, string> sozluk, IEnumerable<Giris> girisler, IEnumerable<Cagri> cagrilar, Func<ulong, ulong> islevSonu, Action<string> gunluk)
    {
        var p = Pe.Oku(dll); if (p == null || sozluk.Count == 0) return null; if (p.Bolumler().Any(b => b.ad == BolumAdi)) throw new InvalidOperationException("GameAssembly.dll zaten yamalı"); ulong ym = p.Disa("il2cpp_string_new_utf16"); if (ym == 0) { gunluk?.Invoke("GameAssembly.dll metin oluşturma işlevini dışa açmıyor; ekrana giderken çeviri yapılamıyor."); return null; }
        uint va = p.YeniYer(); byte[] Al(ulong a, int n) { int h = p.Ham(a); if (h < 0) return null; n = Math.Min(n, dll.Length - h); return dll.AsSpan(h, n).ToArray(); }
        var u = Uret(p.Taban + va, ym, sozluk, girisler, cagrilar, Al, islevSonu, gunluk); if (u.Yamalar.Count == 0) return null; foreach (var (adr, by) in u.Yamalar) by.CopyTo(dll, p.Ham(adr)); gunluk?.Invoke($"Ekrana giderken çevrilen {sozluk.Count} metin: {u.Giris} yazma yöntemi, {u.Cagri} cümle."); 
        // bölümün devamı: yeni işlevlerin yığın düzenleri ve genişletilmiş istisna tablosu
        var ic = new MemoryStream(); ic.Write(u.Kod); void Hizala() { while (ic.Length % 4 != 0) ic.WriteByte(0); } var satir = new List<uint>(); foreach (var (bas, son, duzen) in u.Cerceveler.OrderBy(x => x.bas)) { Hizala(); satir.Add((uint)(bas - p.Taban)); satir.Add((uint)(son - p.Taban)); satir.Add(va + (uint)ic.Length); ic.Write(duzen); } Hizala();
        var (iva, iboy) = p.Istisna; int iham = iva == 0 ? -1 : p.Ham(p.Taban + iva); uint yva = va + (uint)ic.Length; if (iham >= 0) ic.Write(dll, iham, (int)iboy); foreach (var x in satir) ic.Write(BitConverter.GetBytes(x)); p.IstisnaKoy(yva, va + (uint)ic.Length - yva);
        return p.BolumEkle(BolumAdi, ic.ToArray(), va);
    }
    /// <summary>Yamalı GameAssembly.dll içindeki sözlük (doğrulama için); yama yoksa boş.</summary>
    public static Dictionary<string, string> Sozluk(byte[] dll)
    {
        var r = new Dictionary<string, string>(StringComparer.Ordinal); var p = Pe.Oku(dll); if (p == null) return r; var b = p.Bolumler().FirstOrDefault(x => x.ad == BolumAdi); if (b.ad == null) return r; int y = (int)b.raw; if (p.U(y) != Imza) return r; int n = (int)p.U(y + 4), t = y + 16;
        for (int i = 0; i < n; i++) { int s = t + i * 16; uint uz = p.U(s + 8); if (uz != 0) r[Encoding.Unicode.GetString(dll, t + (int)p.U(s + 4), (int)(uz & 0xFFFF) * 2)] = Encoding.Unicode.GetString(dll, t + (int)p.U(s + 12), (int)(uz >> 16) * 2); } return r;
    }
}
