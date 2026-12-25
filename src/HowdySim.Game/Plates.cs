using System.Security.Cryptography;
using System.Text;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;

namespace HowdySim.Game;

/// <summary>
/// The shaders in the form the card takes them, kept on the disk after they were made once. The compilers need some
/// hundred megabytes and do not give them back, so a start that can do without them is quicker and stays small.
/// Whatever is missing, old or damaged is simply made again.
/// </summary>
public static unsafe class Plates
{
    static string Folder => Path.Combine(Settings.Dir, "plates"); static readonly object _gate = new(); static bool _swept;
    /// <summary>How many had to be made anew since the start.</summary>
    public static int Made;

    static byte[] Take(string file)
    {
        try { var b = File.ReadAllBytes(Path.Combine(Folder, file)); return b.Length > 32 && SHA256.HashData(b.AsSpan(32)).AsSpan().SequenceEqual(b.AsSpan(0, 32)) ? b[32..] : null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
    static void Keep(string file, byte[] data)
    {
        try { Directory.CreateDirectory(Folder); var to = Path.Combine(Folder, file); var tmp = $"{to}.{Environment.ProcessId}.tmp"; using (var f = File.Create(tmp)) { f.Write(SHA256.HashData(data)); f.Write(data); } File.Move(tmp, to, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
    /// <summary>One shader. Any thread may ask.</summary>
    public static byte[] Spirv(string name, string source, ShaderKind kind, bool rays = false)
    {
        var id = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"1 {kind} {rays}\n{source}")))[..24]; var file = $"{name}.{id}"; if (Take(file) is { } old && old.Length % 4 == 0) return old;
        lock (_gate)
        {
            // a new version of the game brings new ones; what has lain about for two months goes
            if (!_swept) { _swept = true; try { foreach (var f in new DirectoryInfo(Folder).GetFiles()) if (f.LastWriteTime < DateTime.Now.AddDays(-60)) f.Delete(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
            using var c = ShaderC.CreateCompiler(); using var o = ShaderC.CreateCompilerOptions(); if (rays) { o.SetTargetEnv(TargetEnv.Vulkan, (uint)EnvVersion.Vulkan_1_3); o.SetTargetSpirv(SpirvVersion._1_6); }
            var nm = Encoding.UTF8.GetBytes(name + "\0"); try { using var s = c.Compile(Encoding.UTF8.GetBytes(source), kind, nm.AsSpan(0, nm.Length - 1), "main"u8, o); var b = new ReadOnlySpan<byte>(s.GetBytes(), (int)s.GetLength()).ToArray(); Keep(file, b); Made++; return b; }
            catch (Exception e) { throw new InvalidOperationException($"Shader {name} failed to compile:\n{e.Message}", e); }
        }
    }

    static byte[] _was;
    /// <summary>What the driver made of the shaders last time. It looks for itself whether that still fits the card.</summary>
    public static VkPipelineCache Open(DeviceEx d)
    {
        _was = Take("card") ?? []; fixed (byte* p = _was) { var i = new VkPipelineCacheCreateInfo { InitialDataSize = (nuint)_was.Length, InitialData = p }; return d.CreatePipelineCache(in i, null); }
    }
    public static void Close(DeviceEx d, VkPipelineCache c)
    {
        var n = (int)d.GetPipelineCacheData_Count(c); if (n > 0 && n < 64 << 20) { var b = new byte[n]; d.GetPipelineCacheData_Write(c, b); if (!b.AsSpan().SequenceEqual(_was)) Keep("card", b); } _was = null; d.DestroyPipelineCache(c, null);
    }
}
