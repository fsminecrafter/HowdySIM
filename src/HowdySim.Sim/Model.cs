using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

public enum Trade : byte
{
    None, Laborer, Farmer, Rancher, Miner, Lumberjack, Sawyer, Smith, Gunsmith, Baker, Miller, Distiller, Tanner, Tailor, Carpenter, Mason,
    Founder, Doctor, Undertaker, Bartender, Shopkeeper, Hotelier, Banker, Teacher, Preacher, Lawman, Mayor, Teamster, Engineer, Printer,
    Hunter, Entertainer, Agent, Outlaw, Barber, Count,
}

/// <summary>What somebody looks like they are doing. The renderer turns this into a pose.</summary>
public enum Pose : byte { Stand, Walk, Sit, Sleep, Work, Hammer, Chop, Dig, Aim, HandsUp, Talk, Drink, Pray, Dead, Ride, Drive, Carry, Wave, Play, Crouch, Punch, Dance, Bound, Write, Baton, Knock, Lean, Eat, Reap, Sow, Fish, Pan }

public enum Step : byte
{
    Go, GoIn, Wait, Work, Eat, EatOut, Drink, Buy, Sleep, TakeCargo, GiveCargo, Fell, Plot, Build, Talk, Attack, Hunt, Mount, Dismount,
    TakeWagon, LeaveWagon, Collect, Bury, BoardTrain, Say, Rob, RobShop, Report, Arrest, Pave, Forage, Slaughter, Mourn, Lamp, Extort, PutSign, Feed, Unload, Fence,
    Escort, Inspect, TryDoor, AskAbout, Stalk, BuyNag, Relief, Buck, Floor, Door, Back, Load, Tip, Burn, Clear, Drill, Unlock, Barrier, Search, Peddle, Don, Shear, Hearth, Drove, Rail, Tend, Fodder, Raise, Hook, Lighter, Breaker, Douse, Beat, Grade, Track, Provision, Ration, Mess, Glean, Stoop, Angle, Pan, Vend, Splice, Post, Stage, Ride, Wend,
}

public sealed class PlanStep
{
    public Step K;
    public float X, Y;            // a place, for steps that have one
    public int A = -1, B = -1, C; // ids and amounts, meaning depends on the step
    public bool Out;              // has set off, and decided whether to ride
    public float Dur;             // minutes
    public float Way;             // minutes spent on the way to where the work is
    public double Until;          // absolute end time, for Work and Sleep
    public bool Run;
    public string Text;
    public Pose Pose;
    public float T;               // time spent in the step so far
    public PlanStep() { }
    public PlanStep(Step k) { K = k; }
}

public sealed class Rel
{
    public float Like, Trust, Fear, Love; // -1..1, 0..1, 0..1, 0..1
    public int Met;                       // how often they have spoken
    public int LastDay = -999;
    public double WarmAt = -1e9; public float Warmed; // when the present six hours of good will began, and how much of it is used up
    public string Note;                   // a short memory of the last conversation, written by the narrator
}

public sealed class Person
{
    public int Id;
    public string First, Last, Nick;
    public bool Female, IsPlayer, Dead, Gone, Buried;
    public int BornDay;                  // can be negative: before the game began
    public int DiedDay = -1; public float Rot; /* how far gone the body is, in warm days */ public string Cause; public int KilledBy = -1;

    // who they are
    public float Brave, Greed, Kind, Honest, Social, Temper, Pious, Ambition, Thirst;
    public float[] Skill = new float[(int)Trade.Count];
    public Trade Calling;
    public string Backstory, Quirk;

    // what they look like
    public byte Skin, Hair, HairStyle, Hat, HatColor, Shirt, Pants, Coat, Beard, Boots, BootColor, CoatColor; public int Shorn; // the day they last saw a barber
    public float Height = 1;

    // where they are. In = building id, or -1 outdoors
    public float X, Y, Dir, LastX, LastY; public int In = -1, Level;
    public Pose Pose; public float Junk, JunkStone; // and an armful of wreckage
    public float PoseT;
    public bool Running;

    // condition: 1 is full and content, 0 is desperate
    public float Health = 100, Bleed, Food = 0.8f, Rest = 0.8f, Fun = 0.6f, Company = 0.6f, Warm = 1, Drunk, Sick, Dry;
    public float Aflame, Soaked; public int FireBy = -1; /* minutes of burning left, kerosene in the clothes, and whose doing it is */ public float Cloth = 1;              // how much wear is left in what they have on

    // belongings
    public long Money;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Out; // the person of a player who has left the game: nowhere to be met, and their things still theirs
    public long Fleeced;                 // cents the player has had off them, by the gun, the fingers or from the body. Never more than World.MostOff
    public int[] Inv = new int[Goods.N];
    public G Weapon = G.Count;           // what is in hand, G.Count for nothing
    public bool Drawn;
    public int Loaded; public float Cooldown; [JsonIgnore] public float ReloadFor; [JsonIgnore] public int ReloadFrom; [JsonIgnore] public bool Reloading;
    public int Horse = -1, Riding = -1, Driving = -1;

    // ties
    public int Town = -1, Home = -1, Job = -1, Gang = -1; public byte Aim; /* one more than the kind of place they mean to open */ public int Navvy = -1; /* the branch line they are laying */ public int Ticket = -1; // the depot they mean to leave the country from
    public int Spouse = -1, Mother = -1, Father = -1; public List<int> Kids = new();
    public Dictionary<int, Rel> Rels = new();
    public List<int> Knows = new();      // ids of world events they have seen or heard of
    public long Bounty; public double JailUntil = -1; public int JailAt = -1;
    public bool Deputy, Duty; public int DutyUntil = -1;       // sworn in for a while, and whether in uniform now
    public int Captor = -1;              // who has tied their hands
    public int Quarry = -1; public bool QuarryMask; public byte Badge; public float TipX, TipY; public double TipAt = -1e9; // hunts somebody for the reward: 1 for themselves, 2 for the railroad
    public double SmokeUntil; [JsonIgnore] public Gest Gesture; [JsonIgnore] public double GestureAt; [JsonIgnore] public float GestureFor;
    public float Surrender;              // minutes left with hands up

    // what they are up to
    public List<PlanStep> Plan = new();
    public string Doing = "";
    public float Lane;
    public double NextThink, NextChat;
    public int DaysJobless, DaysHungry, DaysUnpaid, MovedInDay, ReliefDay = -9;
    public int FoeId = -1; public double FoeUntil;
    public float Due;                    // child on the way: days left

    [JsonIgnore] internal Inquiry Asked; [JsonIgnore] public List<Vector2> Path; [JsonIgnore] public int PathI; [JsonIgnore] public Vector2 PathGoal; [JsonIgnore] public int PathFails; [JsonIgnore] public long LastCell; [JsonIgnore] public int Bound = -1, From = -1; // the building this person is walking into, as opposed to merely up to, and the one last come out of
    [JsonIgnore] public string Bubble; [JsonIgnore] public double BubbleUntil; [JsonIgnore] public float Stuck; [JsonIgnore] public float StepPhase; [JsonIgnore] public float Lift, LiftV, Busted; // how far above the floor they are, how fast that changes, and what the landing will cost

    [JsonIgnore] public string Name => First + " " + Last;
    [JsonIgnore] public string Full => string.IsNullOrEmpty(Nick) ? Name : $"{First} \"{Nick}\" {Last}";
    [JsonIgnore] public Vector2 Pos => new(X, Y);
    [JsonIgnore] public bool Alive => !Dead && !Gone;
    public int Age(int day) => (int)Math.Floor((day - BornDay) / (double)Cal.DaysPerYear);
    public bool Adult(int day) => Age(day) >= 16;
    public Rel With(int id) { if (!Rels.TryGetValue(id, out var r)) Rels[id] = r = new Rel(); return r; }
    public float LikeOf(int id) => Rels.TryGetValue(id, out var r) ? r.Like : 0;
    [JsonIgnore] public int Carrying { get { float w = 0; for (var i = 0; i < Goods.N; i++) if (Inv[i] > 0) w += Inv[i] * Goods.All[i].Weight; return (int)w; } }
}

public enum Species : byte { Horse, Cow, Bison, Deer, Rabbit, Wolf, Coyote, Chicken, Dog, Pig, Sheep, Count }

public sealed record SpeciesInfo(string Name, float Walk, float Run, float Health, float Eat, int Meat, int Hide, float Grown, int Litter, bool Hunter, float Size);

public static class Fauna
{
    public static readonly SpeciesInfo[] All =
    [
        new("horse", 1.6f, 8.5f, 120, 0.9f, 12, 2, 40, 1, false, 1f),
        new("steer", 0.9f, 4.0f, 130, 1.0f, 22, 2, 22, 1, false, 1f),
        new("bison", 0.9f, 5.5f, 190, 1.3f, 34, 3, 30, 1, false, 1.2f),
        new("deer", 1.3f, 7.5f, 60, 0.5f, 10, 1, 16, 1, false, 0.9f),
        new("rabbit", 0.9f, 6.0f, 12, 0.07f, 1, 0, 6, 4, false, 0.35f),
        new("wolf", 1.6f, 6.8f, 60, 0, 2, 1, 20, 3, true, 0.7f),
        new("coyote", 1.5f, 6.2f, 34, 0, 1, 1, 14, 3, true, 0.5f),
        new("chicken", 0.6f, 2.6f, 8, 0.02f, 1, 0, 5, 3, false, 0.25f),
        new("dog", 1.4f, 5.5f, 40, 0, 1, 0, 14, 0, false, 0.5f),
        new("pig", 0.9f, 4.2f, 70, 0.5f, 14, 0, 12, 4, false, 0.6f),
        new("sheep", 0.9f, 4.8f, 45, 0.45f, 9, 1, 12, 2, false, 0.6f),
    ];
    public static SpeciesInfo Of(Species s) => All[(int)s];
}

public enum Mood : byte { Graze, Roam, Flee, Hunt, Rest, Tethered, Ridden, Dead, Follow }

public sealed class Animal
{
    public int Id; public Species Kind; public float X, Y, Dir, LastX, LastY;
    public bool Female, Dead; public int BornDay, DiedDay; public float Rot, Thirst, Health, Food = 0.8f, Breed;
    public Mood Mood; public float T, TX, TY; public int Herd = -1, Target = -1, Owner = -1, OwnerBiz = -1, Rider = -1;
    public byte Coat; public int MeatLeft, HideLeft; public bool Saddled, Browse; public string Name; public int[] Slung; // guns in the scabbards and saddlebags, -1 for an empty place
    public int Pen = -1, Barn = -1, Stall, Drove = -1, Bound = -1, Rank; public float Yield; // the pen it belongs in, the barn it stands in, the drove it goes with, and how much milk, wool or eggs there is to be had
    [JsonIgnore] public List<Vector2> Way; [JsonIgnore] public int WayI, Goal; // a way it knows: 1 back to the pen, 2 to the barn, 3 to where the drove set out
    [JsonIgnore] public float StepPhase, Face, Veer, VeerT; [JsonIgnore] public bool Turning; [JsonIgnore] public sbyte Side; // turning on the spot; going round something, and on which side of it
    [JsonIgnore] public Vector2 Pos => new(X, Y);
    public float Grown(int day) => Mx.Sat((day - BornDay) / Fauna.Of(Kind).Grown * 0.7f + 0.3f);
}

public enum VehicleKind : byte { Wagon, Automobile, Coach }

public sealed class Vehicle
{
    public int Id; public VehicleKind Kind; public float X, Y, Dir, LastX, LastY, Speed; public int Driver = -1, Biz = -1, Owner = -1;
    public List<int> Hauls = new(); public int[] Cargo = new int[Goods.N]; public bool Gone; public float Fuel = 10, Junk, JunkStone; // wreckage on its way to the tip, and how much of it will not burn
    [JsonIgnore] public int CargoWeight { get { float w = 0; for (var i = 0; i < Goods.N; i++) w += Cargo[i] * Goods.All[i].Weight; return (int)w; } }
}

public enum BKind : byte
{
    House, TallHouse, Cabin, Shack, Mansion, Boarding, Saloon, Store, Hotel, Bank, Church, School, Sheriff, TownHall, Doctor, Undertaker,
    Blacksmith, Gunsmith, Livery, Station, Tailor, Leather, Bakery, Carpenter, News, Power, Foundry, Kiln, Sawmill, LumberCamp, CoalMine,
    IronMine, CopperMine, GoldMine, Quarry, ClayPit, Farm, Ranch, Mill, Distillery, Trapper, Hideout, Junk, Barber, Barn,
    Hovel, Adobe, Row, Tenement, Townhouse, Villa, Count,
}

/// <summary>For whom a shop or an inn is meant: anybody, those who count every cent, or those who do not have to.</summary>
public enum Tier : byte { Plain, Poor, Fine }

public sealed class Slot { public Trade Trade; public int Wage; public float MinSkill; public int Worker = -1; public int VacantDay; public bool Advertised; }

public sealed class Biz
{
    [JsonIgnore] public string Balk; // what keeps a farmer from taking on more, for anybody who asks
    public string Name; public int Owner = -1;      // person id, -1 for the town, -2 for a company back East
    public long Till; public long In, Out, LastIn, LastOut; // today's and yesterday's takings and costs
    public List<Slot> Slots = new(); public int Open = 8, Close = 18;
    public float[] Mult = new float[Goods.N];       // asking price relative to ordinary
    public float[] Cost = new float[Goods.N];       // what the goods last cost us, in cents
    public int[] Want = new int[Goods.N];           // how much we like to have in stock
    public int[] Reserved = new int[Goods.N];       // sold but not yet collected
    public int[] Coming = new int[Goods.N];         // bought but not yet here
    public int RecipeI; public float Progress; public int BadDays; public bool Closed; public int ClosedDay;
    public List<int> Guests = new();                // people with a room here tonight
    public int Reserve = int.MaxValue;              // what is left in the ground, for mines and pits
    public float Props = 1;                         // how sound the timbering is, 1 when it is new
    public float Fallen;                            // minutes of digging before a caved-in mine can be worked again
    public float ToolWear;
}

public sealed class Building
{
    public int Id; public BKind Kind; public int X0, Y0, W, D, Facing; // W along the street, D back from it. Facing 0 N, 1 E, 2 S, 3 W
    public int Town = -1; public float Z; public int Seed; public byte Tint; public Tier Tier;
    public int Owner = -1; public int Rent; public bool ForSale, Razed; public long Ask; public int AskDay; /* what the player wants for it; razed: there is nothing here any more, only its number */
    public float Condition = 1; public int BuiltDay = -1000; public bool Ruined;
    public int[] Stock = new int[Goods.N];
    public Biz Biz; public int Project = -1;        // construction project still under way
    public List<int> Folk = new();                  // who lives here
    public string Sign;                             // text over the door
    public Blaze Blaze; public bool Lit, Burns; public float Smoke, Fuel, Oil; [JsonIgnore] public double Seen; /* the lamps, the stove, and minutes of coal and oil left in them */ public string Story; public float Junk; // wreckage swept together at the roadside
    public Harm Harm;                               // what has been broken, null while it is whole
    public int Farm = -1, Keep = -1; public int Hook = -1, Owing, CutOff = -99; public bool Asked, Bright; /* which pole the current comes from: -2 straight from the power house, -1 none */ [JsonIgnore] public int Beasts; // the farm a barn belongs to; how many grown animals of a kind are spared the knife, -1 to leave it to the hands; and which kinds live here
    public sbyte Yard;                              // which side of a lumber camp its yard is on, 0 if it has none

    public List<FurnItem> Own; public List<Bin> Bins; // the furniture the player has put in with their own hands, null for a house laid out by others; and what lies in which cupboard
    public List<RoofFall> Falls; // where the roof of a mine is down
    [JsonIgnore] public Layout Plan; [JsonIgnore] public int MeshVersion, Inner;
    [JsonIgnore] public BSpec Spec => Specs.Of(Kind, Tier);
    [JsonIgnore] public int WX => (Facing & 1) == 0 ? W : D;
    [JsonIgnore] public int WY => (Facing & 1) == 0 ? D : W;
    [JsonIgnore] public Vector2 Center => new(X0 + WX * 0.5f, Y0 + WY * 0.5f);
    public long Tin, Missed;                        // what the household has put by at home, and what has been stolen without anybody having noticed yet
    public Strongroom Strong;                       // the back of a bank
    public long Loose;                              // money lying about for anyone to take, out of a safe or a till that came open
    [JsonIgnore] public bool Done => Project < 0 && !Ruined && Harm is not { Unfit: true };
    /// <summary>The work going on here, whether it is being raised or mended.</summary>
    [JsonIgnore] public int Site => Project >= 0 ? Project : Harm?.Mend ?? -1;

    /// <summary>Local (u along the front, v back from the front) to world.</summary>
    public Vector2 ToWorld(float u, float v) => Facing switch
    {
        0 => new(X0 + W - u, Y0 + v),
        1 => new(X0 + D - v, Y0 + W - u),
        2 => new(X0 + u, Y0 + D - v),
        _ => new(X0 + v, Y0 + u),
    };
    public Vector2 ToLocal(float x, float y) => Facing switch
    {
        0 => new(X0 + W - x, y - Y0),
        1 => new(Y0 + W - y, X0 + D - x),
        2 => new(x - X0, Y0 + D - y),
        _ => new(y - Y0, x - X0),
    };
    /// <summary>World heading of local direction (du, dv).</summary>
    public float DirOf(float du, float dv) { var a = ToWorld(0, 0); var b = ToWorld(du, dv); return MathF.Atan2(b.Y - a.Y, b.X - a.X); }
    [JsonIgnore] public float DoorU => (W / 2) + 0.5f;
    [JsonIgnore] public Vector2 DoorOut => ToWorld(DoorU, -0.8f);
    [JsonIgnore] public Vector2 DoorIn => ToWorld(DoorU, 0.8f);
    [JsonIgnore] public Vector2 Front => ToWorld(DoorU, -4.5f);
    public bool Contains(float x, float y, float pad = 0) => x >= X0 - pad && y >= Y0 - pad && x < X0 + WX + pad && y < Y0 + WY + pad;
}

public enum Crop : byte { None, Wheat, Corn, Vegetables, Cotton, Hay }

public sealed class Field
{
    public const int Cell = 2; // metres a side for one plot
    public int Id, Farm, X0, Y0, NX, NY; public Crop Crop; public float[] Growth, Health; public byte[] State; // 0 bare, 1 sown, 2 sod nobody has broken yet
    public Crop Want; public long Sale; public int SaleDay; // what the owner wants grown here, and what is asked for it when it is for sale
    public int Fence = -1, Bought = -999, Blight = -99; public float Water; // fence posts set so far (-1 when there is nothing left to build), and what the farmers carried to the rows
    [JsonIgnore] public int N => NX * NY;
    /// <summary>How many metres of fence go round it, and where each one stands. There is a gate in the middle of every side.</summary>
    [JsonIgnore] public int Round => (NX + NY) * 4 + 4;
    public (int x, int y, bool gate) Post(int i)
    {
        int w = NX * 2 + 2, h = NY * 2 + 2; bool G(int k, int n) => Math.Abs(k - n / 2) < 2; if (i < w) return (X0 - 1 + i, Y0 - 1, G(i, w)); i -= w; if (i < h - 1) return (X0 + w - 2, Y0 + i, G(i + 1, h)); i -= h - 1; if (i < w - 1) return (X0 + w - 3 - i, Y0 + h - 2, G(i + 1, w)); i -= w - 1; return (X0 - 1, Y0 + h - 3 - i, G(i + 1, h));
    }
    public Vector2 PlotPos(int i) => new(X0 + (i % NX + 0.5f) * Cell, Y0 + (i / NX + 0.5f) * Cell);
}

public sealed class Tree { public int Id; public float X, Y; public byte Kind; public float Size; public bool Dead, Stump, Burnt; public int Marked = -1; public bool InWay, Down; public float Lie, Cut; public byte Logs; public float Fire; public int FireBy = -1; } // Down: felled and still lying there, Cut: how much of it has been sawn up

public sealed class Street { public string Name; public bool AlongX; public int X0, Y0, Len, Width = 9; public int Rank; public int PavedTo; /// <summary>Metres that have been levelled. The streets of old towns have always been there.</summary>
    public int Graded = 99999; [JsonIgnore] public bool Raw => Graded < Len; public bool Paved; public string Story; }

public sealed class Town
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int For; // the player they last shut the roads for
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int DueTo; // the player who is owed what is Due
    public int Id; public string Name; public string Kind; public int County; public int CX, CY, Alert; /// <summary>City, cattle, mining, farming, timber: what the town is to its county.</summary>
    [JsonIgnore] public int Role => Kind switch { "city" => 0, "cattle" => 1, "mining" => 2, "farming" => 3, _ => 4 };
    public bool MainAlongX; public List<Street> Streets = new();
    public long Treasury; public int Mayor = -1; public string Motto, Story; public int FoundedYear; public float Zone = 110; public float Ground;
    public float Fear; public bool Telegraph, Rail, PowerOn, Police;
    public List<float> LampX = new(), LampY = new(); public List<byte> LampS = new(); /* gas, burning, broken */ public List<Pole> Poles = new(); public float Owed; public int LampOil, PulledAt, BulbsShort; public bool Pulled, Wired, Changed; public double CutAt = -1e9, OnAt = -1e9; [JsonIgnore] public bool[] Fed; [JsonIgnore] public int[] LampFrom;
    public List<Paper> Papers = new(); public float CemX, CemY; public int Graves; public int LastCrimeDay = -99;
    public float[][] PriceLog = Enumerable.Range(0, Goods.N).Select(_ => new float[48]).ToArray(); public int LogHead;
    public List<int> PopLog = new();
    public int Jobless, Pop; public long Wealth; public int LastGrowDay = -99; public double LastRelief = -1e9;
    public bool Named = true; public int Tax = 4, PaveNext = -1; public float WellX, WellY; public float TipX, TipY, TipWood, TipStone, TipFire; public int TipTried = -99; public float Temper = 0.1f, Dear = 0.3f; public long Purse = 2500; public bool Restless; public int LastCrowd = -99, CheapTill = -99; /* how angry the town is, what food takes out of a day's pay, what the person in the middle has in their pocket */ public float Fame; // cents a house a day, the street the mayor wants paved, and how well the place is known back East
    /// <summary>Who founded it: nought the player, above nought whoever led the settlers, below nought somebody long ago.</summary>
    public List<int> More; /* freight wagons bought after the first */
    public int Steward = -1, Unpaid, PaidDay; /* a mayor hired by the founder, days without the share, and the day the books were last closed */ public long Took, Ran, TookLast, RanLast, FeeLast; public List<string> Acts;
    public int[] Crate; /* the food of a new town, stacked beside the fire, for anybody who is hungry */
    public sbyte Side, Dry; /* where the works lie, 1 east 2 west 3 south 4 north; whether the country is dry */ public int Founder = -1, Born; /* the day the ground was bought */
    /// <summary>What the mayor has set aside for what, what is lent to those who start something, and whether the council may do as it thinks best.</summary>
    public List<Quarter> Quarters = new(); public bool Auto, Grants = true; public int Levy = 4, Officers = 2; /* cents in the dollar of what the shops take; men on the force */
    /// <summary>People on their way who have not stepped off a train yet, what is owed to whoever paid for it all, and what the mayor has put into the chest.</summary>
    public int Wagon = -1; public int Awaited; public long Due, Put; public float Earth, Ores, Woods; /* how good the soil is round about, how much rock and how much wood */ public string Snag; // why the last one who wanted to build could not
}

public sealed class Paper { public int Day; public string Title; public List<string> Heads = new(); public List<string> Bodies = new(); public List<int> Ev = new(); public bool Penned; }

public sealed class Node { /// <summary>A place where one road leaves another.</summary>
    public bool Fork; public int Id; public string Name; public float X, Y; public int Town = -1, Building = -1, Gang = -1; }

public sealed class Road
{
    public int Id, A, B; public string Name, Story; public List<float> PX = new(), PY = new(); public float Length; public int Trips, TripsToday; public bool Signed; public int LaidDay; /// <summary>One of the long roads between counties, which the surveyors laid out and nobody moves.</summary>
    public bool Trunk; [JsonIgnore] public Vector2 Lo, Hi; [JsonIgnore] public int Known = -1;
   
    [JsonIgnore] public int N => PX.Count;
    public Vector2 P(int i) => new(PX[i], PY[i]);
}

public enum HaulState : byte { Waiting, Taken, Carried, Done, Lost }

public sealed class Haul
{
    public int Id; public G Good; public int Qty, From, To, Carrier = -1; public long Paid, Fee; public HaulState State; public double Made; public bool Far; public bool Player; public int Tries;
}

public sealed class Project
{
    public int Id, Building, Town; public int[] Need = new int[Goods.N], Used = new int[Goods.N]; public float Labor, LaborDone, Owed; public long Budget; public int Payer = -1; // person, -1 town
    public bool Done, Player; public int Started; public string Why; [JsonIgnore] public int Bare; // stone, logs: nobody sells it, so it has to be fetched from the land
    public float From; // for a building that is coming down: how much of it stood when that began
    [JsonIgnore] public float Progress => Labor <= 0 ? 1 : Math.Min(1, LaborDone / Labor);
    /// <summary>How much of the building stands, whether it is going up or coming down.</summary>
    [JsonIgnore] public float Stand => Why == "down" ? From * (1 - Progress) : Progress;
    /// <summary>Has the work caught up with the materials?</summary>
    public bool Short(int[] stock, float ahead = 0.002f) { var m = Material(stock); return m < 0.999f && m <= Progress + ahead; }
    /// <summary>How far the materials already on site would let the work go, 0..1.</summary>
    public float Material(int[] stock)
    {
        var worst = 1f;
        for (var i = 0; i < Goods.N; i++) if (Need[i] > 0) worst = Math.Min(worst, (Used[i] + stock[i]) / (float)Need[i]);
        return Math.Min(1, worst);
    }
}

public enum Ev : byte
{
    Founding, Killing, Death, Robbery, ShopRobbery, Assault, Theft, Birth, Wedding, Arrest, Escape, Arrival, Departure, Built, Opened, Closed, Shortage, Glut,
    Storm, Drought, Frost, Wolves, TrainIn, TrainRobbed, Gang, Hired, Fight, Paved, Lamps, Blackout, Sign, Bounty, Funeral, Rich, History, Player, Landmark, Fire, Harvest, Sick, Jail, Trade, Election, Land, Blast, Broke, Unrest, Cavein, Flood, Hail, Tornado, Wire, Stage, StageRobbed,
}

public sealed class WorldEvent
{
    public int Id; public double Time; public Ev Kind; public float X, Y; public int Town = -1, Who = -1, Whom = -1, Place = -1; public string Text; public float Weight; public bool Solved; public int Witnesses; public long Amount; public bool Masked;
}

public sealed class Sign { public int Id; public float X, Y; public List<string> Lines = new(); public List<float> Dirs = new(); public int Day; public int Town = -1; }
public sealed class Landmark { public int Id; public float X, Y; public string Name, Story; public byte Kind; public float Size; public bool Written; }
public sealed class Grave { public float X, Y; public int Person; public string Epitaph; public int Town; public bool Written; }
public sealed class Drop { public int Id; public float X, Y; public G Good; public int N; public long Money; public bool Gone; public int In = -1, Level, Look; public float Up, Dir; /* how high it sticks in a wall */ public double Born = -1e9; public float Age; public int Foul; /* days it has lain there, and how much of it has rotted */ public float FX, FY, FZ; public int Whose = -1; /* where a hat flew from, when, and off whom */ }
public sealed class Gang { public int Id; public string Name; public int Leader = -1; public int Hideout; public long Loot; public string Story; public int NextJobDay; public float Heat; public byte Color; public bool Broken, Own; }
public sealed class Bullet { public float X, Y, Z, DX, DY, DZ, Left, Damage; public int By, In, Level, Head = -1, Past = -1, Through = -1; public float Odds; public bool Dead, Blade, Hit; /* a thrown knife, and whether it struck somebody */ public float Speed => Blade ? 24 : 75; }

public sealed class Train
{
    public float S = -200; public float Speed; public int State; // 0 away, 1 rolling, 2 stopped
    public double NextRun; public int StopI; public double LeaveAt; public List<int> Aboard = new(); public List<int> AboardTo = new(); public int[] Freight = new int[Goods.N]; public long Payroll; public bool Robbed; public int Run; public int Cars = 5; /* 1 towards the east, -1 towards the west; and the halts are counted in the order it comes by them */ public int Dir = 1; /* the branch it is on or bound for, whether it is backing out of one, and until when it stands at a switch */ public int Spur = -1; public bool Back; public double Hold;
}

/// <summary>Everything the player needs beyond what any other person has.</summary>
/// <summary>Something paid for and not yet made.</summary>
public sealed class Commission { public int B, Day; public G Good; public long Paid; public bool Ready; }
public sealed class PlayerState
{
    public int Kills, Robberies, Hauled, Built, Deaths; public long Bank, Loan; public int Fished, Panned; public List<string> Letters = new(); /* read, and kept */ public int BagFor = -1; public long BagPay; /* the mail bag they have been trusted with */ public int Coach = -1, CoachTo, CoachPaid = -1; public double StageAt = -1e9; /* the stagecoach they are in, and when they last held one up */ public float BestLb; public string BestFish; public int LoanDue, Sleeve; /* cards up it */ public float Deft; /* how well they cheat by now */
    public int RoomAt = -1, RoomUntil = -1, RoomBed = -1, Made; public double BathedAt = -9999; public int[] Poured = new int[2]; public Sojourn Stay; public List<string> Journal = new(); public int HaulId = -1; public int Following = -1; /* only in old books: one companion at a time */ public List<int> Crew = new(); public List<Bidding> Bids = new(); public Dictionary<int, int> AskedDay = new();
    public int WorkedMinutes; public int LastSaveDay = -1; public bool Masked, Lamp = true, Word; // Word: somebody has told you how to ask for the back room of the yard
    public long MaskBounty; public int MaskGarb; public double MaskAt = -1e9; public List<int> InOnIt = new(); // what the masked stranger is wanted for and wore, and who knows better
    public double Until = -1; // when to wake
    public float Can; public int Sticks; public bool Bucket; // what is left in the opened can and the opened box, and a bucket of water in the hand
    public int[] Knack = new int[Knacks.N]; public float[] Drill = new float[Knacks.N]; public int Spare = Knacks.Given; public Knack Learnt = HowdySim.Sim.Knack.Count; public double LearntAt = -1e9; // abilities, the practice towards the next step, and steps still to be handed out
    public List<Rag> Closet = new(); public float Fresh; /* how little you look like your poster */ public List<Commission> Orders = new(); // guns being made for you
    public float Noticed, Suspect; public double SeenAt = -1e9, SpotAt = -1e9; public float SeenX, SeenY, SpotX, SpotY; public int SeenIn = -1, SeenLevel; public bool SpotMask; // last seen by the law, and by anybody
    public int BadgeTown = -1, BadgeDay; public double FiredAt = -1e9; /* when you last shot at the law */ public Raid Raid; public List<int> Keys = new(); // the bank being robbed, and the strongrooms there is a key to
    public Dictionary<int, int> Load = new(), Fits = new(); // what each gun is loaded with, and what the gunsmith has done to it
    public int Off = -1, OffLoaded = -1, Hand; // the gun in the second holster, what is in it, and what is held: the first gun, the second, or both
}
