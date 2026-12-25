using System.Net;
using System.Text;
using System.Text.Json;
using HowdySim.Narration;
using HowdySim.Sim;

/// <summary>The Claude Code that is really installed, pointed at a stand-in on this machine: does it find the game's tools, and does it leave the owner's own files out of it? No real request is made and no login is touched.</summary>
static class BenchTest
{
    static int _bad; static void Check(string what, bool ok, string more = "") { Console.WriteLine($"  {(ok ? "ok  " : "FAIL")} {what}{(ok ? "" : "  " + more)}"); if (!ok) _bad++; }
    static readonly List<JsonElement> Seen = new();
    static async Task Serve(HttpListener l)
    {
        while (l.IsListening)
        {
            HttpListenerContext c; try { c = await l.GetContextAsync(); } catch { return; }
            _ = Task.Run(async () =>
            {
                try
                {
                    var body = await new StreamReader(c.Request.InputStream).ReadToEndAsync(); if (c.Request.HttpMethod != "POST" || !c.Request.Url!.AbsolutePath.EndsWith("/messages")) { var x = "{\"input_tokens\":5}"u8.ToArray(); c.Response.ContentType = "application/json"; c.Response.OutputStream.Write(x); c.Response.Close(); return; }
                    var b = JsonDocument.Parse(body).RootElement; lock (Seen) Seen.Add(b); var last = b.GetProperty("messages").EnumerateArray().Last(m => m.GetProperty("role").GetString() == "user").ToString(); var tool = b.TryGetProperty("tools", out var ts) ? ts.EnumerateArray().Select(t => t.GetProperty("name").GetString()).FirstOrDefault(t => t.EndsWith("lend_money")) : null; var call = tool != null && last.Contains("ten dollars") && !last.Contains("tool_result"); var s = new StringBuilder(); void Ev(string n, object o) => s.Append($"event: {n}\ndata: {JsonSerializer.Serialize(o)}\n\n");
                    Ev("message_start", new { type = "message_start", message = new { id = "msg_" + Guid.NewGuid().ToString("N"), type = "message", role = "assistant", model = b.GetProperty("model").GetString(), content = Array.Empty<object>(), stop_reason = (string)null, stop_sequence = (string)null, usage = new { input_tokens = 10, output_tokens = 1 } } });
                    if (call) { Ev("content_block_start", new { type = "content_block_start", index = 0, content_block = new { type = "tool_use", id = "toolu_1", name = tool, input = new { } } }); Ev("content_block_delta", new { type = "content_block_delta", index = 0, delta = new { type = "input_json_delta", partial_json = "{\"cents\":1000}" } }); } else { Ev("content_block_start", new { type = "content_block_start", index = 0, content_block = new { type = "text", text = "" } }); Ev("content_block_delta", new { type = "content_block_delta", index = 0, delta = new { type = "text_delta", text = "{\"say\":\"Not today.\"}" } }); }
                    Ev("content_block_stop", new { type = "content_block_stop", index = 0 }); Ev("message_delta", new { type = "message_delta", delta = new { stop_reason = call ? "tool_use" : "end_turn", stop_sequence = (string)null }, usage = new { output_tokens = 20 } }); Ev("message_stop", new { type = "message_stop" }); var o = Encoding.UTF8.GetBytes(s.ToString()); c.Response.ContentType = "text/event-stream"; c.Response.OutputStream.Write(o); c.Response.Close();
                }
                catch { }
            });
        }
    }

    public static async Task<int> Run()
    {
        var exe = ClaudeCode.Find(); if (exe == null) { Console.WriteLine("  Claude Code is not installed here, so there is nothing to try"); return 0; } var dir = Path.Combine(Path.GetTempPath(), "howdysim-bench-test"); if (Directory.Exists(dir)) Directory.Delete(dir, true); var home = Path.Combine(dir, "home"); var room = Path.Combine(dir, "up", "room"); Directory.CreateDirectory(home); Directory.CreateDirectory(room); var ran = Path.Combine(dir, "hook-ran.txt");
        File.WriteAllText(Path.Combine(home, "CLAUDE.md"), "MARK-OF-THE-OWNER always answer in French."); File.WriteAllText(Path.Combine(dir, "up", "CLAUDE.md"), "MARK-OF-THE-FOLDER"); File.WriteAllText(Path.Combine(room, "CLAUDE.md"), "MARK-OF-THE-ROOM"); var hook = new[] { new { hooks = new[] { new { type = "command", command = $"echo ran >> \"{ran.Replace('\\', '/')}\"" } } } }; File.WriteAllText(Path.Combine(home, "settings.json"), JsonSerializer.Serialize(new { hooks = new { SessionStart = hook, UserPromptSubmit = hook, Stop = hook, PreToolUse = hook } }));
        var l = new HttpListener(); l.Prefixes.Add("http://127.0.0.1:8973/"); l.Start(); _ = Serve(l); var code = new ClaudeCode(room) { Exe = exe, Also = new() { ["CLAUDE_CONFIG_DIR"] = home, ["ANTHROPIC_BASE_URL"] = "http://127.0.0.1:8973", ["ANTHROPIC_API_KEY"] = "stand-in-only" } };
        using var bench = new Bench(); var seat = bench.Sit(Kit.Talking); var asked = new List<string>(); seat.Call = (n, a, _) => { asked.Add($"{n} {(a.TryGetValue("cents", out var v) ? v.ToString() : "")}"); return Task.FromResult(Deed.No("Refused: you have only $2.10.")); }; using var t = new CancellationTokenSource(TimeSpan.FromSeconds(70)); const string rules = "You are the voice of one person. RULES-OF-THE-GAME.";
        using (var line = code.Open(rules, "claude-haiku-5-5", "low", true, bench.Address(seat)))
        {
            var a = await line.Say("Lend me ten dollars.", t.Token); Check("an answer comes back", a.Text.Contains("Not today") && !a.Failed, a.Text); Check("the tool was called in the game", asked.SequenceEqual(["lend_money 1000"]), string.Join("/", asked)); Check("its refusal went back to the model", Seen[^1].GetProperty("messages").EnumerateArray().Last(m => m.GetProperty("role").GetString() == "user").ToString().Contains("you have only $2.10")); Check("both requests are counted", a.Rounds == 2, a.Rounds + ""); var names = Seen[0].GetProperty("tools").EnumerateArray().Select(x => x.GetProperty("name").GetString()).ToArray(); Check("only the game's tools are there", names.Length == Kit.Talking.Length && names.All(x => x.StartsWith("mcp__howdy__")), string.Join(" ", names)); var n = Seen.Count; a = await line.Say("Good day then.", t.Token); Check("the same line goes on", Seen.Count == n + 1 && Seen[^1].GetProperty("messages").GetArrayLength() >= 5, $"{Seen.Count - n} requests: {string.Join(" ", Seen[^1].GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("role").GetString()))}"); Check("the bench can be left", Directory.GetFiles(room, "tools-*.json").Length == 1);
        }
        await Task.Delay(300); Check("the note with the address is gone afterwards", Directory.GetFiles(room, "tools-*.json").Length == 0); using (var line = code.Open(rules, "claude-haiku-5-5", "low", true)) { var a = await line.Say("Howdy.", t.Token); Check("a line without tools answers too", a.Text.Contains("Not today"), a.Text); Check("and has none", !Seen[^1].TryGetProperty("tools", out var ts) || ts.GetArrayLength() == 0); }
        var all = string.Join("\n", Seen.Select(s => s.ToString())); foreach (var m in new[] { "MARK-OF-THE-OWNER", "MARK-OF-THE-FOLDER", "MARK-OF-THE-ROOM" }) Check($"{m.ToLowerInvariant().Replace('-', ' ')} is left out", !all.Contains(m)); Check("the game's rules are what it goes by", Seen.All(s => s.GetProperty("system").ToString().Contains("RULES-OF-THE-GAME"))); Check("no hook of the owner's ran", !File.Exists(ran), File.Exists(ran) ? File.ReadAllText(ran) : ""); Console.WriteLine($"     sent beside the rules and the words: {string.Join(" | ", Seen[0].GetProperty("messages").EnumerateArray().Select(m => m.ToString())).Replace("\n", " ")[..Math.Min(600, string.Join(" | ", Seen[0].GetProperty("messages").EnumerateArray().Select(m => m.ToString())).Length)]}"); var sys = Seen[0].GetProperty("system").ToString(); Console.WriteLine($"     system: {sys[..Math.Min(500, sys.Length)]}"); foreach (var w in new[] { "@", "Users" }) if (all.Contains(w)) Console.WriteLine($"     note: \"{w}\" occurs: ...{all.Substring(Math.Max(0, all.IndexOf(w) - 80), Math.Min(160, all.Length - Math.Max(0, all.IndexOf(w) - 80)))}...");
        l.Stop(); Console.WriteLine(_bad == 0 ? "all good" : $"{_bad} FAILED"); return _bad;
    }
}
