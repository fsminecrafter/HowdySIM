using System.Net;
using System.Net.Sockets;
using HowdySim.Net;
using HowdySim.Party;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// Playing with others. The host's world runs as it does alone, only that it neither stops nor hurries while anybody else is in it. A guest's
/// world is a mirror of the host's: nothing here may tick it, save it or change it, and what the player wants goes through <c>W.By</c>.
/// </summary>
public sealed partial class App
{
    /// <summary>The door to our own world, null unless it is open.</summary>
    HowdySim.Party.Party _party; /// <summary>The world of somebody else we are in, or on the way to, null unless we are a guest.</summary>
    Visit _visit; string _typed; bool _been, _new; int _was = -1; Task _table = Task.CompletedTask;
    /// <summary>Only this computer can be reached, for tests: neither the neighbours nor the firewall hear of it.</summary>
    IPAddress _bind = IPAddress.Any; BadLine _badLine; /// <summary>The word that is asked of whoever finds our game in the list of the local network, from the next time the door is opened; the code lets people in without it. And the word we give at somebody else's door. Null for none.</summary>
    string _doorWord, _visitWord;
    /// <summary>Everybody who plays, the host first, whether we are the host or a guest. Empty when we are alone.</summary>
    IReadOnlyList<Friend> Mates() => _party?.Friends ?? _visit?.Friends ?? [];
    /// <summary>What somebody in a cell may hope for when they do not play alone.</summary>
    string CellNews(Person me)
    {
        var others = false; foreach (var f in Mates()) if (f.Body >= 0 && f.Body != me.Id) others = true; if (!others) return null;
        return W.AllLocked ? "Everybody is behind bars or away, so the days go by fast." : $"A friend can pay {Goods.Money(W.BailOf(me))} at the jail, beat the law and take the keys, or blow a hole in the wall.";
    }
    /// <summary>Says something to everybody. It comes back through Heard like what the others say.</summary>
    void Chat(string line) { _party?.Say(line); _visit?.Say(line); }

    // ------------------------------------------------------------------ our own world, opened to friends

    /// <summary>Opens the running world to friends. Null when it worked, otherwise why not. The door to the internet stays shut until <c>_party.OpenToInternet()</c>.</summary>
    string OpenDoors()
    {
        if (_party != null) return null; if (_visit != null) return "You are a guest here. Only the host can ask others in."; if (W == null || At is not (Stage.Play or Stage.Dead)) return "There is no world open that anybody could come into.";
        var secret = ulong.TryParse(Set.DoorSecret, System.Globalization.NumberStyles.HexNumber, null, out var s) ? s : 0; var o = new PartyOptions { Secret = secret, Password = _doorWord is { Length: > 0 } ? _doorWord : null, Bind = _bind, Line = _badLine, By = DoorBy, Port = DoorPort, Exact = Set.DoorPort != 0, Address = _dry ? null : Set.DoorAddress, Log = Headless ? q => Console.WriteLine("  host: " + q) : null };
        try { _party = HowdySim.Party.Party.Open(W, o); } catch (SocketException e) { _party = null; return HowdySim.Party.Party.Words(e, o); } catch (IOException e) { _party = null; return "This computer will not let anybody knock: " + e.Message; }
        _party.Said += Heard; _party.Notice += Noticed; _party.Door += DoorSaid; if (_party.Secret != secret) { Set.DoorSecret = _party.Secret.ToString("x"); Set.Save(); } return null;
    }
    /// <summary>Sends everybody home. Their people step out of the world and wait there for the next time.</summary>
    void CloseDoors() { if (_party is not { } p) return; if (_moment != null) while (_moment.More()) { } /* nobody may step out of the world while it is being copied */ _party = null; p.Dispose(); }

    /// <summary>How fast our own world runs in this picture. Alone the player says so; in company it is always the same, only that the hours when nobody is up may fly.</summary>
    float Tempo()
    {
        if (_party is not { Company: true } p) return _cue || W.AllAway || _hushed != null ? 0 : Speed * (1 - 0.75f * _wheel); if (W.AllAway) return 0; return Speed = p.Hushed ? Math.Max(Speed, W.Away ? 130 : 12) : 1;
    }
    /// <summary>Before the ticks. While a save is being copied nothing may change in the world, so the others wait too, and to make it short more of it is copied in one picture.</summary>
    void Doors()
    {
        if (_party == null) return; W.GuestMinds = Set.GuestMinds && !Set.Plan; /* what a guest says may go to Claude only on a key of one's own, never on the plan somebody plays with */ if (_moment == null) { _party.Poll(); return; }
        if (_party.Company) for (var t = System.Diagnostics.Stopwatch.GetTimestamp(); System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds < 9;) if (!_moment.More()) break;
    }

    // ------------------------------------------------------------------ somebody else's world

    /// <summary>Leaves whatever is running and knocks at the door of a friend, by the code they gave us.</summary>
    void GoVisiting(string typed) { var code = (typed ?? "").Trim(); SetOut(o => Visit.Join(code, o)); _typed = code; }
    /// <summary>The same with a game from the list on the local network.</summary>
    void GoVisiting(LanGame g) { SetOut(o => Visit.Join(g, o)); _typed = null; }
    void SetOut(Func<VisitOptions, Visit> join, string first = null, string last = "", bool lady = false)
    {
        if (_visit == null && W is { } w && At == Stage.Play && w.Player.Alive && !Headless) { _gated?.CloseGate(); KeepNow(); CloseDoors(); Keep(Copies.Autosave); } var name = W?.Player is { } me && At is Stage.Play ? me.Name : "A traveller"; _table = Clear("", null); At = Stage.Visiting; _been = _new = false; _was = -1;
        _visit = join(new VisitOptions { Key = PlayerKey(), Password = _visitWord is { Length: > 0 } ? _visitWord : null, Name = name, First = first, Last = last, Lady = lady, Clearing = LetGo, Bind = _bind, Line = _badLine, Log = Headless ? q => Console.WriteLine("  guest: " + q) : null }); _visit.Said += Heard; _visit.Notice += Noticed;
    }
    /// <summary>Leaves the visit, if there is one, and goes back to the title page.</summary>
    void GoHome() => Home();
    /// <summary>What we are known by to every host we visit. Made once and kept with the settings.</summary>
    byte[] PlayerKey()
    {
        if (Copies.Number is > 1 and var n) // two copies cannot be the same person in one world
        {
            Set.MoreKeys ??= new(); if (Set.MoreKeys.Count < n - 1) foreach (var q in (Settings.Load().MoreKeys ?? new()).Skip(Set.MoreKeys.Count)) Set.MoreKeys.Add(q); var had = Set.MoreKeys.Count; while (Set.MoreKeys.Count < n - 1) Set.MoreKeys.Add(Convert.ToHexString(Visit.NewKey())); if (Set.MoreKeys.Count > had) Set.Save(); return Convert.FromHexString(Set.MoreKeys[n - 2]);
        }
        try { if (Convert.FromHexString(Set.PlayerKey ?? "") is { Length: >= 16 } k) return k; } catch (FormatException) { } /* the server on this computer may have made one while we were playing */ try { if (Settings.Load().PlayerKey is { } made && Convert.FromHexString(made) is { Length: >= 16 } k) { Set.PlayerKey = made; return k; } } catch (FormatException) { } var key = Visit.NewKey(); Set.PlayerKey = Convert.ToHexString(key); Set.Save(); return key;
    }
    /// <summary>Called when the host's world is about to be opened: ours has to be gone by then, for there is only one size of land at a time.</summary>
    Task LetGo() { if (W != null) { DropMaps(); Scene.Rest(); W = null; At = Stage.Visiting; Page = Leaf.None; } var b = _table; _table = Task.CompletedTask; return b; }

    /// <summary>Closes the door or leaves the visit, whichever it is. Every way out of a world comes through here.</summary>
    /// <returns>What still has to come to an end before another land can be laid out.</returns>
    Task Part() { CloseDoors(); if (_visit is not { } v) return Task.CompletedTask; _visit = null; _typed = null; v.Dispose(); return v.Settled; }

    /// <summary>A picture's worth of the host's world, in place of the ticks. Returns how far the picture is between the last two beats.</summary>
    float Abroad()
    {
        var v = _visit; if (v.State == VisitState.Naming) _new = true; Speed = 1; _acc = 0; var alpha = v.Frame(Dt); if (v.W is { } w && w != W) ComeIn(w); var here = W != null && v.State is VisitState.Playing or VisitState.Again;
        if (!here) { if (At != Stage.Visiting) { if (_glassOpen) CloseGlass(); At = Stage.Visiting; _stageT = 0; Page = Leaf.None; R.Grey = 0; } return 1; } if (At is not (Stage.Play or Stage.Dead) || At == Stage.Dead && W.Player.Alive && v.State == VisitState.Playing && _stageT > 1) { At = Stage.Play; R.Grey = 0; Page = Leaf.None; } return alpha;
    }
    /// <summary>The world of the host is here, for the first time or anew after a broken line.</summary>
    void ComeIn(World w)
    {
        var back = _been && _was == w.You; if (_glassOpen) CloseGlass(); Enter(w); DropMaps(); _opts.Clear(); _awaited.Clear(); At = Stage.Play; Page = Leaf.None; R.Grey = 0; Scene.Free = false; Scene.Placing = null; _inTown = null; _was = w.You; Speed = 1; if (back) return;
        Scene.ZoomTo = 14; Scene.YawTo = Scene.Yaw = -MathF.PI / 4; _goal = null; _stageT = 0; _veil = 1.25f; if (!_been && _typed is { Length: > 0 } code) { Set.Visited.RemoveAll(q => q.Equals(code, StringComparison.OrdinalIgnoreCase)); Set.Visited.Insert(0, code); if (Set.Visited.Count > 6) Set.Visited.RemoveRange(6, Set.Visited.Count - 6); Set.Save(); } _been = true; if (_new && !Headless) MakeYourself(false); _new = false;
    }
    /// <summary>The pages of company lie over the others, also over the calendar while somebody stays at an inn.</summary>
    void Together() { if (At == Stage.Play && W != null && (_party != null || _visit != null)) CompanyHud(); }
}
