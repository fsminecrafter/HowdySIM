using System.Numerics;
using System.Text.Json.Serialization;

namespace HowdySim.Sim;

// Written by docs/multiplayer/audit (seat): what belongs to one player lives in Seat, and the world shows that of whoever it is serving.
public sealed partial class Seat
{
    [JsonIgnore] public float OffWait;
    [JsonIgnore] public float OffFor;
    [JsonIgnore] public int OffFrom;
    [JsonIgnore] public bool OffLoading;
    [JsonIgnore] internal bool _fresh;
    [JsonIgnore] internal bool _wasOff;
    [JsonIgnore] internal bool _threw;
    [JsonIgnore] internal World.Berth _bed;
    /// <summary>What ended the last sleep, for whoever wants to print it.</summary>
    [JsonIgnore] public string Woken;
    /// <summary>The wire being paid out behind the player, and how far the planting has got, from 0 to 1.</summary>
    [JsonIgnore] public Wire Paying;
    [JsonIgnore] public float Planting;
    [JsonIgnore] internal bool _planted;
    [JsonIgnore] internal readonly Dictionary<int, double> _tattled = new();
    [JsonIgnore] internal float _peeping;
    [JsonIgnore] internal double _shooed;
    public Dictionary<int, Tale> Tales = new();
    [JsonIgnore] internal (int who, string what, string place, float minutes)? _errand;
    [JsonIgnore] internal FurnItem _making;
    [JsonIgnore] internal Craft _craft;
    [JsonIgnore] internal bool _ready;
    [JsonIgnore] internal (byte style, byte colour, byte beard) _shear;
    /// <summary>Money comes out of the vault by the armful, not all at once.</summary>
    [JsonIgnore] internal int _shelf;
    [JsonIgnore] public bool Spilling;
    [JsonIgnore] internal double _seenPour = -99;
    [JsonIgnore] internal double _struck1 = -99;
    [JsonIgnore] public float BusyX;
    [JsonIgnore] public float BusyY;
    /// <summary>Wind left for running, 1 when rested.</summary>
    [JsonIgnore] public float Breath = 1;
    /// <summary>Run out, and not yet ready to run again.</summary>
    [JsonIgnore] public bool Blown;
    [JsonIgnore] internal float _still;
    [JsonIgnore] internal double _marked = -1e9;
    [JsonIgnore] internal int _fired;
    [JsonIgnore] internal float _well = -1;
    [JsonIgnore] internal float _wary;
    [JsonIgnore] internal readonly Dictionary<int, (int day, float xp)> _spokenWith = new();
    [JsonIgnore] internal double _told = -100;
    [JsonIgnore] internal double _stare = -100;
    [JsonIgnore] internal int _watch;
    [JsonIgnore] internal double _found = -1e9;
    public int LastHunter = -4;
    [JsonIgnore] public Item? Using;
    [JsonIgnore] public float UsingT;
    [JsonIgnore] public float UsingFor;
    /// <summary>What the law is doing about the player at this moment: 0 nothing, 1 somebody is looking hard, 2 searching, 3 chasing.</summary>
    [JsonIgnore] public int Heat;
    [JsonIgnore] public int NoticedBy = -1;
    [JsonIgnore] public World.Opened? Rummaging;
    [JsonIgnore] internal double _caught = -1e9;
    /// <summary>What the player has just done along with their words, for the narrator who answers them.</summary>
    [JsonIgnore] public string Deeded;
    /// <summary>Set by the front end when it calls <see cref="MovePlayer"/> itself. Otherwise the ordinary tick does it.</summary>
    [JsonIgnore] public bool Live;
    /// <summary>Metres a second over the ground.</summary>
    [JsonIgnore] public Vector2 Vel;
    /// <summary>Speed of the horse or vehicle along its own nose, negative when backing; and how far the front wheels are turned.</summary>
    [JsonIgnore] public float Pace;
    [JsonIgnore] public float Wheel;
    /// <summary>How unsteady the aim is, from 0 to 1, and how long the tool in hand has gone unused, in real seconds.</summary>
    [JsonIgnore] public float Bloom;
    [JsonIgnore] public float Idle;
    [JsonIgnore] internal bool _wasFire;
    [JsonIgnore] internal bool _letGo = true;
    [JsonIgnore] internal readonly Dictionary<int, double> _struck = new();
    [JsonIgnore] internal World.Over _climb;
    [JsonIgnore] internal double _dryT;
    /// <summary>Where the game is looking, if that is not where the player is.</summary>
    [JsonIgnore] public Vector2? Watched;
    [JsonIgnore] public Cards Table;
    public int TrainStop = -1;
    public int TrainBy;
    [JsonIgnore] public Controls Ctl = new();
    [JsonIgnore] public Act? Busy;
    [JsonIgnore] public int BusyId;
    [JsonIgnore] public float BusyT;
    [JsonIgnore] public float BusyNeed;
    [JsonIgnore] public string BusyText;
    [JsonIgnore] internal Vector2 _crumb;
    [JsonIgnore] internal readonly HashSet<int> _forced = new();
    [JsonIgnore] public Sojourn LastStay;
    public int[] Chamber = Enumerable.Repeat(-1, Goods.N).ToArray();
    [JsonIgnore] public int HitCount;
    [JsonIgnore] public bool HitKilled;
    [JsonIgnore] public bool HitHead;
    /// <summary>Which hand fired last, 1 for the left.</summary>
    [JsonIgnore] public int LastHand;
    [JsonIgnore] internal double _rowdy = -100;
    [JsonIgnore] public Talk Conv;
    [JsonIgnore] internal int _token;
    [JsonIgnore] public int Pouring;
    public PlayerState Me = new();
    [JsonIgnore] public List<string> Toasts = new();
}

public sealed partial class World
{
    [JsonIgnore] public ref float OffWait => ref _s.OffWait;
    [JsonIgnore] public ref float OffFor => ref _s.OffFor;
    [JsonIgnore] public ref int OffFrom => ref _s.OffFrom;
    [JsonIgnore] public ref bool OffLoading => ref _s.OffLoading;
    ref bool _fresh => ref _s._fresh;
    ref bool _wasOff => ref _s._wasOff;
    ref bool _threw => ref _s._threw;
    ref Berth _bed => ref _s._bed;
    [JsonIgnore] public ref string Woken => ref _s.Woken;
    [JsonIgnore] public ref Wire Paying => ref _s.Paying;
    [JsonIgnore] public ref float Planting => ref _s.Planting;
    ref bool _planted => ref _s._planted;
    Dictionary<int, double> _tattled => _s._tattled;
    ref float _peeping => ref _s._peeping;
    ref double _shooed => ref _s._shooed;
    [JsonIgnore] public ref Dictionary<int, Tale> Tales => ref _s.Tales;
    ref (int who, string what, string place, float minutes)? _errand => ref _s._errand;
    ref FurnItem _making => ref _s._making;
    ref Craft _craft => ref _s._craft;
    ref bool _ready => ref _s._ready;
    ref (byte style, byte colour, byte beard) _shear => ref _s._shear;
    ref int _shelf => ref _s._shelf;
    [JsonIgnore] public ref bool Spilling => ref _s.Spilling;
    ref double _seenPour => ref _s._seenPour;
    ref double _struck1 => ref _s._struck1;
    [JsonIgnore] public ref float BusyX => ref _s.BusyX;
    [JsonIgnore] public ref float BusyY => ref _s.BusyY;
    [JsonIgnore] public ref float Breath => ref _s.Breath;
    [JsonIgnore] public ref bool Blown => ref _s.Blown;
    ref float _still => ref _s._still;
    ref double _marked => ref _s._marked;
    ref int _fired => ref _s._fired;
    ref float _well => ref _s._well;
    ref float _wary => ref _s._wary;
    Dictionary<int, (int day, float xp)> _spokenWith => _s._spokenWith;
    ref double _told => ref _s._told;
    ref double _stare => ref _s._stare;
    ref int _watch => ref _s._watch;
    ref double _found => ref _s._found;
    [JsonIgnore] public ref int LastHunter => ref _s.LastHunter;
    [JsonIgnore] public ref Item? Using => ref _s.Using;
    [JsonIgnore] public ref float UsingT => ref _s.UsingT;
    [JsonIgnore] public ref float UsingFor => ref _s.UsingFor;
    [JsonIgnore] public ref int Heat => ref _s.Heat;
    [JsonIgnore] public ref int NoticedBy => ref _s.NoticedBy;
    [JsonIgnore] public ref Opened? Rummaging => ref _s.Rummaging;
    ref double _caught => ref _s._caught;
    [JsonIgnore] public ref string Deeded => ref _s.Deeded;
    [JsonIgnore] public ref bool Live => ref _s.Live;
    [JsonIgnore] public ref Vector2 Vel => ref _s.Vel;
    [JsonIgnore] public ref float Pace => ref _s.Pace;
    [JsonIgnore] public ref float Wheel => ref _s.Wheel;
    [JsonIgnore] public ref float Bloom => ref _s.Bloom;
    [JsonIgnore] public ref float Idle => ref _s.Idle;
    ref bool _wasFire => ref _s._wasFire;
    ref bool _letGo => ref _s._letGo;
    Dictionary<int, double> _struck => _s._struck;
    ref Over _climb => ref _s._climb;
    ref double _dryT => ref _s._dryT;
    [JsonIgnore] public ref Vector2? Watched => ref _s.Watched;
    [JsonIgnore] public ref Cards Table => ref _s.Table;
    [JsonIgnore] public ref int TrainStop => ref _s.TrainStop;
    [JsonIgnore] public ref int TrainBy => ref _s.TrainBy;
    [JsonIgnore] public ref Controls Ctl => ref _s.Ctl;
    [JsonIgnore] public ref Act? Busy => ref _s.Busy;
    [JsonIgnore] public ref int BusyId => ref _s.BusyId;
    [JsonIgnore] public ref float BusyT => ref _s.BusyT;
    [JsonIgnore] public ref float BusyNeed => ref _s.BusyNeed;
    [JsonIgnore] public ref string BusyText => ref _s.BusyText;
    ref Vector2 _crumb => ref _s._crumb;
    HashSet<int> _forced => _s._forced;
    [JsonIgnore] public ref Sojourn LastStay => ref _s.LastStay;
    [JsonIgnore] public ref int[] Chamber => ref _s.Chamber;
    [JsonIgnore] public ref int HitCount => ref _s.HitCount;
    [JsonIgnore] public ref bool HitKilled => ref _s.HitKilled;
    [JsonIgnore] public ref bool HitHead => ref _s.HitHead;
    [JsonIgnore] public ref int LastHand => ref _s.LastHand;
    ref double _rowdy => ref _s._rowdy;
    [JsonIgnore] public ref Talk Conv => ref _s.Conv;
    ref int _token => ref _s._token;
    [JsonIgnore] public ref int Pouring => ref _s.Pouring;
    [JsonIgnore] public ref PlayerState Me => ref _s.Me;
    [JsonIgnore] public ref List<string> Toasts => ref _s.Toasts;
}
