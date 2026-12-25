using System.Numerics;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>Puts people, animals, wagons and the train together out of their parts, one joint at a time.</summary>
public sealed partial class Figures
{
    readonly Renderer _r; readonly Models _m; public float T, Dt; public float NightK; public bool Far;

    public static readonly int[] SkinC = [0xF2CDB0, 0xEABF9E, 0xE0AE8A, 0xD49C74, 0xC48A62, 0xAE7650, 0x966140, 0x7C4E34, 0x643E2A, 0x4C2F22];
    public static readonly int[] HairC = [0x2A1E18, 0x4A3020, 0x6E4A2C, 0x9A6A38, 0xC89A54, 0x9A4424, 0x9A948C, 0xDCD8D0];
    public static readonly int[] ShirtC = [0xE8DFC8, 0x9C4436, 0x4E6A86, 0x6E7E50, 0xC8A05A, 0x7A5A78, 0xD0B89A, 0x5A7A7A, 0xB46A44, 0x8A8A86, 0x3E5474, 0xB89048, 0x8C3A44, 0xDCCBA8, 0x66785E, 0x94624A];
    public static readonly int[] PantsC = [0x4A4038, 0x5E4C3A, 0x3A4250, 0x6E6250, 0x7A6248, 0x34302E, 0x566070, 0x84745C];
    public static readonly int[] HatC = [0x3A2C22, 0x6A4C32, 0x8E6C48, 0x2A2624, 0xB89468, 0x5A5650, 0x7A3A2A, 0xD8C8A8];
    /// <summary>The colours each kind of garment is made up in. Straw is straw, and nobody dyes a buffalo.</summary>
    static readonly int[] StrawC = [0xF4E2B0, 0xE8CC8C, 0xD8B878, 0xF8ECCC, 0xC8A468, 0xE4D4A4, 0xD0B08A, 0xF0D898], BonnetC = [0xF0E8D8, 0xC8D4DC, 0xE0B8B4, 0xE8D8A0, 0xB8C8A8, 0x8A9AB0, 0xB07A78, 0x5A5464], PlumeC = [0x4A2E3A, 0x2E4458, 0x6A2E34, 0x3A3632, 0xC8B088, 0x4E5E44, 0x7A5A78, 0xE0D4C0], SombreroC = [0xC8A468, 0x8A6A44, 0xE0CC9C, 0x4A3A2E, 0xA85A3A, 0x6A5A48, 0xD8B478, 0x2E2A28],
        FurC = [0x5A4030, 0x3E2C22, 0x7A5A40, 0x2E2622, 0x94785A, 0x6A5444, 0x4A3A34, 0xA89478], DusterC = [0xC8B48C, 0xB09A74, 0xD8CCB0, 0x8E7C60, 0x6E6454, 0xA88A64, 0x9A9484, 0x5A4E42], PonchoC = [0xA84A34, 0x4A6A7A, 0xC89448, 0x5E6E4A, 0x7A4658, 0x8A7A68, 0x3E4A5E, 0xD0B48C], WaistC = [0x3A332E, 0x6A2E34, 0x2E4458, 0x8A6A3A, 0x4E5E44, 0x5A4634, 0x7A5A78, 0xB8A888];
    public static readonly int[] BootC = [0x6B4A30, 0x2E2623, 0x8E6440, 0x4A3426, 0xA88660, 0x7A342A];
    public static int GarbTint(HowdySim.Sim.G g, int cut, int tint) => g == G.Boots ? BootC[tint % 6] : (g == G.Hat ? cut switch { 4 => BonnetC, 6 => StrawC, 7 => SombreroC, 9 => FurC, 10 => PlumeC, _ => HatC } : cut switch { 4 => DusterC, 5 => PonchoC, 6 => WaistC, 7 => FurC, _ => CoatC })[tint % 8];
    static readonly int[] CoatC = [0x3A332E, 0x5A4634, 0x2E3440, 0x6A5A46, 0x4A3A44, 0x7A5C3C, 0x3E4A3E, 0x84705A];
    static readonly int[] HorseC = [0x6A3E22, 0x8E5228, 0x2C2422, 0x8A847C, 0xC89A58, 0xDDD6CA, 0x4A3020, 0xA87A50], CowC = [0x7E4526, 0xA05C30, 0x2E2624, 0xD8CCBA, 0x9A7450, 0x5E3A26], DogC = [0x8A6238, 0x3A302A, 0xC8A878, 0x6A5A4C], HenC = [0xE8DCC8, 0xA85A2C, 0x4A3A34, 0xC89050];

    public Figures(Renderer r, Models m) { _r = r; _m = m; }

    static Matrix4x4 Sw(float a) => Matrix4x4.CreateRotationY(-a);          // swings a hanging limb forward
    static Matrix4x4 Ox(float a) => Matrix4x4.CreateRotationX(a);           // lifts a hanging limb toward +y
    static Matrix4x4 Rz(float a) => Matrix4x4.CreateRotationZ(a);
    static Matrix4x4 Tr(float x, float y, float z) => Matrix4x4.CreateTranslation(x, y, z);
    static Matrix4x4 Sc(float s) => Matrix4x4.CreateScale(s);
    static Matrix4x4 Sc(float x, float y, float z) => Matrix4x4.CreateScale(x, y, z);

    /// <summary>A bounce that is smooth at the bottom as well as the top.</summary>
    static float Hop(float ph) => 0.5f - 0.5f * MathF.Cos(ph * 2);
    /// <summary>From 0 at a walk to 1 at full stretch.</summary>
    public static float Fast(Species k, float speed) => Mx.Smooth(0.28f, 0.66f, speed / Fauna.Of(k).Run);
    /// <summary>How far a moving beast's back rises, and how it pitches. Whoever sits on it moves the same way.</summary>
    public static (float bob, float rock) Gait(Species k, Models.Dim d, Seen s) { var on = Mx.Sat((s.Speed - 0.1f) * 3); var f = Fast(k, s.Speed); return (Hop(s.Phase) * 0.04f * d.D * (1 + f * 2.2f) * on, MathF.Sin(s.Phase) * (0.02f + 0.08f * f) * on); }

    static readonly int[] PigC = [0xE0A898, 0xD89C8C, 0xC88A70, 0x5E4A44];
    static int SpeciesColor(Animal a) => a.Kind switch { Species.Horse => HorseC[a.Coat % 8], Species.Cow => CowC[a.Coat % 6], Species.Bison => a.Coat % 2 == 0 ? 0x4E3826 : 0x5C412C, Species.Deer => 0xA87A4E, Species.Rabbit => a.Coat % 2 == 0 ? 0xA89078 : 0x8A7660, Species.Wolf => a.Coat % 3 == 0 ? 0x6E6A66 : a.Coat % 3 == 1 ? 0x8A8074 : 0x4A4644, Species.Coyote => 0xA88A62, Species.Chicken => HenC[a.Coat % 4], Species.Pig => PigC[a.Coat % 4], Species.Sheep => a.Coat % 9 == 0 ? 0x5A5048 : a.Coat % 2 == 0 ? 0xE6DECE : 0xD8CEBA, _ => DogC[a.Coat % 4] };

    public void Animal(World w, Animal a, Seen s, float lit)
    {
        var d = _m.Dims[(int)a.Kind]; var k = a.Grown(w.Day); var i = (int)a.Kind; var id = (a.Id % 991 + 1) / 1000f * 0.999f; var t = T + a.Id * 2.1f; var tint = Models.Tint(SpeciesColor(a)); float ph = s.Phase, sp = s.Speed; var moving = sp > 0.2f; var go = Mx.Sat((sp - 0.1f) * 3); var fast = Fast(a.Kind, sp); var (bob, rock) = Gait(a.Kind, d, s);
        if (a.Dead && a.Rot > 0.4f) { Flies(a.Rot, World.Bones, s.X, s.Y, s.Z + 0.35f, a.Id, w.TempAt(a.X, a.Y)); var pale = Mx.Smooth(0.6f, 3, a.Rot); tint = Models.Tint(Mb.Mix(SpeciesColor(a), 0x5E563E, pale * 0.7f)); }
        if (a.Dead && a.Rot > World.Bones) { var size = d.L * k * (a.Kind is Species.Rabbit or Species.Chicken ? 1.1f : 0.92f); _r.Put(_m.Carcass[a.Kind switch { Species.Cow or Species.Bison => 2, Species.Deer when !a.Female => 1, Species.Sheep when !a.Female => 2, _ => 0 }], Sc(size, size * (a.Kind is Species.Pig or Species.Rabbit ? 0.8f : 1), size) * Rz(s.Dir) * Tr(s.X, s.Y, s.Z - 0.15f * MathF.Max(0, a.Rot - World.Dust + 3) * size), 0xFFFFFFFF, 0, id); return; }
        var root = Sc(k) * Rz(s.Dir) * Tr(s.X, s.Y, s.Z); if (s.Fresh) { s.Fresh = false; s.Mix = !a.Dead && a.Mood == Mood.Rest ? 1 : 0; s.Since = a.Dead ? 9 : 0; s.Still = 9; } s.Since = a.Dead ? s.Since + Dt : 0; s.Still = moving ? 0 : s.Still + Dt; var down = a.Dead ? Ease(s.Since / 0.55f) : 0; if (a.Dead) root = Tr(0, 0, (-d.Leg - 0.1f * d.D) * down) * Ox(MathF.PI / 2 * down * down) * Tr(0, -d.Leg * 0.55f * down, d.W * 0.5f * down) * root;
        var rest = !a.Dead && a.Mood == Mood.Rest && !moving && a.Kind != Species.Chicken; s.Mix = Mx.MoveToward(s.Mix, rest ? 1 : 0, Dt * 0.8f); float hop = a.Kind == Species.Rabbit ? Hop(ph) * 0.16f * go : 0, drop = d.Leg * 0.72f * Mx.Smooth(0, 1, s.Mix);
        if (a.Kind == Species.Chicken) { var c = Sw(moving ? 0.1f * MathF.Sin(ph * 2) : 0) * Tr(0, 0, 0.22f + hop) * root; _r.Put(_m.Body[i], c, tint, 0, id); var peck = !moving && !a.Dead && MathF.Sin(t * 1.3f) > 0.4f ? -1.1f + 0.4f * MathF.Sin(t * 12) : 0; _r.Put(_m.Neck[i], Sw(peck) * Tr(0.09f, 0, 0.05f) * c, tint, 0, id); foreach (var q in new[] { -1, 1 }) _r.Put(_m.LegF[i], Sw(moving ? q * 0.6f * MathF.Sin(ph * 2) : 0) * Tr(0, q * 0.04f, 0.13f) * root, 0xFFFFFFFF, 0, id); return; }
        Span<float> under = stackalloc float[4]; var hilly = !a.Dead && !Far && a.Barn < 0 && a.Kind != Species.Rabbit && Hooves(w, a, s, d, k, under); if (!hilly) s.Slant = s.Sink = 0;
        var lame = Ease(s.Mix); var easy = !moving && !a.Dead && a.Kind is not Species.Rabbit; var rested = easy ? (int)MathF.Floor(t / 9) : -1; var shift = easy ? 0.025f * MathF.Sin(t * 0.35f) : 0; var air = 1 + 0.012f * MathF.Sin(t * (moving ? 5 + fast * 6 : 1.6f)); var body = Sc(1, air, air) * Ox(shift * (1 - lame)) * Sw(rock + s.Slant) * Tr(0, 0, d.Leg + d.D * 0.28f + bob + hop - drop + s.Sink) * root; _r.Put(_m.Body[i], body, tint, 0, id); if (Far && d.L < 0.9f) return;
        var graze = !moving && !a.Dead && a.Mood is Mood.Graze or Mood.Tethered && a.Kind is not (Species.Wolf or Species.Coyote or Species.Dog) && Mx.Noise(t * 0.09f, a.Id) * 0.6f + 0.5f > (a.Mood == Mood.Tethered ? 0.62f : 0.40f); s.Blend = Mx.MoveToward(s.Blend, graze ? 1 : 0, Dt * 1.1f); var nod = -s.Blend * (d.Lift + 0.95f) + Mx.Lerp(0.03f * MathF.Sin(t * 0.7f), 0.07f * MathF.Sin(ph * 2) - fast * 0.35f, go) + (a.Dead ? -0.5f * down : 0); var toss = easy && s.Blend < 0.1f && Mx.Hash01(a.Id, (int)MathF.Floor(t / 4), 31) < 0.16f ? Lift(t / 4, 0.1f, 0.2f) * MathF.Sin(t * 13) * 0.22f : 0; nod += toss; if (s.Blend > 0.5f) nod += 0.05f * MathF.Sin(t * 5); var gaze = easy || s.Mix > 0.5f ? 0.5f * Mx.Noise(t * 0.16f, a.Id % 83 + 11) * (1 - s.Blend) : 0; s.Look += (gaze - s.Look) * (1 - MathF.Exp(-Dt * 4));
        var neck = Sw(nod) * Rz(s.Look) * Tr(d.L * 0.40f, 0, d.D * 0.16f) * body; _r.Put(_m.Neck[i], neck, tint, 0, id); if (a.Kind == Species.Deer && !a.Female && k > 0.8f) _r.Put(_m.Antlers, neck, 0xFFFFFFFF, 0, id);
        if (_m.Tail[i] >= 0) _r.Put(_m.Tail[i], Ox(a.Dead ? 0 : a.Kind == Species.Dog && go < 0.6f && Watched is { } near && Vector2.DistanceSquared(near.Pos, a.Pos) < 30 ? 0.55f * MathF.Sin(t * 15) : (0.08f + 0.5f * Mx.Sat(Mx.Noise(t * 0.4f, a.Id % 71) * 2.2f - 0.5f)) * MathF.Sin(t * 5.2f)) * Sw(-0.15f - fast * 0.9f - (a.Dead ? -0.3f : 0.10f * go)) * Tr(-d.L * 0.50f, 0, d.D * 0.22f) * body, tint, 0, id);
        for (var q = 0; q < 4; q++)
        {
            var front = q < 2; var side = (q & 1) == 0 ? -1 : 1; var (swing, fold) = a.Kind == Species.Rabbit ? (0.7f * go * MathF.Sin(ph + (front ? 0 : 2.4f)), 0.6f * go * MathF.Max(0, MathF.Cos(ph + (front ? 0 : 2.4f)))) : Gallop(q, ph, sp, fast, go); if (easy && !front && rested % 3 == (side > 0 ? 0 : 1)) { var c = Lift(t / 9, 0.08f, 0.92f) * (1 - lame); fold += 0.30f * c; swing += 0.05f * c; } // one hind foot is always being rested
            if (lame > 0.001f) { swing = Mx.Lerp(swing, front ? 1.05f : 0.95f, lame); fold = Mx.Lerp(fold, front ? 2.15f : 0.2f, lame); } if (a.Dead) { swing += down * (front ? 0.25f : -0.2f); fold += 0.35f * down * (side > 0 ? 1 : 0.4f); } var along = front ? d.L * 0.36f : -d.L * 0.37f; if (hilly && under[q] > 0) { var up = MathF.Acos(1 - MathF.Min(0.45f, under[q] / d.Leg)); fold += 1.15f * up; } Paw(i, front, swing, fold, Ox(-shift * (1 - lame)) * Tr(along, side * d.W * 0.30f, d.Leg + hop + bob * 0.4f - drop * 0.80f + s.Sink + along * MathF.Sin(s.Slant)) * root, tint, id);
        }
        if (a.Saddled && a.Kind == Species.Horse) { _r.Put(_m.Saddle, body, 0xFFFFFFFF, 0, id); if (a.Slung != null) for (var q = 0; q < 4; q++) if (World.SlungOn(a, q) is var g && g != G.Count) { var side = (q & 1) == 0 ? -1 : 1; _r.Put(_m.Guns[(int)g], q < 2 ? Sw(-0.35f) * Tr(0.10f, side * (d.W * 0.5f + 0.06f), 0.10f) * body : Sw(-1.2f) * Tr(-0.30f, side * (d.W * 0.5f + 0.05f), 0.14f) * body, 0xFFFFFFFF, 0, id); } }
    }

    public Action<Matrix4x4, Vehicle> Rubble;
    /// <summary>The wagon a new town set out with has a canvas top.</summary>
    static bool Pioneer(World w, int id) { foreach (var t in w.Towns) if (t.Wagon == id || t.More != null && t.More.Contains(id)) return true; return false; }
    public void Wagon(World w, Vehicle v, Seen s, float steer = 0)
    {
        var id = (v.Id % 89 + 900) / 1000f; var bump = 0.02f * MathF.Sin(T * 11 + v.Id) * Mx.Sat(s.Speed); var root = Rz(s.Dir) * Tr(s.X, s.Y, s.Z); const uint White = 0xFFFFFFFF;
        if (v.Kind == VehicleKind.Automobile)
        {
            _r.Put(_m.Automobile, Tr(0, 0, bump + (v.Driver >= 0 ? 0.008f * MathF.Sin(T * 40) : 0)) * root, Models.Tint(v.Id % 2 == 0 ? 0x2A4434 : 0x6A2420), 0, id); foreach (var x in new[] { -0.70f, 0.70f }) foreach (var y in new[] { -0.58f, 0.58f }) _r.Put(_m.AutoWheel, Sc(0.44f, 1, 0.44f) * Matrix4x4.CreateRotationY(s.Phase / 0.44f) * Rz(x > 0 ? steer : 0) * Tr(x, y, 0.44f) * root, White, 0, id);
            if (v.Driver >= 0 && NightK > 0.3f) { var f = new Vector3(MathF.Cos(s.Dir), MathF.Sin(s.Dir), 0); _r.Light(new Vector3(s.X, s.Y, s.Z + 1) + f * 3, 9, new Vector3(1, 0.85f, 0.5f) * NightK * 1.6f); } if (v.Driver >= 0) { var b = Vector3.Transform(new(-1.1f, 0.3f, 0.5f), root); for (var i = 0; i < 3; i++) { var a = (T * 1.4f + i / 3f) % 1; _r.Puffs.Add(new Puff { P = b + new Vector3(0, 0, a * 0.7f), R = 0.12f + a * 0.35f, C = new(0.55f, 0.55f, 0.56f, 0.35f * (1 - a)), Spin = i, Stretch = 1 }); } } return;
        }
        if (v.Kind == VehicleKind.Coach)
        {
            var sway = Matrix4x4.CreateRotationX(0.018f * MathF.Sin(T * 3.1f + v.Id) * Mx.Sat(s.Speed * 0.5f)) * Matrix4x4.CreateRotationY(0.014f * MathF.Sin(T * 4.3f + v.Id) * Mx.Sat(s.Speed * 0.5f)); _r.Put(_m.StageBody, sway * Tr(0, 0, bump) * root, White, 0, id); _r.Put(_m.StagePole, root, White, 0, id); foreach (var y in new[] { -0.86f, 0.86f }) { _r.Put(_m.Wheel, Sc(0.70f, 1, 0.70f) * Matrix4x4.CreateRotationY(s.Phase / 0.70f) * Tr(-0.90f, y, 0.70f) * root, Models.Tint(0xF0C468), 0, id); _r.Put(_m.Wheel, Sc(0.56f, 1, 0.56f) * Matrix4x4.CreateRotationY(s.Phase / 0.56f) * Tr(0, y, 0) * Rz(steer * 0.8f) * Tr(1.26f, 0, 0.56f) * root, Models.Tint(0xF0C468), 0, id); }
            if (NightK > 0.3f && v.Driver >= 0) { var f = new Vector3(MathF.Cos(s.Dir), MathF.Sin(s.Dir), 0); _r.Light(new Vector3(s.X, s.Y, s.Z + 1.8f) + f * 1.6f, 8, new Vector3(1, 0.74f, 0.4f) * NightK * 1.4f); } Team(4, 3.35f, 2.55f); return;
        }
        _r.Put(_m.WagonBed, Tr(0, 0, bump) * root, White, 0, id); var load = v.CargoWeight; var covered = (v.Id % 3 == 0 || Pioneer(w, v.Id)) && v.Junk <= 1; if (covered) _r.Put(_m.WagonTop, Tr(0, 0, bump) * root, White, 0, id);
        foreach (var y in new[] { -0.80f, 0.80f }) { _r.Put(_m.Wheel, Sc(0.62f, 1, 0.62f) * Matrix4x4.CreateRotationY(s.Phase / 0.62f) * Tr(-1.09f, y, 0.62f) * root, White, 0, id); _r.Put(_m.Wheel, Sc(0.52f, 1, 0.52f) * Matrix4x4.CreateRotationY(s.Phase / 0.52f) * Tr(0, y, 0) * Rz(steer * 0.8f) * Tr(1.01f, 0, 0.52f) * root, White, 0, id); }
        if (load > 0 && !covered) Cargo(v.Cargo, root, id); else if (v.Junk > 1) Rubble?.Invoke(root, v);
        Team(2, 2.75f, 0); void Team(int n, float ahead, float gap) { var d = _m.Dims[0]; var i0 = (int)Species.Horse; for (var h = 0; h < n; h++)
        {
            var hc = Models.Tint(HorseC[(v.Id * 3 + h * (n > 2 ? 3 : v.Id % 2)) % 8]); var y = h % 2 == 0 ? -0.44f : 0.44f; var at = ahead + h / 2 * gap; var ph = s.Phase * 2.9f + h * 0.6f; var moving = s.Speed > 0.15f; var body = Sc(1.06f) * Tr(at, y, (d.Leg + d.D * 0.28f) * 1.06f + (moving ? 0.02f * MathF.Abs(MathF.Sin(ph)) : 0)) * root; _r.Put(_m.Body[i0], body, hc, 0, id); _r.Put(_m.Harness, body, White, 0, id);
            _r.Put(_m.Neck[i0], Sw(-0.18f + (moving ? 0.06f * MathF.Sin(ph * 2) : 0.04f * MathF.Sin(T + h))) * Tr(d.L * 0.40f, 0, d.D * 0.16f) * body, hc, 0, id); _r.Put(_m.Tail[i0], Ox(0.15f * MathF.Sin(T * 1.7f + h)) * Tr(-d.L * 0.5f, 0, d.D * 0.22f) * body, hc, 0, id);
            for (var q = 0; q < 4; q++) { var front = q < 2; var side = (q & 1) == 0 ? -1 : 1; var (swing, fold) = Gallop(q, ph, s.Speed, 0, Mx.Sat(s.Speed * 1.5f)); Paw(i0, front, swing, fold, Sc(1.06f) * Tr(at + (front ? d.L * 0.38f : -d.L * 0.39f), y + side * d.W * 0.31f, d.Leg * 1.06f) * root, hc, id); }
        } }
    }

    /// <summary>The load is drawn from what is really on the wagon.</summary>
    void Cargo(int[] c, Matrix4x4 root, float id)
    {
        int logs = c[(int)G.Log], beams = c[(int)G.Lumber], planks = c[(int)G.Plank], bricks = c[(int)G.Brick] + c[(int)G.Stone], ore = c[(int)G.Coal] + c[(int)G.IronOre] + c[(int)G.CopperOre] + c[(int)G.GoldOre] + c[(int)G.Clay]; const uint White = 0xFFFFFFFF;
        if (logs > 0) _r.Put(_m.LogPile, Sc(0.75f, 0.62f, 0.6f) * Tr(-0.35f, 0, 0.88f) * root, White, 0, id); else if (beams > 0) _r.Put(_m.BeamPile, Sc(0.85f, 1.0f, Mx.Lerp(0.4f, 0.9f, Mx.Sat(beams / 20f))) * Tr(-0.35f, 0, 0.88f) * root, White, 0, id); else if (planks > 0) _r.Put(_m.PlankPile, Sc(0.85f, 1.05f, Mx.Lerp(0.4f, 1, Mx.Sat(planks / 30f))) * Tr(-0.35f, 0, 0.88f) * root, White, 0, id); else if (bricks > 0) _r.Put(_m.BrickPile, Sc(1.1f, 1.2f, 0.8f) * Tr(-0.4f, 0, 0.88f) * root, White, 0, id);
        else if (ore > 0) _r.Put(_m.OreHeap, Sc(0.95f, 0.46f, 0.6f) * Tr(-0.35f, 0, 0.90f) * root, OreTint(c), 0, id); else for (var i = 0; i < 4; i++) { var at = Tr(-1.1f + i * 0.55f, i % 2 == 0 ? -0.28f : 0.28f, 0.88f) * root; if (i % 3 == 0) _r.Put(_m.Barrel, Sc(0.85f) * at, White, 0, id); else if (i % 3 == 1) _r.Put(_m.CrateBox, Sc(0.65f) * at, White, 0, id); else _r.Put(_m.Sack, Tr(0, 0, 0.16f) * at, White, 0, id); }
    }
    public static uint OreTint(int[] c) => c[(int)G.Coal] > 0 ? Models.Tint(0x2E2C2C) : c[(int)G.CopperOre] > 0 ? Models.Tint(0x6E8A72) : c[(int)G.GoldOre] > 0 ? Models.Tint(0xB09A62) : c[(int)G.Clay] > 0 ? Models.Tint(0xA86A48) : Models.Tint(0x8A5844);

    public void Train(World w, Train t, Func<float, float> railZ, View v, float S)
    {
        if (t.State == 0) return; const uint White = 0xFFFFFFFF; var turn = S * t.Dir;
        (Matrix4x4 m, Vector3 p) On(float back) { var (p, d, s) = w.TrainAt(t, S, back); var z = railZ(s); return (Rz(d) * Tr(p.X, p.Y, z), new(p.X, p.Y, z)); }
        var (lm, lp) = On(5.6f); if (v.Sees(lp, 14))
        {
            _r.Put(_m.Loco, lm, White, 1, 0.99f); foreach (var x in new[] { -1.6f, 0.1f, 1.8f }) foreach (var y in new[] { -0.92f, 0.92f }) _r.Put(_m.LocoWheel, (y < 0 ? Sc(1, -1, 1) : Matrix4x4.Identity) * Sc(0.78f, 1, 0.78f) * Matrix4x4.CreateRotationY(turn / 0.78f) * Tr(x, y, 1.0f) * lm, White, 0, 0.99f); foreach (var x in new[] { 3.0f, 3.9f }) foreach (var y in new[] { -0.9f, 0.9f }) _r.Put(_m.CarWheel, Sc(0.4f, 1, 0.4f) * Tr(x, y, 0.68f) * lm, White, 0, 0.99f);
            var stack = Vector3.Transform(new(3.65f, 0, 4.0f), lm); var busy = t.State == 1 ? 1f : 0.35f; for (var i = 0; i < 16; i++) { var a = (T * 0.35f + i / 16f) % 1; var (bp, _, _) = w.TrainAt(t, S, 2 + a * t.Speed * 2.6f); var drift = new Vector3(w.Sky.WindX, w.Sky.WindY, 0) * a * 1.8f; _r.Puffs.Add(new Puff { P = new Vector3(bp.X, bp.Y, stack.Z + a * 5.5f) + drift, R = 0.4f + a * 2.2f, C = new(0.24f, 0.23f, 0.22f, 0.62f * (1 - a) * busy), Spin = i * 2.1f, Stretch = 1 }); }
            if (t.State == 2) for (var i = 0; i < 5; i++) { var a = (T * 0.8f + i / 5f) % 1; var q = Vector3.Transform(new(3.2f, (i % 2 == 0 ? -1 : 1) * (1.3f + a * 1.6f), 0.7f), lm); _r.Puffs.Add(new Puff { P = q, R = 0.3f + a * 0.9f, C = new(0.95f, 0.95f, 0.93f, 0.4f * (1 - a)), Spin = i, Stretch = 1 }); }
            if (NightK > 0.2f) _r.Light(Vector3.Transform(new(8, 0, 2), lm), 17, new Vector3(1, 0.9f, 0.65f) * 2.4f * NightK);
        }
        var (tm, tp) = On(11.6f); if (v.Sees(tp, 8)) { _r.Put(_m.Tender, tm, White, 0, 0.98f); Trucks(tm, 1.5f); }
        for (var c = 0; c < t.Cars; c++) { var (cm, cp) = On(20.2f + c * 11.9f); if (!v.Sees(cp, 10)) continue; var coach = c < 2; _r.Put(coach ? _m.Coach : _m.Boxcar, cm, coach ? Models.Tint(0x7A3226) : Models.Tint(c % 2 == 0 ? 0x8A4A32 : 0x6A5A46), NightK, 0.97f - c * 0.01f); Trucks(cm, 4.0f); if (coach && NightK > 0.2f) _r.Light(cp + new Vector3(0, 0, 2.4f), 8, new Vector3(1, 0.7f, 0.36f) * NightK, -1); }
        void Trucks(Matrix4x4 m, float x) { foreach (var q in new[] { -x - 0.6f, -x + 0.6f, x - 0.6f, x + 0.6f }) foreach (var y in new[] { -0.82f, 0.82f }) _r.Put(_m.CarWheel, Sc(0.42f, 1, 0.42f) * Tr(q, y, 0.70f) * m, White, 0, 0.97f); }
    }
}
