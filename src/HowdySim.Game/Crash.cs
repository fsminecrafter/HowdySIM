using System.Runtime.InteropServices;
using System.Text;

namespace HowdySim.Game;

/// <summary>
/// When something goes wrong that nobody caught, the game writes down what it was and tries to save the world beside the
/// player's own saves. It never writes over one of them.
/// </summary>
static class Crash
{
    static int _once; public static Func<string> State; public static Func<string, string> Rescue; public static bool Silent;
    public static string Folder => Path.Combine(Settings.Dir, "crash");

    public static void Watch()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Down(e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Note("in the background", e.Exception); e.SetObserved(); };
    }

    /// <summary>Writes a report and gives back where it is. A second one within the same second gets a name of its own.</summary>
    public static string Note(string where, Exception e, string more = null)
    {
        try
        {
            Directory.CreateDirectory(Folder); foreach (var old in new DirectoryInfo(Folder).GetFiles("*.txt").OrderByDescending(f => f.LastWriteTime).Skip(30)) old.Delete();
            var s = new StringBuilder(); s.AppendLine($"HowdySim, {DateTime.Now:yyyy-MM-dd HH:mm:ss}, {where}").AppendLine($"Build of {File.GetLastWriteTime(typeof(Crash).Assembly.Location):yyyy-MM-dd HH:mm}, {RuntimeInformation.FrameworkDescription}, {RuntimeInformation.OSDescription}").AppendLine($"Memory in use: {Environment.WorkingSet / 1048576} MB"); string at = null; try { at = State?.Invoke(); } catch (Exception x) { at = "The state of the game could not be read: " + x.Message; }
            if (at != null) s.AppendLine(at); if (more != null) s.AppendLine(more); s.AppendLine().AppendLine(e?.ToString() ?? "No details."); var name = $"{DateTime.Now:yyyy-MM-dd HH-mm-ss}"; var f = Path.Combine(Folder, name + ".txt"); for (var k = 2; File.Exists(f); k++) f = Path.Combine(Folder, $"{name} {k}.txt"); File.WriteAllText(f, s.ToString()); return f;
        }
        catch (Exception x) when (x is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>The end of the line: report, rescue, tell the player, and stop.</summary>
    public static void Down(Exception e)
    {
        if (Interlocked.Exchange(ref _once, 1) != 0) return; var f = Note("the game stopped", e); string saved = null, no = null; try { saved = Rescue?.Invoke($"rescued {DateTime.Now:yyyy-MM-dd HH-mm-ss}"); } catch (Exception x) { no = x.Message; }
        try { if (f != null) File.AppendAllText(f, saved != null ? $"\nThe world was saved as \"{saved}\".\n" : no != null ? $"\nThe world could not be saved: {no}\n" : "\nThere was no world to save.\n"); } catch (IOException) { }
        Console.Error.WriteLine($"The game stopped: {e}\nReport: {f}\nSaved as: {saved ?? no ?? "nothing"}"); if (Silent || !OperatingSystem.IsWindows()) return;
        var card = e?.ToString().Contains("DEVICE_LOST") == true; // the driver has started over, and everything the game had on the card is gone
        MessageBoxW(0, $"{(card ? "The graphics card stopped answering, so HowdySim had to stop. You can start the game again right away." : $"HowdySim ran into a problem and had to stop.\n\n{e?.GetType().Name}: {e?.Message}")}\n\n{(saved != null ? $"Your world was saved as \"{saved}\". Your other saves were not touched." : no != null ? "Your world could not be saved this time. Your last autosave was not touched." : "There was no world to save yet. Your saves were not touched.")}\n\nA report was written to:\n{f}", "HowdySim", 0x10);
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBoxW(nint window, string text, string title, uint kind);
}
