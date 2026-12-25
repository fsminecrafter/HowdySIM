using HowdySim.Net;
using HowdySim.Party;
using HowdySim.Sim;
using Brutal.ImGuiApi;
using System.Numerics;

namespace HowdySim.Game;

/// <summary>Playing with friends, as far as one sees it: opening a world, going to somebody else's, who is there, and what they say.</summary>
public sealed partial class App
{
    readonly ImInputString _codeLine = new(80), _chatLine = new(200), _wordLine = new(40); LanBrowser _nearby; string _wentTo, _doorNews; bool _warm, _openNext, _toFriends, _chatting, _chatFresh; bool _wasThere; int _sendAway = -1; float _copied; (string man, string woman, string last)? _hint;
    /// <summary>A gold that can be read on grass and on snow, for names and news.</summary>
    const uint Gold = 0xF4CF7A;
    readonly List<(string who, string what, float at)> _chat = new(); const float ChatStays = 14;

    // ------------------------------------------------------------------ on the title page

    void FriendsPage()
    {
        if (_nearby == null) try { _nearby = new LanBrowser(Headless && !_onLan); /* a script looks on this computer only, so that no firewall asks */ } catch (System.Net.Sockets.SocketException) { }
        Warm(); var s = Saves(); if (!Ink.Open("friends", 1080, s.Length > 0 || Set.Visited.Count > 0 ? 800 : 560, "Play with friends", 0.5f, 0.45f, 44)) { Page = Leaf.None; Shut(); Ink.Close(); return; }
        Ink.Pane("ours", 470, -1, () =>
        {
            Ink.Label("They come to you"); Ink.Say("Your computer runs the world. It is open for as long as you play, and up to seven friends can come in.", 17); Ink.Gap(8);
            if (s.Length > 0) { if (Ink.Button($"Open {Path.GetFileNameWithoutExtension(s[0].Name)}", -1, true, true, "Your last book, open to friends", 19)) OpenFor(s[0].FullName); Ink.Gap(10); Ink.Label("Or another book"); Ink.Pane("books", -1, 330, () => { foreach (var f in s.Skip(1).Take(30)) if (Ink.Row(Path.GetFileNameWithoutExtension(f.Name), f.LastWriteTime.ToString("d MMM HH:mm"), true, size: 17)) { OpenFor(f.FullName); break; } }); Ink.Hair(); }
            if (Ink.Button("Open a new world", -1, true, s.Length == 0, "Choose the land and who you are. The gates open when you step off the train.", 19)) { Shut(); _openNext = true; Page = Leaf.Begin; Lands(); _seed.SetValue((_seedText ?? "").AsSpan()); } Ink.Gap(4); Ink.Say("You can also open the world you are in: press Esc and choose \"Open to friends\".", Ink.Italic, 16, Ink.Faded); Ink.Gap(6); Ink.Hair(); if (Ink.Button("How friends get in", 230, size: 17, tip: "UDP or TCP, the port, and a free tunnel for friends who live elsewhere")) { Shut(); Ways(); } Ink.Say(WaysNow, Ink.Italic, 16, Ink.Faded);
        });
        Ink.Beside(40); Ink.Pane("theirs", -1, -1, () =>
        {
            Ink.Label("You go to them"); Ink.Say("Type or paste the code your friend gives you.", 17); Ink.Gap(4); var go = Ink.Field("code", _codeLine, 380, "the code", enter: true); Ink.Beside(); if (Ink.Button("Paste", 90, size: 17)) { var t = Headless ? "" : (ImGui.GetClipboardText().ToString() ?? "").Trim(); if (t.Length is > 0 and < 78) _codeLine.SetValue(t.AsSpan()); }
            Ink.Gap(6); var typed = _codeLine.ToString().Trim(); if ((Ink.Button("Go there", -1, typed.Length > 0, true, size: 19) || go) && typed.Length > 0) { Visiting(typed); return; } Ink.Gap(12);
            Ink.Label("Open on your network"); var l = _nearby?.Games ?? []; if (l.Count == 0) Ink.Say("Nobody yet. Games in your house show up here by themselves.", Ink.Italic, 16.5f, Ink.Faded); foreach (var g in l) if (Ink.Row(g.Name, $"{g.Players} of {g.MaxPlayers}", g.Players < g.MaxPlayers && !g.NeedsCode, size: 18, note: g.NeedsCode ? "needs the code" : g.Note)) { Shut(); _wentTo = g.At.ToString(); _wasThere = false; _visitWord = null; _wordLine.Clear(); _chat.Clear(); GoVisiting(g); return; }
            if (Set.Visited.Count > 0) { Ink.Gap(12); Ink.Label("Where you have been"); foreach (var c in Set.Visited.Take(6)) if (Ink.Row(c, "", true, size: 17)) { Visiting(c); return; } }
            Ink.Gap(14); Ink.Hair(); Ink.Say("Windows may ask whether HowdySim may use the network. Allow it for private networks, or nobody will find you.", Ink.Italic, 16, Ink.Faded);
        }); Ink.Close();
    }
    static (string, string, string) Made() { var r = new Rng(Random.Shared.Next(1, int.MaxValue)); return (Namer.First(r, false), Namer.First(r, true), Namer.Last(r)); }
    /// <summary>The first opening takes a second of preparation. It is done while the page is being read, so that the click answers at once.</summary>
    void Warm() { if (_warm) return; _warm = true; HowdySim.Party.Party.Prepare(); }
    void Shut() { _nearby?.Dispose(); _nearby = null; }
    void OpenFor(string file) { Shut(); _openNext = true; Open(file); }
    void Visiting(string typed) { if (_dry) typed = "127.0.0.1"; /* random typing knocks nowhere but here */ Shut(); _wentTo = typed; _wasThere = false; _visitWord = null; _wordLine.Clear(); _chat.Clear(); GoVisiting(typed); }

    /// <summary>From knocking at the door until one stands in the world, and when it did not work out.</summary>
    void VisitPage()
    {
        if (_visit == null) { At = Stage.Title; return; } var io = ImGui.GetIO().DisplaySize; var s = Ink.S; Backdrop(ImGui.GetBackgroundDrawList(), io); switch (_visit.State)
        {
            case VisitState.Naming:
                _hint ??= Made(); var (hm, hw, hl) = _hint.Value; Ink.Open("newcomer", 560, 470, "Who are you?", cross: false); Ink.Centre(_visit.HostName == "" ? "Nobody there has met you before." : $"You have not been in {_visit.HostName} before.", Ink.Italic, 18, Ink.Faded); Ink.Gap(10); Ink.Label("Christian name"); Ink.Field("first", _first, -1, _lady ? hw : hm); Ink.Gap(8); Ink.Label("Family name"); Ink.Field("last", _last2, -1, hl); Ink.Gap(12); var man = !_lady; if (Ink.Tick("A man", ref man)) _lady = !man; Ink.Beside(34); Ink.Tick("A woman", ref _lady); Ink.Gap(18);
                if (Ink.Button("Step off the train", -1, true, true, size: 21)) { var a = _first.ToString().Trim(); var b = _last2.ToString().Trim(); _visit.Name(a == "" ? _lady ? hw : hm : a, b == "" ? hl : b, _lady); _hint = null; } Ink.Gap(3); if (Ink.Button("Turn back", -1, size: 17)) GoHome(); Ink.Close(); break;
            case VisitState.Over when _visit.Reason is Why.NeedsPassword or Why.WrongPassword:
                Ink.Open("word", 560, 340, "There is a password", cross: false); Ink.Gap(6); Ink.Say(_visit.Reason == Why.WrongPassword ? "That was not it. Ask your friend for the word." : "Your friend has put a password on the gate.", 18); Ink.Gap(8); var said = Ink.Field("gateword", _wordLine, -1, "the password", enter: true); Ink.Gap(12);
                if (Ink.Button("Knock again", -1, !_wordLine.IsEmpty, true, size: 20) || said) { _visitWord = _wordLine.ToString().Trim(); GoVisiting(_wentTo); Ink.Close(); return; } Ink.Gap(3); if (Ink.Button("Turn back", -1, size: 18)) GoHome(); Ink.Close(); break;
            case VisitState.Over:
                Ink.Open("noway", 600, 400, _wasThere ? "The visit is over" : "You did not get there", cross: false); Ink.Gap(10); Ink.Say(_visit.Why == "" ? "You are on your way home." : _visit.Why, 20); Ink.Gap(18); if (Ink.Button("Try again", -1, _wentTo != null, true, size: 20)) { _wasThere = false; GoVisiting(_wentTo); Ink.Close(); return; } Ink.Gap(3); if (Ink.Button("Another code", -1, size: 18)) { _toFriends = true; GoHome(); } Ink.Gap(3); if (Ink.Button("Back to the title page", -1, size: 18)) GoHome(); Ink.Close(); break;
            default:
                Ink.Open("journey", 640, 330, "On the way", cross: false); Ink.Gap(12); Ink.Centre(_visit.Doing + new string('.', 1 + (int)(Ink.T * 2) % 3), Ink.Italic, 22, Ink.Black); Ink.Gap(10); var p = ImGui.GetCursorScreenPos(); var w = Ink.Width; var d = ImGui.GetWindowDrawList(); d.AddRect(p, Ink.F(p.X + w, p.Y + 14 * s), Ink.C(Ink.Black, 0.8f), 0, default, 1.6f * s); d.AddRectFilled(Ink.F(p.X + 3 * s, p.Y + 3 * s), Ink.F(p.X + 3 * s + (w - 6 * s) * Mx.Sat(_visit.Progress), p.Y + 11 * s), Ink.C(Ink.Red, 0.9f)); ImGui.Dummy(Ink.F(w, 14 * s)); Ink.Gap(18); if (Ink.Button("Turn back", -1, size: 18)) GoHome(); Ink.Close(); break;
        }
    }

    // ------------------------------------------------------------------ while playing

    
    /// <summary>The page behind the menu: opening and closing the world, the code, and who is there.</summary>
    void CompanyPage()
    {
        if (!Ink.Open("company", 760, _visit != null ? 280 + 30 * Mates().Count : _party == null ? 590 : Math.Min(900, 470 + (_doorWord is { Length: > 0 } ? 34 : 0) + (_pen?.State == Narration.Pen.Ready ? 60 : 0) + 62 * Mates().Count), _party == null && _visit == null ? "Open to friends" : "Who is here", 0.5f, 0.45f, 44)) Page = Leaf.Menu; _copied -= Dt;
        if (_visit != null) { Ink.Centre(_visit.HostName == "" ? "You are a guest here." : $"This is {_visit.HostName}.", Ink.Italic, 18, Ink.Faded); Ink.Gap(8); People(); Ink.Gap(14); if (Ink.Button("Go home", -1, true, true, "Your person waits here until you come back", 19)) { Page = Leaf.None; Ink.Close(); GoHome(); return; } Ink.Close(); return; }
        if (_party == null)
        {
            Ink.Say("Friends can come into this world while you play. It stays yours: it is saved on your computer, and it is open for as long as you are here.", 18); Ink.Gap(6); Ink.Say("While they are here the clock cannot be stopped, and the night only passes quickly when everybody sleeps.", 18); Ink.Gap(14);
            Warm(); Ink.Label("A password for your own network, if you want one"); Ink.Field("doorword", _wordLine, -1, "none"); Ink.Gap(3); Ink.Say(DoorBy == Carry.Tcp ? "By TCP your world is in no list, so everybody needs the code. With a password they can come by your address too." : Tunnelled ? "With a tunnel nobody walks in without the code. With a password they can use that instead." : "Whoever is in your network sees this world in a list and can walk in. With a password they have to know it. The code you hand out works without.", Ink.Italic, 16, Ink.Faded); Ink.Gap(10); Ink.Label("For friends who live elsewhere"); if (Ink.Button("How friends get in", 230, size: 17, tip: "UDP or TCP, the port, and a free tunnel such as playit.gg")) Ways(); Ink.Say(WaysNow, Ink.Italic, 16, Ink.Faded); Ink.Gap(12); if (Ink.Button("Open the gates", -1, true, true, size: 21)) { _doorWord = _wordLine.ToString().Trim(); Unlock(); } Ink.Gap(10); Ink.Say("Windows may ask whether HowdySim may use the network. Allow it for private networks.", Ink.Italic, 16, Ink.Faded); Ink.Close(); return;
        }
        Ink.Centre("Give your friends this code", Ink.Italic, 18, Ink.Faded); Ink.Gap(4); Code(_party.Code); Ink.Gap(8); if (Ink.Button(_copied > 0 ? "Copied" : "Copy the code", 330, true, true, size: 18)) { if (!Headless) ImGui.SetClipboardText(_party.Code); _copied = 2.5f; } Ink.Beside(12); if (Ink.Button("Close the gates", 330, size: 18)) { CloseDoors(); _doorNews = null; Noticed("The gates are closed."); Ink.Close(); return; }
        if (_doorWord is { Length: > 0 }) { Ink.Gap(4); Ink.Say($"Those who pick your world from the list in your network are asked for the password: {_doorWord}", Ink.Italic, 16.5f, Ink.Faded); }
        Ink.Rule(); People(); Ink.Rule(); Ink.Label("Friends who live elsewhere"); if (Tunnelled) { TunnelSays(); Ink.Gap(3); if (Ink.Button("How friends get in", 330, size: 17)) Ways(); } else switch (_party.Internet.Door)
        {
            case Door.Open: Ink.Say("Your router lets them in. The code above works from anywhere.", Ink.Body, 17.5f, Ink.Green); if (Ink.Button("Close it to the internet", 330, size: 17)) _party.CloseToInternet(); break;
            case Door.Trying: Ink.Say("Asking your router" + new string('.', 1 + (int)(Ink.T * 2) % 3), Ink.Italic, 17.5f, Ink.Faded); break;
            default:
                Ink.Say(_doorNews ?? "The code works in your own network. For friends elsewhere, your router has to open one port for this game. It is closed again with the gates.", Ink.Body, 17.5f, _doorNews == null ? Ink.Black : Ink.Red); Ink.Gap(3); if (Ink.Button(_doorNews == null ? "Ask the router to let them in" : "Ask it again", 330, size: 17)) { _doorNews = null; if (Headless) DoorSaid("A scripted game leaves the router alone."); else _party.OpenToInternet(); } Ink.Beside(12); if (Ink.Button("Use a tunnel instead", 330, size: 17, tip: "playit.gg, free and without the router, step by step")) Ways();
                if (_party.Places.FirstOrDefault(q => q.Kind == PlaceKind.Vpn) is { } vpn) Ink.Say($"Friends in your {vpn.Name} network can come in as it is.", Ink.Italic, 16, Ink.Green); else if (_doorNews != null) Ink.Say("If it will not, a tunnel does it, or all of you join a network such as Tailscale, and the code works there.", Ink.Italic, 16, Ink.Faded); break;
        }
        if (_pen?.State == Narration.Pen.Ready) { Ink.Rule(); if (Set.Plan) Ink.Say("When your guests talk to people, they hear the plainer words. Your claude.ai plan is for your own play only.", Ink.Italic, 16, Ink.Faded); else { var b = Set.GuestMinds; if (Ink.Tick("Claude also speaks to your guests, on your account", ref b)) { Set.GuestMinds = W.GuestMinds = b; Set.Save(); } } }
        Ink.Close();
    }
    void Unlock() { _chat.Clear(); _doorNews = null; if (OpenDoors() is { } no) Say(no, 8); else Noticed("Your world is open. The code is in the menu, under \"Who is here\"."); }
    /// <summary>The code as large as it will go on one line.</summary>
    static void Code(string c) { var size = 46f; while (size > 17 && Ink.Size(Ink.Key, size, c).X > Ink.Width - 24 * Ink.S) size -= 1; Ink.Centre(c, Ink.Key, size, Ink.Red); }
    static readonly string[] Counted = ["", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight"];
    void People()
    {
        var l = Mates(); Ink.Label(l.Count < 2 ? "Only you, so far" : $"{(l.Count < Counted.Length ? Counted[l.Count] : l.Count.ToString())} of you"); foreach (var f in l)
        {
            var how = f.Coming ? "on the way in" : f.Lost ? "the line is down, we wait for them" : f.Idle ? "resting" : f.Place; Ink.Row(f.Name + (f.You ? ", that is you" : f.Host ? ", whose world it is" : ""), f.You || f.Host ? "" : f.Ms < 1 ? "under 1 ms" : $"{f.Ms} ms", size: 18, col: f.Lost ? Ink.Red : Ink.Black, note: how);
            if (_party != null && !f.You && f.Body >= 0) { if (Ink.Button(_sendAway == f.Body ? $"Really send {f.Name.Split(' ')[0]} away" : "Send away", 240, main: _sendAway == f.Body, tip: "They cannot come back until you open the gates anew", size: 15)) { if (_sendAway == f.Body) { _party.Kick(f.Body, "The host has sent you away."); _sendAway = -1; } else _sendAway = f.Body; } Ink.Gap(3); }
        }
    }

    void Heard(string who, string what) { _chat.Add((who, what, Ink.T)); while (_chat.Count > 40) _chat.RemoveAt(0); }
    void Noticed(string line) => Heard(null, line);
    void DoorSaid(string line) { if (_party == null) return; _doorNews = Tunnelled || _party.Internet.Door == Door.Open ? null : line; Noticed(line); }

    /// <summary>Names over heads, what is said, and whatever is wrong with the line.</summary>
    void CompanyHud()
    {
        if (_visit != null) _wasThere = true; var d = ImGui.GetBackgroundDrawList(); var z = ImGui.GetIO().DisplaySize; var s = Ink.S; var me = W.Player; var l = Mates(); foreach (var f in l)
        {
            if (f.You || f.Body < 0 || W.P(f.Body) is not { } p || p.In != me.In || p.In >= 0 && p.Level != me.Level || Scene.HeadOf(p) is not { } h) continue; var q = Scene.View.Project(h); var w = Ink.Size(Ink.Bold, 17, f.Name).X; Ink.Over(d, f.Name, Ink.Bold, 17, q.X - w / 2, q.Y - (p.Bubble != null && p.BubbleUntil > W.Time ? 74 : 30) * s, f.Lost ? Ink.Shade : Gold);
        }
        if (_visit is { } v && (v.State == VisitState.Again || v.Quiet > 3)) Banner(d, z, v.State == VisitState.Again ? "The line is down. Trying again" + new string('.', 1 + (int)(Ink.T * 2) % 3) : $"No word from {(v.HostName == "" ? "the host" : v.HostName)} for {(int)v.Quiet} seconds"); else if (W.InBed && l.Count > 1 && (_party?.Awake ?? _visit?.Awake) is { Length: > 0 } up) Banner(d, z, $"The night passes slowly. Still up: {up}");
        var y = z.Y * 0.74f; if (Page == Leaf.None && W.Conv == null)
        {
            if (!_chatting && Hit(ImGuiKey.T)) { _chatting = _chatFresh = true; _chatLine.Clear(); }
            for (var i = _chat.Count - 1; i >= 0 && y > z.Y * 0.34f; i--)
            {
                var (who, what, at) = _chat[i]; var a = _chatting ? 1 : Mx.Sat((ChatStays - (Ink.T - at)) / 1.5f); if (a <= 0) break; var line = who == null ? what : $"{who}: {what}"; var font = who == null ? Ink.Italic : Ink.Body; var rows = Ink.Lines(line, font, 18, 460 * s).ToList(); y -= rows.Count * 23 * s; for (var k = 0; k < rows.Count; k++) { var x1 = 24 * s + Ink.Size(font, 18, rows[k]).X; d.AddRectFilled(Ink.F(16 * s, y + k * 23 * s), Ink.F(x1, y + (k + 1) * 23 * s), Ink.C(0x1A120C, 0.5f * a)); uint c0 = Ink.C(0x1A120C, 0.5f * a), c1 = Ink.C(0x1A120C, 0); d.AddRectFilledMultiColor(Ink.F(x1, y + k * 23 * s), Ink.F(x1 + 40 * s, y + (k + 1) * 23 * s), c0, c1, c1, c0); } for (var k = 0; k < rows.Count; k++) Ink.Over(d, rows[k], font, 18, 24 * s, y + k * 23 * s, who == null ? Gold : Ink.Sheet, a); y -= 3 * s;
            }
        }
        if (!_chatting) return; if (Page != Leaf.None || W.Conv != null) { _chatting = false; return; }
        Ink.Open("chat", 520, 62, null, 0, 0, 10, false); ImGui.SetWindowPos(Ink.F(18 * s, z.Y * 0.75f)); var sent = Ink.Field("said", _chatLine, -1, "Say it, Enter sends it", _chatFresh, true); _chatFresh = false; Ink.Close(); if (sent) { var t = _chatLine.ToString().Trim(); if (t.Length > 0) { Chat(t); } _chatting = false; } else if (ImGui.IsKeyPressed(ImGuiKey.Escape, false)) _chatting = false;
    }
    static void Banner(ImDrawListPtr d, Brutal.Numerics.float2 z, string line) { var w = Ink.Size(Ink.Italic, 21, line); var x = (z.X - w.X) / 2; var y = z.Y * 0.12f; Ink.Sheet_(d, x - 22 * Ink.S, y, w.X + 44 * Ink.S, w.Y + 20 * Ink.S, 1, false); d.AddText(Ink.Italic, 21 * Ink.S, Ink.F(x, y + 9 * Ink.S), Ink.C(Ink.Red), line); }
}
