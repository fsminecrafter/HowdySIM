using System.Collections.Concurrent;
using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>Somebody who wants to know the way and is waiting to hear it.</summary>
sealed class Inquiry { public Vector2 From, To; public Walker Manner; public int Mood; public Person Who; public List<Vector2> Way; public bool Done, Dropped; public long Nodes; }

/// <summary>
/// Finding the way across a county can take as long as drawing a whole picture. In the game that is done on another core,
/// and only while the picture is being painted and shown: then nothing in the world moves, so both may look at it. When the
/// next step is due the search stops where it is, waits, and goes on after it. Without a picture to keep up with, everybody
/// still looks for their way at once, as before.
/// </summary>
public sealed partial class World
{
    /// <summary>Set around the steps that belong to a picture: whoever wants to go somewhere asks, and sets off when the answer is there.</summary>
    [JsonIgnore] public bool Scouting;
    [JsonIgnore] public int Asking => _asks.Count; [JsonIgnore] public int Routed; [JsonIgnore] public double Scouted;
    readonly ConcurrentQueue<Inquiry> _asks = new(); readonly object _turn = new(); readonly ManualResetEventSlim _go = new(false); Thread _scout; volatile bool _gate, _over; bool _shut;
    /// <summary>True on the thread that looks for ways while the picture is painted. It writes its notes beside those of everybody else.</summary>
    [ThreadStatic] static bool _aside;

    /// <summary>From here on nothing in the world changes until <see cref="CloseGate"/>.</summary>
    public void OpenGate()
    {
        if (_over) return; if (_scout == null) { if (_asks.IsEmpty) return; _netB ??= new(); _scout = new Thread(Scout) { IsBackground = true, Name = "scout", Priority = ThreadPriority.AboveNormal }; _shut = true; Monitor.Enter(_turn); _scout.Start(); }
        if (!_shut) return; _shut = false; _gate = true; Monitor.Exit(_turn); _go.Set();
    }
    /// <summary>The world is about to change. Returns as soon as the search has stopped, which takes a few hundredths of a thousandth of a second.</summary>
    public void CloseGate() { if (_scout == null || _shut || _over) return; _gate = false; _go.Reset(); Monitor.Enter(_turn); _shut = true; }
    /// <summary>For good, when this world is left.</summary>
    public void EndScouts() { if (_scout == null || _over) { _over = true; return; } CloseGate(); _over = true; Monitor.Exit(_turn); _go.Set(); _scout = null; }

    void Scout()
    {
        _aside = true;
        try
        {
            while (true)
            {
                _go.Wait(); if (_over) return; lock (_turn)
                {
                    while (_gate && !_over)
                    {
                        if (!_asks.TryDequeue(out var q)) { _go.Reset(); break; } /* questions only come while the gate is shut */
                        if (q.Dropped) continue; var t = System.Diagnostics.Stopwatch.GetTimestamp(); var n = PathNodes; _manner = q.Manner; _mood = q.Mood;
                        try { q.Way = Wend(q.From, q.To, q.Who.Id); } catch (Exception e) when (e is ArgumentException or InvalidOperationException or IndexOutOfRangeException or NullReferenceException) { q.Way = null; q.Dropped = true; } /* a road was laid anew while the search stood still: they will ask again */
                        _manner = Walker.Follower; q.Nodes = PathNodes - n; Routed++; Scouted += System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds; q.Done = true;
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
    }
    /// <summary>Called now and then from within a search: steps aside while the world moves on.</summary>
    void Pause()
    {
        while (!_gate) { Monitor.Exit(_turn); try { _go.Wait(); } finally { Monitor.Enter(_turn); } if (_over) throw new OperationCanceledException(); }
    }

    /// <summary>The way for somebody on foot, on a horse or on a wagon, if it is known already. Otherwise asks for it and says to wait.</summary>
    /// <returns>true when there is an answer, which may be that there is no way</returns>
    bool Inquire(Person p, Vector2 here, Vector2 goal, float slack, out List<Vector2> way)
    {
        way = null; var q = p.Asked; if (_over) { way = Stroll(p, here, goal); p.PathGoal = goal; p.PathI = 0; return true; }
        if (q != null && (q.Dropped || Vector2.DistanceSquared(q.To, goal) > MathF.Max(9, slack * slack))) { q.Dropped = true; p.Asked = q = null; }
        if (q == null)
        {
            var d = Vector2.Distance(here, goal); if (d < 14 && FindPath(here, goal, false, 700) is { } near) { way = near; p.PathGoal = goal; p.PathI = 0; return true; }
            var (m, mood) = Humour(p, here, goal); if (d > 60 && NoWay(here, goal)) { p.PathGoal = goal; return true; }
            p.Asked = q = new Inquiry { From = here, To = goal, Manner = m, Mood = mood, Who = p }; _asks.Enqueue(q); return false;
        }
        if (!q.Done) return false; p.Asked = null; way = q.Way; p.PathGoal = q.To; p.PathI = 0;
        /* whoever kept walking meanwhile joins the new way where it is nearest */ if (way is { Count: > 1 }) { var best = Vector2.DistanceSquared(way[0], here); for (var i = 1; i < Math.Min(24, way.Count); i++) { var l = Vector2.DistanceSquared(way[i], here); if (l < best) { best = l; p.PathI = i; } } }
        return true;
    }
}
