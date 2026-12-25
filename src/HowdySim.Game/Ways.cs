using Brutal.ImGuiApi;
using HowdySim.Net;

namespace HowdySim.Game;

/// <summary>How friends get in: by UDP or TCP, at which port, and through which tunnel, with the steps for playit.gg beside it.</summary>
public sealed partial class App
{
    readonly ImInputString _portLine = new(8), _tunnelLine = new(140); float _waysSeen = -9; Leaf _waysFrom; string _tunnelNo;
    /// <summary>What is written in the settings, or the usual when that makes no sense.</summary>
    Carry DoorBy => Enum.IsDefined(Set.DoorBy) ? Set.DoorBy : Carry.Udp;
    int DoorPort => Set.DoorPort is >= 1024 and <= 65535 ? Set.DoorPort : NetHost.DefaultPort; bool Tunnelled => Set.DoorAddress is { Length: > 0 };
    static string Named(Carry c) => c switch { Carry.Tcp => "TCP", Carry.Both => "UDP and TCP", _ => "UDP" };
    /// <summary>In one line, for the other pages.</summary>
    string WaysNow => $"By {Named(DoorBy)}, port {DoorPort}{(Tunnelled ? $", through {Set.DoorAddress}" : "")}";
    void Ways() { _waysFrom = Page; Page = Leaf.Ways; }

    void WaysPage()
    {
        if (Ink.T - _waysSeen is > 0.3f or < 0) { _portLine.SetValue($"{DoorPort}".AsSpan()); _tunnelLine.SetValue((Set.DoorAddress ?? "").AsSpan()); _tunnelNo = null; } _waysSeen = Ink.T;
        if (!Ink.Open("ways", 1120, 760, "How friends get in", 0.5f, 0.45f, 44)) Page = _waysFrom; var open = _party != null; Ink.Pane("choices", 490, -1, () =>
        {
            Ink.Label("What carries the game"); Ink.Gap(2); void Way(Carry c, string name, string what) { if (Ink.Row(name, DoorBy == c ? "chosen" : "", true, DoorBy == c, size: 20) && DoorBy != c) { Set.DoorBy = c; Set.Save(); } Ink.Say(what, Ink.Body, 16.5f, Ink.Faded, 470); Ink.Gap(5); }
            Way(Carry.Udp, "UDP only", "The usual one, and the smoothest. playit.gg carries it for free."); Way(Carry.Tcp, "TCP only", "For tunnels and networks that let nothing else through. Your world is in no list then, so everybody needs the code."); Way(Carry.Both, "Both", "Each friend's game takes whichever gets through.");
            Ink.Hair(6); Ink.Label("Port"); Ink.Field("doorport", _portLine, 130, $"{NetHost.DefaultPort}"); Ink.Beside(14); if (Ink.Button("The usual one", 150, DoorPort != NetHost.DefaultPort, size: 16)) { _portLine.SetValue($"{NetHost.DefaultPort}".AsSpan()); }
            var typed = _portLine.ToString().Trim(); var n = typed == "" ? NetHost.DefaultPort : int.TryParse(typed, out var v) ? v : 0; if (n is < 1024 or > 65535) Ink.Say("A port is a number from 1024 to 65535.", Ink.Body, 16.5f, Ink.Red); else { if (n != DoorPort) { Set.DoorPort = n == NetHost.DefaultPort ? 0 : n; Set.Save(); } Ink.Say("A door number on this computer. The tunnel or the router must be told the same one.", Ink.Italic, 16, Ink.Faded); }
            if (open && (_party.Port != DoorPort || _party.By != DoorBy)) Ink.Say($"Your gates are open by {Named(_party.By)} at port {_party.Port}. What you changed counts from the next time you open them.", Ink.Body, 16.5f, Ink.Red);
            Ink.Hair(6); Ink.Label("Address of your tunnel, if you use one"); var go = Ink.Field("tunnel", _tunnelLine, 385, "name.at.ply.gg:12345", enter: true); Ink.Beside(); if (Ink.Button("Paste", 90, size: 17)) { var t = Headless ? "" : (ImGui.GetClipboardText().ToString() ?? "").Trim(); if (t.Length is > 0 and < 138) _tunnelLine.SetValue(t.AsSpan()); }
            var at = _tunnelLine.ToString().Trim(); var same = at == (Set.DoorAddress ?? ""); Ink.Gap(3); if (Ink.Button(at == "" && Tunnelled ? "Take it out" : "Use this address", 235, !same, !same, size: 17) || go && !same) { _tunnelNo = at == "" ? null : NetHost.Unfit(at); if (_tunnelNo == null) { Set.DoorAddress = at == "" ? null : at; Set.Save(); _doorNews = null; if (!_dry) _party?.UseAddress(Set.DoorAddress); } }
            Ink.Gap(2); if (_tunnelNo != null && !same) Ink.Say(_tunnelNo, Ink.Body, 16.5f, Ink.Red); else if (!Tunnelled) Ink.Say("Leave it empty when nobody comes through a tunnel.", Ink.Italic, 16, Ink.Faded); else if (!open) Ink.Say("It goes into your code when you open the gates.", Ink.Body, 16.5f, Ink.Green); else TunnelSays();
        });
        Ink.Beside(40); Ink.Pane("steps", -1, -1, () =>
        {
            var by = DoorBy == Carry.Tcp ? "TCP" : "UDP"; Ink.Label("With playit.gg, step by step"); Ink.Say("A free way for friends who live elsewhere, without touching your router. Only you need it, your friends do not.", Ink.Body, 16.5f, Ink.Faded); Ink.Gap(6);
            var i = 0; void Step(string s) { i++; var p = ImGui.GetCursorScreenPos(); ImGui.GetWindowDrawList().AddText(Ink.Head, 25 * Ink.S, Ink.F(p.X, p.Y - 4 * Ink.S), Ink.C(Ink.Red), $"{i}"); ImGui.SetCursorScreenPos(Ink.F(p.X + 32 * Ink.S, p.Y)); ImGui.BeginGroup(); Ink.Say(s, Ink.Body, 17.5f, Ink.Black, Ink.Width / Ink.S); ImGui.EndGroup(); Ink.Gap(5); }
            Step("Get the playit program from playit.gg, on this computer, and start it."); Step("It shows a link. Open it, sign in or make an account, and accept this computer there."); Step("On their website go to Tunnels, make a new one, and pick \"Other software\", the one for programs they do not know."); Step($"Protocol: {by}. Port your program uses, or local port: {DoorPort}. If it asks, the local address is 127.0.0.1, one port is enough, and the proxy protocol is none."); Step("Copy the address they give you, name, colon and number, and paste it here on the left."); Step("Open your gates and send your friends the code. The way through the tunnel is in it. Leave the playit program running while you play.");
            Ink.Gap(2); if (by == "TCP") { Ink.Say("playit.gg wants its paid plan for TCP. With UDP it costs nothing.", Ink.Bold, 16.5f, Ink.Red); Ink.Gap(4); } if (Ink.Button("Open playit.gg in your browser", 330, size: 17)) Browse("https://playit.gg/download"); Ink.Gap(8);
            Ink.Hair(); Ink.Say("They are a company of their own, and their pages may look a little different by now. Everything your game sends is sealed, so they carry it without being able to read it.", Ink.Italic, 16, Ink.Faded); Ink.Gap(4); Ink.Say("With a tunnel nobody walks in without the code or the password, neighbours included.", Ink.Italic, 16, Ink.Faded);
        }); Ink.Close();
    }
    /// <summary>How it stands with the tunnel while the gates are open.</summary>
    void TunnelSays() { if (_party.Trouble is { } no) Ink.Say(no, Ink.Body, 17, Ink.Red); else if (_party.Outside is { } e) Ink.Say($"Your code leads through {Set.DoorAddress}. It works from anywhere, as long as the tunnel's program runs.", Ink.Body, 17, Ink.Green); else Ink.Say("Looking up the address" + new string('.', 1 + (int)(Ink.T * 2) % 3), Ink.Italic, 17, Ink.Faded); }
}
