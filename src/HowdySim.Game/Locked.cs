using System.Runtime.InteropServices;
using System.Text;

namespace HowdySim.Game;

/// <summary>Keeps a pasted key on disk, encrypted by Windows so that only this Windows user can read it back.</summary>
static class Locked
{
    [StructLayout(LayoutKind.Sequential)] struct Blob { public int N; public IntPtr P; }
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CryptProtectData(ref Blob data, string what, IntPtr extra, IntPtr a, IntPtr b, int flags, out Blob result);
    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CryptUnprotectData(ref Blob data, IntPtr what, IntPtr extra, IntPtr a, IntPtr b, int flags, out Blob result);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

    static string File_ => Path.Combine(Settings.Dir, "storyteller.key");
    public static string Read() { try { return File.Exists(File_) ? Encoding.UTF8.GetString(Run(File.ReadAllBytes(File_), false)) : null; } catch { return null; } }
    public static void Write(string key) { Directory.CreateDirectory(Settings.Dir); File.WriteAllBytes(File_, Run(Encoding.UTF8.GetBytes(key), true)); }
    public static void Forget() { if (File.Exists(File_)) File.Delete(File_); }

    static byte[] Run(byte[] bytes, bool shut)
    {
        var h = GCHandle.Alloc(bytes, GCHandleType.Pinned); Blob o = default;
        try { var i = new Blob { N = bytes.Length, P = h.AddrOfPinnedObject() }; if (!(shut ? CryptProtectData(ref i, "HowdySim", 0, 0, 0, 1, out o) : CryptUnprotectData(ref i, 0, 0, 0, 0, 1, out o))) throw new IOException("Windows would not " + (shut ? "lock" : "open") + " the key."); var r = new byte[o.N]; Marshal.Copy(o.P, r, 0, o.N); return r; }
        finally { h.Free(); if (o.P != 0) LocalFree(o.P); }
    }
}
