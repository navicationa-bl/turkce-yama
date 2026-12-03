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
    /// Çalışan oyunun belleğinde metin arar (yalnızca okuma). Şifreli metin dosyalarının
    /// oyun tarafından çözülmüş halini görmek için kullanılır; oyuna hiçbir şey yazılmaz.
    /// </summary>
    internal static class Bellek
    {
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int a, bool i, int pid);
        [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr adr, byte[] buf, IntPtr n, out IntPtr okunan);
        [DllImport("kernel32.dll")] static extern IntPtr VirtualQueryEx(IntPtr h, IntPtr adr, out MBI m, IntPtr n);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [StructLayout(LayoutKind.Sequential)]
        struct MBI { public IntPtr BaseAddress, AllocationBase; public uint AllocationProtect; public IntPtr RegionSize; public uint State, Protect, Type; }

        public static void Dok(string surecAdi, string aranan, string cikti)
        {
            var p = Process.GetProcessesByName(surecAdi).FirstOrDefault() ?? throw new Exception("Süreç bulunamadı: " + surecAdi);
            var h = OpenProcess(0x0410, false, p.Id);
            Directory.CreateDirectory(cikti);
            var desenler = new List<byte[]> { Encoding.UTF8.GetBytes(aranan), Encoding.Unicode.GetBytes(aranan) };
            long adr = 0; int bulunan = 0;
            while (VirtualQueryEx(h, (IntPtr)adr, out var m, (IntPtr)Marshal.SizeOf<MBI>()) != IntPtr.Zero)
            {
                long boy = (long)m.RegionSize;
                if (m.State == 0x1000 && (m.Protect & 0x100) == 0 && (m.Protect & 0x01) == 0 && boy < 512L * 1024 * 1024)
                {
                    var buf = new byte[boy];
                    if (ReadProcessMemory(h, m.BaseAddress, buf, (IntPtr)boy, out var ok))
                    {
                        for (int d = 0; d < desenler.Count; d++)
                        {
                            int i = Ara(buf, desenler[d], 0);
                            if (i < 0) continue;
                            var dosya = Path.Combine(cikti, $"{adr:X}_{(d == 0 ? "utf8" : "utf16")}.bin");
                            File.WriteAllBytes(dosya, buf);
                            Console.WriteLine($"{adr:X} (+{i:X}) boy={boy} {(d == 0 ? "UTF-8" : "UTF-16")} -> {dosya}");
                            bulunan++;
                        }
                    }
                }
                adr = (long)m.BaseAddress + boy;
                if (adr <= 0) break;
            }
            CloseHandle(h);
            Console.WriteLine($"{bulunan} bölge bulundu.");
        }

        /// <summary>
        /// Oyun açılırken belleği sürekli tarar; aranan metnin hemen ardından ayraç (, ; tab ") gelen
        /// bir bölge bulunca (yani ham CSV/metin dosyası çözülmüş haldeyken) o bölgeyi kaydeder.
        /// </summary>
        public static void Yakala(string surecAdi, string aranan, string cikti, int saniye)
        {
            Directory.CreateDirectory(cikti);
            var desen = Encoding.UTF8.GetBytes(aranan);
            var bitis = DateTime.Now.AddSeconds(saniye);
            Process p = null;
            while (DateTime.Now < bitis && (p = Process.GetProcessesByName(surecAdi).FirstOrDefault()) == null) System.Threading.Thread.Sleep(20);
            if (p == null) throw new Exception("Süreç başlamadı.");
            Console.WriteLine("Süreç bulundu, taranıyor...");
            var h = OpenProcess(0x0410, false, p.Id);
            var gorulen = new HashSet<string>();
            int tur = 0;
            while (DateTime.Now < bitis && !p.HasExited)
            {
                tur++;
                long adr = 0;
                while (VirtualQueryEx(h, (IntPtr)adr, out var m, (IntPtr)Marshal.SizeOf<MBI>()) != IntPtr.Zero)
                {
                    long boy = (long)m.RegionSize;
                    // yalnızca özel (heap) bellek: MEM_PRIVATE, okunabilir, 64KB-64MB
                    if (m.State == 0x1000 && m.Type == 0x20000 && (m.Protect & 0x100) == 0 && (m.Protect & 0x01) == 0 && boy >= 65536 && boy < 64L * 1024 * 1024)
                    {
                        var buf = new byte[boy];
                        if (ReadProcessMemory(h, m.BaseAddress, buf, (IntPtr)boy, out _))
                        {
                            int i = 0;
                            while ((i = Ara(buf, desen, i)) >= 0)
                            {
                                int s = i + desen.Length;
                                if (s < buf.Length && (buf[s] == ',' || buf[s] == ';' || buf[s] == '\t' || buf[s] == '"'))
                                {
                                    var ad = $"{adr:X}_{boy}";
                                    if (gorulen.Add(ad))
                                    {
                                        File.WriteAllBytes(Path.Combine(cikti, ad + ".bin"), buf);
                                        Console.WriteLine($"YAKALANDI tur {tur}: {adr:X} +{i:X} boy={boy}");
                                    }
                                    break;
                                }
                                i++;
                            }
                        }
                    }
                    adr = (long)m.BaseAddress + boy;
                    if (adr <= 0) break;
                }
            }
            CloseHandle(h);
            Console.WriteLine($"{tur} tur tarandı, {gorulen.Count} bölge kaydedildi.");
        }

        /// <summary>
        /// Açık süreç tutamacında, içinde <paramref name="aranan"/> geçen ve ardından ayraç gelen özel bellek
        /// bölgelerini tarar; aranan metni içeren kesintisiz (NUL'suz) metin bloğunu dosyaya yazar.
        /// </summary>
        public static int MetinBloguDok(IntPtr h, string aranan, string cikti)
        {
            var desen = Encoding.UTF8.GetBytes(aranan);
            long adr = 0; int n = 0;
            while (VirtualQueryEx(h, (IntPtr)adr, out var m, (IntPtr)Marshal.SizeOf<MBI>()) != IntPtr.Zero)
            {
                long boy = (long)m.RegionSize;
                if (m.State == 0x1000 && m.Type == 0x20000 && (m.Protect & 0x100) == 0 && (m.Protect & 0x01) == 0 && boy < 256L * 1024 * 1024)
                {
                    var buf = new byte[boy];
                    if (ReadProcessMemory(h, m.BaseAddress, buf, (IntPtr)boy, out _))
                    {
                        int i = 0;
                        while ((i = Ara(buf, desen, i)) >= 0)
                        {
                            int bas = i, son = i;
                            while (bas > 0 && buf[bas - 1] != 0) bas--;
                            while (son < buf.Length && buf[son] != 0) son++;
                            if (son - bas > 100000)
                            {
                                var dosya = Path.Combine(cikti, $"blok_{adr:X}_{son - bas}.bin");
                                using (var f = File.Create(dosya)) f.Write(buf, bas, son - bas);
                                Console.WriteLine($"Metin bloğu: {son - bas} bayt -> {dosya}");
                                n++;
                            }
                            i = son;
                        }
                    }
                }
                adr = (long)m.BaseAddress + boy;
                if (adr <= 0) break;
            }
            return n;
        }

        public static int Ara(byte[] b, byte[] d, int bas)
        {
            int son = b.Length - d.Length;
            for (int i = bas; i <= son; i++)
            {
                if (b[i] != d[0]) continue;
                int j = 1; while (j < d.Length && b[i + j] == d[j]) j++;
                if (j == d.Length) return i;
            }
            return -1;
        }
    }
}
