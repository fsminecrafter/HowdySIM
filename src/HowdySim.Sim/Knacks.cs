using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

/// <summary>What somebody can get better at. New ones go before the count.</summary>
public enum Knack { Shooting, Reloading, Stealth, Charisma, Health, Stamina, Count }

/// <summary>The abilities, what each step is worth and how much practice the next one takes.</summary>
public static class Knacks
{
    public const int N = (int)Knack.Count, Most = 10, Given = 7;
    public static readonly (string Name, string About, string Practice)[] Of =
    [
        ("Shooting", "A steadier hand. Shots go where you point them.", "Hit something alive. Far away and in the head teaches most."),
        ("Reloading", "Quicker fingers, for loading and for the next shot.", "Load a gun that is less than half full."),
        ("Stealth", "The law takes longer to notice you, and so do shopkeepers.", "Creep about behind people's backs, and get away with things."),
        ("Charisma", "People warm to you sooner, and say yes more often.", "Talk to people and strike bargains."),
        ("Health", "It takes more to put you in the ground.", "Get hurt and get over it."),
        ("Stamina", "Longer legs under you, and the breath back sooner.", "Run until you cannot."),
    ];
    /// <summary>Practice needed to go from this step to the next.</summary>
    public static float Need(int step) => 16 * MathF.Pow(1.38f, step);

    public static float Sway(int n) => 1 - 0.055f * n;
    public static float LoadTime(int n) => 1 - 0.05f * n;
    public static float ShotTime(int n) => 1 - 0.03f * n;
    public static float Notice(int n) => 1 - 0.06f * n;
    public static float Warmth(int n) => 1 + 0.08f * n;
    public static float Yes(int n) => 0.025f * n; // added to every yes or no
    public static float Life(int n) => 100 + 8 * n;
    public static float RunFor(int n) => 22 + 6 * n;
    public static float RestFor(int n) => 15 - 0.8f * n;

    /// <summary>What a step means, in numbers a player can weigh.</summary>
    public static string Worth(Knack k, int n) => k switch
    {
        Knack.Shooting => n == 0 ? "as steady as anybody" : $"shots spread {(1 - Sway(n)) * 100:0}% less",
        Knack.Reloading => n == 0 ? "ordinary fingers" : $"loads in {LoadTime(n) * 100:0}% of the time, fires {(1 / ShotTime(n) - 1) * 100:0}% faster",
        Knack.Stealth => n == 0 ? "noticed like anybody" : $"noticed {(1 / Notice(n) - 1) * 100:0}% later",
        Knack.Charisma => n == 0 ? "takes people as they come" : $"friends {(Warmth(n) - 1) * 100:0}% sooner, better odds of a yes",
        Knack.Health => $"{Life(n):0} points of health",
        _ => $"runs {RunFor(n):0} seconds, rests {RestFor(n):0}",
    };
}

public sealed partial class World
{
    public int Able(Knack k) => Me.Knack[(int)k];
    /// <summary>Your way with people, added to the odds of a yes.</summary>
    float Tongue => Knacks.Yes(Able(Knack.Charisma));
    /// <summary>How much life there is in somebody who is well.</summary>
    public float Hale(Person p) => p.IsPlayer ? Knacks.Life(Able(Knack.Health)) : 100;

    /// <summary>Gives one of the steps that are still to be handed out, or takes one back while the choice is being made.</summary>
    public bool Spend(Knack k, int by)
    {
        ref var n = ref Me.Knack[(int)k]; if (by > 0 && (Me.Spare <= 0 || n >= Knacks.Most) || by < 0 && n <= 0) return false; var well = Player.Health >= Hale(Player) - 0.5f; n += by; Me.Spare -= by; Player.Health = well ? Hale(Player) : MathF.Min(Player.Health, Hale(Player)); return true;
    }

    /// <summary>Practice. Enough of it and the next step comes by itself.</summary>
    public void Practise(Knack k, float xp)
    {
        if (xp <= 0 || Player is not { Alive: true }) return; var i = (int)k; if (Me.Knack[i] >= Knacks.Most) return; Me.Drill[i] += xp;
        while (Me.Knack[i] < Knacks.Most && Me.Drill[i] >= Knacks.Need(Me.Knack[i])) { Me.Drill[i] -= Knacks.Need(Me.Knack[i]); Me.Knack[i]++; Toast($"{Knacks.Of[i].Name} is now {Me.Knack[i]}. {char.ToUpperInvariant(Knacks.Worth(k, Me.Knack[i])[0])}{Knacks.Worth(k, Me.Knack[i])[1..]}."); Me.Learnt = k; Me.LearntAt = Time; }
        if (Me.Knack[i] >= Knacks.Most) Me.Drill[i] = 0;
    }

    // ------------------------------------------------------------------ where the practice comes from

          

    /// <summary>Whether there is breath to run with this instant. Riding and driving cost the horse, not you.</summary>
    bool Winded(Person p, float dt, bool wants)
    {
        var n = Able(Knack.Stamina); if (wants && !Blown) { _still = 0; Breath -= dt / Knacks.RunFor(n) * (p.Carrying > 60 ? 1.4f : 1); Practise(Knack.Stamina, dt * (Breath < 0.35f ? 0.16f : 0.07f)); if (Breath <= 0) { Breath = 0; Blown = true; } }
        else if ((_still += dt) > 0.7f) Breath = MathF.Min(1, Breath + dt / Knacks.RestFor(n) * (Vel.LengthSquared() < 0.05f ? 1.4f : 1)); if (Blown && Breath > 0.3f) Blown = false; return Blown;
    }
    /// <summary>A bullet or a blade of yours found something alive.</summary>
    void Marked(Vector2 at, bool head, bool killed) { var far = Math.Clamp(Vector2.Distance(at, Player.Pos) / 22, 0.5f, 2.2f); Practise(Knack.Shooting, (2 + (head ? 3 : 0) + (killed ? 1.5f : 0)) * far * (Time - _marked < 0.25 ? 0.15f : 1)); _marked = Time; }
    /// <summary>Only rounds that were really fired teach anybody to load.</summary>
    void Loaded(int had, int n, int mag) { if (had * 2 < mag && _fired > 0) Practise(Knack.Reloading, 1 + Math.Min(n - had, _fired) * 0.35f); _fired = Math.Max(0, _fired - (n - had)); }
    /// <summary>A friendly word is worth less the tenth time in a day.</summary>
    void Charmed(Person q, float like, bool deal = false)
    {
        var (day, xp) = _spokenWith.GetValueOrDefault(q.Id); if (day != Day) xp = 0; var add = MathF.Min(deal ? 9 : 5 - xp, (deal ? 4 : 0) + MathF.Max(0, like) * 22); if (add <= 0) return; _spokenWith[q.Id] = (Day, xp + add); Practise(Knack.Charisma, add);
    }
    /// <summary>Getting well again, and creeping about unseen. Ten times a second.</summary>
    void Learn(Person p)
    {
        if (_well >= 0 && p.Health - _well is > 0 and < 60) Practise(Knack.Health, (p.Health - _well) * 0.05f); _well = p.Health;
        if (Me.Noticed > _wary) _wary = Me.Noticed; else if (Me.Noticed <= 0 && _wary > 0) { if (_wary > 0.3f && Time - Me.SeenAt > 5) Practise(Knack.Stealth, 5 * _wary); _wary = 0; }
        if (!Ctl.Crouch || Vel.LengthSquared() < 0.2f || p.Riding >= 0 || p.Driving >= 0 || !Due(5)) return; var near = 0; foreach (var q in PeopleNear(p.X, p.Y, 13)) if (!q.IsPlayer && q.Alive && q.Pose != Pose.Sleep && q.In == p.In && !WithMe(q)) { if (Looking(q, p, 30)) return; near++; } if (near > 0) Practise(Knack.Stealth, 0.11f * MathF.Min(3, near));
    }
}
