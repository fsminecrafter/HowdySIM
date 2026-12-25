using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace HowdySim.Narration;

/// <summary>
/// Asks Claude through the player's own Claude Code, which is signed in to their claude.ai plan. The game starts the
/// program as Anthropic ships it and reads what it prints. Signing in happens in Claude Code itself; the login is never seen here.
/// </summary>
public sealed class ClaudeCode
{
    public const string SetupPage = "https://code.claude.com/docs/en/setup";
    public string Exe; public string[] Before = []; internal Dictionary<string, string> Also /* only for the test that points the real program at a stand-in */; public string Plan { get; private set; } = "";
    static readonly object Desk = new(); int _folds; public int Folds => _folds; readonly string _room; public ClaudeCode(string room) { _room = room; Exe = Find(); }

    /// <summary>The installed program, wherever the installer put it.</summary>
    public static string Find()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); var at = new List<string> { Path.Combine(home, ".local", "bin") }; at.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)); at.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "node_modules", "@anthropic-ai", "claude-code", "bin"));
        foreach (var p in at) try { var f = Path.Combine(p.Trim('"'), OperatingSystem.IsWindows() ? "claude.exe" : "claude"); if (File.Exists(f)) return f; } catch (ArgumentException) { } return null;
    }

    ProcessStartInfo Info(params string[] args)
    {
        Directory.CreateDirectory(_room); var i = new ProcessStartInfo(Exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = _room, StandardOutputEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false), StandardErrorEncoding = Encoding.UTF8 };
        foreach (var a in Before.Concat(args)) i.ArgumentList.Add(a);
        // a key or a Console profile lying about in the environment would be used, and billed, in place of the plan
        foreach (var k in i.Environment.Keys.Where(k => k.StartsWith("ANTHROPIC_", StringComparison.OrdinalIgnoreCase) || k.Equals("CLAUDECODE", StringComparison.OrdinalIgnoreCase) || (k.StartsWith("CLAUDE_CODE_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("CLAUDE_AGENT_", StringComparison.OrdinalIgnoreCase)) && !k.Equals("CLAUDE_CODE_GIT_BASH_PATH", StringComparison.OrdinalIgnoreCase)).ToList()) i.Environment.Remove(k);
        i.Environment.Remove("MAX_THINKING_TOKENS"); i.Environment["ENABLE_TOOL_SEARCH"] = "false"; i.Environment["DISABLE_AUTOUPDATER"] = "1"; if (Also != null) foreach (var (k, v) in Also) i.Environment[k] = v; return i;
    }

    /// <summary>Null when Claude Code is signed in to a claude.ai plan, otherwise what is wrong. Makes no request.</summary>
    public async Task<string> Status(CancellationToken stop)
    {
        Plan = ""; if (Exe == null) return "Claude Code is not installed"; using var p = Process.Start(Info("auth", "status")) ?? throw new IOException("Claude Code would not start"); p.StandardInput.Close(); _ = p.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            var text = await p.StandardOutput.ReadToEndAsync(stop).ConfigureAwait(false); await p.WaitForExitAsync(stop).ConfigureAwait(false); var a = text.IndexOf('{'); var b = text.LastIndexOf('}'); if (a < 0 || b < a) return "Claude Code did not say whether it is signed in"; using var d = JsonDocument.Parse(text[a..(b + 1)]); var e = d.RootElement;
            if (!e.TryGetProperty("loggedIn", out var l) || l.ValueKind != JsonValueKind.True) return "Claude Code is not signed in"; var how = e.TryGetProperty("authMethod", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : ""; if (how != "claude.ai") return "Claude Code is signed in, but not to a claude.ai plan"; if (e.TryGetProperty("subscriptionType", out var s) && s.ValueKind == JsonValueKind.String) Plan = s.GetString() is { Length: > 0 } n ? char.ToUpperInvariant(n[0]) + n[1..] : ""; return null;
        }
        catch (JsonException) { return "Claude Code did not say whether it is signed in"; }
        finally { Kill(p); }
    }

    /// <summary>Opens a line to this model with these instructions. It costs nothing until something is said. With an address, the game's own tools are offered on it and no others.</summary>
    public Line Open(string rules, string model, string effort, bool quick, string tools = null, int fold = 0, bool live = false)
    {
        // the instructions go in a file, since they are long and full of quotation marks
        Directory.CreateDirectory(_room); var name = Path.Combine(_room, $"rules-{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(rules)))[..12]}.txt"); lock (Desk) if (!File.Exists(name)) File.WriteAllText(name, rules); /* two may be started in the same moment, and neither may read half a page */ string config = null;
        var a = new List<string> { "-p" }; if (tools == null) a.AddRange(["--safe-mode", "--tools", "", "--strict-mcp-config"]);
        else
        {
            // safe mode would shut the game's tools out as well, so here the player's own settings, memory and plugins are left out one by one
            config = Path.Combine(_room, $"tools-{Guid.NewGuid():N}.json"); File.WriteAllText(config, JsonSerializer.Serialize(new { mcpServers = new { howdy = new { type = "http", url = tools } } })); a.AddRange(["--tools", "", "--strict-mcp-config", "--mcp-config", config, "--allowedTools", "mcp__howdy", "--setting-sources", ""]);
        }
        a.AddRange(["--disable-slash-commands", "--no-session-persistence", "--model", model, "--effort", effort, "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--system-prompt-file", name]); if (live) a.Add("--include-partial-messages"); var i = Info([.. a]);
        // Claude Code sums a talk up by itself; the window cannot be set below 100,000 tokens, so the share of it does the rest
        if (fold > 0) { i.Environment["CLAUDE_CODE_AUTO_COMPACT_WINDOW"] = "100000"; i.Environment["CLAUDE_AUTOCOMPACT_PCT_OVERRIDE"] = Math.Clamp(fold / 1000, 1, 100).ToString(); } else i.Environment["DISABLE_AUTO_COMPACT"] = "1"; if (quick) i.Environment["MAX_THINKING_TOKENS"] = "0"; return new Line(Process.Start(i) ?? throw new IOException("Claude Code would not start"), config) { Folded = () => Interlocked.Increment(ref _folds) };
    }
    /// <summary>Clears out the notes on tools that a game which was cut off left behind.</summary>
    public void Sweep() { try { if (Directory.Exists(_room)) foreach (var f in Directory.GetFiles(_room, "tools-*.json")) if (File.GetLastWriteTimeUtc(f) < DateTime.UtcNow.AddDays(-1)) File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    static void Kill(Process p) { try { if (!p.HasExited) p.Kill(true); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } }

    public readonly record struct Answer(string Text, bool Failed, long In, long Out, int Rounds = 1);

    /// <summary>One running Claude Code. It remembers what has been said on it, so only the newest words are sent each time.</summary>
    public sealed class Line : IDisposable
    {
        readonly Process _p; readonly string _config; readonly SemaphoreSlim _one = new(1); public bool Dead { get; private set; } public readonly DateTime Since = DateTime.UtcNow; internal Action Folded;
        internal Line(Process p, string config) { _p = p; _config = config; _ = p.StandardError.ReadToEndAsync(); }
        public bool Ready { get { try { return !Dead && !_p.HasExited; } catch (InvalidOperationException) { return false; } } }

        public async Task<Answer> Say(string text, CancellationToken stop, Action<string> hear = null)
        {
            await _one.WaitAsync(stop).ConfigureAwait(false);
            try
            {
                await _p.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { type = "user", message = new { role = "user", content = text } }).AsMemory(), stop).ConfigureAwait(false); await _p.StandardInput.FlushAsync(stop).ConfigureAwait(false);
                var heard = new StringBuilder(); while (await _p.StandardOutput.ReadLineAsync(stop).ConfigureAwait(false) is { } l)
                {
                    if (!l.StartsWith('{')) continue; JsonDocument d; try { d = JsonDocument.Parse(l); } catch (JsonException) { continue; }
                    using (d)
                    {
                        var e = d.RootElement; if (!e.TryGetProperty("type", out var t)) continue; if (t.GetString() == "stream_event") { if (hear != null) Partly(e, heard, hear); continue; } if (t.GetString() == "system" && e.TryGetProperty("subtype", out var st) && st.GetString() == "compact_boundary") { Folded?.Invoke(); continue; } if (t.GetString() != "result") continue; long N(string k) => e.TryGetProperty("usage", out var u) && u.ValueKind == JsonValueKind.Object && u.TryGetProperty(k, out var v) && v.TryGetInt64(out var n) ? n : 0;
                        return new Answer(e.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.String ? r.GetString() : "", e.TryGetProperty("is_error", out var f) && f.ValueKind == JsonValueKind.True, N("input_tokens") + N("cache_creation_input_tokens") + N("cache_read_input_tokens"), N("output_tokens"), e.TryGetProperty("num_turns", out var nt) && nt.TryGetInt32(out var turns) ? Math.Max(1, turns) : 1);
                    }
                }
                Dispose(); return new Answer("Claude Code stopped without an answer", true, 0, 0);
            }
            catch { Dispose(); throw; } // an answer that comes later would be taken for the next one
            finally { _one.Release(); }
        }
        /// <summary>A few more letters. Each new message, such as the one after a tool, starts from nothing.</summary>
        static void Partly(JsonElement e, StringBuilder heard, Action<string> hear)
        {
            if (!e.TryGetProperty("event", out var v) || v.ValueKind != JsonValueKind.Object || !v.TryGetProperty("type", out var k)) return; if (k.GetString() == "message_start") { heard.Clear(); return; }
            if (k.GetString() == "content_block_delta" && v.TryGetProperty("delta", out var d) && d.TryGetProperty("text", out var x) && x.ValueKind == JsonValueKind.String) { heard.Append(x.GetString()); hear(heard.ToString()); }
        }
        public void Dispose() { if (Dead) return; Dead = true; Kill(_p); if (_config != null) try { File.Delete(_config); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }
}
