using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace TurkceYamaArac
{
    /// <summary>
    /// Çok küçük bir x64 hata ayıklayıcı: verilen adreslere kesme noktası koyar, her tetiklenişte
    /// yazmaçları kaydeder ve devam eder. Oyunun şifre çözme döngüsünü gözlemek (algoritmayı öğrenmek) için.
    /// Oyunun belleği kalıcı olarak değiştirilmez; iş bitince kesme noktaları kaldırılıp ayrılınır.
    /// </summary>
    internal static class HataAyiklayici
    {
        [DllImport("kernel32.dll")] static extern bool DebugActiveProcess(int pid);
        [DllImport("kernel32.dll")] static extern bool DebugActiveProcessStop(int pid);
        [DllImport("kernel32.dll")] static extern bool DebugSetProcessKillOnExit(bool k);
        [DllImport("kernel32.dll")] static extern bool WaitForDebugEvent(IntPtr ev, int ms);
        [DllImport("kernel32.dll")] static extern bool ContinueDebugEvent(int pid, int tid, uint status);
        [DllImport("kernel32.dll")] static extern IntPtr OpenThread(int a, bool i, int tid);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int a, bool i, int pid);
        [DllImport("kernel32.dll")] static extern bool GetThreadContext(IntPtr h, IntPtr ctx);
        [DllImport("kernel32.dll")] static extern bool SetThreadContext(IntPtr h, IntPtr ctx);
        [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] b, IntPtr n, out IntPtr r);
        [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(IntPtr h, IntPtr a, byte[] b, IntPtr n, out IntPtr r);
        [DllImport("kernel32.dll")] static extern bool FlushInstructionCache(IntPtr h, IntPtr a, IntPtr n);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("psapi.dll")] static extern bool EnumProcessModules(IntPtr h, IntPtr[] m, int cb, out int need);

        const uint DBG_CONTINUE = 0x00010002, DBG_EXCEPTION_NOT_HANDLED = 0x80010001;
        // CONTEXT (x64) alan ofsetleri
        const int C_FLAGS = 0x30, C_EFLAGS = 0x44, C_RAX = 0x78, C_RCX = 0x80, C_RDX = 0x88, C_RBX = 0x90, C_RSP = 0x98, C_RBP = 0xA0,
                  C_RSI = 0xA8, C_RDI = 0xB0, C_R8 = 0xB8, C_R9 = 0xC0, C_R10 = 0xC8, C_R11 = 0xD0, C_R12 = 0xD8, C_R13 = 0xE0, C_R14 = 0xE8, C_R15 = 0xF0, C_RIP = 0xF8;
        static readonly string[] Ad = { "rax", "rcx", "rdx", "rbx", "rsp", "rbp", "rsi", "rdi", "r8", "r9", "r10", "r11", "r12", "r13", "r14", "r15" };
        static readonly int[] Of = { C_RAX, C_RCX, C_RDX, C_RBX, C_RSP, C_RBP, C_RSI, C_RDI, C_R8, C_R9, C_R10, C_R11, C_R12, C_R13, C_R14, C_R15 };

        /// <summary>Kesme noktasında süreç dururken çağrılır (ör. bellekten veri dökmek için).</summary>
        public static Action<IntPtr> Durunca;

        /// <param name="adresler">exe içindeki adresler (0x140000000 tabanına göre)</param>
        public static void Izle(string surecAdi, long[] adresler, string kayit, int enCok, int saniye)
        {
            var bitis = DateTime.Now.AddSeconds(saniye);
            Process p = null;
            while (DateTime.Now < bitis && (p = Process.GetProcessesByName(surecAdi).FirstOrDefault()) == null) System.Threading.Thread.Sleep(5);
            if (p == null) throw new Exception("Süreç başlamadı.");
            if (!DebugActiveProcess(p.Id)) throw new Exception("Bağlanılamadı: " + Marshal.GetLastWin32Error());
            DebugSetProcessKillOnExit(false);
            var hp = OpenProcess(0x1F0FFF, false, p.Id);
            var ev = Marshal.AllocHGlobal(256);
            var ctxHam = Marshal.AllocHGlobal(1232 + 16);
            var ctx = (IntPtr)(((long)ctxHam + 15) & ~15L);
            long taban = 0;
            var orijinal = new Dictionary<long, byte>();
            long bekleyen = 0; // tek adım sonrası yeniden kurulacak kesme
            int sayac = 0;
            using var w = new StreamWriter(kayit, false, new UTF8Encoding(false));
            bool bitti = false;
            while (!bitti && DateTime.Now < bitis.AddSeconds(120))
            {
                if (!WaitForDebugEvent(ev, 1000)) continue;
                int kod = Marshal.ReadInt32(ev, 0), pid = Marshal.ReadInt32(ev, 4), tid = Marshal.ReadInt32(ev, 8);
                uint durum = DBG_CONTINUE;
                if (kod == 3) // CREATE_PROCESS
                {
                    var hFile = Marshal.ReadIntPtr(ev, 16); if (hFile != IntPtr.Zero) CloseHandle(hFile);
                    taban = Marshal.ReadInt64(ev, 40);
                    if (taban == 0) taban = (long)p.MainModule.BaseAddress;
                    foreach (var a in adresler)
                    {
                        long g = taban + (a - 0x140000000);
                        var b = new byte[1]; ReadProcessMemory(hp, (IntPtr)g, b, (IntPtr)1, out _);
                        orijinal[g] = b[0];
                        Yaz(hp, g, 0xCC);
                    }
                    Console.WriteLine($"Taban {taban:X}, {adresler.Length} kesme noktası kuruldu.");
                }
                else if (kod == 6) { var hFile = Marshal.ReadIntPtr(ev, 16); if (hFile != IntPtr.Zero) CloseHandle(hFile); }
                else if (kod == 5) bitti = true; // süreç kapandı
                else if (kod == 1) // EXCEPTION
                {
                    uint ex = (uint)Marshal.ReadInt32(ev, 16);
                    long adr = Marshal.ReadInt64(ev, 16 + 16);
                    var ht = OpenThread(0x1FFFFF, false, tid);
                    if (ex == 0x80000003 && orijinal.ContainsKey(adr)) // bizim int3
                    {
                        Marshal.WriteInt32(ctx, C_FLAGS, 0x100003);
                        GetThreadContext(ht, ctx);
                        var sb = new StringBuilder();
                        sb.Append($"{adr - taban + 0x140000000:X}");
                        for (int i = 0; i < Ad.Length; i++) sb.Append(' ').Append(Ad[i]).Append('=').Append(Marshal.ReadInt64(ctx, Of[i]).ToString("X"));
                        w.WriteLine(sb.ToString());
                        sayac++;
                        if (Durunca != null) { w.Flush(); Durunca(hp); }
                        Yaz(hp, adr, orijinal[adr]);
                        Marshal.WriteInt64(ctx, C_RIP, adr);
                        if (sayac < enCok) { Marshal.WriteInt32(ctx, C_EFLAGS, Marshal.ReadInt32(ctx, C_EFLAGS) | 0x100); bekleyen = adr; }
                        SetThreadContext(ht, ctx);
                        if (sayac >= enCok)
                        {
                            foreach (var kv in orijinal) Yaz(hp, kv.Key, kv.Value);
                            bitti = true;
                        }
                    }
                    else if (ex == 0x80000004 && bekleyen != 0) // tek adım
                    {
                        Yaz(hp, bekleyen, 0xCC); bekleyen = 0;
                    }
                    else if (ex == 0x80000003) durum = DBG_CONTINUE; // ilk sistem kesmesi
                    else durum = DBG_EXCEPTION_NOT_HANDLED;
                    CloseHandle(ht);
                }
                ContinueDebugEvent(pid, tid, durum);
            }
            foreach (var kv in orijinal) Yaz(hp, kv.Key, kv.Value);
            DebugActiveProcessStop(p.Id);
            Console.WriteLine($"{sayac} kayıt -> {kayit}");
        }

        static void Yaz(IntPtr hp, long adr, byte b)
        {
            WriteProcessMemory(hp, (IntPtr)adr, new[] { b }, (IntPtr)1, out _);
            FlushInstructionCache(hp, (IntPtr)adr, (IntPtr)1);
        }
    }
}
