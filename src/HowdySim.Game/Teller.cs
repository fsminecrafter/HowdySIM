using System.Diagnostics;
using System.Runtime.InteropServices;
using Brutal.ImGuiApi;
using HowdySim.Narration;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>Signing in to Claude, choosing what it writes and with which model, choosing the land a new game is played in, and keeping a land for another time.</summary>
public sealed partial class App
{
    const string ConsoleKeys = "https://platform.claude.com/keys/api-keys", Billing = "https://platform.claude.com/spending/billing", AntPage = "https://github.com/anthropics/anthropic-cli/releases/latest";

    // ------------------------------------------------------------------ the sign-in page

    Leaf _from; string _ant; bool _antLooked; Process _signing; string _howdy; Task<string> _asking; readonly ImInputString _key = new(260); string _keyNote;

    void Pen() { _pen = new Storyteller { Enabled = Set.Haiku && !_dry, Limit = (decimal)Set.Limit, Key = Set.Plan || _dry ? null : Locked.Read(), Code = Set.Plan && !_dry ? ClaudeCodeHere() : null, Most = (int)Set.Most }; Tune(); _ = _pen.Check(); }
    /// <summary>Hands the choices on the page to the storyteller. They count from the next thing it writes.</summary>
    void Tune() { if (_pen == null) return; _pen.Brain = Brain.Of(Set.Model); _pen.Depth = Set.Depth; _pen.Amount = Set.Amount; _pen.Split = Set.Split; _pen.Fold = Set.Fold * 1000; if (W != null && _visit == null) _pen.NotesDir = NotesDir(W); }
    static string NotesDir(World w) => Path.Combine(Settings.Dir, "notes", string.Concat(w.Towns[0].Name.Where(c => char.IsLetterOrDigit(c) || c == ' ')).Trim() + " " + w.Seed);
    string Writer => Brain.Of(Set.Model).Name;
    static ClaudeCode ClaudeCodeHere() { var c = new ClaudeCode(Path.Combine(Settings.Dir, "claude")); if (Environment.GetEnvironmentVariable("HOWDYSIM_CLAUDE") is { Length: > 0 } stand) { var a = stand.Split('|'); c.Exe = a[0]; c.Before = a[1..]; } return c; }
    void Repen() { _pen?.Dispose(); Pen(); if (W != null && _visit == null) W.Narrator = _pen; }
    void Tell() { _tellTab = _pen?.State is Narration.Pen.Ready or Narration.Pen.Spent ? 1 : 0; Tell_(); }
    void Tell_() { _from = Page; Page = Leaf.Teller; _ant = null; _antLooked = false; _howdy = _keyNote = null; _key.Clear(); }

    /// <summary>Opens a page in the player's own browser. A scripted run only says that it would have.</summary>
    void Browse(string url) { if (Headless) { Console.WriteLine("  would open " + url); return; } try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception e) { Say("The browser would not open: " + e.Message, 8); } }

    /// <summary>Anthropic's sign-in program, wherever it was unpacked. On Windows the older tool of the same name is a .bat, so it is not mistaken for it.</summary>
    static string FindAnt()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); var at = new List<string> { AppContext.BaseDirectory, Settings.Dir, Path.Combine(home, "go", "bin"), Path.Combine(home, "bin"), Path.Combine(home, "Downloads") }; at.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries));
        try { var d = new DirectoryInfo(Path.Combine(home, "Downloads")); if (d.Exists) at.AddRange(d.GetDirectories("ant*").OrderByDescending(x => x.LastWriteTime).Select(x => x.FullName)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        foreach (var p in at) { try { var f = Path.Combine(p.Trim('"'), "ant.exe"); if (File.Exists(f)) return f; } catch (ArgumentException) { } } return null;
    }

    int _tellTab; static readonly string[] Depths = ["Low", "Medium", "High", "Extra"], Amounts = ["Low", "Medium", "High", "Ultra", "Matrix"], Splits = ["Single", "World and the rest", "Basic", "Advanced"];
    static readonly string[] DepthNotes = ["Answers straight away. Best for talk.", "A short think first. Talk takes a little longer.", "Thinks things through. Expect to wait for an answer.", "Thinks for as long as it likes. Slow and dear, but the cleverest plots."];
    static readonly string[] AmountNotes =
    [
        "Builds the world once: names of towns, roads and landmarks, their stories, and the headstones. After that people use their built-in lines.",
        "Also what people say when you talk to them, and it remembers them. Every four days it plans what is to come, such as a gang that means to rob a bank. Once a week it writes the newspaper.",
        "Also lives: people you have met can quit, marry, move or fall out. Every three days it decides what the mayors build and spend. Every number of the local paper is written.",
        "Also what people say to each other near you, in the same room or within three metres outside, and what the others answer.",
        "Everybody gets a past when the game begins, and every day each person has a one in twenty chance that something in their life takes a turn. The dearest by far.",
    ];
    static readonly string[] SplitNotes = ["One chat does everything and knows everything. Slowest, because it does one thing at a time.", "One chat for the land and its names, one for all that happens in it.", "One chat for the land and what is to come, one for people, the papers and the mayors.", "A chat for each kind of work, all at the same time. They read each other's notebooks and can wait for one another."];

    /// <summary>A row of buttons of which one is chosen.</summary>
    static bool Choice(string label, string[] names, int at, out int now) { Ink.Label(label); var w = (Ink.Width / Ink.S - 8 * (names.Length - 1)) / names.Length; now = at; for (var i = 0; i < names.Length; i++) { if (i > 0) Ink.Beside(); if (Ink.Button(names[i], w, true, i == at, size: 17)) now = i; } return now != at; }

    void TellerPage()
    {
        if (!_antLooked) { _antLooked = true; _ant = FindAnt(); } if (_signing is { HasExited: true }) { _signing.Dispose(); _signing = null; Repen(); } if (_asking is { IsCompleted: true } q) { _asking = null; _howdy = q.IsCompletedSuccessfully && q.Result != null ? $"\"{q.Result}\"" : "No answer. " + _pen.Describe(); }
        if (!Ink.Open("teller", 1040, 850, "The storyteller")) { Page = At == Stage.Play && _from == Leaf.None ? Leaf.Menu : _from; Set.Save(); } var ready = _pen?.State is Narration.Pen.Ready or Narration.Pen.Spent;
        Ink.Tabs(["The account", "What it writes", "Its notebooks"], ref _tellTab, 18); if (_tellTab == 0) Account(ready); else if (_tellTab == 1) Manner(ready); else Notebooks(); Ink.Close();
    }

    static readonly int[] Folds = [20, 50, 90, 0]; static readonly string[] FoldNames = ["20K", "50K", "90K", "Off"];
    string FoldNote(int k) => (k == 0 ? "A long chat is never summed up." : $"Past {k},000 tokens, Claude sums up a chat and goes on from its notes." + (k == 20 ? " Cheapest, but small things are forgotten sooner." : "")) + (Brain.Of(Set.Model).Steep > 1 ? " Above 100,000 tokens every request costs five times as much." : "");
    void Manner(bool ready)
    {
        var changed = false; if (Choice("Model", Brain.All.Select(b => b.Name).ToArray(), Array.IndexOf(Brain.All, Brain.Of(Set.Model)), out var m)) { Set.Model = Brain.All[m].Id; changed = true; } Ink.Say(Brain.Of(Set.Model).What, Ink.Italic, 17, Ink.Faded); Ink.Gap(10);
        if (Choice("Thinking", Depths, (int)Set.Depth, out var d)) { Set.Depth = (Depth)d; changed = true; } Ink.Say(DepthNotes[(int)Set.Depth], Ink.Italic, 17, Ink.Faded); Ink.Gap(10);
        if (Choice("How much it writes", Amounts, (int)Set.Amount, out var a)) { Set.Amount = (Amount)a; changed = true; } Ink.Pane("amount", -1, 74, () => Ink.Say(AmountNotes[(int)Set.Amount], Ink.Italic, 17, Ink.Faded)); Ink.Gap(6);
        if (Choice("Chats", Splits, (int)Set.Split, out var s)) { Set.Split = (Split)s; changed = true; } Ink.Say(SplitNotes[(int)Set.Split], Ink.Italic, 17, Ink.Faded); if (_pen != null) Ink.Say(string.Join("   ", _pen.Desks.Select(x => x.Name)), Ink.Bold, 15.5f, Ink.Black); Ink.Gap(10);
        var at = Array.IndexOf(Folds, Set.Fold); if (Choice("Autocompact", FoldNames, at < 0 ? 1 : at, out var f)) { Set.Fold = Folds[f]; changed = true; } Ink.Say(FoldNote(Set.Fold), Ink.Italic, 17, Set.Fold == 0 ? Ink.Red : Ink.Faded); if (changed) { Tune(); Set.Save(); }
        Ink.Rule(); var (dollars, requests, start) = Storyteller.Estimate(Brain.Of(Set.Model), Set.Depth, Set.Amount); static string Price(double x) => x < 0.01 ? "less than a cent" : $"about ${x:0.00}";
        Ink.Label("What to expect"); Ink.Say(requests == 0 ? "Nothing is written while you play." : Set.Plan ? $"Around {requests} requests for an hour of play with a fair amount of talk. They count against your plan." : $"Around {requests} requests for an hour of play with a fair amount of talk, {Price(dollars)}.", 18); Ink.Say(Set.Plan ? "A new territory takes a few requests before it begins." + (Set.Amount == Amount.Matrix ? " With everybody's past it takes about forty." : "") : $"Beginning a new territory costs {Price(start)}.", 18); var over = Set.Plan ? requests / (double)Set.Most : dollars / Set.Limit; if (over > 1) Ink.Say($"The limit below would be reached after about {Math.Max(5, Math.Round(60 / over / 5) * 5):0} minutes. After that people use their built-in lines.", Ink.Italic, 16, Ink.Red); else Ink.Say("These are estimates. The limit below is what counts.", Ink.Italic, 16, Ink.Faded); Ink.Gap(6); Limits();
    }
    void Limits()
    {
        if (Set.Plan) { var n = Set.Most; if (Ink.Slide("Stop after", ref n, 50, 2000, 260, $"{n:0} requests a sitting")) { Set.Most = MathF.Round(n / 50) * 50; if (_pen != null) _pen.Most = (int)Set.Most; } }
        else { var v = Set.Limit; if (Ink.Slide("Stop after spending", ref v, 0.05f, 10f, 260, $"${v:0.00} a sitting")) { Set.Limit = v < 3 ? MathF.Round(v * 20) / 20 : MathF.Round(v * 2) / 2; if (_pen != null) _pen.Limit = (decimal)Set.Limit; } }
    }

    int _book;
    void Notebooks()
    {
        if (_pen == null || W == null) { Ink.Gap(30); Ink.Centre("The notebooks belong to a game. Begin one, and they fill up as you play.", Ink.Italic, 19, Ink.Faded); return; }
        Ink.Say("Each chat keeps notes, so that it knows tomorrow what it began today, and so that the others can read along. They are saved with your game.", Ink.Italic, 17.5f, Ink.Faded); Ink.Gap(8); var l = _pen.Desks; _book = Math.Clamp(_book, 0, l.Count - 1);
        for (var i = 0; i < l.Count; i++) if (Ink.Row(l[i].Name, l[i].Busy ? "busy with " + l[i].Doing : "resting", true, _book == i)) _book = i; Ink.Rule();
        Ink.Pane("book", -1, -52, () => Ink.Say(Storyteller.NotesOf(W, l[_book].Name), 17.5f)); Ink.Gap(4); if (Ink.Button("Open the folder with the notes", 290, _pen.NotesDir != null && Directory.Exists(_pen.NotesDir), size: 16)) Browse(_pen.NotesDir);
    }

    void Account(bool ready)
    {
        var off = !Set.Haiku; Ink.Centre("Claude can write what people say, the papers, the place names and much more. Choose which account it uses.", Ink.Italic, 18.5f, Ink.Faded); Ink.Gap(4);
        if (Ink.Button("My claude.ai plan", 470, _signing == null, Set.Plan, size: 20)) Use(true); Ink.Beside(24); if (Ink.Button("Claude Console", -1, _signing == null, !Set.Plan, size: 20)) Use(false); Ink.Gap(2);
        Ink.Pane("note1", 470, 26, () => Ink.Centre("No extra cost. Uses some of your plan's allowance.", Ink.Italic, 16, Ink.Faded)); Ink.Beside(24); Ink.Pane("note2", -1, 26, () => Ink.Centre("Pay for what is written, by the word.", Ink.Italic, 16, Ink.Faded)); Ink.Rule(2);
        Ink.Centre(ready ? $"Signed in with {_pen.How}" : _pen?.State == Narration.Pen.Checking ? "Looking for a sign-in..." : off ? "Switched off" : "Not signed in", Ink.Bold, 22, ready ? Ink.Green : Ink.Red); Ink.Centre(_pen is { State: Narration.Pen.NoKey, Trouble: "", Code: null } ? "Either of these two ways will do. Until then people use their built-in lines." : _pen?.Describe() ?? "", Ink.Italic, 17, Ink.Faded); Ink.Gap(4);
        if (Set.Plan) PlanWay(ready); else ConsoleWays(ready);
        Ink.Rule(2); var b = Set.Haiku; if (Ink.Tick("Let Claude write", ref b)) { Set.Haiku = b; Repen(); } Ink.Beside(30); if (Ink.Button("Look again", 130, !off, size: 16)) Repen(); Ink.Beside(); if (Ink.Button("Ask it to say howdy", 200, _pen?.State is Narration.Pen.Ready or Narration.Pen.Trouble && _asking == null, size: 16, tip: Set.Plan ? "One tiny request on your plan, to see that it works" : "One tiny paid request, to see that it works")) { _howdy = "..."; var p = _pen; _asking = Task.Run(p.Howdy); } if (!Set.Plan && _pen?.Trouble.Contains("credit") == true) { Ink.Beside(); if (Ink.Button("Add credit in the Console", 240, size: 16)) Browse(Billing); }
        if (_howdy != null) Ink.Say(_howdy, Ink.Hand, 25); Ink.Gap(3); Limits();
    }
    void Use(bool plan) { if (Set.Plan == plan) return; Set.Plan = plan; _howdy = _keyNote = null; Set.Save(); Repen(); }

    /// <summary>The plan is reached through Claude Code, Anthropic's own program, which does its own signing in.</summary>
    void PlanWay(bool ready) => Ink.Pane("plan", -1, 320, () =>
    {
        var c = _pen?.Code; Ink.Say("Through Claude Code", Ink.Bold, 22); Ink.Say("The game starts the Claude Code on this computer and reads its answers. It never sees your password or login.", Ink.Italic, 16.5f, Ink.Faded); Ink.Gap(8);
        if (c?.Exe == null) { Ink.Label("First"); Ink.Say("Install Claude Code. It is Anthropic's own program, and it comes with paid plans.", 18); Ink.Gap(4); if (Ink.Button("Open the instructions", 220, size: 16)) Browse(ClaudeCode.SetupPage); Ink.Beside(); if (Ink.Button("I have installed it", 190, size: 16)) Repen(); return; }
        Ink.Say("Claude Code is here:", 18); Ink.Say(c.Exe, Ink.Italic, 15.5f, Ink.Green); Ink.Gap(8);
        if (!ready && _pen.State != Narration.Pen.Checking) { Ink.Label("Then"); Ink.Say(_signing != null ? "Approve in the browser tab. This page notices when it is done." : "Claude Code opens a small window and a browser tab. Sign in with your claude.ai account there. Claude Code itself will use that account too.", 18); Ink.Gap(4); if (Ink.Button(_signing != null ? "Waiting for Claude Code" : "Have Claude Code sign in", 300, _signing == null, true, size: 18)) SignInPlan(c); Ink.Gap(8); }
        Ink.Say("Requests count against the same limits as claude.ai and Claude Code. When the plan is used up for now, people go back to their built-in lines and Claude is asked again later. Nothing is billed unless you turned on extra usage for your plan. Claude Code itself also tells Claude which folder it runs in and what kind of computer this is.", Ink.Italic, 16, Ink.Faded);
    });

    void ConsoleWays(bool ready)
    {
        Ink.Pane("way1", 470, 385, () =>
        {
            Ink.Say("With your browser", Ink.Bold, 22); Ink.Say("No key to copy. Needs a Claude Console account with credit, separate from claude.ai.", Ink.Italic, 16.5f, Ink.Faded); Ink.Gap(6); Ink.Label("First");
            if (_ant != null) { Ink.Say("The sign-in program is here:", 18); Ink.Say(_ant, Ink.Italic, 15.5f, Ink.Green); }
            else { var chip = RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "windows_arm64" : "windows_amd64"; Ink.Say($"Get Anthropic's sign-in program, called ant. Download the file ending in {chip}.zip and unpack it in your Downloads folder.", 18); Ink.Gap(4); if (Ink.Button("Open the download page", 220, size: 16)) Browse(AntPage); Ink.Beside(); if (Ink.Button("I have unpacked it", 190, size: 16)) { _ant = FindAnt(); if (_ant == null) Say("There is no ant.exe in Downloads, or in a folder there whose name starts with ant.", 8); } }
            Ink.Gap(8); Ink.Label("Then"); Ink.Say(_signing != null ? "Approve in the browser tab. This page notices when it is done." : "A small window and a browser tab open. Choose your account there and approve.", 18); Ink.Gap(4);
            if (Ink.Button(_signing != null ? "Waiting for the browser" : "Sign in with the browser", 300, _ant != null && _signing == null, _ant != null && !ready, size: 18)) SignIn();
            Ink.Gap(8); Ink.Say("If you also use Claude Code and it says its own /login is ending, run /login there first. Otherwise it can switch to this sign-in and bill the Console account.", Ink.Italic, 15, Ink.Faded);
        });
        Ink.Beside(24); Ink.Pane("way2", -1, 385, () =>
        {
            Ink.Say("With a key", Ink.Bold, 22); Ink.Say("Quicker if you already have one.", Ink.Italic, 16.5f, Ink.Faded); Ink.Gap(8);
            if (_pen?.Key != null) { Ink.Say("A key is kept for this Windows user.", 18); Ink.Gap(6); if (Ink.Button("Forget the key", 200, size: 16)) { Locked.Forget(); Repen(); } return; }
            Ink.Label("First"); Ink.Say("Make a key in the Claude Console and copy it.", 18); Ink.Gap(4); if (Ink.Button("Open the Console", 200, size: 16)) Browse(ConsoleKeys); Ink.Gap(10); Ink.Label("Then"); Ink.Say("Put it here.", 18); Ink.Gap(4);
            Ink.Field("key", _key, 330, "sk-ant-...", secret: true); Ink.Beside(); if (Ink.Button("Paste", 90, size: 17)) { var t = ImGui.GetClipboardText().ToString()?.Trim() ?? ""; if (t.Length is > 0 and < 250) _key.SetValue(t.AsSpan()); else _keyNote = "There is no key on the clipboard."; } Ink.Gap(6);
            if (Ink.Button("Use this key", 200, !_key.IsEmpty, !_key.IsEmpty, size: 18)) UseKey(_key.ToString().Trim()); if (_keyNote != null) { Ink.Gap(4); Ink.Say(_keyNote, Ink.Italic, 16, Ink.Red); }
            Ink.Gap(10); Ink.Say("Windows keeps it encrypted for your user. It is never put in a save or a template.", Ink.Italic, 15, Ink.Faded);
        });
    }

    void SignInPlan(ClaudeCode c)
    {
        if (Headless) { Console.WriteLine($"  would run {c.Exe} auth login --claudeai"); return; }
        try { _signing = Process.Start(new ProcessStartInfo(c.Exe, "auth login --claudeai") { UseShellExecute = true, WorkingDirectory = Settings.Dir }); } catch (Exception e) { Say("Claude Code would not start: " + e.Message, 8); }
    }
    void SignIn()
    {
        if (Headless) { Console.WriteLine($"  would run {_ant} auth login"); return; }
        try { _signing = Process.Start(new ProcessStartInfo(_ant, "auth login") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(_ant)! }); } catch (Exception e) { Say("The sign-in program would not start: " + e.Message, 8); }
    }
    void UseKey(string k)
    {
        if (_dry) return;
        if (!k.StartsWith("sk-ant-") || k.Length < 20 || k.Any(char.IsWhiteSpace)) { _keyNote = "That is not a Claude key. They begin with sk-ant-."; return; } try { Locked.Write(k); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _keyNote = e.Message; return; } _key.Clear(); _keyNote = null; Repen();
    }

    // ------------------------------------------------------------------ who are you, and where

    static string LandDir => Path.Combine(Settings.Dir, "territories"); readonly List<(string file, TerritoryCard card, DateTime when)> _lands = new(); string _land; bool _burn;
    void Lands() { _lands.Clear(); _burn = false; var d = new DirectoryInfo(LandDir); if (d.Exists) foreach (var f in d.GetFiles("*.land").OrderByDescending(f => f.LastWriteTime)) try { _lands.Add((f.FullName, World.ReadCard(f.FullName), f.LastWriteTime)); } catch (Exception e) when (e is IOException or System.Text.Json.JsonException or UnauthorizedAccessException) { } if (_land != null && !_lands.Exists(l => l.file == _land)) _land = null; }
    static string LandFile(string name) { var n = string.Concat(name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or ',' or '-')).Trim(); return Path.Combine(LandDir, (n.Length == 0 ? "Territory" : n) + ".land"); }
    static string FreeLand(string name) { var n = name; for (var i = 2; File.Exists(LandFile(n)); i++) n = $"{name} {i}"; return n; }

    void Beginning()
    {
        if (!Ink.Open("begin", 1330, 850, "Who are you, and where?", 0.5f, 0.45f, 48)) { Page = Leaf.None; Set.Save(); }
        Ink.Pane("who", 300, 640, () => { Ink.Label("Christian name"); Ink.Field("first", _first, -1, _lady ? "Cora" : "Cole"); Ink.Gap(8); Ink.Label("Family name"); Ink.Field("last", _last2, -1, "Harlan"); Ink.Gap(12); var man = !_lady; if (Ink.Tick("A man", ref man)) _lady = !man; Ink.Beside(34); if (Ink.Tick("A woman", ref _lady)) { } Ink.Gap(8); Ink.Say("Nobody out here knows you. That can be a fine thing.", Ink.Italic, 17, Ink.Faded); Ink.Gap(22); Ink.Label("Storyteller"); Ink.Say(_pen?.Describe() ?? "", Ink.Italic, 16, _pen?.State == Narration.Pen.Ready ? Ink.Green : Ink.Faded); Ink.Gap(4); if (_pen?.State != Narration.Pen.Ready) { if (Ink.Button("Sign in to Claude", 260, size: 16)) Tell(); } else if (Ink.Button("What it writes, and how", 260, size: 16)) Tell(); });
        Ink.Beside(34); Ink.Pane("where", -1, 640, () =>
        {
            Ink.Label("Which land"); Ink.Pane("lands", -1, 126, () => { if (Ink.Row("A new one", "nobody has seen it", true, _land == null)) { _land = null; _burn = false; } foreach (var (file, c, when) in _lands) if (Ink.Row(c.Name, $"{(c.Km > 0 ? $"{c.Km} km, " : "")}{(c.Day == 0 ? "first day" : Cal.Date(c.Day))}", true, _land == file, note: c.Named ? "named by Claude" : null)) { _land = file; _burn = false; } if (_lands.Count == 0) Ink.Say("Lands you keep as templates are listed here.", Ink.Italic, 16, Ink.Faded); }); Ink.Hair(); Ink.Gap(6);
            if (_lands.Find(l => l.file == _land) is { card: { } k } at) { Ink.Say($"{(k.Towns.Length > 16 ? string.Join(", ", k.Towns.Take(16)) + $" and {k.Towns.Length - 16} more" : string.Join(", ", k.Towns))}. {k.People} people, {k.Stories} stories already written.", 17); if (k.Named) Ink.Say("Everything here is named already, so starting costs nothing.", Ink.Italic, 16, Ink.Green); Ink.Gap(6); if (Ink.Button(_burn ? "Really burn it" : "Burn this template", 200, main: _burn, size: 15)) { if (!_burn) _burn = true; else { try { File.Delete(at.file); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Say(e.Message, 8); } Lands(); } } }
            else Chosen(456);
        });
        Ink.Gap(10); if (Ink.Button("Begin", -1, true, true, size: 22)) Begin(); Ink.Close();
    }

    /// <summary>Lays out a land on another thread, so the window stays alive and can say what is going on. With Claude the land itself comes first, then Claude decides who settled where, and then it is built.</summary>
    void Make(int seed, int size, bool claude, Task before = null)
    {
        _seedText = seed.ToString(); var pen = claude ? _pen : null; var wait = _patience = pen != null ? new Narration.Patience() : null; var ground = _ground is { } g && g.Seed == seed && g.S == size ? g : null; var look = ground == null && _looking != null ? _looking : null;
        _making = Task.Run(async () =>
        {
            if (before != null) await before; if (look != null) try { var l = await look; if (l.land.Seed == seed && l.land.S == size) ground = l.land; } catch { } float a = 0, b = 1; LandPlan plan = null;
            if (pen != null)
            {
                _pace = new("Raising hills and letting the rivers run", 0, 0.03f); ground ??= new Chart(seed, size); if (_loadSheet == null) _sheetIn = Bare(ground); for (var i = 0; i < 60 && pen.State == Narration.Pen.Checking; i++) await Task.Delay(100); if (pen.State != Narration.Pen.Ready) wait.End();
                if (!wait.Over) { (a, b) = (0.38f, 0.62f); _pace = new($"{Writer} looks the land over and decides who settles where", 0.03f, a); var t = pen.Plan(ground); await Task.WhenAny(t, wait.Lost); if (t.IsCompletedSuccessfully) plan = t.Result; else if (t.IsFaulted) Console.Error.WriteLine("No plan: " + t.Exception!.GetBaseException().Message); }
            }
            var w = World.Create(seed, "Cole", "Harlan", false, s => Pass(s, Course, a, b), size, plan, ground, Seen); if (pen != null) await Christen(w, wait, b); Pass("Opening the shops", Course, 0, 1); if (before != null) Rouse(w); return w;
        });
    }
    /// <summary>Has Claude name what has no name yet in a land nobody is in, and keeps the result, so that it is only ever paid for once.</summary>
    async Task Christen(World w, Narration.Patience wait, float from)
    {
        var pen = _pen; if (pen == null || w.Named) return; async Task While(Task t) { await Task.WhenAny(t, wait.Lost); if (t.IsFaulted) Console.Error.WriteLine("Claude could not finish: " + t.Exception!.GetBaseException().Message); }
        void At(string s, float x) => _pace = new(s, Mx.Lerp(from, 0.97f, x), Mx.Lerp(from, 0.97f, Math.Min(1, x + 0.2f)));
        if (!wait.Over) { var s = Writer + (w.Wishes != null ? " is naming the roads and streets" : " is naming the towns"); At(s, 0); await While(pen.Christen(w, x => At(s, x * 0.5f), wait)); } if (!w.Named && w.Wishes == null) return; w.Named = true; if (!wait.Over) { At(Writer + " is cutting the headstones", 0.5f); await While(pen.Chronicle(w, wait)); }
        if (Set.Amount == Amount.Matrix && !wait.Over) { At("Everybody is given a past", 0.7f); await While(pen.Biographies(w, x => At($"Everybody is given a past, {x * 100:0}%", 0.7f + 0.3f * x), wait)); }
        wait.End(); if (Set.KeepNamed) try { _pace = new("Putting the template on the shelf", 0.97f, 0.99f); var n = FreeLand(w.Towns[0].Name); World.WriteTerritory(LandFile(n), n, w); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.Error.WriteLine("The territory could not be kept: " + e.Message); }
    }
    void Begin()
    {
        static string Name(ImInputString s, string d) { var t = s.ToString().Trim(); return t.Length == 0 ? d : t; }
        _who = Name(_first, _lady ? "Cora" : "Cole"); _family = Name(_last2, "Harlan"); Set.Save(); if (_land is { } file) { var card = _lands.Find(l => l.file == file).card; var b4 = Clear(card?.Name ?? "Unrolling the map", Arrive); _making = Task.Run(async () => { await b4; var w = World.ReadTerritory(file, Random.Shared.Next(), s => Pass(s, Reading, 0, 1), Seen); Pass("Opening the shops", Reading, 0, 1); Rouse(w); return w; }); return; }
        if (SeedText() == 0) Roll(); var seed = SeedText(); var size = SizeM; var claude = Set.Settle && _pen?.State == Narration.Pen.Ready; if (_fresh is { } f && !claude && f.Seed == seed && f.Size == size) { Arrive(f); return; }
        var before = Clear("A new land", Arrive); if (_lookedAt == (seed, size) && _sight != null) { _loadSheet = _sight; _sight = null; _lookedAt = default; } Make(seed, size, claude, before);
    }
    void Arrive(World w)
    {
        w.MakePlayer(_who, _family, _lady); w.Settled(); _fresh = null; Step(w); Say($"{Cal.Date(w.Day)}. You step down from the train with {Goods.Money(w.Player.Money)}, some bread and a knife.", 9); var help = !Set.Seen; if (help) { Set.Seen = true; Set.Save(); } MakeYourself(help);
    }

    // ------------------------------------------------------------------ keeping a land for another time

    readonly ImInputString _landName = new(40); bool _asIs, _write = true; Task<string> _keeping; volatile string _keepText;

    void KeepPage()
    {
        if (_keeping is { IsCompleted: true } k) { _keeping = null; Say(k.IsCompletedSuccessfully ? k.Result : "It could not be kept: " + k.Exception!.InnerException?.Message, 8); if (k.IsCompletedSuccessfully) { Page = Leaf.None; return; } }
        if (!Ink.Open("keep", 720, 600, "Keep the territory", 0.5f, 0.45f, 46)) Page = Leaf.Menu; Ink.Say("This keeps the land, the towns, the people, and every name and story in it. It does not keep you. Choose it when you start a new game, as often as you like, and Claude does not have to write any of it again.", 18.5f); Ink.Gap(12); Ink.Label("What to call it"); Ink.Field("landname", _landName, -1, W.Towns[0].Name); Ink.Gap(12); Ink.Label("Which day");
        if (Ink.Row("As it was on the first day", Cal.Date(0), true, !_asIs)) _asIs = false; if (Ink.Row("As it stands today, without you", Cal.Date(W.Day), true, _asIs)) _asIs = true; Ink.Gap(4); Ink.Say(_asIs ? "Who has died stays dead and what was built stays built. Your buildings go to the town." : "The same land and people, starting over, with the names and stories written since.", Ink.Italic, 16, Ink.Faded); Ink.Gap(10);
        if (_pen?.State == Narration.Pen.Ready) { Ink.Tick(W.Named ? "Have Claude write the stories still missing" : "Have Claude name the places and write their stories", ref _write); Ink.Gap(8); } if (Ink.Button(_keeping != null ? _keepText ?? "Writing it down" : "Keep it", -1, _keeping == null, true, size: 20)) KeepLand(_landName.ToString().Trim()); if (File.Exists(LandFile(_landName.ToString()))) { Ink.Gap(3); Ink.Centre("This replaces the template with the same name.", Ink.Italic, 16, Ink.Red); } Ink.Close();
    }
    void KeepLand(string name)
    {
        if (_visit != null) { Say("Only the host can keep this territory."); return; } if (name.Length == 0) name = W.Towns[0].Name; var now = W.Pack(); var asIs = _asIs; var pen = _write && _pen?.State == Narration.Pen.Ready ? _pen : null; _keepText = "Writing it down"; _keeping = Task.Run(async () =>
        {
            var w = asIs ? World.WithoutPlayer(now) : World.FirstDay(now); if (w == null) return "This territory was laid out by another version of the game, so its first day is gone. It can still be kept as it stands today.";
            var had = pen?.Spent ?? 0; if (pen != null) { if (!w.Named) { _keepText = Writer + " is naming the places"; await pen.Christen(w); } _keepText = Writer + " is writing the rest"; await pen.Chronicle(w); } World.WriteTerritory(LandFile(name), name, w); return $"{name} is kept. Choose it under \"Step off the train\"." + (pen != null && pen.Spent > had ? $" The writing cost ${pen.Spent - had:0.0000}." : "");
        });
    }
}
