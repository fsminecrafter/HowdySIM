using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using Brutal.StbApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using HowdySim.Narration;
using HowdySim.Sim;

namespace HowdySim.Game;

public enum Stage { Splash, Title, Making, Play, Dead, /* on the way into the world of somebody else, or turned away from it */ Visiting }
public enum Leaf { None, Satchel, Map, Journal, Paper, Build, Trade, Bank, Cards, Books, Plans, Posters, Freight, Read, Menu, Settings, Credits, Saves, Begin, Help, Teller, Keep, Bed, Rummage, Furnish, Lodge, Since, Dial, Mirror, Land, Charter, Hall, Estate, Poker, Post, Jobs, Friends, Company, Ways }

public sealed class Settings
{
    public float Sound { get; set; } = 0.7f; public float Music { get; set; } = 0.5f; public float Scale { get; set; } = 1; public float Detail { get; set; } = 1; public bool Full { get; set; } public bool PointDrive { get; set; } public bool VSync { get; set; } = true; public bool Shadows { get; set; } = true; public bool Mirrors { get; set; } = true; public bool Rays { get; set; } public bool RayLamps { get; set; } = true; public bool RaySun { get; set; } = true; public bool RayMirror { get; set; } = true; public bool RayBounce { get; set; } = true; public bool Splash { get; set; } = true; public bool Haiku { get; set; } = true; public string Model { get; set; } = Brain.All[0].Id; public Depth Depth { get; set; } public Amount Amount { get; set; } = Amount.Medium; public Split Split { get; set; } = Split.Basic; public int Fold { get; set; } = 50; public bool KeepNamed { get; set; } = true; public int LandKm { get; set; } = 8; public bool Settle { get; set; } = true; public bool Plan { get; set; } public float Most { get; set; } = 400; public float Limit { get; set; } = 0.5f; public bool Seen { get; set; } public bool Mini { get; set; } = true; public bool MapShops { get; set; } = true; public bool MapMarks { get; set; } = true; public bool Fahrenheit { get; set; }
    /// <summary>What hosts know us by, made once; what our own join code is made with, so that it stays the same; the codes that worked, the newest first; whether guests may talk with people through Claude at our cost.</summary>
    public string PlayerKey { get; set; } public string DoorSecret { get; set; } public List<string> Visited { get; set; } = new(); public bool GuestMinds { get; set; }
    /// <summary>How friends get in: by UDP, TCP or both; at which port, 0 for the usual one; and the address of the tunnel they come through, if there is one. The server takes these too unless it is told otherwise.</summary>
    public Net.Carry DoorBy { get; set; } public int DoorPort { get; set; } public string DoorAddress { get; set; }
    public static string Dir => Environment.GetEnvironmentVariable("HOWDYSIM_HOME") is { Length: > 0 } home ? home : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HowdySim");
    /// <summary>What the second copy of the game, the third and so on are known by to hosts. Each is a player of their own.</summary>
    public List<string> MoreKeys { get; set; } = new();
    static string Paper => Path.Combine(Dir, "settings.json"); JsonObject _was; JsonObject Now() => (JsonObject)JsonSerializer.SerializeToNode(this);
    static string Read() { for (var i = 0; ; i++) try { return File.ReadAllText(Paper); } catch (IOException e) when (i < 5 && e is not (FileNotFoundException or DirectoryNotFoundException)) { Thread.Sleep(20); } }
    public static Settings Load() { Settings s; try { s = JsonSerializer.Deserialize<Settings>(Read()) ?? new(); } catch { s = new(); } s._was = s.Now(); return s; }
    /// <summary>Writes down what was changed here. Whatever another copy of the game has changed meanwhile stays as that one left it.</summary>
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir); Copies.Alternate("settings", () =>
            {
                var now = Now(); var was = _was ?? new Settings().Now(); JsonObject on; try { on = JsonNode.Parse(Read()) as JsonObject ?? now; } catch { on = null; } if (on == null) on = Now(); else foreach (var (k, v) in now) if (!on.ContainsKey(k) || !JsonNode.DeepEquals(v, was[k])) on[k] = v?.DeepClone();
                var tmp = $"{Paper}.{Environment.ProcessId}.tmp"; File.WriteAllText(tmp, on.ToJsonString()); File.Move(tmp, Paper, true); _was = now;
            });
        }
        catch { }
    }
}

/// <summary>The person at the keyboard: what their hands do, and what is printed over the picture.</summary>
public sealed partial class App
{
    public Settings Set = new(); public Stage At = Stage.Splash; public Leaf Page; int _pageId; string _read; float _stageT, _speedWas = 1, _optT, _banner; string _bannerText = "", _bannerNote = ""; Town _inTown; Vector2? _goal; string _goalName; Storyteller _pen; Sound _sound;
    Task<World> _making; volatile string _makingText = "Laying out the territory"; string _seedText; World _fresh; readonly ImInputString _line = new(320), _first = new(24), _last2 = new(24), _seed = new(12); bool _lady, _focusLine; string _who = "Cole", _family = "Harlan"; List<Option> _opts = new(); ImTextureRef _logo; GpuImage _paperImg, _logoImg; float _mapZ = 1; Vector2 _mapAt = new(World.S / 2f); string _note; float _noteT; readonly List<(string text, float left)> _toasts = new();

    // ------------------------------------------------------------------ opening and closing the book

    public void Play(int w, int h)
    {
        _ = Copies.Number; Set = Settings.Load(); Heed(); if (Set.Splash) Unfold(w, h); else { Start(w, h, false, true); if (Set.Full) Fullscreen(true); Ready(); Dress(); _sound = new Sound(); Pen(); Make(Random.Shared.Next(1, 999999), World.Least, false); At = Stage.Title; _imprint = true; } if (!Set.VSync) Dev.MarkSwapchainDirty(); Dev.VSync = Set.VSync; R.Shadows = Set.Shadows; R.Mirrors = Set.Mirrors; Shine(); if (R.Scale != Set.Detail) { R.Scale = Set.Detail; Dev.Device.WaitIdle(); R.Resize(); }
        while (!Win.ShouldClose && !_quit) Turn(Hands, Screen);
        _gated?.CloseGate(); KeepNow(); var ours = _visit == null; _ = Part(); if (ours && At == Stage.Play && W.Player.Alive) Keep(Copies.Autosave); Set.Save(); _sound?.Dispose(); _pen?.Dispose(); R.Settle(); Dev.Device.WaitIdle(); Environment.Exit(0);
    }
    /// <summary>What a report says about the game, and how the world is saved when it goes down. Names no accounts and no keys.</summary>
    void Heed()
    {
        Crash.State = () => $"Stage {At}, page {Page}, {Win?.FramebufferSize}, detail {Set?.Detail}, scale {Set?.Scale}\n{(Dev == null ? "No card yet" : $"{Dev.AdapterName}, driver {Dev.Driver}, queue {Dev.Priority}, picture {Dev.FrameNumber}, {_clock.Elapsed.TotalSeconds:0.0} s after the start")}, full screen {Set?.Full}, shadows {Set?.Shadows}, reflections {Set?.Mirrors}, raytracing {Set?.Rays}{(W == null ? ", no world" : $"\nWorld of {World.S} m, seed {W.Seed}, day {W.Day} {Cal.Clock(W.Time)}, {W.Sky.Describe()}, {W.People.Count} people, {W.Buildings.Count} buildings, last chore '{W.LastChore}'\nPlayer at {W.Player.X:0.0},{W.Player.Y:0.0}, in {W.Player.In}, level {W.Player.Level}, riding {W.Player.Riding}, driving {W.Player.Driving}, {W.Player.Pose}")}";
        Crash.Rescue = name => { if (W == null || _visit != null || At != Stage.Play || !W.Player.Alive) return null; _gated?.CloseGate(); var d = W.Pack(); World.WriteSave(Path.Combine(Settings.Dir, "saves", name + ".howdy"), d); return name; };
    }
    void Dress((byte[] paper, Stamp.Plate logo)? woven = null)
    {
        Ink.Body = Body; Ink.Bold = Bold; Ink.Italic = Italic; Ink.Head = Head; Ink.Hand = Hand; Ink.Click = () => _sound?.Click(); var (paper, logo) = woven ?? Weave(); _paperImg = Dev.CreateTexture(1024, 1024, VkFormat.R8G8B8A8UNorm, paper); Ink.Paper = _vk.AddTexture(R.Linear, _paperImg.View, VkImageLayout.ShaderReadOnlyOptimal); Ink.HasPaper = true;
        if (logo != null) { _logoImg = Dev.CreateTexture(logo.W, logo.H, VkFormat.R8G8B8A8UNorm, logo.Px); _logo = _vk.AddTexture(R.Linear, _logoImg.View, VkImageLayout.ShaderReadOnlyOptimal); }
    }
    void Fullscreen(bool on) { if (_dry) return; var m = Glfw.PrimaryMonitor; var v = m.VideoMode; if (on) Win.SetFullscreen(m, new int2(v.Width, v.Height), v.RefreshRate); else Win.SetWindowed(new int2(v.Width / 10, v.Height / 10), new int2(v.Width * 8 / 10, v.Height * 8 / 10)); Dev?.MarkSwapchainDirty(); }

    void Step(World w) { if (_pen != null) { w.Narrator = _pen; _pen.NotesDir = NotesDir(w); } Enter(w); At = Stage.Play; Page = Leaf.None; Speed = 1; Scene.Free = false; Scene.ZoomTo = 14; Scene.YawTo = Scene.Yaw = -MathF.PI / 4; _inTown = null; _goal = null; DropMaps(); _stageT = 0; Tally.Sweep(); }
    string Keep(string name) { try { _saving?.Wait(); var d = W.Pack(); var f = SaveFile(name); Directory.CreateDirectory(Path.GetDirectoryName(f)!); World.WriteSave(f, d); return null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "Could not write the save: " + e.Message; } }
    void Open(string file)
    {
        if (World.Unfit(file) is { } no) { Say("That save cannot be read: " + no, 8); return; } var before = Clear(Path.GetFileNameWithoutExtension(file), w => { Step(w); Say("Picked up where you left off."); });
        _making = Task.Run(async () => { await before; var w = World.Unpack(File.ReadAllBytes(file), s => Pass(s, Reading, 0, 1), Seen); Pass("Opening the shops", Reading, 0, 1); Rouse(w); return w; });
    }
    Task<string> _saving;
    /// <summary>The daily save. Taken when the player is busy with something other than moving, and squeezed and written on another thread.</summary>
    World.Moment _moment;
    /// <summary>The name the save in hand gets, and the one somebody asked for while another was still being written.</summary>
    string _keepAs, _asked;
    void KeepAs(string name) { if (_visit != null) { Say("Only the host can write this world down. Your things wait here for you."); return; } if (_saving != null || _moment != null) { _asked = name; return; } _keepAs = name; KeepQuietly(); }
    /// <summary>Sees a save through that is only half written down, before the world it is of goes away.</summary>
    void KeepNow() { if (_moment != null) { while (_moment.More()) { } if (_saving is { } s) s.Wait(); _saving = null; KeepQuietly(); } _saving?.Wait(); if (_asked is { } name && W != null) Keep(Copies.Named(name, SaveFile)); _asked = _keepAs = null; }
    static string SaveFile(string name) => Path.Combine(Settings.Dir, "saves", string.Concat(name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or ',' or '-')) + ".howdy");
    void KeepQuietly() { if (_saving != null || _visit != null) return; if (_moment == null) { _moment = W.Hold(); return; } var h = _moment; var file = SaveFile(_keepAs is { } asked ? Copies.Named(asked, SaveFile) : Copies.Autosave); _moment = null; _saving = Task.Run(() => { try { Directory.CreateDirectory(Path.GetDirectoryName(file)!); var parts = h.Write(); World.WriteSave(file, World.Squeeze(parts)); return null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "Could not write the save: " + e.Message; } }); }
    static FileInfo[] Saves() { var d = new DirectoryInfo(Path.Combine(Settings.Dir, "saves")); return d.Exists ? d.GetFiles("*.howdy").OrderByDescending(f => f.LastWriteTime).ToArray() : []; }
    void Say(string s, float secs = 5) { _note = s; _noteT = secs; }

    // ------------------------------------------------------------------ hands

    static bool Typing => ImGui.GetIO().WantTextInput; static bool Down(ImGuiKey k) => !Typing && ImGui.IsKeyDown(k); static bool Hit(ImGuiKey k) => !Typing && ImGui.IsKeyPressed(k, false);
    void Turnpage(Leaf l, int id = 0) { if (Page == l && l is not Leaf.Read) { Page = Leaf.None; return; } Page = l; _pageId = id; _sound?.Page(); if (l == Leaf.Map) _mapAt = W.Player.Pos; }

    /// <summary>Reads the keyboard and mouse and turns them into what the player's person does this moment.</summary>
    void Hands()
    {
        var io = ImGui.GetIO(); if (Hit(ImGuiKey.F12)) _shot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), $"HowdySim {DateTime.Now:yyyy-MM-dd HH-mm-ss}.png"); if (Hit(ImGuiKey.F11)) { Set.Full = !Set.Full; Fullscreen(Set.Full); }
        if (At != Stage.Play || W == null || W.Away || _hushed != null) return; var me = W.Player; var c = W.Ctl; c.MX = c.MY = 0; c.Throttle = c.Steer = 0; c.Point = Set.PointDrive; c.Run = c.Crouch = c.Surrender = c.Aim = c.Fire = c.FireOff = c.Reload = false; c.Head = -1; if (ImGui.IsKeyPressed(ImGuiKey.Escape, false)) { if (_cue) _cue = false; else if (_lay != null) { _lay = null; Scene.Laying = null; } else if (Scene.Placing != null) Scene.Placing = null; else if (_fitMode != 0) StopFitting(true); else if (_swap >= 0) _swap = -1; else if (W.Conv != null) W.By.EndTalk(); else if (Page == Leaf.Poker) QuitTable(); else if (Page != Leaf.None) Page = Page is Leaf.Settings or Leaf.Credits or Leaf.Saves or Leaf.Help or Leaf.Keep or Leaf.Teller ? Leaf.Menu : Leaf.None; else Page = Leaf.Menu; } if (!me.Alive) return;
        if (!io.WantCaptureMouse && io.MouseWheel != 0 && Scene.Placing == null && _wheel <= 0) Scene.ZoomTo = Math.Clamp(Scene.ZoomTo * MathF.Pow(0.87f, io.MouseWheel), 6, 62); if (Hit(ImGuiKey.Z)) Scene.YawTo -= MathF.PI / 4; if (Hit(ImGuiKey.C)) Scene.YawTo += MathF.PI / 4;
        if (Hit(ImGuiKey.Space)) { if (Speed > 0) { _speedWas = Speed; Speed = 0; } else Speed = _speedWas; } if (Hit(ImGuiKey.Period)) Speed = Speed <= 0 ? 1 : Math.Min(8, Speed * 2); if (Hit(ImGuiKey.Comma)) Speed = Math.Max(1, Speed / 2);
        if (Hit(ImGuiKey.I)) Turnpage(Leaf.Satchel); if (Hit(ImGuiKey.M)) Turnpage(Leaf.Map); if (Hit(ImGuiKey.J)) Turnpage(Leaf.Journal); if (Hit(ImGuiKey.B)) Turnpage(Leaf.Build); if (Hit(ImGuiKey.N)) ReadPaper(); if (Hit(ImGuiKey.F1)) Turnpage(Leaf.Help);
        if (W.InBed) { if (Hit(ImGuiKey.W) || Hit(ImGuiKey.S) || Hit(ImGuiKey.A) || Hit(ImGuiKey.D) || W.Dozing && Hit(ImGuiKey.E)) { if (W.Dozing) W.By.Rouse($"{Cal.Clock(W.Time)}. You get up early."); else W.By.GetUp(); } return; } if (me.JailUntil > W.Time) return;
        if (Page is Leaf.Dial or Leaf.Mirror) { c.AimDir = me.Dir; return; }
        float f = (Down(ImGuiKey.W) || Down(ImGuiKey.UpArrow) ? 1 : 0) - (Down(ImGuiKey.S) || Down(ImGuiKey.DownArrow) ? 1 : 0), s = (Down(ImGuiKey.D) || Down(ImGuiKey.RightArrow) ? 1 : 0) - (Down(ImGuiKey.A) || Down(ImGuiKey.LeftArrow) ? 1 : 0); float cy = MathF.Cos(Scene.Yaw), sy = MathF.Sin(Scene.Yaw); c.MX = cy * f - sy * s; c.MY = sy * f + cy * s; c.Throttle = f; c.Steer = s; if ((f != 0 || s != 0) && Page is not (Leaf.None or Leaf.Map or Leaf.Menu)) Page = Leaf.None; c.Run = io.KeyShift; c.Crouch = io.KeyCtrl; c.Surrender = Down(ImGuiKey.H);
        if (Scene.Placing == null && _fitMode == 0 && Beckoning()) { c.AimDir = me.Dir; if (_cue) c.MX = c.MY = c.Throttle = c.Steer = 0; return; } if (_lay != null) { Surveying(); return; } if (Scene.Placing != null) { Placing(); return; } if (_fitMode != 0) { FittingHands(me); return; } if (Wheel(me)) { c.AimDir = me.Dir; return; } var free = !io.WantCaptureMouse && Page == Leaf.None && W.Conv == null && _swap < 0; var both = W.Both; c.Aim = free && !both && ImGui.IsMouseDown(ImGuiMouseButton.Right); { var q = Scene.View.Pick(io.MousePos.X, io.MousePos.Y, W.StandHeight(me.X, me.Y, me.In, me.Level) + 1.2f); c.AimAt = new(q.X, q.Y); c.AimZ = 0; if (Goods.IsGun(me.Weapon) && !AtHead(me, c, new(io.MousePos.X, io.MousePos.Y))) Higher(me, c, io.MousePos.X, io.MousePos.Y, q); c.AimDir = MathF.Atan2(c.AimAt.Y - me.Y, c.AimAt.X - me.X); } var lb = free && ImGui.IsMouseDown(ImGuiMouseButton.Left); c.Fire = both ? free && ImGui.IsMouseDown(ImGuiMouseButton.Right) : lb; c.FireOff = both && lb; c.Reload = Hit(ImGuiKey.R); if (Hit(ImGuiKey.X) && Goods.IsGun(me.Weapon)) Swap(me.Weapon);
        if (Hit(ImGuiKey.Q) && Has(me, _before)) Pick(me, _before); if (Hit(ImGuiKey.G)) Try(W.By.Take(Item.Mask));
        if (W.Conv != null || _swap >= 0 || Typing) return; for (var i = 0; i < Math.Min(_opts.Count, 9); i++) if (i == 0 && Hit(ImGuiKey.E) || ImGui.IsKeyPressed(ImGuiKey._1 + i, false) && Page == Leaf.None) { Do(_opts[i]); break; }
    }

    /// <summary>With the pointer over somebody's head, that is what the gun is laid on.</summary>
    bool AtHead(Person me, Controls c, Vector2 m)
    {
        var v = Scene.View; var perM = v.H / (2 * v.HalfH); var near = MathF.Max(9 * Ink.S, 0.19f * perM); foreach (var (id, s) in Scene.Bodies)
        {
            if (id == me.Id || W.P(id) is not { Alive: true } p || (p.In != me.In || p.In >= 0 && p.Level != me.Level) && !(me.In < 0 && p.In >= 0 && p.Level == 1 && W.B(p.In).ToLocal(p.X, p.Y).Y < 0) || Scene.HeadOf(p) is not { } top) continue; var at = top - new Vector3(0, 0, 0.32f); var dd = Vector2.Distance(v.Project(at), m); if (dd >= near) continue; near = dd; c.Head = id; c.AimAt = new(at.X, at.Y); c.AimZ = at.Z;
        }
        return c.Head >= 0;
    }
    /// <summary>Loads the next kind of round there is some of.</summary>
    void Swap(G gun) { var q = W.NextLoad(gun, 1); if (q == W.Feed(W.Player, gun)) { var t = Armoury.Gun(gun).Takes; Say($"You have nothing else that fits. It also takes {Goods.Name(Array.Find(t, x => x != q)).ToLowerInvariant()}.", 3); return; } Try(W.By.LoadWith(gun, q), () => { _sound?.Click(); Say($"Loading {Goods.Name(q).ToLowerInvariant()}.", 2); }, 3); }

    /// <summary>A gun can be pointed at an upper window, a roof, or somebody standing higher or lower, if that is what lies under the pointer.</summary>
    void Higher(Person me, Controls c, float mx, float my, Vector3 flat)
    {
        var v = Scene.View; var z0 = W.StandHeight(me.X, me.Y, me.In, me.Level); foreach (var (id, s) in Scene.Bodies) { if (id == me.Id || W.P(id) is not { Alive: true } p || MathF.Abs(s.Z - z0) < 0.8f) continue; var at = new Vector3(s.X, s.Y, s.Z + 1.1f); if (Vector2.Distance(v.Project(at), new(mx, my)) < 24 * Ink.S) { c.AimAt = new(at.X, at.Y); c.AimZ = at.Z; return; } }
        if (me.In >= 0 && !(me.Level == 1 && W.B(me.In).ToLocal(me.X, me.Y).Y < 0)) return; var back = -v.Fwd; var best = 0f; foreach (var b in W.BuildingsNear(flat.X, flat.Y, 16))
        {
            if (b.Ruined || b.Project >= 0 || !Scene.Opaque(b.Id)) continue; var p = b.ToLocal(flat.X, flat.Y); var q = b.ToLocal(flat.X + back.X, flat.Y + back.Y) - p; void Wall(float gap, float speed, bool alongU) { if (MathF.Abs(speed) < 1e-4f) return; var t = gap / speed; if (t <= best || t > 40) return; var a = alongU ? p.X + q.X * t : p.Y + q.Y * t; var z = flat.Z + back.Z * t; if (a < 0 || a > (alongU ? b.W : b.D) || z < b.Z + 0.3f || z > b.Z + Shell.Top(b)) return; best = t; }
            if (q.Y < 0) Wall(-p.Y, q.Y, true); else Wall(b.D - p.Y, q.Y, true); if (q.X < 0) Wall(-p.X, q.X, false); else Wall(b.W - p.X, q.X, false);
        }
        if (best > 0) { var h = flat + back * best; c.AimAt = new(h.X, h.Y); c.AimZ = h.Z; }
    }

    public void Do(Option o)
    {
        switch (o.Act)
        {
            case Act.Talk: if (Barter(o.Id)) return; Try(W.By.BeginTalk(W.P(o.Id)), () => { Page = Leaf.None; _line.Clear(); _focusLine = false; }); return; case Act.Trade: _back = false; Turnpage(Leaf.Trade, o.Id); return; case Act.Back: Try(W.By.AskBack(W.B(o.Id)), () => { _back = true; Turnpage(Leaf.Trade, o.Id); }); return; case Act.Lodge: _innTab = 0; _roomPick = -1; Turnpage(Leaf.Lodge, o.Id); return; case Act.Bank: Turnpage(Leaf.Bank, o.Id); return; case Act.Cards: Try(W.By.SitDown(o.Id, 25), () => Turnpage(Leaf.Cards, o.Id)); return; case Act.Books: Turnpage(Leaf.Books, o.Id); return; case Act.Plans: Turnpage(Leaf.Plans, o.Id); return; case Act.Posters: Turnpage(Leaf.Posters, o.Id); return; case Act.Freight: Turnpage(Leaf.Freight, o.Id); return; case Act.Post: _postTab = 0; Turnpage(Leaf.Post, o.Id); return; case Act.Jobs: _slipT = 0; Turnpage(Leaf.Jobs, o.Id); return;
            case Act.Land: _landTab = 0; Turnpage(Leaf.Land, o.Id); return; case Act.Charter: OpenCharter(o.Id == 0); return; case Act.Hall: OpenHall(W.T(o.Id)); return; case Act.Dial: Turnpage(Leaf.Dial, o.Id); return; case Act.Mirror: case Act.Barber: LookInGlass(o.Id); return; case Act.Sleep: Try(W.By.SitOnBed()); return; case Act.Furnish: Turnpage(Leaf.Furnish, o.Id); return;
        }
        W.By.Perform(o).Then(text => { if (text == null) return; if (o.Act is Act.Read or Act.Grave) { _read = text; Turnpage(Leaf.Read, (int)o.Act); } else Say(text); }); _optT = 0;
    }
    void ReadPaper() { var t = W.TownAt(W.Player.X, W.Player.Y) ?? W.NearestTown(W.Player.X, W.Player.Y, out _); if (Page == Leaf.Paper) { Page = Leaf.None; return; } if (W.Player.Inv[(int)G.Newspaper] <= 0) { Say("You have no newspaper. The newspaper office sells them, and some stores."); return; } if (t.Papers.Count == 0) { Say($"Nothing has been printed in {t.Name} yet."); return; } W.By.ReadPaper(t); Turnpage(Leaf.Paper, t.Id * 1000 + t.Papers.Count - 1); }

    void Placing()
    {
        var io = ImGui.GetIO(); var b = Scene.Placing; if (Hit(ImGuiKey.R) || io.MouseWheel != 0 && !io.WantCaptureMouse) b.Facing = (b.Facing + (io.MouseWheel < 0 ? 3 : 1)) & 3; var q = Scene.View.Pick(io.MousePos.X, io.MousePos.Y, W.HeightAt(Math.Clamp(b.Center.X, 1, World.S - 2), Math.Clamp(b.Center.Y, 1, World.S - 2))); b.X0 = (int)(q.X - b.WX / 2f); b.Y0 = (int)(q.Y - b.WY / 2f); _placeNo = W.StakeCheck(b.Kind, b.X0, b.Y0, b.Facing, b.Tier) ?? (W.Player.Money < W.LandPrice(b.X0, b.Y0, b.Kind, b.Tier) ? "You cannot pay for the ground." : Vector2.Distance(b.Center, W.Player.Pos) >= 90 ? "Too far off. Walk over there first." : null); Scene.PlacingOk = _placeNo == null;
        if (io.WantCaptureMouse || !ImGui.IsMouseClicked(ImGuiMouseButton.Left)) return; if (Vector2.Distance(b.Center, W.Player.Pos) >= 90) { Say("Too far off. Walk over there first."); return; } var had = W.Projects.Count; Try(W.By.Stake(b.Kind, b.X0, b.Y0, b.Facing, b.Tier), () => { Scene.Placing = null; When(() => W.Projects.FindLast(q => q.Id >= had && q.Payer == W.You), q => Turnpage(Leaf.Plans, q.Id)); });
    }

    // ------------------------------------------------------------------ every frame

    void Screen()
    {
        var io = ImGui.GetIO(); Ink.Frame(io.DisplaySize.X, io.DisplaySize.Y, Dt, Set.Scale); _stageT += Dt; _noteT -= Dt; if (_making is { IsCompleted: true } m) { _making = null; if (m.IsFaulted) { Console.Error.WriteLine(m.Exception); Say("That did not work out: " + m.Exception!.GetBaseException().Message, 20); var back = At == Stage.Making; At = Stage.Title; if (back) Home(); } else if (At == Stage.Making) { _patience = null; _filled = 1; _then(m.Result); _then = null; _outline = null; Take(ref _loadSheet); _veil = 1.25f; } else { _fresh = m.Result; Enter(_fresh); Scene.Free = true; Scene.FreeAt = new(_fresh.Towns[0].CX, _fresh.Towns[0].CY); Scene.Focus = new(Scene.FreeAt, 2); Speed = 2; Scene.Zoom = Scene.ZoomTo = 34; } }
        _pen?.Pump(_visit == null ? W : null); switch (At) { case Stage.Splash: if (_bill == null) Splash(); break; case Stage.Title: Title(); break; case Stage.Making: Waiting(); break; case Stage.Play: InPlay(); break; case Stage.Dead: Buried(); break; case Stage.Visiting: VisitPage(); break; } Together(); if (_bill != null) Engrave(); Unveil(); Notes(io); Ink.Tips(); _sound?.Frame(this, Dt); Scene?.Heard.Clear(); if (W != null && At is Stage.Splash) Speed = 1;
    }

    void Splash()
    {
        var d = ImGui.GetForegroundDrawList(); var z = ImGui.GetIO().DisplaySize; var a = Mx.Smooth(0, 0.6f, _stageT) * (1 - Mx.Smooth(2.6f, 3.2f, _stageT)); d.AddRectFilled(Ink.F(0, 0), z, Ink.C(0x0B0806, 1 - Mx.Smooth(3.0f, 3.5f, _stageT))); if (_logoImg != null) { var w = Math.Min(z.X * 0.42f, 760 * Ink.S); var h = w * _logoImg.Height / _logoImg.Width; d.AddImage(_logo, Ink.F((z.X - w) / 2, (z.Y - h) / 2), Ink.F((z.X + w) / 2, (z.Y + h) / 2), Ink.F(0, 0), Ink.F(1, 1), Ink.C(0xFFFFFF, a)); } if (_stageT > 3.5f) { At = Stage.Title; _stageT = 0; }
    }

    void Title()
    {
        var io = ImGui.GetIO().DisplaySize; if (W != null) { var t = W.Towns[0]; var k = Ink.T * 0.035f; Scene.Free = true; Scene.FreeAt = new(t.CX + MathF.Cos(k) * 46, t.CY + MathF.Sin(k) * 30); Scene.ZoomTo = 30; } if (Page == Leaf.Begin) { Beginning(); return; } if (Page == Leaf.Settings) { SettingsPage(); return; } if (Page == Leaf.Teller) { TellerPage(); return; } if (Page == Leaf.Saves) { SavesPage(false); return; } if (Page == Leaf.Credits) { CreditsPage(); return; } if (Page == Leaf.Friends) { FriendsPage(); return; } if (Page == Leaf.Ways) { WaysPage(); return; }
        _openNext = false; if (_toFriends) { _toFriends = false; Page = Leaf.Friends; return; } Ink.Open("title", 560, 830, null, 0.09f - 0.85f * MathF.Pow(1 - _slid, 3), 0.5f, 46); Ink.Gap(6); Ink.Centre("THE TERRITORY IN THE YEAR", Ink.Bold, 16, Ink.Faded, 2); Ink.Gap(2); Ink.Centre($"{Cal.First}", Ink.Head, 34, Ink.Red, 10); Ink.Gap(4); Ink.Centre("HOWDYSIM", Ink.Head, 78, Ink.Black, 3); Ink.Ornament(); Ink.Centre("in which everything is made by somebody,", Ink.Italic, 20, Ink.Faded); Ink.Centre("and nobody is made for you", Ink.Italic, 20, Ink.Faded); Ink.Gap(24);
        if (Ink.Button("Step off the train", -1, true, true, size: 22)) { Page = Leaf.Begin; Lands(); _seed.SetValue((_seedText ?? "").AsSpan()); } Ink.Gap(3); var s = Saves(); if (Ink.Button("Pick up where you left off", -1, s.Length > 0, size: 20)) Open(s[0].FullName); Ink.Gap(3); if (Ink.Button("Open another book", -1, s.Length > 0, size: 20)) Page = Leaf.Saves; Ink.Gap(3); if (Ink.Button("Play with friends", -1, size: 20)) Page = Leaf.Friends; Ink.Gap(3); var tells = _pen?.State == Narration.Pen.Ready; if (Ink.Button(tells ? "The storyteller" : "Sign in to Claude", -1, size: 20)) Tell(); Ink.Gap(3); if (Ink.Button("Settings", -1, size: 20)) Page = Leaf.Settings; Ink.Gap(3); if (Ink.Button("Credits", -1, size: 20)) Page = Leaf.Credits; Ink.Gap(3); if (Ink.Button("Leave", -1, size: 20)) _quit = true; Ink.Gap(12); Ink.Centre(_pen?.Describe() ?? "", Ink.Italic, 15.5f, tells ? Ink.Green : Ink.Faded); Ink.Close();
        if (_imprint) Imprint(); if (W == null && _bill == null) { var d = ImGui.GetForegroundDrawList(); var q = _makingText + new string('.', 1 + (int)(Ink.T * 2) % 3); Ink.Over(d, q, Ink.Italic, 22, io.X * 0.55f, io.Y * 0.5f, Ink.Sheet); }
    }

    // ------------------------------------------------------------------ in the saddle

    void InPlay()
    {
        if (_openNext) { _openNext = false; Unlock(); } Attend(); if (_plates >= 0) { Proofs(); return; } if (W.Away || _hushed != null) { if (_hushed == null) BeginWaiting(); Waiting2(); return; } var me = W.Player; if (!me.Alive) { At = Stage.Dead; _stageT = 0; Page = Leaf.None; W.By.EndTalk(); Speed = 0.35f; _first.Clear(); _last2.Clear(); return; }
        if (W.Rummaging != null && Page != Leaf.Rummage) { if (!_rummaged) { Page = Leaf.Rummage; _sound?.Click(); } else W.By.CloseUp(); } _rummaged = W.Rummaging != null; var asleep = W.Dozing; var jailed = me.JailUntil > W.Time; if (W.InBed && !asleep) { if (Speed > 1) Speed = 1; _fellAsleep = W.Time; } if (W.OnEdge && !_onEdge) { _onEdge = true; Page = Leaf.Bed; } else if (_onEdge && Page != Leaf.Bed) { if (W.OnEdge) W.By.GetUp().Then(_ => _onEdge = false); else _onEdge = false; } if (asleep || jailed) { if (jailed) Speed = 420; else if (_dark > 0.7f) Speed = Math.Clamp((float)(W.Me.Until - W.Time) * 2.5f, 12, 130); } else if (Speed >= 9) Speed = 1;
        if (_glassOpen && Page != Leaf.Mirror) CloseGlass(); _optT -= Dt; if (_optT <= 0) { _opts = W.Options(); _optT = 0.12f; } Scene.Hover = _opts.Count > 0 && _opts[0].Act is Act.Talk or Act.Loot ? _opts[0].Id : -1; var town = W.TownAt(me.X, me.Y); if (town != _inTown) { _inTown = town; if (town != null) { _banner = 5; _bannerText = town.Name; _bannerNote = W.IsCapital(town) ? $"The capital of the territory, founded {town.FoundedYear}, pop. {town.Pop}" : town.Founder >= 0 ? $"{W.Title(town)}, founded {town.FoundedYear}, pop. {town.Pop}" : string.IsNullOrEmpty(town.Motto) ? $"{World.KindOf(town)}, founded {town.FoundedYear}, pop. {town.Pop}" : $"\"{town.Motto}\", pop. {town.Pop}"; } } Goal(); if (W.Courier == null && W.Day != W.Me.LastSaveDay && W.Hour > 5 && (asleep || jailed || Page != Leaf.None || W.Conv != null || Speed == 0 || W.Hour > 20)) { if (_acc < 0.03f || Speed != 1) { var first = W.Me.LastSaveDay < 0; W.Me.LastSaveDay = W.Day; if (!first) KeepQuietly(); } } if (_saving is { IsCompleted: true } sv) { _saving = null; if (sv.Result is { } se) Say(se, 8); else if (_keepAs != null) Say("Written down."); _keepAs = null; if (_asked is { } next) { _asked = null; KeepAs(next); } }
        MindTable(); if (_glassOpen) Scene.Hover = -1; else Bubbles(); Eyelids(asleep); Hud(asleep, jailed); if (!asleep && !jailed) { Eyes(me); Riding(); if (!_cue) Sights(me); WheelPage(me); OrdersPage(); } else _cue = false; if (W.Conv != null) TalkPage(); SwapPage(); switch (Page) { case Leaf.Dial: DialPage(); break; case Leaf.Mirror: MirrorPage(); break; case Leaf.Land: LandPage(); break; case Leaf.Charter: CharterPage(); break; case Leaf.Hall: HallPage(); break; case Leaf.Estate: EstatePage(); break; case Leaf.Satchel: SatchelPage(); break; case Leaf.Map: MapPage(); break; case Leaf.Journal: JournalPage(); break; case Leaf.Paper: PaperPage(); break; case Leaf.Build: BuildPage(); break; case Leaf.Trade: TradePage(); break; case Leaf.Lodge: LodgePage(); break; case Leaf.Since: SincePage(); break; case Leaf.Bed: BedPage(); break; case Leaf.Rummage: RummagePage(); break; case Leaf.Furnish: FurnishPage(); break; case Leaf.Bank: BankPage(); break; case Leaf.Cards: CardsPage(); break; case Leaf.Poker: PokerPage(); break; case Leaf.Books: BooksPage(); break; case Leaf.Plans: PlansPage(); break; case Leaf.Posters: PostersPage(); break; case Leaf.Freight: FreightPage(); break; case Leaf.Post: PostPage(); break; case Leaf.Jobs: JobsPage(); break; case Leaf.Company: CompanyPage(); break; case Leaf.Ways: WaysPage(); break; case Leaf.Read: ReadPage(); break; case Leaf.Menu: MenuPage(); break; case Leaf.Settings: SettingsPage(); break; case Leaf.Teller: TellerPage(); break; case Leaf.Keep: KeepPage(); break; case Leaf.Credits: CreditsPage(); break; case Leaf.Saves: SavesPage(true); break; case Leaf.Help: HelpPage(); break; }
    }
    void Goal() { FavorGoal(); if (W.HaulBy(W.Me.HaulId) is { } h) { var b = W.B(h.State == HaulState.Carried ? h.To : h.From); _goal = b.Front; _goalName = (h.State == HaulState.Carried ? "Deliver to " : "Load at ") + W.NameOf(b); } else if (_goalName != null && (_goalName.StartsWith("Deliver to ") || _goalName.StartsWith("Load at "))) { _goal = null; _goalName = null; } if (_goal is { } g && _goalName != null && Vector2.Distance(g, W.Player.Pos) < 7 && W.Me.HaulId < 0) { _goal = null; _goalName = null; } }

    void Bubbles()
    {
        var d = ImGui.GetBackgroundDrawList(); var me = W.Player; var v = Scene.View; foreach (var p in W.PeopleNear(v.Focus.X, v.Focus.Y, Math.Min(70, v.HalfH * 2.6f)))
        {
            if (p.Bubble == null || p.BubbleUntil < W.Time || !p.Alive || p.In != me.In || p.In >= 0 && p.Level != me.Level || Scene.HeadOf(p) is not { } h) continue; if (W.Conv != null && (p.IsPlayer || p.Id == W.Conv.With)) continue; var q = v.Project(h); var size = 17.5f; var z = Ink.Size(Ink.Hand, size, p.Bubble, 230 * Ink.S); var s = Ink.S; float x = q.X - z.X / 2 - 10 * s, y = q.Y - z.Y - 26 * s, x1 = x + z.X + 20 * s, y1 = y + z.Y + 9 * s; var a = (float)Math.Clamp((p.BubbleUntil - W.Time) * 1.5, 0, 0.95); d.AddRectFilled(Ink.F(x + 2 * s, y + 3 * s), Ink.F(x1 + 2 * s, y1 + 3 * s), Ink.C(0x120A05, 0.35f * a), 7 * s); d.AddTriangleFilled(Ink.F(q.X - 7 * s, y1 - 1), Ink.F(q.X + 7 * s, y1 - 1), Ink.F(q.X - 2 * s, y1 + 11 * s), Ink.C(Ink.Sheet, a)); d.AddRectFilled(Ink.F(x, y), Ink.F(x1, y1), Ink.C(Ink.Sheet, a), 7 * s); d.AddRect(Ink.F(x, y), Ink.F(x1, y1), Ink.C(Ink.Black, 0.6f * a), 7 * s, default, 1.2f * s); d.AddText(Ink.Hand, size * s, Ink.F(x + 10 * s, y + 3 * s), Ink.C(Ink.Black, a), p.Bubble, 230 * s);
        }
        if (me.In < 0 && me.Alive && W.Conv == null && Page == Leaf.None)
        {
            Building near = null; var best = 2.6f; foreach (var b in W.Buildings) if (b.Biz != null && b.Done && !b.Ruined && World.Fronted(b.Kind) && b.Kind != BKind.Station) { var g = Vector2.Distance(b.DoorOut, me.Pos); if (g < best) { best = g; near = b; } }
            if (near != null) { /* the card in the door, read from close by */ var at = near.ToWorld(near.DoorU, -0.1f); var q = v.Project(new(at.X, at.Y, near.Z + 2.75f)); var a = Mx.Sat((2.6f - best) * 1.6f); var z = Ink.Size(Ink.Bold, 17, near.Biz.Name); var says = W.Notice(near); var z2 = Ink.Size(Ink.Italic, 16, says); Ink.Over(d, near.Biz.Name, Ink.Bold, 17, q.X - z.X / 2, q.Y - 40 * Ink.S, Ink.Sheet, a); Ink.Over(d, says, Ink.Italic, 16, q.X - z2.X / 2, q.Y - 20 * Ink.S, Ink.Sheet, a); }
        }
        if (Scene.Hover >= 0 && W.P(Scene.Hover) is { Alive: true } t && W.Conv == null && Scene.HeadOf(t) is { } th && (t.Bubble == null || t.BubbleUntil < W.Time)) { var q = v.Project(th); var n = t.With(W.You).Met > 1 || t.Nick != null ? t.Full : W.Describe(t); var z = Ink.Size(Ink.Bold, 16, n); Ink.Over(d, n, Ink.Bold, 16, q.X - z.X / 2, q.Y - 26 * Ink.S, Ink.Sheet); }
    }

    void Notes(ImGuiIOPtr io)
    {
        var d = ImGui.GetForegroundDrawList(); if (_noteT > 0 && Page == Leaf.Help) _noteT += Dt; else if (_noteT > 0 && _note != null) { var a = Math.Min(1, _noteT * 2); var z = Ink.Size(Ink.Italic, 21, _note, 900 * Ink.S); var y = io.DisplaySize.Y * (Page == Leaf.None ? 0.17f : 0.02f); Ink.Sheet_(d, (io.DisplaySize.X - z.X) / 2 - 22 * Ink.S, y, z.X + 44 * Ink.S, z.Y + 20 * Ink.S, a, false); d.AddText(Ink.Italic, 21 * Ink.S, Ink.F((io.DisplaySize.X - z.X) / 2, y + 9 * Ink.S), Ink.C(Ink.Black, a), _note, 900 * Ink.S); }
        d = ImGui.GetBackgroundDrawList(); if (_banner > 0 && At == Stage.Play && !_glassOpen) { _banner -= Dt; var a = Mx.Sat(_banner) * Mx.Sat((5 - _banner) * 1.4f); var z = Ink.Size(Ink.Head, 62, _bannerText); var y = io.DisplaySize.Y * 0.27f; Ink.Over(d, _bannerText, Ink.Head, 62, (io.DisplaySize.X - z.X) / 2, y, Ink.Sheet, a); var z2 = Ink.Size(Ink.Italic, 23, _bannerNote); Ink.Over(d, _bannerNote, Ink.Italic, 23, (io.DisplaySize.X - z2.X) / 2, y + z.Y + 4 * Ink.S, Ink.Sheet, a); }
    }

    // ------------------------------------------------------------------ what is always on the screen

    float _pant, _sere; void Hud(bool asleep, bool jailed)
    {
        var d = ImGui.GetBackgroundDrawList(); var s = Ink.S; var me = W.Player; var io = ImGui.GetIO().DisplaySize; void T(string x, ImFontPtr f, float size, float px, float py, uint c, float a = 1) => d.AddText(f, size * s, Ink.F(px, py), Ink.C(c, a), x);
        // where and when
        float x = 22 * s, y = 20 * s, w = 318 * s, h = 112 * s; Ink.Sheet_(d, x, y, w, h); var place = W.TrainStop >= 0 ? "On the train" : W.Me.Coach >= 0 ? "On the stagecoach" : me.In >= 0 ? W.NameOf(W.B(me.In)) : W.PlaceName(me.X, me.Y); place = char.ToUpperInvariant(place[0]) + place[1..]; var pz = Ink.Size(Ink.Bold, 20, place).X; T(place, Ink.Bold, 20 * Math.Min(1, (w - 40 * s) / pz), x + 20 * s, y + 18 * s, Ink.Black); T($"{Cal.Weekday(W.Day)}, {Cal.Date(W.Day)}", Ink.Body, 17, x + 20 * s, y + 45 * s, Ink.Black); if (!W.Aboard && W.TownAt(me.X, me.Y) is { } here && W.IsCapital(here)) { var cz = Ink.Size(Ink.Bold, 14, "CAPITAL").X; Star(d, x + w - 30 * s, y + 55 * s, 8 * s); T("CAPITAL", Ink.Bold, 14, x + w - cz - 45 * s, y + 47.5f * s, Ink.Red); } T($"{Cal.Clock(W.Time)}   {Scene.Weather(W, W.SkyAt(W.Player.X, W.Player.Y))}, {Degrees(W.TempAt(W.Player.Pos))}", Ink.Italic, 17, x + 20 * s, y + 68 * s, Ink.Faded); if (Speed is 0 or > 1 and < 30) { var q = Speed == 0 ? "PAUSED" : $"x{Speed:0}"; T(q, Ink.Bold, 15, x + w - Ink.Size(Ink.Bold, 15, q).X - 20 * s, y + 71 * s, Ink.Red); }
        // how you are
        h = 206 * s; y = io.Y - h - 22 * s; _pant = Mx.Lerp(_pant, W.Breath < 0.995f && !_glassOpen ? 1 : 0, Mx.Sat(Dt * 5)); if (_pant > 0.02f) { var by = y - 42 * s * _pant; Ink.Sheet_(d, x, by, w, 52 * s); Ink.Gauge(d, W.Blown ? "Winded" : "Breath", W.Breath, W.Blown ? Ink.Red : 0x4E7F86, x + 20 * s, by + 13 * s, 200, 74, _pant); } _sere = Mx.Lerp(_sere, me.Dry > 0.3f ? 1 : 0, Mx.Sat(Dt * 4)); if (_sere > 0.02f) { var ty = y - 42 * s * (_pant + _sere); Ink.Sheet_(d, x, ty, w, 52 * s); Ink.Gauge(d, me.Dry > 0.75f ? "Parched" : "Water", 1 - me.Dry, me.Dry > 0.75f ? Ink.Red : 0x3F6E96, x + 20 * s, ty + 13 * s, 200, 74, _sere); } Ink.Sheet_(d, x, y, w, h); var gy = y + 19 * s; void Bar(string n, float v, uint c) { Ink.Gauge(d, n, v, c, x + 20 * s, gy, 200, 74); gy += 18.5f * s; } Bar("Health", me.Health / W.Hale(me), me.Bleed > 0 ? Ink.Red : Ink.Green); Bar("Food", me.Food, Ink.Brass); Bar("Rest", me.Rest, Ink.Blue); Bar("Warmth", me.Warm, 0xB0562A); Bar("Spirits", (me.Fun + me.Company) / 2, 0x6A4A6E); gy += 4 * s; d.AddLine(Ink.F(x + 20 * s, gy), Ink.F(x + w - 20 * s, gy), Ink.C(Ink.Black, 0.5f), 1); gy += 6 * s;
        T(Goods.Money(me.Money), Ink.Head, 25, x + 20 * s, gy, Ink.Black);   gy += 31 * s; var state = new List<string>(); if (me.Bleed > 0) state.Add("bleeding"); if (me.Sick > 0.2f) state.Add("feverish"); if (me.Drunk > 0.3f) state.Add(me.Drunk > 0.7f ? "very drunk" : "drunk"); if (W.Me.Masked) state.Add("masked");  if (me.Deputy) state.Add($"{W.RankOf(me)} in {W.T(W.Me.BadgeTown)?.Name}"); if (me.Carrying > 40) state.Add("heavy laden"); if (W.Company() is { Count: > 0 } cos) state.Add(cos.Count == 1 ? $"with {cos[0].First}" : $"with {cos.Count} riders"); if (state.Count > 0) T(string.Join(", ", state), Ink.Italic, 16, x + 20 * s, gy, Ink.Red);
        // trouble
        var rx = io.X - (_glassOpen ? 640 : 22) * s; var ry = 20 * s; if (_glassOpen) { } else if (Set.Mini && !asleep && !jailed) ry = Mini(d, me, rx, ry, s); else Watch(me); if (!asleep && !jailed) ry = RaidNote(d, rx, ry, s); var wide = 282 * s; if (!asleep && !jailed && !_glassOpen) Trouble(d, me, io.X / 2 + wide / 2, _goal != null && me.In < 0 ? 72 * s : 20 * s, s);
        foreach (var t in W.Toasts) _toasts.Add((t, 7)); W.Toasts.Clear(); if (_toasts.Count > 6) _toasts.RemoveRange(0, _toasts.Count - 6); for (var i = _toasts.Count - 1; i >= 0; i--) { var (x1, l1) = _toasts[i]; if (l1 <= 0) _toasts.RemoveAt(i); else _toasts[i] = (x1, l1 - Dt); } foreach (var t in _toasts) { var said = Ink.Lines(t.text, Ink.Body, 17, 330 * s).ToList(); var z = Ink.F(said.Max(q => Ink.Size(Ink.Body, 17, q).X), said.Sum(q => Ink.Size(Ink.Body, 17, q).Y)); Ink.Sheet_(d, rx - z.X - 28 * s, ry, z.X + 28 * s, z.Y + 15 * s, Math.Min(1, t.left), false); d.AddRectFilled(Ink.F(rx - z.X - 28 * s, ry), Ink.F(rx - z.X - 24 * s, ry + z.Y + 15 * s), Ink.C(Ink.Red, Math.Min(1, t.left))); var ty = ry + 7 * s; foreach (var q in said) { d.AddText(Ink.Body, 17 * s, Ink.F(rx - z.X - 14 * s, ty), Ink.C(Ink.Black, Math.Min(1, t.left)), q); ty += Ink.Size(Ink.Body, 17, q).Y; } ry += z.Y + 23 * s; }
        // the way there
        if (_goal is { } g && me.In < 0 && !_glassOpen) { var to = g - me.Pos; var dist = to.Length(); var v = Scene.View; var dir = new Vector2(Vector3.Dot(new(to, 0), v.Right), -Vector3.Dot(new(to, 0), v.Up)); if (dir.LengthSquared() > 1e-3f) dir = Vector2.Normalize(dir); var c = Ink.F(io.X / 2, 58 * s); var n = $"{_goalName ?? "Your mark"}, {(int)(dist * 1.09f)} yards"; var z = Ink.Size(Ink.Bold, 18, n); Ink.Sheet_(d, c.X - z.X / 2 - 46 * s, 22 * s, z.X + 66 * s, 38 * s, 1, false); T(n, Ink.Bold, 18, c.X - z.X / 2 + 8 * s, 31 * s, Ink.Black); var o = Ink.F(c.X - z.X / 2 - 22 * s, 41 * s); Vector2 P(float f, float r) => new(dir.X * f - dir.Y * r, dir.Y * f + dir.X * r); var a = P(13, 0) * s; var b = P(-9, 8) * s; var e = P(-9, -8) * s; d.AddTriangleFilled(Ink.F(o.X + a.X, o.Y + a.Y), Ink.F(o.X + b.X, o.Y + b.Y), Ink.F(o.X + e.X, o.Y + e.Y), Ink.C(Ink.Red)); }
        if (asleep || _glassOpen) return; if (jailed) { var q = $"In the cells until {Cal.Date(Cal.Day(me.JailUntil))}"; var z = Ink.Size(Ink.Head, 34, q); var hope = CellNews(me); var high = io.Y * (hope == null ? 0.42f : 0.27f); /* in company the names of the others stand in the middle */ d.AddRectFilled(Ink.F(0, 0), io, Ink.C(0x050308, 0.55f)); Ink.Over(d, q, Ink.Head, 34, (io.X - z.X) / 2, high, Ink.Sheet); if (hope != null) { var z2 = Ink.Size(Ink.Italic, 19, hope); Ink.Over(d, hope, Ink.Italic, 19, (io.X - z2.X) / 2, high + z.Y + 10 * s, Ink.Sheet); } return; }
        // what can be done here
        if (Scene.Placing is { } pl) { var q = _placeNo != null ? $"{pl.Spec.Name}. {_placeNo}" : $"{pl.Spec.Name}. {(W.LandPrice(pl.X0, pl.Y0, pl.Kind, pl.Tier) is > 0 and var lp ? $"The ground costs {Goods.Money(lp)}. " : "")}Click to stake it out, R to turn it, Esc to leave it."; var z = Ink.Size(Ink.Bold, 19, q); Ink.Sheet_(d, (io.X - z.X) / 2 - 22 * s, io.Y - 84 * s, z.X + 44 * s, 44 * s, 1, false); T(q, Ink.Bold, 19, (io.X - z.X) / 2, io.Y - 73 * s, Scene.PlacingOk ? Ink.Black : Ink.Red); return; }
        if ((LayHint() ?? FitHint()) is { } fh && W.Busy == null) { var z = Ink.Size(Ink.Bold, 18, fh.text); Ink.Sheet_(d, (io.X - z.X) / 2 - 22 * s, io.Y - 84 * s, z.X + 44 * s, 44 * s, 1, false); T(fh.text, Ink.Bold, 18, (io.X - z.X) / 2, io.Y - 73 * s, fh.ok ? Ink.Black : Ink.Red); return; }
        if (W.Busy == Act.Angle) { AnglingSheet(d, io.X, io.Y, s); return; }
        if (W.Busy is { } busy) { var q = char.ToUpperInvariant(W.BusyText[0]) + W.BusyText[1..] + "..."; var z = Ink.Size(Ink.Bold, 18, q); var bx = io.X / 2 - 130 * s; var by = io.Y - 96 * s; Ink.Sheet_(d, bx, by, 260 * s, 54 * s, 1, false); T(q, Ink.Bold, 18, io.X / 2 - z.X / 2, by + 7 * s, Ink.Black); var k = W.BusyNeed > 1e6f ? Ink.T * 0.25f % 1 : W.BusyT / W.BusyNeed; if (W.Busy == Act.Build && (uint)W.BusyId < W.Projects.Count) k = W.Projects[W.BusyId].Progress; d.AddRectFilled(Ink.F(bx + 16 * s, by + 36 * s), Ink.F(bx + 16 * s + 228 * s * Mx.Sat(k), by + 42 * s), Ink.C(Ink.Red)); d.AddRect(Ink.F(bx + 16 * s, by + 36 * s), Ink.F(bx + 244 * s, by + 42 * s), Ink.C(Ink.Black, 0.7f), 0, default, 1); return; }
        if (_opts.Count > 0 && W.Conv == null && _swap < 0 && Page == Leaf.None) { var n = Math.Min(_opts.Count, 7); var mw = 0f; for (var i = 0; i < n; i++) mw = Math.Max(mw, Ink.Size(i == 0 ? Ink.Bold : Ink.Body, 18.5f, _opts[i].Label).X); var ph = n * 27 * s + 18 * s; var bx = io.X / 2 - mw / 2 - 32 * s; var by = io.Y - ph - 26 * s; Ink.Sheet_(d, bx, by, mw + 66 * s, ph, 0.97f, false); for (var i = 0; i < n; i++) { var ly = by + 10 * s + i * 27 * s; d.AddRectFilled(Ink.F(bx + 14 * s, ly + 1 * s), Ink.F(bx + 36 * s, ly + 23 * s), Ink.C(i == 0 ? Ink.Red : Ink.Black), 3 * s); var key = i == 0 ? "E" : (i + 1).ToString(); var kz = Ink.Size(Ink.Bold, 16, key); T(key, Ink.Bold, 16, bx + 25 * s - kz.X / 2, ly + 3 * s, Ink.Sheet); T(_opts[i].Label, i == 0 ? Ink.Bold : Ink.Body, 18.5f, bx + 46 * s, ly + 1 * s, Ink.Black); } }
        else if (_opts.Count == 0 && W.Time < 1440 && Page == Leaf.None && W.Conv == null) { var q = "F1  the keys"; Ink.Over(d, q, Ink.Italic, 17, io.X - Ink.Size(Ink.Italic, 17, q).X - 24 * s, io.Y - 146 * s, Ink.Sheet, 0.8f); }
    }

    string Degrees(float c) => Set.Fahrenheit ? $"{World.FahrenheitOf(c)}\u00b0F" : $"{MathF.Round(c):0}\u00b0C";

    void Buried()
    {
        var old = W.Player; var z = ImGui.GetIO().DisplaySize; R.Grey = Mx.Sat(_stageT * 0.5f); if (_stageT < 2.2f) return; Ink.Open("dead", 640, 620, null, 0.5f, 0.46f, 50, false); Ink.Gap(8); Ink.Centre("HERE LIES", Ink.Bold, 17, Ink.Faded, 4); Ink.Centre(old.Name.ToUpperInvariant(), Ink.Head, 38, Ink.Black, 2); Ink.Centre($"{Cal.Year(old.BornDay)} - {Cal.Year(W.Day)}", Ink.Head, 24, Ink.Red); Ink.Ornament(); Ink.Centre($"who {old.Cause ?? "died"}", Ink.Italic, 21); Ink.Gap(6); var m = W.Me; Ink.Centre(string.Join("  \u00b7  ", new[] { m.Kills > 0 ? $"{m.Kills} killed" : null, m.Robberies > 0 ? $"{m.Robberies} robberies" : null, m.Hauled > 0 ? $"{m.Hauled} loads hauled" : null, m.Built > 0 ? $"{m.Built} raised" : null }.Where(t => t != null).DefaultIfEmpty("left little behind")), Ink.Body, 18, Ink.Faded); Ink.Gap(12); Ink.Rule(); Ink.Centre("The territory goes on. Another train is due, and somebody is always on it.", Ink.Italic, 18, Ink.Faded); Ink.Gap(10); Ink.Label("Who steps down?"); Ink.Field("first", _first, 250, _lady ? "Cora" : "Cole"); Ink.Beside(16); Ink.Field("last", _last2, -1, "Harlan"); Ink.Gap(6); var man = !_lady; if (Ink.Tick("A man", ref man)) _lady = !man; Ink.Beside(40); Ink.Tick("A woman", ref _lady); Ink.Gap(14); var go = Ink.Button("Step off the train", -1, true, true, size: 21); Ink.Gap(3); var leave = Ink.Button("Close the book", -1, size: 18); Ink.Close();
        if (go) { var f = _first.ToString().Trim(); var l = _last2.ToString().Trim(); W.By.NewLife(f == "" ? _lady ? "Cora" : "Cole" : f, l == "" ? "Harlan" : l, _lady).Then(_ => { R.Grey = 0; At = Stage.Play; Speed = 1; _goal = null; Page = Leaf.None; Scene.Free = false; MakeYourself(false); }); } if (leave) { R.Grey = 0; if (W.Courier == null) W.Player.Plan.Clear(); Home(); }
    }
}
