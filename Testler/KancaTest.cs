using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Iced.Intel;
using TurkceYama.Motorlar.Unity;
using static Iced.Intel.AssemblerRegisters;

namespace TyTest;

/// <summary>IL2CPP ekran kancasının ürettiği makine kodu bu süreçte, sahte "metin yaz" işlevleriyle gerçekten çalıştırılarak denenir.</summary>
static unsafe partial class Program
{
    [DllImport("kernel32.dll")] static extern nint VirtualAlloc(nint a, nint b, uint t, uint p);
    [DllImport("kernel32.dll")] static extern bool RtlAddFunctionTable(uint* t, uint n, ulong b); [DllImport("kernel32.dll")] static extern nint RtlLookupFunctionEntry(ulong pc, ulong* b, nint h); [DllImport("kernel32.dll")] static extern nint RtlVirtualUnwind(uint t, ulong b, ulong pc, nint fe, byte* ctx, nint* hd, ulong* ef, nint x);
    static readonly List<nint> _yeniler = new();
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })] static nint YeniMetin(char* h, int n) { var s = SahteMetin(new string(h, 0, n)); _yeniler.Add(s); return s; }
    static nint SahteMetin(string s) { var b = (byte*)NativeMemory.AllocZeroed((nuint)(0x18 + s.Length * 2)); *(int*)(b + 0x10) = s.Length; for (int i = 0; i < s.Length; i++) ((char*)(b + 0x14))[i] = s[i]; return (nint)b; }
    static string Oku(nint p) => p == 0 ? null : new string((char*)(p + 0x14), 0, *(int*)(p + 0x10));

    static void T_Il2CppKanca()
    {
        const int boy = 0x40000; var blok = (byte*)VirtualAlloc(0, boy, 0x3000, 0x40); ulong bas = (ulong)blok; void Derle(ulong yer, Action<Assembler> f) { var c = new Assembler(64); f(c); var ms = new MemoryStream(); c.Assemble(new StreamCodeWriter(ms), yer); ms.ToArray().CopyTo(new Span<byte>((void*)yer, 0x800)); }
        // sahte il2cpp_string_new_utf16: gerçeği gibi uçucu yazmaçları bozar
        ulong ym = bas + 0x1000; Derle(ym, c => { c.sub(rsp, 0x28); c.mov(rax, (ulong)(nint)(delegate* unmanaged[Stdcall]<char*, int, nint>)&YeniMetin); c.call(rax); c.xor(ecx, ecx); c.mov(rdx, -1L); c.mov(r8, -1L); c.mov(r9, -1L); c.xorps(xmm2, xmm2); c.xorps(xmm3, xmm3); c.add(rsp, 0x28); c.ret(); });
        // hedef 1: IL2CPP yöntemlerinin olağan başı (yer göreli bayt denetimi + dal); parametreleri [rcx]'e yazar
        ulong h1 = bas + 0x2000, bayrak = bas + 0x2F00; Derle(h1, c => { var g = c.CreateLabel(); c.AddInstruction(Instruction.Create(Code.Cmp_rm8_imm8, new MemoryOperand(Register.RIP, (long)bayrak), 0)); c.jne(g); c.AddInstruction(Instruction.Create(Code.Mov_rm8_imm8, new MemoryOperand(Register.RIP, (long)bayrak), 1)); c.Label(ref g); c.push(rbx); c.mov(__qword_ptr[rcx], rdx); c.mov(__qword_ptr[rcx + 8], r8); c.mov(__qword_ptr[rcx + 16], r9); c.movss(__dword_ptr[rcx + 24], xmm2); c.pop(rbx); c.ret(); });
        // hedef 2: durağan yöntem, metin ilk parametrede; girişte itme komutları
        ulong h2 = bas + 0x3000; Derle(h2, c => { c.push(rbx); c.sub(rsp, 0x20); c.mov(rax, rcx); c.add(rsp, 0x20); c.pop(rbx); c.ret(); });
        // hedef 3: ilk 5 baytın ortasına dönen döngü: yamalanmamalı
        ulong h3 = bas + 0x4000; Derle(h3, c => { var d = c.CreateLabel(); c.xor(eax, eax); c.Label(ref d); c.inc(eax); c.cmp(eax, 3); c.jl(d); c.ret(); });
        // hedef 4: yedi parametreli yöntem; dönen metin çevrilir, yığındaki parametreler de aynen ulaşmalı. Hedef 5: hem parametresi hem dönüşü çevrilen
        ulong h4 = bas + 0x7000, h5 = bas + 0x7800; Derle(h4, c => { c.sub(rsp, 0x18); c.mov(rax, __[rsp + 0x18 + 0x28]); c.mov(__qword_ptr[rdx], rax); c.mov(rax, __[rsp + 0x18 + 0x30]); c.mov(__qword_ptr[rdx + 8], rax); c.mov(rax, __[rsp + 0x18 + 0x38]); c.mov(__qword_ptr[rdx + 16], rax); c.mov(__qword_ptr[rdx + 24], r9); c.mov(rax, rcx); c.add(rsp, 0x18); c.ret(); });
        Derle(h5, c => { c.mov(__qword_ptr[rdx], rcx); c.mov(rax, r8); c.nop(); c.nop(); c.ret(); });
        // birleştirme: rcx ve rdx ile gelen iki metni [r8] dizisine koyar; çağıran "call"
        ulong bir = bas + 0x5000, cag = bas + 0x6000; Derle(bir, c => { c.mov(__qword_ptr[r8], rcx); c.mov(__qword_ptr[r8 + 8], rdx); c.ret(); }); Derle(cag, c => { c.sub(rsp, 0x28); c.call(bir); c.add(rsp, 0x28); c.ret(); });
        byte[] Al(ulong a, int n) => a < bas || a + (ulong)n > bas + boy ? null : new Span<byte>((void*)a, n).ToArray(); var soz = new Dictionary<string, string> { ["Start"] = "Başla", ["Settings"] = "Ayarlar", ["Flashlight"] = "El Feneri", ["Exit"] = "Çıkış" }; for (int i = 0; i < 400; i++) soz["Word " + i] = "Sözcük " + i;
        var atlanan = new List<string>(); var u = Il2CppKanca.Uret(bas + 0x10000, ym, soz, new Il2CppKanca.Giris[] { new(h1, 2, false, 4, "h1"), new(h2, 1, false, 2, "h2"), new(h3, 2, false, 2, "h3"), new(h4, 0, true, 7, "h4"), new(h5, 1, true, 2, "h5") }, new Il2CppKanca.Cagri[] { new(cag + 4, bir, 2) }, Al, a => a + 0x100, atlanan.Add);
        u.Kod.CopyTo(new Span<byte>((void*)(bas + 0x10000), u.Kod.Length)); foreach (var (adr, by) in u.Yamalar) by.CopyTo(new Span<byte>((void*)adr, by.Length)); Esit(4, u.Giris, "yamalanan giriş"); Esit(1, u.Cagri, "yamalanan çağrı"); Dogru(atlanan.Any(x => x.Contains("h3")), "ortasına atlanan işlev atlandı");
        var f1 = (delegate* unmanaged[Stdcall]<nint*, nint, nint, nint, void>)h1; var f1f = (delegate* unmanaged[Stdcall]<nint*, nint, float, nint, void>)h1; var f2 = (delegate* unmanaged[Stdcall]<nint, nint>)h2; var kutu = stackalloc nint[8];
        string Yaz1(string s) { var p = s == null ? 0 : SahteMetin(s); f1(kutu, p, unchecked((nint)1234567890123L), 987654321); Esit(1234567890123L, (long)kutu[1], "r8 korunmalı"); Esit(987654321L, (long)kutu[2], "r9 korunmalı"); if (kutu[0] == p && s != null && soz.ContainsKey(s)) return "ÇEVRİLMEDİ"; return Oku(kutu[0]); }
        Esit("Başla", Yaz1("Start")); Esit("El Feneri", Yaz1("Flashlight")); Esit("Sözcük 399", Yaz1("Word 399")); Esit("Start!", Yaz1("Start!")); Esit("start", Yaz1("start")); Esit("", Yaz1("")); Esit(null, Yaz1(null)); Esit(new string('x', 5000), Yaz1(new string('x', 5000)));
        var p2 = SahteMetin("Bilinmeyen"); f1(kutu, p2, 0, 0); Esit(p2, kutu[0], "sözlükte olmayan metin aynı nesne kalmalı"); f1f(kutu, SahteMetin("Exit"), 2.5f, 7); Esit("Çıkış", Oku(kutu[0])); Esit(2.5f, *(float*)&kutu[3], "kesirli parametre korunmalı");
        Esit("Ayarlar", Oku(f2(SahteMetin("Settings")))); Esit(1, (int)*(byte*)bayrak, "taşınan komut çalıştı");
        var f3 = (delegate* unmanaged[Stdcall]<nint, nint, nint*, void>)cag; f3(SahteMetin("Start"), SahteMetin("Exit"), kutu); Esit("Start", Oku(kutu[0]), "maskede olmayan parametre"); Esit("Çıkış", Oku(kutu[1]), "cümleye katılan ad");
        var f4 = (delegate* unmanaged[Stdcall]<nint, nint*, nint, nint, nint, nint, nint, nint>)h4; Esit("El Feneri", Oku(f4(SahteMetin("Flashlight"), kutu, 3, 44, 55, 66, 77)), "dönen metin"); Esit("55,66,77,44", $"{kutu[0]},{kutu[1]},{kutu[2]},{kutu[3]}", "yığındaki parametreler");
        var f5 = (delegate* unmanaged[Stdcall]<nint, nint*, nint, nint>)h5; Esit("Çıkış", Oku(f5(SahteMetin("Start"), kutu, SahteMetin("Exit")))); Esit("Başla", Oku(kutu[0])); Esit((nint)0, f5(0, kutu, 0), "boş değer");
        // yığın düzenleri: Windows'un geri sarıcısı her çerçeveden doğru dönüş adresini bulmalı
        var tab = (uint*)NativeMemory.AllocZeroed((nuint)(12 * u.Cerceveler.Count)); var dz = (byte*)(bas + 0x30000); int sira = 0; foreach (var (b0, s0, duzen) in u.Cerceveler.OrderBy(x => x.bas)) { duzen.CopyTo(new Span<byte>(dz, duzen.Length)); tab[sira * 3] = (uint)(b0 - bas); tab[sira * 3 + 1] = (uint)(s0 - bas); tab[sira * 3 + 2] = (uint)((ulong)dz - bas); dz += (duzen.Length + 3) & ~3; sira++; }
        Dogru(RtlAddFunctionTable(tab, (uint)sira, bas), "tablo eklendi"); var ctx = (byte*)NativeMemory.AlignedAlloc(2048, 16);
        foreach (var (b0, s0, duzen) in u.Cerceveler)
        {
            int ayir = (duzen[5] & 15) == 2 ? ((duzen[5] >> 4) + 1) * 8 : BitConverter.ToUInt16(duzen, 6) * 8, itme = (duzen[2] - ((duzen[5] & 15) == 2 ? 1 : 2)) * 8; new Span<byte>(ctx, 2048).Clear(); var yig = (nint*)NativeMemory.AllocZeroed(1024); yig[(ayir + itme) / 8] = 0x1234567; *(ulong*)(ctx + 0x98) = (ulong)yig; ulong pc = b0 + duzen[1] + 1u; *(ulong*)(ctx + 0xF8) = pc; ulong taban; var fe = RtlLookupFunctionEntry(pc, &taban, 0); Dogru(fe != 0, "işlev kaydı bulunmalı"); nint hd; ulong ef; RtlVirtualUnwind(0, taban, pc, fe, ctx, &hd, &ef, 0); Esit(0x1234567UL, *(ulong*)(ctx + 0xF8), $"dönüş adresi (ayrılan {ayir}, itilen {itme})");
        }
        var sw = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 1_000_000; i++) f1(kutu, p2, 0, 0); Dogru(sw.ElapsedMilliseconds < 1500, $"1 milyon yazma {sw.ElapsedMilliseconds} ms");
    }
}
