using System.Security.Cryptography;
using System.Text;

namespace HowdySim.Game;

/// <summary>
/// The game can be open more than once. Each copy takes the lowest free number and holds it for as long as it runs, by
/// keeping a file open that nobody else can open; Windows lets go of it even if the game goes down.
/// </summary>
public static class Copies
{
    static string Folder => Path.Combine(Settings.Dir, "running"); static FileStream _held; static int _number;
    static FileStream Hold(int n) { try { return new FileStream(Path.Combine(Folder, n.ToString()), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } }
    /// <summary>1 for the first copy, 2 for one opened beside it, and so on.</summary>
    public static int Number
    {
        get
        {
            if (_number > 0) return _number; try { Directory.CreateDirectory(Folder); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return _number = 1; }
            for (var n = 1; n < 20; n++) if ((_held = Hold(n)) != null) return _number = n; return _number = 1;
        }
    }
    /// <summary>Whether no other copy is running at this moment.</summary>
    public static bool Alone { get { var me = Number; for (var n = 1; n < 20; n++) if (n != me) { using var f = Hold(n); if (f == null) return Directory.Exists(Folder) == false; } return true; } }

    /// <summary>The name of the save this copy writes by itself. The first one's is as it always was.</summary>
    public static string Autosave => Number == 1 ? "autosave" : $"autosave {Number}";
    static readonly HashSet<string> _ours = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The name a save gets that somebody asked for. While another copy is open, one that this copy did not write itself is not written over.</summary>
    public static string Named(string name, Func<string, string> file)
    {
        lock (_ours) { if (!_ours.Contains(name) && File.Exists(file(name)) && !Alone) { var k = 2; while (File.Exists(file($"{name} {k}")) && !_ours.Contains($"{name} {k}")) k++; name = $"{name} {k}"; } _ours.Add(name); return name; }
    }

    /// <summary>Does something while no other copy does the same.</summary>
    public static void Alternate(string what, Action act)
    {
        using var m = new Mutex(false, $"HowdySim {what} {Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Settings.Dir.ToLowerInvariant())))[..16]}"); var got = false;
        try { try { got = m.WaitOne(2000); } catch (AbandonedMutexException) { got = true; } act(); } finally { if (got) m.ReleaseMutex(); }
    }
}
