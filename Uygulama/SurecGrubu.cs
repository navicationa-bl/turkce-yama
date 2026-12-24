using System.Diagnostics;
using System.Runtime.InteropServices;

namespace TurkceYama.Arayuz;

/// <summary>Alt süreçler arayüze bağlıdır: arayüz çökse ya da görev yöneticisinden kapatılsa bile arkada çalışan iş kalmaz.</summary>
static class SurecGrubu
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string ad); [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr h, int tur, ref Sinir s, int boy); [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr h, IntPtr p);
    [StructLayout(LayoutKind.Sequential)] struct Temel { public long A, B; public uint Bayrak; public UIntPtr C, D; public uint E; public UIntPtr F; public uint G, H; } [StructLayout(LayoutKind.Sequential)] struct Sinir { public Temel T; public ulong I1, I2, I3, I4, I5, I6; public UIntPtr M1, M2, M3, M4; }
    static readonly IntPtr _is = Kur(); static IntPtr Kur() { var h = CreateJobObject(IntPtr.Zero, null); var s = new Sinir { T = new Temel { Bayrak = 0x2000 } }; SetInformationJobObject(h, 9, ref s, Marshal.SizeOf<Sinir>()); return h; }
    public static void Ekle(Process p) { if (_is != IntPtr.Zero) try { AssignProcessToJobObject(_is, p.Handle); } catch (InvalidOperationException) { } }
}
