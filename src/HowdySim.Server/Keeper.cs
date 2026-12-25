using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using HowdySim.Net;
using HowdySim.Party;
using HowdySim.Sim;

namespace HowdySim.Server;

/// <summary>
/// A world that stays open without anybody sitting at this computer: no window, no sound, no storyteller. While nobody is in it, it stands still.
/// It is saved every few minutes, when the last player has gone, and on closing. Whose world it is comes back to their own person, by the key in the settings of the game.
/// </summary>
sealed class Keeper
{
    const string Help = """
        HowdySim server. Opens a world for friends to play in, without a window.

          HowdySim Server [WORLD] [options]

          WORLD            the name of a save, or the path of one. Without it the newest is taken.
          --new NAME [KM]  lays out a new land first, 8 kilometres wide unless you say otherwise
          --as "MAE TULLY"  with --new: who you are in it yourself. Add --lady for a woman.
          --password WORD  asked of whoever finds the server in the list of the local network; the code works without it
          --guests N       how many may be in at once, 1 to 8. 8 unless you say otherwise.
          --udp, --tcp or --both
                           what friends come by. UDP unless you say otherwise, and playit.gg carries that for free.
          --port N         the port to listen at, 41899 unless you say otherwise. Taken as it is, or the server says it is not free.
          --address NAME:PORT
                           where friends come in through a tunnel such as playit.gg, or a port forwarded by hand.
                           It goes into the code. --address none leaves out the one set in the game.
          --internet       asks the router to let friends in from outside. Never done without this word.
          --here           only this computer can join, for trying it out
          --minutes N      how often to save, 5 unless you say otherwise
          --seconds N      closes by itself after so long

        What you do not say about UDP, TCP, the port and the address is taken from the game: Play with friends, How friends get in.
        While it runs you can type: who, code, say TEXT, kick NAME, save, quit.
        """;
    static string Dir => Environment.GetEnvironmentVariable("HOWDYSIM_HOME") is { Length: > 0 } home ? home : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HowdySim");
    static string Saves => Path.Combine(Dir, "saves"); static readonly Stopwatch Clock = Stopwatch.StartNew();
    static void Tell(string s) => Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {s}");

    readonly ConcurrentQueue<string> _typed = new(); readonly ManualResetEventSlim _closed = new(); volatile bool _over; World W; Party.Party P; string _file; World.Moment _moment; Task<string> _writing; double _saveAt; bool _dirty, _manned;
    /// <summary>For whoever wants to know how it is doing: ticks run, their time in milliseconds, the longest, and how many came late.</summary>
    int _ticks, _late; double _ms, _worst, _since;

    public int Run(string[] args)
    {
        string Arg(string n) { var i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; } bool Has(string n) => args.Contains(n); if (Has("--help") || Has("-h") || Has("/?")) { Console.WriteLine(Help); return 0; }
        var name = args.Length > 0 && !args[0].StartsWith("--") ? args[0] : null; int Num(string n, int other, int least, int most) => int.TryParse(Arg(n), out var v) ? Math.Clamp(v, least, most) : other;
        var settings = Settings();
        var by = Carry.Udp; int port = 0; string address = null; try { by = (Carry)((int?)settings?["DoorBy"] ?? 0); port = (int?)settings?["DoorPort"] ?? 0; address = (string)settings?["DoorAddress"]; } catch (Exception e) when (e is InvalidOperationException or FormatException or OverflowException) { } if (!Enum.IsDefined(by)) by = Carry.Udp; if (port is < 1024 or > 65535) port = 0;
        if (Has("--both") || Has("--udp") && Has("--tcp")) by = Carry.Both; else if (Has("--udp")) by = Carry.Udp; else if (Has("--tcp")) by = Carry.Tcp; if (Has("--port")) { if (!int.TryParse(Arg("--port"), out port) || port is < 1024 or > 65535) { Tell("A port is a number from 1024 to 65535."); return 1; } } if (Has("--address")) address = Arg("--address") is { } said && said != "none" ? said : null; if (address is { Length: > 0 } && NetHost.Unfit(address) is { } unfit) { Tell("The address: " + unfit); return 1; }
        try { if (!Open(name, Arg("--new"), args)) return 1; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException) { Tell("The world could not be opened: " + e.Message); return 1; }
        var here = Has("--here"); byte[] owner = null; try { owner = Convert.FromHexString((string)settings?["PlayerKey"] ?? ""); } catch (FormatException) { } if (owner is not { Length: >= 16 }) owner = Own(); var secret = Path.Combine(Dir, "server.txt"); ulong.TryParse(File.Exists(secret) ? File.ReadAllText(secret).Trim() : "", System.Globalization.NumberStyles.HexNumber, null, out var old);
        var o = new PartyOptions { Empty = true, Owner = owner, Password = Arg("--password"), Secret = old, MostGuests = Num("--guests", 8, 1, 8), By = by, Port = port > 0 ? port : NetHost.DefaultPort, Exact = port > 0, Address = address, Bind = here ? IPAddress.Loopback : IPAddress.Any, Listed = !here, Name = $"{Path.GetFileNameWithoutExtension(_file)}, a server", Log = Has("--log") ? Tell : null };
        try { P = Party.Party.Open(W, o); } catch (SocketException e) { Tell(Party.Party.Words(e, o)); return 1; }
        if (P.Secret != old) try { File.WriteAllText(secret, P.Secret.ToString("x")); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell("The code will be another one next time: " + e.Message); }
        for (var t = Now; address is { Length: > 0 } && P.Outside == null && P.Trouble == null && Now - t < 6;) Thread.Sleep(50); // so that the first code already leads through the tunnel
        P.Said += (who, what) => Tell($"{who}: {what}"); P.Notice += Tell; P.Door += Tell; Ring(); if (Has("--internet")) P.OpenToInternet(); Console.WriteLine(); Console.WriteLine($"    Friends join with this code:   {_code = P.Code}"); Console.WriteLine($"    By {(by == Carry.Both ? "UDP and TCP" : by == Carry.Tcp ? "TCP" : "UDP")}, at port {P.Port}{(P.Outside != null && address is { Length: > 0 } ? $", and through the tunnel at {address}" : "")}."); if (address is not { Length: > 0 } && !here && !Has("--internet")) Console.WriteLine("    It works in your own network. For friends elsewhere see docs/playit.md, or --help."); Console.WriteLine(); Note(); if (owner is not { Length: > 0 }) Tell("The settings of the game on this computer cannot be changed, so nobody is known as the owner of this world. Whoever comes in gets a person of their own."); else Tell($"Whoever plays on this computer is {W.P(W.Seats[0].Body).Full}, whose world it is. Everybody else gets a person of their own.");
        Console.WriteLine("    Type  who, code, say TEXT, kick NAME, save  or  quit."); Console.WriteLine();
        new Thread(() => { try { while (Console.ReadLine() is { } l) _typed.Enqueue(l); } catch (Exception e) when (e is IOException or InvalidOperationException) { } }) { IsBackground = true, Name = "words typed" }.Start();
        var minutes = Num("--minutes", 5, 1, 600) * 60.0; _saveAt = Now + minutes; var until = Num("--seconds", 0, 0, int.MaxValue) is > 0 and var n ? Now + n : double.MaxValue; var next = Now; _since = Now;
        while (!_over && Now < until) { while (_typed.TryDequeue(out var l)) Obey(l.Trim()); Beat(ref next, minutes); }
        Close(); return 0;
    }
    static double Now => Clock.Elapsed.TotalSeconds; string _code;
    void Note() { try { File.WriteAllText(Path.Combine(Dir, "join code.txt"), _code); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    /// <summary>The game knows its players by a key in its settings. If there is none on this computer yet, it gets one here, so that whoever plays on it is the owner of this world.</summary>
    static byte[] Own()
    {
        var file = Path.Combine(Dir, "settings.json"); var j = Settings(); if (j == null && File.Exists(file)) return null; /* it cannot be read, so it is left as it is */ var key = Visit.NewKey(); j ??= new JsonObject(); j["PlayerKey"] = Convert.ToHexString(key);
        try { File.WriteAllText(file + ".new", j.ToJsonString()); File.Move(file + ".new", file, true); return key; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
    static JsonNode Settings() { try { return JsonNode.Parse(File.ReadAllText(Path.Combine(Dir, "settings.json"))); } catch { return null; } }

    // ------------------------------------------------------------------ opening

    bool Open(string name, string fresh, string[] args)
    {
        Directory.CreateDirectory(Saves); string File_(string s) => Path.Combine(Saves, string.Concat(s.Where(c => char.IsLetterOrDigit(c) || c is ' ' or ',' or '-')) + ".howdy"); var newest = new DirectoryInfo(Saves).GetFiles("*.howdy").OrderByDescending(f => f.LastWriteTime).FirstOrDefault(); if (fresh == null && name == null && newest == null) { Tell("There is no world on the shelf yet, so a new one is laid out."); fresh = "Server"; }
        if (fresh != null)
        {
            _file = File_(fresh); if (File.Exists(_file)) { Tell($"There is a world called {fresh} already. Open it by its name, or choose another."); return false; } var km = Array.IndexOf(args, "--new") is >= 0 and var i && i + 2 < args.Length && int.TryParse(args[i + 2], out var k) ? Math.Clamp(k, 2, 64) : 8; var seed = Random.Shared.Next(1, 999999); Tell($"A new land of {km} kilometres, number {seed}."); var me = (Array.IndexOf(args, "--as") is >= 0 and var q && q + 1 < args.Length ? string.Concat(args[q + 1].Where(c => char.IsLetter(c) || " -'.".Contains(c)).Take(40)) : "").Split(' ', 2, StringSplitOptions.RemoveEmptyEntries); var lady = args.Contains("--lady"); W = World.Create(seed, me.Length > 0 ? me[0] : lady ? "Cora" : "Cole", me.Length > 1 ? me[1] : "Harlan", lady, s => Tell("  " + s), km * 1024); _dirty = true; /* a new land is kept even if nobody ever comes */
        }
        else
        {
            _file = name == null ? newest.FullName : File.Exists(name) ? Path.GetFullPath(name) : File_(name); if (!File.Exists(_file)) { Tell($"There is no world called {name}. On the shelf: {string.Join("; ", Directory.GetFiles(Saves, "*.howdy").Select(Path.GetFileNameWithoutExtension))}"); return false; } if (World.Unfit(_file) is { } no) { Tell("That world cannot be opened: " + no); return false; }
            var t = Now; W = World.Unpack(File.ReadAllBytes(_file)); var before = Path.Combine(Dir, "before the server"); Directory.CreateDirectory(before); File.Copy(_file, Path.Combine(before, Path.GetFileName(_file)), true); Tell($"{Path.GetFileNameWithoutExtension(_file)}: {Cal.Date(W.Day)}, {W.Towns.Count} towns, {W.People.Count(p => p.Alive)} people, opened in {Now - t:0.0} s. As it was is kept in \"{before}\".");
        }
        for (var i = 0; i < 12; i++) { W.Tick(); W.Fx.Clear(); } W.Limber(); return true; // the first beats take longest, because every table is made then
    }

    // ------------------------------------------------------------------ the loop

    /// <summary>One turn: what has come in from the others, a tick when it is due, a piece of the save if one is being written, and then a moment's rest.</summary>
    void Beat(ref double next, double minutes)
    {
        if (_writing is { IsCompleted: true } w) { if (w.Result is { } no) Tell(no); _writing = null; } if (_moment != null) { Copy(); next = Math.Max(next, Now - 0.3); return; }
        P.Poll(); if (P.Code is var c && c != _code) { _code = c; Tell($"The code to give out is now   {c}"); Note(); } var any = P.Anybody; if (_manned && !any) { _saveAt = 0; Tell("Nobody is in. The world stands still until somebody comes."); } _manned = any; if (_dirty && _writing == null && Now > _saveAt) { _saveAt = Now + minutes; _dirty = false; _moment = W.Hold(); return; } if (!any) { P.BeforePicture(); W.Fx.Clear(); next = Now; Thread.Sleep(15); return; }
        _dirty = true; if (W.AllAway || W.AllLocked) { W.PassTime(60); P.AfterTick(); W.Fx.Clear(); next = Now; Thread.Sleep(1); return; } /* everybody stays at an inn or sits in jail: the days may fly */ var hushed = P.Hushed;
        if (Now >= next || hushed)
        {
            var t = Now; do { W.Tick(); P.AfterTick(); P.BeforePicture(); W.Fx.Clear(); _ticks++; } while (hushed && Now - t < 0.05 && !W.AllAway && !W.AllLocked && (hushed = P.Hushed)); var ms = (Now - t) * 1000; _ms += ms; if (!hushed) _worst = Math.Max(_worst, ms); next = hushed ? Now : next + World.Dt; if (Now - next > 0.5) { _late++; next = Now; } /* too far behind to make up for it */
        }
        var left = next - Now; if (left > 0.003) Thread.Sleep(left > 0.02 ? 8 : 1);
    }
    /// <summary>Copies the world for a save, a helping at a time, but all of it before the next tick, for it must be one and the same moment.</summary>
    void Copy() { if (_moment.More()) return; var h = _moment; _moment = null; var file = _file; _writing = Task.Run(() => { try { World.WriteSave(file, World.Squeeze(h.Write())); return null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "The world could not be saved: " + e.Message; } }); }

    void Obey(string l)
    {
        var (word, rest) = l.IndexOf(' ') is > 0 and var i ? (l[..i].ToLowerInvariant(), l[(i + 1)..].Trim()) : (l.ToLowerInvariant(), ""); switch (word)
        {
            case "": break; case "quit" or "exit" or "stop": _over = true; break; case "code": Tell(P.Code); break; case "say": P.Say(rest); break; case "save": _dirty = true; _saveAt = 0; Tell("Written down in a moment."); break;
            case "who": if (P.Friends.Count == 0) Tell("Nobody."); foreach (var f in P.Friends) Tell($"{f.Name}, {f.Place}{(f.Coming ? "" : f.Lost ? ", the line is down" : $", {f.Ms} ms")}{(f.Idle ? ", asleep" : "")}"); Tell($"{Cal.Date(W.Day)}, {Cal.Clock(W.Time)}. {_ticks} ticks in {Now - _since:0} s, {_ms / Math.Max(1, _ticks):0.0} ms each, at most {_worst:0}, {_late} times late. {Environment.WorkingSet >> 20} MB."); (_ticks, _late, _ms, _worst, _since) = (0, 0, 0, 0, Now); break;
            case "kick": { var f = P.Friends.FirstOrDefault(q => q.Body >= 0 && q.Name.StartsWith(rest, StringComparison.OrdinalIgnoreCase)); if (rest == "" || f == null) Tell("Nobody of that name is here."); else P.Kick(f.Body); break; } default: Tell("who, code, say TEXT, kick NAME, save, quit"); break;
        }
    }

    // ------------------------------------------------------------------ closing

    /// <summary>However it is closed, by quit, Ctrl+C, the cross of the window or the computer shutting down, the world is written down first.</summary>
    void Ring()
    {
        void Wait(PosixSignalContext c) { c.Cancel = true; _over = true; _closed.Wait(20000); } foreach (var s in new[] { PosixSignal.SIGINT, PosixSignal.SIGTERM, PosixSignal.SIGHUP, PosixSignal.SIGQUIT }) try { _bells.Add(PosixSignalRegistration.Create(s, Wait)); } catch (PlatformNotSupportedException) { }
    }
    readonly List<PosixSignalRegistration> _bells = new();
    void Close()
    {
        var t = Now; if (_moment != null) while (_moment.More()) { } _writing?.Wait(); if (_moment != null) { Copy(); _writing?.Wait(); } _dirty |= _manned; P.Dispose(); try { if (_dirty) World.WriteSave(_file, W.Pack()); Tell($"The world is closed{(_dirty ? $" and written down as {Path.GetFileNameWithoutExtension(_file)}" : "")}, in {Now - t:0.0} s."); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Tell("The world could not be saved: " + e.Message); } _closed.Set();
    }
}
