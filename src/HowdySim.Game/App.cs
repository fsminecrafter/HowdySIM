using System.Numerics;
using Brutal;
using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Backends;
using Brutal.Numerics;
using Brutal.StbApi;
using Brutal.VulkanApi;
using HowdySim.Party;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>The window, the clock and the loop. Owns the world and hands it to the scene, the interface and the sound.</summary>
public sealed partial class App
{
    public Gpu Dev; public Renderer R; public Models M; public Glyphs T; public Scene Scene; public World W; public GlfwWindow Win;
    GlfwBackend _glfw; VulkanBackend _vk; public ImFontPtr Body, Bold, Italic, Head, Hand;
    public float Speed = 1, Dt, Fps = 60; float _acc; readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew(); double _last;
    string _shot; bool _quit; public bool Headless;
    /// <summary>Milliseconds spent on the last frame: simulation, scene, interface, drawing, waiting.</summary>
    public readonly double[] Ms = new double[7]; public int Ticks; void Lap(int i, ref long t) { var n = System.Diagnostics.Stopwatch.GetTimestamp(); Ms[i] = (n - t) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; t = n; }

    static ImFontPtr Font(float size, params string[] names)
    {
        var fonts = ImGui.GetIO().Fonts; var dir = Environment.GetFolderPath(Environment.SpecialFolder.Fonts); foreach (var n in names) { var p = Path.Combine(dir, n); if (File.Exists(p)) return fonts.AddFontFromFileTTF(p, size); } return fonts.AddFontDefault();
    }

    public void Start(int width, int height, bool validation, bool visible)
    {
        Raise(width, height, visible, visible); if (visible) Blank.Lay(Win, 0x120D0A, false); Dev = new Gpu(Win, validation) { VSync = visible }; Win.OnFramebufferSize += (_, _) => Dev.MarkSwapchainDirty();
        Type(); R = new Renderer(Dev); _glfw = new GlfwBackend(Win, GlfwBackend.ClientApi.Vulkan); M = new Models(R);
    }
    /// <summary>The window. It can be made without being shown yet.</summary>
    void Raise(int width, int height, bool visible, bool shown)
    {
        if (!Glfw.Init()) throw new InvalidOperationException("The window system would not start."); _ = Vulkan.GetInstanceProcAddr; Glfw.WindowHint(GlfwWindowHint.ClientApi, Glfw.Constants.GLFW_NO_API); if (!shown) Glfw.WindowHint(GlfwWindowHint.Visible, 0); Headless = !visible;
        Win = Glfw.CreateWindow(new GlfwWindow.CreateInfo { Title = Copies.Number == 1 ? "HowdySim" : $"HowdySim ({Copies.Number})", Size = new int2(width, height) });
    }
    /// <summary>The pages' own workshop and its typefaces.</summary>
    void Type()
    {
        ImGui.CreateContext(); ImGui.GetIO().BackendFlags |= ImGuiBackendFlags.RendererHasTextures; ImGui.GetIO().IniFilename = null; Body = Font(19, "constan.ttf", "georgia.ttf", "times.ttf"); Bold = Font(19, "constanb.ttf", "georgiab.ttf", "timesbd.ttf"); Italic = Font(19, "constani.ttf", "georgiai.ttf", "timesi.ttf"); Head = Font(34, "georgiab.ttf", "palab.ttf", "timesbd.ttf"); Hand = Font(21, "segoepr.ttf", "constani.ttf", "timesi.ttf"); Ink.Key = Font(30, "consolab.ttf", "courbd.ttf", "constanb.ttf");
    }
    /// <summary>What draws the pages. Any pass of the same kind as the one given will do for them later.</summary>
    void Pens(VkRenderPass pass) => _vk = new VulkanBackend(new VulkanBackend.CreateInfo { Device = Dev.Device, GraphicsQueue = Dev.Queue, RenderPass = pass, MinImageCount = 2, ImageCount = Math.Max(2, Dev.SwapCount), SampleCount = VkSampleCountFlags._1Bit, DescriptorPoolSize = 64 });

    /// <summary>The renderer needs the interface's render pass and the interface needs fonts, so this happens in a fixed order.</summary>
    void Ready()
    {
        Thread.CurrentThread.Priority = ThreadPriority.Highest; /* it sleeps most of the time, but when a picture is due it must not queue behind a renderer that keeps every core busy, or behind the game's own helpers */ _glfw.NewFrame(); ImGui.NewFrame(); T = new Glyphs(Head, 64); ImGui.EndFrame(); R.Init(T.Px, Glyphs.W, Glyphs.H);
        Pens(R.UiPass); Scene = new Scene(R, M, T); Dev.Soft = true;
    }

    public void Enter(World w) { if (_party != null && _party.W != w) CloseDoors(); W = w; Scene.Load(w); _acc = 0; }

    readonly double[] _past = new double[24]; int _pastN; double _owed; public float Beats = 1 / 30f;
    /// <summary>
    /// Time since the last picture. The display shows pictures at an even beat but the machine hands them over unevenly, now
    /// and then three at once after a long wait, so the raw figure jumps about, and everything that moves by it would twitch.
    /// This follows the average length of a frame and quietly works off the difference, so that a minute stays a minute.
    /// </summary>
    float Beat()
    {
        var now = _clock.Elapsed.TotalSeconds; var raw = now - _last; _last = now; Fps = Mx.Lerp(Fps, (float)(1 / Math.Max(raw, 1e-4)), 0.05f); if (Headless && (_party != null || _visit != null)) { /* others play too, so a minute has to be a minute here as well */ while (_clock.Elapsed.TotalSeconds - _last + raw < 1 / 60.0) Thread.Sleep(1); var late = _clock.Elapsed.TotalSeconds; raw += late - _last; _last = late; return MathF.Min((float)raw, 0.25f); } return Headless ? Beats : Even(raw);
    }
    public float Even(double raw)
    {
        if (raw > 0.25) { _pastN = 0; _owed = 0; return 0.25f; }
        _past[_pastN++ % _past.Length] = raw; var n = Math.Min(_pastN, _past.Length); var mean = 0.0; for (var i = 0; i < n; i++) mean += _past[i]; mean /= n; _owed += raw - mean; var pay = Math.Clamp(_owed * (Math.Abs(_owed) < mean * 2 ? 0.10 : 0.22), -mean * 0.6, mean); _owed -= pay; return (float)(mean + pay);
    }

    World _gated;
    /// <summary>One turn of the loop: wait for the display, then input, simulation, scene, interface and picture, so that what is shown is as fresh as it can be.</summary>
    void Turn(Action hands, Action ui)
    {
        var t = System.Diagnostics.Stopwatch.GetTimestamp(); var open = Dev.BeginFrame(out var cmd, out var image); if (Dev.SwapWidth > 0 && (R.Final.Width != Dev.SwapWidth || R.Final.Height != Dev.SwapHeight)) R.Resize(); if (open) R.Suit(); if (!open && !Headless) Thread.Sleep(8); _gated?.CloseGate(); Lap(4, ref t);
        Glfw.PollEvents(); Dt = Beat(); _glfw.NewFrame(); _vk.NewFrame(); ImGui.NewFrame(); ImString.SharedStorage.Reset(); hands?.Invoke(); World built = null; // a world that came in while the pages were drawn has nothing laid ready for the picture yet
        if (_visit != null) { t = System.Diagnostics.Stopwatch.GetTimestamp(); if (W != null) Scene.Collect(); var alpha = Abroad(); Ticks = 0; Lap(0, ref t); if (W != null) { Scene.Build(Dt, alpha, _visit is { State: VisitState.Playing, Quiet: < 1 } ? 1 : 0); built = W; } Lap(1, ref t); }
        else if (W != null)
        {
            t = System.Diagnostics.Stopwatch.GetTimestamp(); Scene.Collect(); W.Live = true; Doors(); if (W.AllAway && _wait > 0.6f) { W.PassTime(38); _acc = 0; _party?.AfterTick(); } var pace = Tempo(); _acc += Dt * pace; var n = 0; var full = false; if (_moment == null && (Speed > 100 || _party is { Company: true }) && !W.AllAway && W.AllLocked) { W.PassTime(22); _party?.AfterTick(); full = true; } /* days in a cell, alone or all together */ W.Scouting = !W.AllAway && _hushed == null && Speed <= 4; if (_moment != null) { if (!_moment.More()) KeepQuietly(); } else while (_acc >= World.Dt && n < 60 && !full) { W.Tick(); _party?.AfterTick(); _acc -= World.Dt; n++; full = System.Diagnostics.Stopwatch.GetElapsedTime(t).TotalMilliseconds > 22; /* while time flies, in jail or in bed, the picture should still move */ } W.Paced = true; W.Watched = Scene.Free ? Scene.FreeAt : null; if (n == 0 && _moment == null && W.Waiting is > 0 and var idle) W.Between(pace <= 0 ? idle / 6 + 1 : (int)(idle / MathF.Max(1, (World.Dt - _acc) / MathF.Max(1e-5f, Dt * pace))) + 1); W.Scouting = false; Ticks = n; if (n >= 60 || full) _acc = 0; W.MovePlayer(MathF.Min(Dt * pace, 2), Dt); _party?.BeforePicture();
            Lap(0, ref t); Scene.Build(Dt, _acc / World.Dt, _cue && pace <= 0 ? 0 : Speed); built = W; Lap(1, ref t);
        }
        ui?.Invoke(); ImGui.Render(); Lap(2, ref t); if (_gated != (_visit == null ? W : null)) { _gated?.EndScouts(); _gated = _visit == null ? W : null; } _gated?.OpenGate(); if (!open) return; Letters(); if (_bill is { Pull: true }) _bill.TakeProof(cmd, R.Final, Hang); // from here until the next turn the world stands still, and the ways people asked for are looked up
        void Ui(CommandBuffer c) { var u = System.Diagnostics.Stopwatch.GetTimestamp(); _bill?.Under(c, R.Final.Width, R.Final.Height); _vk.RenderDrawData(ImGui.GetDrawData(), c); Lap(5, ref u); } if (W != null && built == W) Scene.Paint(cmd, Ui); else R.DrawPlain(cmd, new Vector3(0.07f, 0.05f, 0.04f), Ui); var e = System.Diagnostics.Stopwatch.GetTimestamp(); Dev.EndFrame(image, R.Final); Lap(6, ref e); Lap(3, ref t);
        if (_grab != null) { _grab(Dev.ReadBack(R.Final)); _grab = null; }
        if (_shot != null) { var px = Dev.ReadBack(R.Final); for (var i = 3; i < px.Length; i += 4) px[i] = 255; Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_shot))!); Stb.WritePng(_shot, R.Final.Width, R.Final.Height, 4, px); _shot = null; }
    }
}
