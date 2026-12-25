using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.GlfwApi;
using Brutal.GlfwApi.Win32;
using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Backends;
using Brutal.Numerics;
using Brutal.ShaderCApi;
using Brutal.StbApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>
/// The sheet the game opens with: a wood engraving of the evening train, printed while the rest is still being loaded. How far
/// the train has come is how far the loading has come. Sky, country and lettering are cut by one small shader, line by line,
/// so they are sharp at any size; the bridge, the train, the rider and the town are drawn over it with the pen the pages use.
/// </summary>
sealed unsafe class Handbill
{
    const uint Sheet = Ink.Sheet, Black = Ink.Black, Red = 0x9E301E, Warm = 0xF4E8CB, Lamp = 0xF0BC54, Wall = 0x4B3728;
    public const string Dry = "Passengers travel at their own risk. So does everybody else.";
    readonly Gpu _g; readonly VkPipelineLayout _layout; readonly VkPipeline _press; public readonly VkRenderPass Pass; public GpuImage Target; VkFramebuffer _fb;

    // where everything stands, in pixels, for the size the window has now
    float W, H, S, M, U, _x0, _y0, _x1, _y1, _hz, _sunX, _sunY, _sunR, _bankL, _bankR, _deck, _floor, _rider, _ridge, _stop;
    /// <summary>Seconds since the first impression; how far the loading is, how far the train is, both 0 to 1.</summary>
    public float T, Done, At; float _go, _roll; readonly List<Puff1> _smoke = new(); float _emit; int _puffs;
    /// <summary>How much of it is there: the proof that melts away at the end, and the lettering with the small print.</summary>
    public float Alpha = 1, Words = 1; public string Doing = "";
    struct Puff1 { public float X, Y, VX, VY, Age, Seed; }

    // ------------------------------------------------------------------ the press

    [StructLayout(LayoutKind.Sequential)] struct Plate { public Vector4 A, B, C, D, E, F; }

    /// <summary>Turns the two shaders into code for the card. It needs no device, so it can be done while the driver is still starting.</summary>
    public static (byte[] vs, byte[] fs) Cut()
    {
        var c = ShaderC.CreateCompiler(); var o = ShaderC.CreateCompilerOptions(); byte[] One(string n, string s, ShaderKind k) { var nm = System.Text.Encoding.UTF8.GetBytes(n + "\0"); using var r = c.Compile(System.Text.Encoding.UTF8.GetBytes(s), k, nm.AsSpan(0, nm.Length - 1), "main"u8, o); return new ReadOnlySpan<byte>(r.GetBytes(), (int)r.GetLength()).ToArray(); }
        try { return (One("splash.vert", Vs, ShaderKind.VertexShader), One("splash.frag", Fs, ShaderKind.FragmentShader)); } catch (Exception e) { throw new InvalidOperationException("The splash screen's shader failed to compile:\n" + e.Message, e); }
    }

    public Handbill(Gpu g, (byte[] vs, byte[] fs) code)
    {
        _g = g; var d = g.Device; const VkFormat Ldr = VkFormat.R8G8B8A8UNorm; // the same kind of pass as the pages are drawn in, so that this and the pages' own pen fit both
        var att = new VkAttachmentDescription { Format = Ldr, Samples = VkSampleCountFlags._1Bit, LoadOp = VkAttachmentLoadOp.DontCare, StoreOp = VkAttachmentStoreOp.Store, StencilLoadOp = VkAttachmentLoadOp.DontCare, StencilStoreOp = VkAttachmentStoreOp.DontCare, InitialLayout = VkImageLayout.ColorAttachmentOptimal, FinalLayout = VkImageLayout.TransferSrcOptimal };
        var re = new VkAttachmentReference { Attachment = 0, Layout = VkImageLayout.ColorAttachmentOptimal }; var sub = new VkSubpassDescription { PipelineBindPoint = VkPipelineBindPoint.Graphics, ColorAttachmentCount = 1, ColorAttachments = &re };
        Pass = d.CreateRenderPass(new VkRenderPassCreateInfo { AttachmentCount = 1, Attachments = &att, SubpassCount = 1, Subpasses = &sub }, null);
        _layout = d.CreatePipelineLayout([], [new VkPushConstantRange { StageFlags = VkShaderStageFlags.FragmentBit, Offset = new ByteSize32(0), Size = new ByteSize32((uint)sizeof(Plate)) }], null);
        var main = stackalloc byte[5]; "main\0"u8.CopyTo(new Span<byte>(main, 5)); var st = stackalloc VkPipelineShaderStageCreateInfo[2]; st[0] = new VkPipelineShaderStageCreateInfo { Stage = VkShaderStageFlags.VertexBit, Module = ShaderModuleExtensions.FromSpirv(d, code.vs, null), Name = main }; st[1] = new VkPipelineShaderStageCreateInfo { Stage = VkShaderStageFlags.FragmentBit, Module = ShaderModuleExtensions.FromSpirv(d, code.fs, null), Name = main };
        var ca = new VkPipelineColorBlendAttachmentState { BlendEnable = true, SrcColorBlendFactor = VkBlendFactor.SrcAlpha, DstColorBlendFactor = VkBlendFactor.OneMinusSrcAlpha, SrcAlphaBlendFactor = VkBlendFactor.One, DstAlphaBlendFactor = VkBlendFactor.One, ColorWriteMask = VkColorComponentFlags.RBit | VkColorComponentFlags.GBit | VkColorComponentFlags.BBit | VkColorComponentFlags.ABit };
        var dyn = stackalloc VkDynamicState[2]; dyn[0] = VkDynamicState.Viewport; dyn[1] = VkDynamicState.Scissor; var ds = new VkPipelineDynamicStateCreateInfo { DynamicStateCount = 2, DynamicStates = dyn }; var vp = new VkPipelineViewportStateCreateInfo { ViewportCount = 1, ScissorCount = 1 }; var vi = new VkPipelineVertexInputStateCreateInfo(); var ia = new VkPipelineInputAssemblyStateCreateInfo { Topology = VkPrimitiveTopology.TriangleList };
        var rs = new VkPipelineRasterizationStateCreateInfo { CullMode = VkCullModeFlags.None, LineWidth = 1 }; var ms = new VkPipelineMultisampleStateCreateInfo { RasterizationSamples = VkSampleCountFlags._1Bit }; var dz = new VkPipelineDepthStencilStateCreateInfo(); var cb = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = 1, Attachments = &ca };
        _press = d.CreateGraphicsPipeline(VkPipelineCache.NullHandle, new VkGraphicsPipelineCreateInfo { StageCount = 2, Stages = st, VertexInputState = &vi, InputAssemblyState = &ia, ViewportState = &vp, RasterizationState = &rs, MultisampleState = &ms, DepthStencilState = &dz, ColorBlendState = &cb, DynamicState = &ds, Layout = _layout, RenderPass = Pass }, null);
    }

    /// <summary>A picture of its own to print on, for as long as the renderer has none.</summary>
    public void Fit()
    {
        if (_g.SwapWidth <= 0 || Target != null && Target.Width == _g.SwapWidth && Target.Height == _g.SwapHeight) return; Drop();
        Target = _g.CreateImage(_g.SwapWidth, _g.SwapHeight, VkFormat.R8G8B8A8UNorm, VkImageUsageFlags.ColorAttachmentBit | VkImageUsageFlags.TransferSrcBit, VkImageAspectFlags.ColorBit); var v = Target.View; _fb = _g.Device.CreateFramebuffer(new VkFramebufferCreateInfo { RenderPass = Pass, AttachmentCount = 1, Attachments = &v, Width = Target.Width, Height = Target.Height, Layers = 1 }, null);
    }
    /// <summary>Lets go of that picture.</summary>
    public void Drop() { if (Target == null) return; _g.Device.WaitIdle(); _g.Device.DestroyFramebuffer(_fb, null); _g.DestroyImage(Target); Target = null; }

    /// <summary>The sheet is done with. What it has on the card goes once no picture in the making needs them; the pass stays, because the pages' pen was made for it.</summary>
    public void Pulp() { Drop(); var g = _g; g.Later(() => { g.Device.DestroyPipeline(_press, null); g.Device.DestroyPipelineLayout(_layout, null); }); }

    /// <summary>One whole picture, before there is a renderer.</summary>
    public void Print(CommandBuffer c, Action<CommandBuffer> ui)
    {
        _g.Flush(c); Gpu.Barrier(c, Target.Handle, VkImageLayout.Undefined, VkImageLayout.ColorAttachmentOptimal, VkImageAspectFlags.ColorBit); c.BeginRenderPass(new VkRenderPassBeginInfo { RenderPass = Pass, Framebuffer = _fb, RenderArea = new VkRect2D(new VkExtent2D(Target.Width, Target.Height)) }, VkSubpassContents.Inline); Under(c, Target.Width, Target.Height); ui(c); c.EndRenderPass();
    }
    /// <summary>Prints the shaded part into the pass that is open, under whatever the pages draw next.</summary>
    public void Under(CommandBuffer c, int w, int h)
    {
        if (Proof != null || H <= 0) return; c.SetViewport(0, [new VkViewport { Width = w, Height = h, MaxDepth = 1 }]); c.SetScissor(0, [new VkRect2D(new VkExtent2D(w, h))]); c.BindPipeline(VkPipelineBindPoint.Graphics, _press);
        Span<Plate> p = [new Plate { A = new(W, H, S, T), B = new(Roller, 1, Words, 0), C = new(_x0, _y0, _x1, _y1), D = new(_hz, _sunX, _sunY, _sunR), E = new(_bankL, _bankR, _deck, _floor), F = new(_rider, _ridge, 0.150f * M, 0.092f * H) }];
        c.PushConstants(_layout, VkShaderStageFlags.FragmentBit, 0, (ReadOnlySpan<byte>)MemoryMarshal.AsBytes(p)); c.Draw(3, 1, 0, 0);
    }

    // ------------------------------------------------------------------ the clock

    /// <summary>Finds a place for everything. Heights go by the height of the window and widths by its middle, so a wide screen simply shows more of the country.</summary>
    void Lay(float w, float h)
    {
        W = w; H = h; M = MathF.Min(h, w / 1.45f); S = MathF.Max(0.6f, M / 900); U = M / 1000; var m = MathF.Round(20 * U); _x0 = m; _y0 = m; _x1 = w - m; _y1 = MathF.Round(h - m - 78 * U); _hz = 0.632f * h; _sunX = w / 2; _sunR = 0.150f * M; _sunY = _hz - 0.066f * M; _deck = _hz - 0.030f * M; _floor = _hz + 0.074f * M;
        _bankL = w / 2 - MathF.Min(0.37f * w, 0.76f * h); _bankR = w / 2 + MathF.Min(0.27f * w, 0.56f * h); _rider = w / 2 - MathF.Min(0.295f * w, 0.80f * h); _ridge = _y1 - 22 * U; _stop = _bankR + 62 * U;
    }
    /// <summary>The lines round the sheet, for the empty one that is shown before there is a card to draw with.</summary>
    public static (float x0, float y0, float x1, float y1, float t, uint c)[] Rules(float w, float h) { var b = new Handbill(); b.Lay(w, h); float i = 6 * b.S, e = 1.2f * b.S; return [(b._x0 - e, b._y0 - e, b._x1 + e, h - b._y0 + e, 2 * e, 0x3D2F24), (b._x0 + i, b._y0 + i, b._x1 - i, b._y1 - i, MathF.Max(1, b.S), 0x6D5E4D), (b._x0, b._y1 - e, b._x1, b._y1 + e, 2 * e, 0x3D2F24)]; }
    Handbill() { }
    /// <summary>The top of the ground the rider stands on. The shader has the same sum.</summary>
    float Ridge(float x) { var a = (x - _rider) / (0.27f * M); var k = Mx.Smooth(0.60f * W, W, x); return _ridge - 52 * U * MathF.Exp(-a * a) - 26 * U * k * k + 7 * U * MathF.Sin(x / (0.13f * M) + 1); }

    public void Restart() { T = At = Done = _go = _roll = _emit = 0; _puffs = 0; _smoke.Clear(); }
    public void Step(float dt, float w, float h)
    {
        Lay(w, h); dt = MathF.Min(dt, 0.05f); T += dt; Done = Mx.Sat(Done); var want = (Done - At) * 1.5f + (Done >= 1 ? 0.05f : 0); _go += (Math.Clamp(want, 0, 0.42f) - _go) * (1 - MathF.Exp(-dt * 3.2f)); var move = MathF.Max(0, MathF.Min(_go * dt, Done - At)); if (T < 0.35f) move = 0; At += move; var px = move * (_stop - _x0); _roll += px / U; var v = dt > 0 ? px / dt : 0;
        _emit -= dt * (0.6f + MathF.Min(1.6f, v / (150 * U))); if (_emit <= 0 && T > 0.35f && At > 0.02f) { _emit = 0.21f; _smoke.Add(new Puff1 { X = Nose - 47 * Tr, Y = Rail - 96 * Tr, VX = v * 0.36f + (R(_puffs, 71) - 0.5f) * 46 * U, VY = -(66 + 34 * R(_puffs, 72)) * U, Seed = Mx.Hash01(_puffs, 3, 8) }); _puffs++; if (_smoke.Count > 64) _smoke.RemoveAt(0); }
        for (var i = 0; i < _smoke.Count; i++) { var p = _smoke[i]; p.Age += dt; var drag = MathF.Exp(-dt * 1.5f); p.VX = p.VX * drag - 34 * U * (1 - drag) * (0.8f + p.Seed); p.VY = p.VY * drag - 13 * U * (1 - drag); p.X += p.VX * dt; p.Y += p.VY * dt; _smoke[i] = p; } _smoke.RemoveAll(p => p.Age > Life);
    }
    const float Life = 6.5f; float Tr => 1.18f * U; float Nose => _x0 + (_stop - _x0) * At; float Rail => _deck - 5 * U;

    // ------------------------------------------------------------------ the pen

    ImDrawListPtr _d; float _a;
    static uint C(uint rgb, float a) => Ink.C(rgb, a);
    static uint Mix(uint a, uint b, float k) { uint F(int s) => (uint)Mx.Lerp(a >> s & 255, b >> s & 255, k); return F(16) << 16 | F(8) << 8 | F(0); }
    static float R(int i, int k) => Mx.Hash01(i, k, 1886);
    void Line(float x0, float y0, float x1, float y1, float w, uint c = Black, float a = 1) => _d.AddLine(new(x0, y0), new(x1, y1), C(c, _a * a), w);
    void Box(float x0, float y0, float x1, float y1, uint c, float a = 1) { float l = MathF.Min(x0, x1), r = MathF.Max(x0, x1), t = MathF.Min(y0, y1), b = MathF.Max(y0, y1); _d.AddQuadFilled(new(l, t), new(r, t), new(r, b), new(l, b), C(c, _a * a)); }
    void Tri(float x0, float y0, float x1, float y1, float x2, float y2, uint c, float a = 1) { if ((x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0) < 0) (x1, y1, x2, y2) = (x2, y2, x1, y1); _d.AddTriangleFilled(new(x0, y0), new(x1, y1), new(x2, y2), C(c, _a * a)); }

    /// <summary>A closed shape in its own units, y upward, with the corners taken off, and along every edge that faces the sun a line of light cut just inside it.</summary>
    void Shape(float ox, float oy, float u, uint tint, int soft, float light, params ReadOnlySpan<float> v)
    {
        var p = new Vector2[v.Length / 2]; for (var i = 0; i < p.Length; i++) p[i] = new(v[i * 2], v[i * 2 + 1]); for (var k = 0; k < soft; k++) { var q = new Vector2[p.Length * 2]; for (var i = 0; i < p.Length; i++) { var b = p[(i + 1) % p.Length]; q[i * 2] = Vector2.Lerp(p[i], b, 0.24f); q[i * 2 + 1] = Vector2.Lerp(p[i], b, 0.76f); } p = q; }
        var area = 0f; for (var i = 0; i < p.Length; i++) { var b = p[(i + 1) % p.Length]; area += p[i].X * b.Y - b.X * p[i].Y; } if (area > 0) Array.Reverse(p); // clockwise, or the edges come out hard
        Span<float2> s = stackalloc float2[p.Length]; for (var i = 0; i < p.Length; i++) s[i] = new(ox + p[i].X * u, oy - p[i].Y * u); if (_halo > 0) { _d.AddPolyline(s, C(Sheet, _a), ImDrawFlags.Closed, _halo * 2); return; } _d.AddConcavePolyFilled(s, C(tint, _a)); if (light <= 0) return;
        var sun = Vector2.Normalize(new(0.86f, 0.5f)); var n = p.Length; Span<bool> lit = stackalloc bool[n]; var all = true; for (var i = 0; i < n; i++) { var e = p[(i + 1) % n] - p[i]; lit[i] = Vector2.Dot(new Vector2(-e.Y, e.X), sun) > 0.22f * e.Length(); all &= lit[i]; } if (all) return; var at = 0; while (lit[at]) at++;
        Span<float2> run = stackalloc float2[n + 1]; var m = 0; for (var k = 0; k <= n; k++) { var i = (at + k) % n; if (k < n && lit[i]) { var e = p[(i + 1) % n] - p[i]; var l = MathF.Max(0.001f, e.Length()); var o = new Vector2(-e.Y, e.X) / l * 1.3f; if (m == 0) { var a = p[i] - o; run[m++] = new(ox + a.X * u, oy - a.Y * u); } var b = p[(i + 1) % n] - o; run[m++] = new(ox + b.X * u, oy - b.Y * u); } else { if (m > 2) _d.AddPolyline(run[..m], C(Warm, _a * light), default, MathF.Max(0.9f, 0.62f * u)); m = 0; } }
    }
    float _halo;
    /// <summary>How far across the sheet the roller has come.</summary>
    float Roller => 1.12f * W * Mx.Smooth(0.05f, 0.95f, T);

    /// <summary>A proof of the last whole picture, title page and all. It is what melts away in the end, because a drawing of many layers would show its bones if each of them faded by itself.</summary>
    public Stamp Proof; public bool Pull;
    public void TakeProof(CommandBuffer c, GpuImage last, Func<GpuImage, ImTextureRef> hang)
    {
        const VkImageAspectFlags Col = VkImageAspectFlags.ColorBit; const VkImageLayout Src = VkImageLayout.TransferSrcOptimal, Dst = VkImageLayout.TransferDstOptimal; Pull = false; var p = _g.CreateTexture(last.Width, last.Height, last.Format); Gpu.Barrier(c, last.Handle, Src, Src, Col); Gpu.Barrier(c, p.Handle, VkImageLayout.Undefined, Dst, Col);
        var sub = new VkImageSubresourceLayers { AspectMask = Col, LayerCount = 1 }; var all = new VkImageBlit { SrcSubresource = sub, DstSubresource = sub }; all.SrcOffsets[1] = all.DstOffsets[1] = new VkOffset3D { X = last.Width, Y = last.Height, Z = 1 }; c.BlitImage(last.Handle, Src, p.Handle, Dst, [all], VkFilter.Nearest); Gpu.Barrier(c, p.Handle, Dst, VkImageLayout.ShaderReadOnlyOptimal, Col); Proof = new Stamp { Img = p, Wide = p.Width, High = p.Height, Tex = hang(p) };
    }

    /// <summary>Everything that is drawn over the shaded plate, from the back to the front.</summary>
    public void Draw(ImDrawListPtr d)
    {
        _d = d; if (Proof != null) { d.AddImage(Proof.Tex, new(0, 0), ImGui.GetIO().DisplaySize, new(0, 0), new(1, 1), C(0xFFFFFF, Mx.Smooth(0, 1, Alpha))); return; }
        _a = 1; var i = 6 * S; var inked = MathF.Min(_x1 - i, Roller - 0.045f * W); if (inked > _x0 + i) { d.PushClipRect(new(_x0 + i, _y0 + i), new(inked, _y1 - i), true); Birds(); Town(); Trestle(); Smoke(); Train(); Scrub(); Rider(); Grass(); d.PopClipRect(); } Frame();
    }

    void Birds() { for (var i = 0; i < 6; i++) { var x = _sunX + (R(i, 1) * 0.5f + 0.16f) * M + T * 7 * U; var y = _sunY - (0.10f + R(i, 2) * 0.13f) * M; var w = (5 + 4 * R(i, 3)) * U; var f = MathF.Sin(T * (5 + 2 * R(i, 4)) + i * 2) * 0.55f; Line(x - w, y - w * (0.3f + f * 0.5f), x, y, 1.5f * S); Line(x, y, x + w, y - w * (0.36f + f * 0.5f), 1.5f * S); } }

    /// <summary>The town at the end of the line. Its windows are lit one after another as the loading goes on, and the lamp on the platform last.</summary>
    void Town()
    {
        var y = _deck; var x = _bankR + 92 * U; var n = 0; void House(float w, float h, int kind)
        {
            float x1 = x + w * U, top = y - h * U, e = 1.5f * S; Box(x - e, top - e, x1 + e, y, Sheet); if (kind == 1) { var up = MathF.Min(w * 0.42f, 17) * U; Tri(x - 5 * U, top + e, x1 + 5 * U, top + e, (x + x1) / 2, top - up - 2 * e, Sheet); Tri(x - 3 * U, top, x1 + 3 * U, top, (x + x1) / 2, top - up, Black); } Box(x, top, x1, y, Black); if (kind == 0) { Box(x - 2 * U, top - 3 * U, x1 + 2 * U, top + 1 * U, Black); Box(x + w * 0.2f * U, top + 6 * U, x1 - w * 0.2f * U, top + 12 * U, Sheet, 0.85f); }
            for (var q = top + (kind == 0 ? 15 : 4) * U; q < y - 2 * U; q += 3.6f * U) Line(x + 1.5f * U, q, x1 - 1.5f * U, q, MathF.Max(0.6f, 0.5f * S), Warm, 0.34f); var cols = Math.Max(1, (int)(w / 15)); var rows = h > 52 ? 2 : 1; for (var r = 0; r < rows; r++) for (var i = 0; i < cols; i++) { var wx = x + (i + 0.5f) * w * U / cols; var wy = y - (rows == 2 && r == 1 ? 38 : 15) * U; var lit = Mx.Sat((Done - 0.10f - 0.84f * R(n * 7 + r * 3 + i, 5)) * 14); Box(wx - 4.4f * U, wy - 10 * U, wx + 4.4f * U, wy + 1.8f * U, Black); Box(wx - 3.3f * U, wy - 9 * U, wx + 3.3f * U, wy + 1 * U, Mix(0x54402F, Lamp, lit)); Line(wx, wy - 9 * U, wx, wy + U, 0.9f * S); }
            x = x1 + (3 + 6 * R(n, 9)) * U; n++;
        }
        // the depot with its long roof, then the street
        Box(x - 8 * U, y - 6 * U, x + 88 * U, y, Black); House(80, 30, 2); Box(x - 96 * U, y - 34 * U, x + 6 * U, y - 29 * U, Black); Tri(x - 88 * U, y - 33 * U, x - 2 * U, y - 33 * U, x - 45 * U, y - 52 * U, Black); x += 10 * U; House(34, 46, 0); House(26, 36, 1); House(42, 62, 0); var sx = x + 10 * U; House(20, 40, 1); Box(sx - 5 * U, y - 66 * U, sx + 5 * U, y - 40 * U, Black); Tri(sx - 7 * U, y - 65 * U, sx + 7 * U, y - 65 * U, sx, y - 100 * U, Black); Line(sx, y - 108 * U, sx, y - 98 * U, 1.4f * S); for (var i = 0; i < 24 && x < _x1; i++) House(24 + 26 * R(i, 21), 30 + 30 * R(i, 22), R(i, 23) > 0.42f ? 0 : 1);
        // the tank the engines drink from
        var tx = _bankR + 24 * U; foreach (var k in new[] { -9f, -3f, 3f, 9f }) Line(tx + k * 1.2f * U, y, tx + k * U, y - 46 * U, 1.9f * U); Line(tx - 10 * U, y - 8 * U, tx + 10 * U, y - 40 * U, 1.1f * U); Line(tx + 10 * U, y - 8 * U, tx - 10 * U, y - 40 * U, 1.1f * U); Box(tx - 15 * U, y - 76 * U, tx + 15 * U, y - 46 * U, Black); for (var i = -4; i <= 4; i++) Line(tx + i * 3.2f * U, y - 74 * U, tx + i * 3.2f * U, y - 48 * U, 0.7f * S, Warm, 0.4f); Tri(tx - 18 * U, y - 75 * U, tx + 18 * U, y - 75 * U, tx, y - 90 * U, Black);
        // the lamp on the platform is lit when the train is in
        var lx = _bankR + 78 * U; var ly = y - 47 * U; var on = Mx.Smooth(0.97f, 1, At); Line(lx, y, lx, ly, 2.2f * U); Box(lx - 5 * U, ly - 11 * U, lx + 5 * U, ly, Black); Box(lx - 3.4f * U, ly - 9.4f * U, lx + 3.4f * U, ly - 1.4f * U, Mix(0x54402F, Lamp, on)); Tri(lx - 6.5f * U, ly - 10 * U, lx + 6.5f * U, ly - 10 * U, lx, ly - 17 * U, Black); if (on <= 0) return;
        for (var i = 0; i < 16; i++) { var (sn, cs) = MathF.SinCos(i * MathF.Tau / 16 + 0.2f); var far = (17 + 7 * (i & 1) + 1.5f * MathF.Sin(T * 7 + i)) * U * on; Line(lx + cs * 11 * U, ly - 5.4f * U + sn * 11 * U, lx + cs * far, ly - 5.4f * U + sn * far, 1.3f * S, Red, on); }
    }

    void Trestle()
    {
        var foot = _floor; var y = _deck; for (var x = _bankL + 20 * U; x < _bankR - 8 * U; x += 58 * U)
        {
            var g = foot + 9 * U * MathF.Sin(x * 0.013f / U + 2); var h = g - y; var e = 13 * U; Line(x - 5 * U, y, x - e, g, 3.1f * U); Line(x + 5 * U, y, x + e, g, 3.1f * U); Line(x, y, x, g, 2.1f * U); for (var k = 1; k <= 2; k++) { var q = y + h * k / 3; var z = Mx.Lerp(5, 13, k / 3f) * U; Line(x - z - 3 * U, q, x + z + 3 * U, q, 2.2f * U); } Line(x - 6 * U, y + 4 * U, x + 9 * U, y + h * 0.33f, 1.1f * U); Line(x + 6 * U, y + 4 * U, x - 9 * U, y + h * 0.33f, 1.1f * U); Line(x - 9 * U, y + h * 0.33f, x + 12 * U, y + h * 0.95f, 1.1f * U); Line(x + 9 * U, y + h * 0.33f, x - 12 * U, y + h * 0.95f, 1.1f * U);
            if (x + 58 * U < _bankR - 8 * U) { Line(x + 9 * U, y + h * 0.33f, x + 49 * U, y + h * 0.33f, 1.3f * U); Line(x, y + 6 * U, x + 29 * U, y + h * 0.33f, 1 * U, Black, 0.8f); Line(x + 58 * U, y + 6 * U, x + 29 * U, y + h * 0.33f, 1 * U, Black, 0.8f); } Box(x - 15 * U, g - 2 * U, x + 15 * U, g + 2 * U, Black);
        }
        Box(_x0, y - 1 * U, _x1, y + 5 * U, Black); for (var x = _x0; x < _x1; x += 7 * U) Box(x, y - 3.4f * U, x + 3.6f * U, y - 1 * U, Black); Box(_x0, Rail, _x1, Rail + 1.5f * U, Black); Line(_x0, y + 1.6f * U, _x1, y + 1.6f * U, 0.8f * S, Warm, 0.55f);
    }

    /// <summary>Round after round of smoke, each with its crescent of lines on the side away from the sun.</summary>
    void Smoke()
    {
        Span<(float2 c, float r)> ball = stackalloc (float2, float)[4]; foreach (var p in _smoke)
        {
            var g = 1 - MathF.Exp(-p.Age * 0.62f); var big = (6 + 36 * g * (0.62f + 0.62f * p.Seed)) * U; var f = Mx.Sat((Life - p.Age) / (Life * 0.6f)); var t = p.Seed * 40 + p.Age * 0.35f;
            for (var j = 0; j < 4; j++) { var (sn, cs) = MathF.SinCos(j * 1.9f + 2.4f + p.Seed * 3 + MathF.Sin(t) * 0.4f); ball[j] = j == 0 ? (new(p.X, p.Y), big) : (new(p.X + cs * big * 0.66f, p.Y + sn * big * 0.54f), big * (0.52f + 0.2f * R(j, (int)(p.Seed * 999)))); }
            foreach (var (c, r) in ball) _d.AddCircleFilled(c, r + 1.3f * S, C(Black, _a * f * f * 0.92f), 30); // one outline round the whole of it
            for (var j = 0; j < 4; j++) { var (c, r) = ball[j]; _d.AddCircleFilled(c, r, C(Warm, _a * MathF.Min(1, f * 1.8f)), 30); if (r < 4 * S) continue; var n = 2 + (int)(3.6f * g * r / big); for (var i = 0; i < n; i++) { var wide = 1.25f - i * 0.2f; var mid = 2.2f + 0.5f * (p.Seed - 0.5f); _d.PathArcTo(c, r * (0.93f - i * 0.125f), mid - wide, mid + wide, 14); _d.PathStroke(C(Black, _a * f * (0.88f - 0.09f * i)), default, MathF.Max(0.7f, (1.7f - 0.2f * i) * S)); } }
        }
    }

    // ------------------------------------------------------------------ the train

    void Wheel(float x, float r, int spokes)
    {
        var c = new float2(Nose + x * Tr, Rail - r * Tr); var R0 = r * Tr; _d.AddCircle(c, R0 * 0.9f, C(Black, _a), 26, MathF.Max(1.2f, R0 * 0.2f)); var t = _roll / (r * 1.18f); for (var i = 0; i < spokes; i++) { var (s, k) = MathF.SinCos(t + i * MathF.Tau / spokes); _d.AddLine(c, new(c.X + k * R0 * 0.86f, c.Y + s * R0 * 0.86f), C(Black, _a), MathF.Max(0.8f, 0.09f * R0)); } _d.AddCircleFilled(c, R0 * 0.24f, C(Black, _a), 12);
    }
    void Car(params ReadOnlySpan<float> v) => Shape(Nose, Rail, Tr, Black, 0, 0, v);
    void Bar(float x0, float y0, float x1, float y1, uint c, float a = 1) => Box(Nose + x0 * Tr, Rail - y0 * Tr, Nose + x1 * Tr, Rail - y1 * Tr, c, a);
    void Cut1(float x0, float y0, float x1, float y1, float w = 0.9f, float a = 0.8f) => Line(Nose + x0 * Tr, Rail - y0 * Tr, Nose + x1 * Tr, Rail - y1 * Tr, MathF.Max(0.7f, w * Tr), Warm, a);
    void Rod(float x0, float y0, float x1, float y1, float w, uint c = Black) => Line(Nose + x0 * Tr, Rail - y0 * Tr, Nose + x1 * Tr, Rail - y1 * Tr, w * Tr, c);

    void Train()
    {
        // the engine: pilot, truck, cylinder, boiler with its bands, stack, lamp, bell, domes and cab
        Wheel(-31, 7, 8); Wheel(-50, 7, 8); Wheel(-80, 14, 12); Wheel(-111, 14, 12); Car(-3, 3, -22, 16, -24, 3); for (var i = 0; i < 4; i++) Cut1(-7 - i * 4, 3.5f, -20.5f - i * 0.8f, 13.5f - i * 2.4f, 0.6f, 0.7f);
        Bar(-22, 15, -139, 20, Black); Bar(-33, 10, -50, 20, Black); Cut1(-35, 18, -48, 18, 0.8f, 0.7f); var (s, k) = MathF.SinCos(_roll / (14 * 1.18f)); Rod(-80 + k * 6, 14 - s * 6, -111 + k * 6, 14 - s * 6, 2.2f); Rod(-50, 14, -80 + k * 6, 14 - s * 6, 1.8f);
        Bar(-26, 21, -104, 45, Black); Car(-24, 24, -26, 45.5f, -31, 45.5f, -31, 21, -26, 21); for (var i = 0; i < 5; i++) Cut1(-34 - i * 15, 22, -34 - i * 15, 44.5f, 0.8f, 0.55f); Cut1(-32, 42, -100, 42, 1.3f, 0.95f); Cut1(-32, 38.6f, -100, 38.6f, 0.8f, 0.6f); Cut1(-32, 35.6f, -100, 35.6f, 0.6f, 0.4f); Bar(-30, 29, -122, 30.5f, Red);
        Car(-43, 44, -51, 44, -51, 57, -60, 73, -57, 80, -37, 80, -34, 73, -43, 57); Cut1(-38, 74, -44.5f, 58, 0.9f, 0.9f); Cut1(-41, 75, -46, 60, 0.6f, 0.5f); Bar(-33.5f, 73.5f, -60.5f, 75.2f, Red); Bar(-25, 46, -36, 57, Black); Box(Nose - 25.5f * Tr, Rail - 55 * Tr, Nose - 28.5f * Tr, Rail - 48.5f * Tr, Lamp); for (var i = -2; i <= 2; i++) Rod(-22, 52 + i * 1.2f, 10 + 12 * (2 - Math.Abs(i)), 52 + i * 6.5f - (2 - Math.Abs(i)) * 0.5f, 0.9f, Warm);
        Car(-66, 45, -68, 52, -66, 56, -70, 58, -74, 56, -72, 52, -74, 45); Car(-79, 45, -79, 55, -81, 58, -89, 58, -91, 55, -91, 45); Cut1(-81, 47, -81, 55, 0.8f, 0.7f); Car(-95, 45, -95, 60, -98, 64, -102, 60, -102, 45);
        Bar(-104, 20, -138, 64, Black); Car(-99, 64, -101, 68, -120, 71, -142, 68, -145, 64); Bar(-109, 42, -119, 58, Lamp); Bar(-123, 42, -133, 58, Lamp); Cut1(-105, 38, -137, 38, 0.8f, 0.6f); Cut1(-105, 24, -137, 24, 0.6f, 0.5f); Rod(-127, 42, -127, 52, 6); _d.AddCircleFilled(new(Nose - 127 * Tr, Rail - 53 * Tr), 2.8f * Tr, C(Black, _a), 12); // somebody drives it
        // the tender, heaped with wood
        for (var i = 0; i < 4; i++) Wheel(-156 - i * 15 - (i > 1 ? 4 : 0), 7, 8); Bar(-145, 13, -218, 18, Black); Car(-147, 18, -147, 40, -145, 43, -217, 43, -215, 40, -215, 18); Cut1(-149, 39, -213, 39, 0.8f, 0.7f); Cut1(-149, 21, -213, 21, 0.7f, 0.6f); Bar(-152, 28, -210, 29.4f, Red); for (var i = 0; i < 9; i++) { var c = new float2(Nose - (156 + i * 6.6f) * Tr, Rail - (45 + 3.4f * (i & 1)) * Tr); _d.AddCircleFilled(c, 3.9f * Tr, C(Black, _a), 10); _d.AddCircle(c, 2.4f * Tr, C(Warm, _a * 0.6f), 10, 0.7f * S); }
        // one car for the mail and two for people
        for (var n = 0; n < 3; n++)
        {
            var x = -224 - n * 136f; foreach (var q in new[] { 14f, 30f, 98f, 114f }) Wheel(x - q, 7, 8); Bar(x, 13, x - 128, 17, Black); Bar(x - 3, 17, x - 125, 51, Black); Car(x, 51, x - 1, 54, x - 10, 57, x - 118, 57, x - 127, 54, x - 128, 51); Bar(x - 14, 57, x - 114, 62, Black); Bar(x - 11, 62, x - 117, 63.6f, Black); Cut1(x - 5, 49.4f, x - 123, 49.4f, 0.8f, 0.7f); Cut1(x - 5, 27, x - 123, 27, 0.8f, 0.5f); Cut1(x - 5, 21, x - 123, 21, 0.7f, 0.5f);
            if (n == 0) { foreach (var q in new[] { 24f, 84f }) { Bar(x - q, 19, x - q - 20, 46, Wall); for (var i = 1; i < 6; i++) Rod(x - q - i * 3.4f, 19, x - q - i * 3.4f, 46, 0.7f); Cut1(x - q, 46, x - q, 19, 0.7f, 0.6f); } } else for (var i = 0; i < 9; i++) { Bar(x - 11 - i * 12, 31, x - 18 - i * 12, 46, Lamp); if (R(i + n * 9, 6) > 0.45f) { Bar(x - 13 - i * 12, 31, x - 17 - i * 12, 38, Black); _d.AddCircleFilled(new(Nose + (x - 15 - i * 12) * Tr, Rail - 40 * Tr), 2 * Tr, C(Black, _a), 10); } }
        }
    }

    // ------------------------------------------------------------------ the near ground

    void Scrub()
    {
        for (var i = 0; i < 90; i++)
        {
            var q = R(i, 31); var y = _floor + 16 * U + q * q * (_ridge - _floor - 30 * U); var x = _x0 + R(i, 32) * (_x1 - _x0); var k = (4 + 22 * q * q) * U * (0.7f + 0.6f * R(i, 33)); if (y > Ridge(x) - 8 * U) continue; var away = MathF.Sign(x - _sunX); for (var j = 0; j < 7; j++) { var a = -1.57f + (j - 3) * 0.36f + 0.05f * MathF.Sin(T * 1.6f + i + j); var (s, c) = MathF.SinCos(a); Line(x, y, x + c * k, y + s * k * (0.8f + 0.3f * R(i * 7 + j, 34)), MathF.Max(0.8f, 0.10f * k)); } Line(x, y + 1, x + away * k * 2.1f, y + k * 0.42f, MathF.Max(0.8f, 0.14f * k), Black, 0.65f);
        }
    }
    void Grass()
    {
        for (var i = 0; i < 420; i++) { var x = _x0 + (_x1 - _x0) * (i + R(i, 41)) / 420; var y = Ridge(x) + 3 * U; var h = (7 + 21 * R(i, 42) * R(i, 43)) * U; var lean = (R(i, 44) - 0.5f) * 0.7f + 0.16f * MathF.Sin(T * 1.9f - x * 0.012f / U) + 0.10f; var w = 1.4f * U; Tri(x - w, y, x + w, y, x + lean * h, y - h, Black); }
    }

    /// <summary>Somebody who has stopped to watch it go by. Drawn twice: once as a white edge, which an engraver leaves round whatever stands in front, and once in black.</summary>
    void Rider()
    {
        var u = 3.2f * U; var x = _rider - 46 * u; var y = Ridge(_rider) + 2.5f * U; var nod = 1.1f * MathF.Sin(T * 0.8f); var sw = MathF.Sin(T * 1.3f) * 2.2f + MathF.Sin(T * 0.47f) * 1.6f; const float L = 0.95f; void P(int soft, float light, params ReadOnlySpan<float> v) => Shape(x, y, u, Black, soft, light, v);
        void Cuts(float x0, float y0, float x1, float y1, float bend, float dx, float dy, int n, float a) { if (_halo > 0) return; for (var i = 0; i < n; i++) { var k = 1 - 0.13f * i; float ax = x0 + dx * i, ay = y0 + dy * i, bx = Mx.Lerp(ax, x1 + dx * i, k), by = Mx.Lerp(ay, y1 + dy * i, k); var mx = (ax + bx) / 2 + (by - ay) * bend; var my = (ay + by) / 2 - (bx - ax) * bend; _d.AddBezierQuadratic(new(x + ax * u, y - ay * u), new(x + mx * u, y - my * u), new(x + bx * u, y - by * u), C(Warm, _a * a * (1 - 0.6f * i / n)), MathF.Max(0.7f, 0.36f * u * (1 - 0.35f * i / n)), 12); } }
        for (var pass = 0; pass < 2; pass++)
        {
            _halo = pass == 0 ? 2.6f * S : 0;
            // far legs, tail, near legs, trunk
            P(1, 0.5f, 66, 44, 76, 44, 80, 29, 78, 26, 75, 13, 78, 9, 76, 7, 72, 9, 72, 14, 75, 26, 72, 32); P(1, 0.5f, 24, 40, 34, 40, 31, 27, 29, 22, 28, 9, 31, 2, 31, 0, 24, 0, 25, 9, 25, 22);
            P(2, 0.6f, 17, 58, 11, 57, 6 + sw * 0.3f, 48, 4 + sw * 0.7f, 36, 5 + sw, 22, 9 + sw * 1.1f, 14, 11 + sw, 24, 13 + sw * 0.6f, 36, 17, 46);
            P(1, L, 62, 46, 74, 46, 73, 34, 71.4f, 23, 70, 20, 69.6f, 8, 72.6f, 2.4f, 72.6f, 0, 65.6f, 0, 66, 8, 65.8f, 20, 65.4f, 24, 63, 34); P(1, L, 13, 50, 32, 46, 28, 35, 22, 26, 21, 21, 19.6f, 9, 22.8f, 2.4f, 22.8f, 0, 15.4f, 0, 16, 9, 15.6f, 20, 14.6f, 25, 15, 34, 12, 42);
            P(2, L, 76, 52, 75, 44, 68, 36, 56, 31.5f, 42, 31, 31, 35, 20, 38, 12.5f, 46, 13, 56, 19, 62, 28, 64, 38, 61, 50, 60, 60, 64, 70, 62);
            // neck and head, with the mane blowing
            P(2, L, 56, 62, 63, 72, 70, 82 + nod * 0.5f, 75, 88 + nod, 79, 88.5f + nod, 84, 84 + nod, 89.6f, 75.5f + nod, 95, 69.5f + nod, 94.6f, 65 + nod, 90.6f, 64 + nod, 86.4f, 67.4f + nod, 81.6f, 70 + nod, 78, 70 + nod * 0.6f, 76.6f, 62, 76, 50, 66, 44); P(0, L, 74.4f, 86 + nod, 75.6f, 94 + nod, 78.6f, 87.5f + nod); P(0, 0, 77, 87 + nod, 79.6f, 93.4f + nod, 81, 86 + nod);
            P(0, 0, 50, 62, 50, 78, 58, 78, 67, 72, 72, 62, 62, 56); for (var i = 0; i < 9; i++) { var k = i / 8f; float bx = Mx.Lerp(59, 74.6f, k), by = Mx.Lerp(67, 87.5f + nod, k), w = MathF.Sin(T * 2.1f + i * 0.7f); P(0, 0, bx, by + 1.6f, bx + 1, by - 3.5f, bx - 6.5f - w * 0.8f, by - 1.5f + w); }
            // the long coat over the horse's back, saddle, leg and boot
            P(1, 0.6f, 36, 60, 41, 66, 45, 63, 56, 64, 58, 69, 60, 62, 57, 56, 40, 56); P(2, 0.8f, 40, 74, 53, 74, 55, 64, 46, 60, 39, 48 + sw * 0.4f, 27 + sw * 0.3f, 43 + sw * 0.6f, 27, 52 + sw * 0.4f, 34, 62); P(1, L, 46, 67, 58, 66, 64, 58, 62, 47, 60.6f, 39, 66, 34.4f, 65.8f, 32, 56, 32.4f, 55.4f, 39, 56, 52, 46, 56);
            // trunk, arm with the rein, neck, face, hat
            P(1, L, 38, 72, 38.6f, 82, 41, 88.4f, 46, 90.4f, 52, 90, 56, 86, 57, 79, 55, 70, 54, 64, 41, 64); P(1, L, 48, 88, 55, 87, 60, 77, 69, 73.4f, 69, 70, 56.4f, 71.6f, 49, 79); P(0, 0, 43.6f, 86, 53, 86, 53.4f, 92, 43.6f, 93); P(1, 0.8f, 44.6f, 97, 44.6f, 91.6f, 47, 88.6f, 52.6f, 88, 54.2f, 90, 54, 92.2f, 56, 93.6f, 54.4f, 97);
            P(1, 0, 36, 98, 45, 95.6f, 55, 95.8f, 65, 99, 64, 100, 55, 98.4f, 45, 98.6f, 37, 99.8f); P(1, L, 44.4f, 98, 45, 105, 47.6f, 107.4f, 50, 106, 53, 107.4f, 55.4f, 104.4f, 55.8f, 98);
        }
        Line(x + 68 * u, y - 71.6f * u, x + 91 * u, y - (66 + nod) * u, 0.9f * u); Line(x + 82 * u, y - (85.6f + nod) * u, x + 90.6f * u, y - (66.4f + nod) * u, 0.6f * u, Warm, 0.6f); Line(x + 44.8f * u, y - 99.1f * u, x + 55.5f * u, y - 98.9f * u, 0.8f * u, Red); _d.AddCircleFilled(new(x + 81.4f * u, y - (80.6f + nod) * u), 0.75f * u, C(Warm, _a * 0.9f), 8);
        Line(x + 60 * u, y - 60 * u, x + 37 * u, y - 45 * u, 2.8f * u); Line(x + 59 * u, y - 60.6f * u, x + 40 * u, y - 48.4f * u, 0.6f * u, Warm, 0.7f); // the rifle in its boot
        Cuts(30, 60, 26, 42, 0.22f, -2.3f, -0.4f, 5, 0.75f); Cuts(71, 58, 66, 42, -0.18f, -2.2f, -0.6f, 5, 0.65f); Cuts(38, 36, 56, 35, 0.10f, 0.6f, 1.9f, 4, 0.55f); Cuts(73, 80, 73, 62, -0.10f, -2.4f, -2, 4, 0.55f); Cuts(41, 84, 40, 68, 0.10f, 2.1f, 0.6f, 4, 0.5f); Cuts(43, 60, 31, 47, 0.10f, -2.2f, 1.2f, 4, 0.55f);
    }

    // ------------------------------------------------------------------ the margin

    void Frame()
    {
        var d = _d; var w = 2.4f * S; d.AddRect(new(_x0, _y0), new(_x1, H - _y0), C(Black, _a * 0.9f), 0, default, w); var i = 6 * S; d.AddRect(new(_x0 + i, _y0 + i), new(_x1 - i, _y1 - i), C(Black, _a * 0.65f), 0, default, MathF.Max(1, S)); d.AddLine(new(_x0, _y1), new(_x1, _y1), C(Black, _a * 0.9f), w);
        var small = 21.5f * U; var a = _a * Mx.Smooth(0.5f, 1.1f, T) * Words; if (a > 0) d.AddText(Ink.Italic, small, new((W - Ink.Size(Ink.Italic, small / Ink.S, Dry).X) / 2, _y0 + 0.285f * H), C(Black, a), Dry);
        var y = (_y1 + H - _y0) / 2; if (Doing.Length > 0) d.AddText(Ink.Italic, small, new(_x0 + 24 * U, y - small * 0.62f), C(Black, _a * Mx.Smooth(0.2f, 0.6f, T)), Doing);
        Mark?.Draw(d, _x1 - 26 * U - Mark.Wide, y - Mark.High / 2f, _a); if (Mark != null || T > 1) Shown += ImGui.GetIO().DeltaTime;
    }
    /// <summary>The printer's mark at the foot of the sheet: the logo of the framework the game is built with. Its licence wants it shown whole and legible before play begins, so it is never coloured or cut, and the sheet stays up until it has been there for two seconds.</summary>
    public Stamp Mark; public float Shown; public int MarkWide => (int)MathF.Round(236 * U);

    // ------------------------------------------------------------------ the block

    const string Vs = "#version 450\nvoid main() { vec2 p = vec2((gl_VertexIndex << 1) & 2, gl_VertexIndex & 2); gl_Position = vec4(p * 2.0 - 1.0, 0.0, 1.0); }";
    const string Fs = """
#version 450
layout(push_constant) uniform Plate { vec4 A, B, C, D, E, F; } q;
layout(location = 0) out vec4 o;
const vec3 PAPER = vec3(233, 220, 191) / 255.0, INK = vec3(42, 28, 20) / 255.0, RED = vec3(166, 52, 32) / 255.0, OCHRE = vec3(214, 160, 82) / 255.0;

float hash(vec2 p) { vec3 a = fract(vec3(p.xyx) * 0.1031); a += dot(a, a.yzx + 33.33); return fract((a.x + a.y) * a.z); }
float vn(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f); return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
float fbm(vec2 p) { float s = 0.0, a = 0.5; for (int i = 0; i < 4; i++) { s += a * vn(p); p = mat2(1.62, 1.22, -1.22, 1.62) * p + 17.1; a *= 0.5; } return s / 0.9375; }

// One set of cut lines. c counts them, n says how many there are to a pixel, k is the share of the paper that takes ink.
float lines(float c, float n, float k) { float d = abs(fract(c) - 0.5) * 2.0, a = clamp(1.1 * n, 0.02, 0.6); k = k * (1.0 + 2.0 * a) - a; return clamp((k - d) / (2.0 * a) + 0.5, 0.0, 1.0); }
float over(float d) { return clamp(d + 0.5, 0.0, 1.0); }

// ---- the lettering: fat slabs top and bottom, thin sides, as the poster printers liked it
float bx(vec2 p, float x0, float y0, float x1, float y1) { vec2 h = vec2(x1 - x0, y1 - y0) * 0.5, r = abs(p - vec2(x0 + x1, y0 + y1) * 0.5) - h; return length(max(r, 0.0)) + min(max(r.x, r.y), 0.0); }
float rb(vec2 p, vec2 c, vec2 h, float r) { vec2 k = abs(p - c) - h + r; return length(max(k, 0.0)) + min(max(k.x, k.y), 0.0) - r; }
float sm(float a, float b, float k) { float h = max(k - abs(a - b), 0.0) / k; return min(a, b) - h * h * k * 0.25; }
const float SL = 0.205;
float stem(vec2 p, float x, float w, float l, float r) { float d = sm(bx(p, x - w, 0.0, x + w, 1.0), min(bx(p, l, 0.0, r, SL), bx(p, l, 1.0 - SL, r, 1.0)), 0.13); return max(d, max(-p.y, p.y - 1.0)); }
float slab(vec2 p, float d, float l, float r, float y) { return max(sm(d, bx(p, l, y, r, y + SL), 0.10), max(-p.y, p.y - 1.0)); }
float dia(vec2 p, vec2 a, vec2 b, float w) { float t = (p.y - a.y) / (b.y - a.y), s = (b.x - a.x) / (b.y - a.y); float d = (abs(p.x - mix(a.x, b.x, t)) - w) / sqrt(1.0 + s * s); return max(d, max(min(a.y, b.y) - p.y, p.y - max(a.y, b.y))); }
float cap(vec2 p, vec2 a, vec2 b, float ra, float rb) { vec2 e = b - a; float h = clamp(dot(p - a, e) / dot(e, e), 0.0, 1.0); return length(p - a - e * h) - mix(ra, rb, h); }
const int SN = 33; const vec3 SP[SN] = vec3[SN](vec3(0.500, 0.285, 0.052), vec3(0.488, 0.224, 0.063), vec3(0.470, 0.170, 0.075), vec3(0.434, 0.134, 0.089), vec3(0.390, 0.112, 0.100), vec3(0.347, 0.102, 0.103), vec3(0.300, 0.102, 0.103), vec3(0.246, 0.110, 0.103), vec3(0.195, 0.130, 0.102), vec3(0.155, 0.165, 0.102), vec3(0.128, 0.210, 0.102), vec3(0.119, 0.259, 0.103), vec3(0.125, 0.310, 0.105), vec3(0.147, 0.356, 0.105), vec3(0.185, 0.400, 0.105), vec3(0.243, 0.444, 0.106), vec3(0.310, 0.490, 0.108), vec3(0.377, 0.539, 0.108), vec3(0.435, 0.590, 0.108), vec3(0.474, 0.645, 0.107), vec3(0.495, 0.700, 0.105), vec3(0.496, 0.755, 0.103), vec3(0.480, 0.805, 0.102), vec3(0.448, 0.848, 0.102), vec3(0.405, 0.880, 0.102), vec3(0.354, 0.896, 0.103), vec3(0.300, 0.900, 0.103), vec3(0.250, 0.897, 0.102), vec3(0.205, 0.885, 0.098), vec3(0.166, 0.861, 0.088), vec3(0.135, 0.825, 0.075), vec3(0.119, 0.771, 0.064), vec3(0.108, 0.710, 0.052));
float glyph(int i, vec2 p)
{
    if (i == 0) { float d = min(stem(p, 0.18, 0.095, 0.0, 0.36), stem(p, 0.58, 0.095, 0.40, 0.76)); return min(d, bx(p, 0.18, 0.44, 0.58, 0.56)); }
    if (i == 1) return max(rb(p, vec2(0.32, 0.5), vec2(0.32, 0.5), 0.27), -rb(p, vec2(0.32, 0.5), vec2(0.135, 0.285), 0.12));
    if (i == 2) return min(min(dia(p, vec2(0.345, 1.0), vec2(0.515, 0.13), 0.062), dia(p, vec2(0.525, 0.13), vec2(0.70, 1.0), 0.105)), min(slab(p, dia(p, vec2(0.17, 0.0), vec2(0.345, 1.0), 0.105), 0.0, 0.36, 0.0), slab(p, dia(p, vec2(0.70, 1.0), vec2(0.87, 0.0), 0.062), 0.69, 1.04, 0.0)));
    if (i == 3) { float a = max(rb(p, vec2(0.34, 0.5), vec2(0.34, 0.5), 0.27), 0.09 - p.x), b = max(rb(p, vec2(0.36, 0.5), vec2(0.13, 0.285), 0.12), 0.28 - p.x); a = min(a, bx(p, 0.09, 0.0, 0.42, 1.0)); b = min(b, bx(p, 0.28, 0.215, 0.36, 0.785)); float d = max(a, -b); return min(d, min(bx(p, 0.0, 0.0, 0.3, SL), bx(p, 0.0, 1.0 - SL, 0.3, 1.0))); }
    if (i == 4) return min(slab(p, bx(p, 0.325, 0.56, 0.515, 1.0), 0.21, 0.63, 1.0 - SL), min(slab(p, dia(p, vec2(0.16, 0.0), vec2(0.43, 0.62), 0.105), 0.0, 0.36, 0.0), slab(p, dia(p, vec2(0.68, 0.0), vec2(0.42, 0.62), 0.066), 0.49, 0.84, 0.0)));
    if (i == 5) { float d = 9.0; for (int k = 0; k + 1 < SN; k++) d = min(d, cap(p, SP[k].xy, SP[k + 1].xy, SP[k].z, SP[k + 1].z)); return min(d, min(bx(p, 0.470, 0.0, 0.570, 0.35), bx(p, 0.040, 0.65, 0.140, 1.0))); }
    if (i == 6) return stem(p, 0.19, 0.095, 0.0, 0.38);
    float a = slab(p, slab(p, bx(p, 0.105, 0.0, 0.215, 1.0), 0.0, 0.26, 0.0), 0.0, 0.32, 1.0 - SL), b = slab(p, slab(p, bx(p, 0.79, 0.0, 0.98, 1.0), 0.82, 1.06, 0.0), 0.71, 1.06, 1.0 - SL); return min(min(a, b), min(dia(p, vec2(0.17, 0.0), vec2(0.53, 0.84), 0.115), dia(p, vec2(0.87, 0.0), vec2(0.53, 0.84), 0.066)));
}
const float AT[8] = float[8](0.0, 0.80, 1.47, 2.55, 3.26, 4.14, 4.79, 5.21), WD[8] = float[8](0.76, 0.64, 1.04, 0.68, 0.84, 0.61, 0.38, 1.06); const float ALL = 6.27;
vec2 bent(vec2 p) { float x = p.x / q.F.z, t = x / (ALL * 0.5); return vec2(x + ALL * 0.5, p.y / q.F.z / (1.0 + 0.30 * t * t)); }
float word(vec2 p) { vec2 b = bent(p); float d = 9.0; for (int i = 0; i < 8; i++) if (b.x > AT[i] - 0.14 && b.x < AT[i] + WD[i] + 0.14) d = min(d, glyph(i, b - vec2(AT[i], 0.0))); return d * q.F.z; }

// ---- the country
float butte(float x, float c, float w, float h, float s) { float d = abs(x - c) - w, top = 1.0 - 0.13 * smoothstep(0.42, 0.46, vn(vec2((x - c) / (w * 0.42) + 3.0, h * 90.0))) - 0.07 * smoothstep(0.55, 0.58, vn(vec2((x - c) / (w * 0.17), h * 70.0))); return h * max(top * (1.0 - smoothstep(0.0, s * 0.8, d)), 0.44 * (1.0 - smoothstep(-s, s * 3.4, d))); }
float far(float x) { float j = (vn(vec2(x * 60.0, 1.0)) - 0.5) * 0.012; return max(max(butte(x + j, -0.60, 0.13, 0.082, 0.030), butte(x + j, 0.36, 0.075, 0.064, 0.022)), max(butte(x + j, 0.60, 0.045, 0.094, 0.02), butte(x + j, 1.05, 0.20, 0.080, 0.03))) + 0.010 + 0.006 * vn(vec2(x * 22.0, 7.0)) + 0.0016 * vn(vec2(x * 210.0, 3.0)); }
float near(float x) { float j = (vn(vec2(x * 46.0, 4.0)) - 0.5) * 0.018; return max(butte(x + j, -0.93, 0.19, 0.170, 0.040), max(butte(x + j, 0.845, 0.075, 0.142, 0.028), butte(x + j, 1.42, 0.16, 0.190, 0.04))) + 0.004 + 0.010 * vn(vec2(x * 13.0, 2.0)) + 0.0025 * vn(vec2(x * 170.0, 5.0)); }
float ridge(float x) { float a = (x - q.F.x) / (0.27 * q.F.z / 0.150), k = smoothstep(0.60 * q.A.x, q.A.x, x), u = q.F.z / 150.0; return q.F.y - 52.0 * u * exp(-a * a) - 26.0 * u * k * k + 7.0 * u * sin(x / (0.13 * q.F.z / 0.150) + 1.0); }

void main()
{
    vec2 p = gl_FragCoord.xy; float W = q.A.x, H = q.A.y, S = q.A.z, T = q.A.w, M = q.F.z / 0.150;
    float blot = fbm(p / (190.0 * S)), fib = vn(vec2(p.x / (2.1 * S), p.y / (13.0 * S))) + vn(vec2(p.x / (15.0 * S), p.y / (1.9 * S))) - 1.0, grain = hash(p);
    vec3 paper = PAPER * (1.0 + (blot - 0.5) * 0.13 + fib * 0.022 + (grain - 0.5) * 0.028); paper -= vec3(0.10, 0.12, 0.13) * smoothstep(0.62, 0.80, fbm(p / (60.0 * S) + 9.0)) * 0.30; vec2 rim = min(p, vec2(W, H) - p) / (46.0 * S); paper *= 1.0 - 0.13 * (exp(-rim.x) + exp(-rim.y)); paper = mix(PAPER, paper, smoothstep(0.0, 0.5, T)); // it takes over from the plain sheet the window opened with
    float go = smoothstep(0.0, 0.09 * W, q.B.x - p.x), pit = max(3.4, 4.7 * S), w = (vn(p / (47.0 * S)) - 0.5) * 2.2 * S; // the ink comes with the roller, from left to right

    // the sky: ruled lines that give way to the clouds, and rays
    vec2 s = p - q.D.yz; float R = q.D.w, r = length(s) / R, up = (q.D.x - p.y) / M, ang = atan(s.y, s.x); vec2 cp = vec2((p.x + T * 5.0 * S) / (330.0 * S), p.y / (58.0 * S)); float n0 = fbm(cp), n1 = fbm(cp + vec2(0.06, 0.24));
    float cs = (p.y + w + (n0 - 0.5) * 34.0 * S) / pit, ns = fwidth(cs), ray = smoothstep(0.44, 0.56, vn(vec2(ang * 9.0 + 0.4, 3.0 + T * 0.05))), cl = smoothstep(0.52, 0.66, n0) * smoothstep(0.02, 0.10, up), k = 0.17 + 0.25 * smoothstep(1.2, 5.5, r);
    k += (0.10 - ray * 0.27) * smoothstep(6.0, 1.3, r); k = mix(k, clamp(0.36 + (n1 - n0) * 2.6, 0.05, 0.66), cl * 0.9); k *= mix(0.10, 1.0, smoothstep(0.05, 0.42, (p.y - q.C.y) / H)); k *= smoothstep(1.02, 1.5, r); k *= 1.0 - 0.85 * smoothstep(1.35, 0.75, length((p - vec2(W * 0.5, q.C.y + 0.300 * H)) / (M * vec2(0.36, 0.045)))); float jag = (vn(vec2(p.x / (9.0 * S), floor(cs) * 7.0)) - 0.5) * 0.16; float ink = lines(cs, ns, k + jag * k * 1.6);
    float dawn = exp(-max(up, 0.0) * 5.2) * 0.85, och = dawn * (0.82 + 0.3 * (grain - 0.5)), red = 0.30 * cl * exp(-abs(r - 1.2) * 0.45) * smoothstep(0.0, 0.10, n0 - n1);
    // the sun is a block of its own, and never quite where the black one expects it
    float sun = over((R - length(s - vec2(1.6, 1.2) * S))); red = mix(red, 1.0, sun); och *= 1.0 - sun; ink = max(ink * (1.0 - sun), sun * lines(cs, ns, 0.40 * smoothstep(0.0, 1.0, s.y / R)));

    // tablelands, two deep
    float x = (p.x - W * 0.5) / M; vec2 cv = vec2((p.x + w * 1.6) / (pit * 0.92), (p.x * 0.42 * sign(x) + p.y + w) / pit); vec2 nv = fwidth(cv);
    float hf = far(x), df = p.y - (q.D.x - hf * M); float inF = clamp(df / max(1.0, fwidth(df)) + 0.5, 0.0, 1.0) * step(p.y, q.D.x + 1.0); if (inF > 0.0) { float t = up / hf, g = vn(vec2(x * 95.0, 1.0)); float kf = t > 0.46 ? 0.20 + 0.34 * g : 0.18; float i2 = t > 0.46 ? lines(cv.x, nv.x, kf) : lines(cs, ns, 0.20 + 0.12 * g); i2 = max(i2, 1.0 - smoothstep(0.6 * S, 1.7 * S, df)); ink = mix(ink, i2, inF); red *= 1.0 - inF; och = mix(och, 0.45, inF); }
    float hn = near(x), dn = p.y - (q.D.x - hn * M); float inN = clamp(dn / max(1.0, fwidth(dn)) + 0.5, 0.0, 1.0) * step(p.y, q.D.x + 1.0); if (inN > 0.0) { float t = up / hn, g = vn(vec2(x * 62.0, up * 9.0)); float kn = 0.34 + 0.52 * (g - 0.25) + 0.25 * smoothstep(0.90, 0.97, t) ; float i2 = t > 0.46 ? lines(cv.x, nv.x, clamp(kn, 0.10, 0.86)) : lines(cv.y, nv.y, 0.34 + 0.25 * (g - 0.5)); i2 = max(i2, 1.0 - smoothstep(0.8 * S, 2.2 * S, dn)); ink = mix(ink, i2, inN); red *= 1.0 - inN; och = mix(och, 0.30, inN); }

    // the plain, with the river coming down it
    if (p.y > q.D.x)
    {
        float v = p.y - q.D.x, V = v / M, p0 = pit * 0.80, g = 0.017, v2 = v + w * 0.4 + (vn(vec2(p.x / (190.0 * S), v / (64.0 * S))) - 0.5) * v * 0.22; float c = log(1.0 + g * v2 / p0) / g, n = 1.0 / (p0 + g * v2) * 1.1; float a2 = (p.x - q.D.y) / (v + 0.03 * M), tone = 0.20 + 0.34 * (fbm(vec2(p.x / (210.0 * S), v / (26.0 * S))) - 0.32) + 0.16 * smoothstep(0.48, 0.66, vn(vec2(a2 * 1.7, 3.0))) + 0.5 * V; tone -= 0.18 * exp(-abs(p.x - q.D.y) / (0.10 * M + v));
        ink = lines(c, n, clamp(tone, 0.06, 0.8)); red = 0.0; och = 0.62 * exp(-V * 7.0) + 0.10;
        float lv = log(1.0 + V * 26.0), mid = q.D.y + M * (0.03 + 0.62 * V) * sin(lv * 5.2 + 0.2) + M * 0.10 * V, wide = M * (0.0035 + 0.17 * V) * (1.0 + 0.5 * cos(lv * 5.2 + 0.2) * cos(lv * 5.2 + 0.2)), e = wide - abs(p.x - mid) + (vn(vec2(p.x / (21.0 * S), p.y / (5.0 * S))) - 0.5) * 24.0 * S * V * 3.0; if (e > -4.0 * S) { float row = floor(c), sh = vn(vec2(p.x / (34.0 * S + v * 0.6) + row * 5.3, row * 1.7 + T * 0.8)), on = over(e); float f = on * smoothstep(1.5, 0.3, abs(p.x - q.D.y) / (R * (0.6 + 2.2 * V))) * smoothstep(0.40, 0.50, sh); ink = mix(ink, lines(c, n, 0.50 * smoothstep(0.52, 0.72, sh)), on); ink = max(ink, over(0.9 * S + V * 3.4 * S - abs(e))); red = f * lines(c + 0.5, n, 0.62); och = mix(och, 0.10, on); }
    }

    // the two banks the bridge stands between
    float bl = q.E.z + max(0.0, p.x - q.E.x) * 1.15, br = q.E.z + max(0.0, q.E.y - p.x) * 1.15, by = min(bl, br) + (vn(vec2(p.x / (11.0 * S), 2.0)) - 0.5) * 7.0 * S * step(1.0, min(bl, br) - q.E.z), fl = q.E.w + (vn(vec2(p.x / (60.0 * S), 9.0)) - 0.35) * 13.0 * S; float inB = over(p.y - by) * over(fl - p.y);
    if (inB > 0.0) { float t = (p.y - q.E.z) / (q.E.w - q.E.z); float i2 = lines(cv.y * 0.95, nv.y, 0.66 - 0.30 * t + 0.4 * (vn(p / (17.0 * S)) - 0.5)); i2 = max(i2, 1.0 - smoothstep(1.0 * S, 3.0 * S, p.y - by)); ink = mix(ink, i2, inB); red *= 1.0 - inB; och = mix(och, 0.22, inB); }

    // the ground under the rider: nearly all ink
    float yr = ridge(p.x), inR = over(p.y - yr); if (inR > 0.0) { float c = (p.y - yr * 0.72 + w * 2.0) / (pit * 1.45), n = fwidth(c); float i2 = 1.0 - (1.0 - lines(c, n, 0.80 + 0.5 * (vn(vec2(p.x / (26.0 * S), floor(c) * 3.0)) - 0.5))) * smoothstep(5.0 * S, 16.0 * S, p.y - yr); ink = mix(ink, i2, inR); red *= 1.0 - inR; och = mix(och, 0.0, inR); }

    // the lettering
    if (q.B.z > 0.0 && p.y < q.F.w + q.F.z * 1.62)
    {
        vec2 l = vec2(p.x - W * 0.5, p.y - q.F.w); float L = q.F.z, d = word(l); vec2 v = vec2(0.060, 0.066) * L; float e = d; for (int i = 1; i <= 7; i++) e = min(e, word(l - v * float(i) / 7.0)); float gap = 0.020 * L, a = q.B.z;
        float clear = over(gap + 1.5 * S - e) * a; ink *= 1.0 - clear; och *= 1.0 - clear; red *= 1.0 - clear; float shade = over(-e) * over(d - gap) * a; red = max(red, shade); ink = max(ink, shade * lines((p.x + p.y) / (pit * 0.8), 1.414 / (pit * 0.8), 0.34));
        float face = over(-d), cut = over(abs(d + 0.040 * L) - 0.0085 * L); ink = max(ink, face * cut * a);
    }

    float ins = min(min(p.x - q.C.x, q.C.z - p.x), min(p.y - q.C.y, q.C.w - p.y)) - 6.0 * S, in1 = over(ins); ink *= in1; red *= in1; och *= in1;
    vec3 c = paper; c = mix(c, c * OCHRE / PAPER, och * go * 0.9); c = mix(c, RED * (0.94 + 0.12 * grain), red * go * 0.93); float rub = 0.90 + 0.10 * smoothstep(0.15, 0.55, fbm(p / (7.0 * S))); c = mix(c, INK, clamp(ink, 0.0, 1.0) * go * rub);
    c *= 1.0 - 0.30 * step(q.B.x, p.x) * exp(min(0.0, q.B.x - p.x) / (26.0 * S)); o = vec4(c, q.B.y);
}
""";
}

/// <summary>A picture brought to exactly the size it is shown at, so that a large one does not fall apart into dots.</summary>
sealed class Stamp
{
    public GpuImage Img; public ImTextureRef Tex; public int Wide, High; public sealed record Plate(byte[] Px, int W, int H);
    public static Plate Read(string name) { var file = Path.Combine(AppContext.BaseDirectory, "Assets", name); if (!File.Exists(file)) return null; using var px = Stb.Load(file, 4); return new(px.AsSpan().ToArray(), px.Width, px.Height); }
    public void Draw(ImDrawListPtr d, float x, float y, float a = 1) { x = MathF.Round(x); y = MathF.Round(y); d.AddImage(Tex, new(x, y), new(x + Wide, y + High), new(0, 0), new(1, 1), Ink.C(0xFFFFFF, a)); }
    /// <summary>Every new dot is the mean of the old ones it covers.</summary>
    public static byte[] Shrink(Plate p, int w, int h)
    {
        var o = new byte[w * h * 4]; Parallel.For(0, h, y =>
        {
            int y0 = y * p.H / h, y1 = Math.Max(y0 + 1, (y + 1) * p.H / h); for (var x = 0; x < w; x++) { int x0 = x * p.W / w, x1 = Math.Max(x0 + 1, (x + 1) * p.W / w); long r = 0, g = 0, b = 0, a = 0; for (var j = y0; j < y1; j++) for (var i = x0; i < x1; i++) { var k = (j * p.W + i) * 4; var q = p.Px[k + 3]; r += p.Px[k] * q; g += p.Px[k + 1] * q; b += p.Px[k + 2] * q; a += q; } var t = (y * w + x) * 4; if (a > 0) { o[t] = (byte)(r / a); o[t + 1] = (byte)(g / a); o[t + 2] = (byte)(b / a); } o[t + 3] = (byte)(a / ((y1 - y0) * (x1 - x0))); }
        }); return o;
    }
}

/// <summary>What Windows has to be asked for by name: an empty sheet in the window before there is a card to draw with, and the buttons of a gamepad.</summary>
static unsafe class Blank
{
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int L, T, R, B; }
    [DllImport("user32.dll")] static extern nint GetDC(nint w); [DllImport("user32.dll")] static extern int ReleaseDC(nint w, nint dc); [DllImport("user32.dll")] static extern int FillRect(nint dc, in Rect r, nint brush); [DllImport("user32.dll")] static extern int GetClientRect(nint w, out Rect r); [DllImport("gdi32.dll")] static extern nint CreateSolidBrush(uint c); [DllImport("gdi32.dll")] static extern int DeleteObject(nint o); [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint w, int what, in int v, int size); [DllImport("xinput1_4.dll")] static extern int XInputGetState(int pad, ulong* state);
    /// <summary>Keeps the window off the screen while it is put up and painted, so that nobody sees it white.</summary>
    public static void Hide(GlfwWindow w, bool on) { if (OperatingSystem.IsWindows()) try { DwmSetWindowAttribute((nint)w.GetWin32Window(), 13, on ? 1 : 0, 4); } catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { } }
    /// <summary>One colour, and if asked the empty frame the engraving will be printed in.</summary>
    public static void Lay(GlfwWindow w, uint colour, bool frame)
    {
        if (!OperatingSystem.IsWindows()) return; var h = (nint)w.GetWin32Window(); var dc = GetDC(h); if (dc == 0) return; GetClientRect(h, out var r); void Fill(float x0, float y0, float x1, float y1, uint c) { var b = CreateSolidBrush(Ink.C(c, 0)); FillRect(dc, new Rect { L = (int)MathF.Round(x0), T = (int)MathF.Round(y0), R = (int)MathF.Round(x1), B = (int)MathF.Round(y1) }, b); DeleteObject(b); }
        Fill(0, 0, r.R, r.B, colour); if (frame && r.B > 0) foreach (var (x0, y0, x1, y1, t, c) in Handbill.Rules(r.R, r.B)) { Fill(x0, y0, x1, y0 + t, c); Fill(x0, y1 - t, x1, y1, c); Fill(x0, y0, x0 + t, y1, c); Fill(x1 - t, y0, x1, y1, c); } ReleaseDC(h, dc);
    }
    /// <summary>Is a button down on any gamepad? Asking is slow where none is plugged in, so it is done on a thread of its own.</summary>
    public static bool Pad() { if (!OperatingSystem.IsWindows()) return false; var s = stackalloc ulong[2]; try { for (var i = 0; i < 4; i++) if (XInputGetState(i, s) == 0 && (ushort)(s[0] >> 32) != 0) return true; } catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { } return false; }
}

/// <summary>What the splash screen needs from the renderer before the renderer is ready itself.</summary>
public sealed unsafe partial class Renderer
{
    /// <summary>The letters on the pages need a sampler, and they are wanted before Init has been. Init makes its own later.</summary>
    public void Early() => _linear = Sampler(VkFilter.Linear, false);
}

/// <summary>Getting the game ready behind the splash screen, and the change from there to the title page.</summary>
public sealed partial class App
{
    const float Read = 2.6f, Least = 2.0f, SlideIn = 0.65f, Melt = 1.5f; // seconds: to read it, for the printer's mark, for the title page to come in, and for the engraving to go
    Handbill _bill; Stamp.Plate _mark; Stamp _corner; bool _posed, _imprint; volatile bool _pressed; float _slid = 1, _laid, _near, _aired, _peep = 2; string _step = "Damping the paper";

    // ------------------------------------------------------------------ loading

    /// <summary>
    /// Brings the game up behind the splash screen. The window with an empty sheet comes first, then the card, then the engraving, and from
    /// then on there is a new picture at every beat: what can be done elsewhere is done on other threads, and the rest in small pieces between two pictures.
    /// </summary>
    void Unfold(int w, int h)
    {
        Thread.CurrentThread.Priority = ThreadPriority.Highest; Raise(w, h, true, false); Blank.Hide(Win, true); if (Set.Full) Fullscreen(true); void Lay() => Blank.Lay(Win, Ink.Sheet, true); Win.Visible = true; Lay(); Blank.Hide(Win, false); Win.OnRefresh += _ => { if (Dev == null) Lay(); }; Heedful();
        var cut = Task.Run(Handbill.Cut); var card = Task.Run(() => new Gpu(Win, Proofing) { VSync = true }); _ = Task.Run(Rehearse); _pace = new(Course[0].say, 0, Course[1].at); Make(Random.Shared.Next(1, 999999), World.Least, false); var mark = Task.Run(() => Stamp.Read("LOGO_BRUTAL_BLK.png"));
        while (!card.IsCompleted || !cut.IsCompleted) { Glfw.WaitEventsTimeout(0.008); if (Win.ShouldClose) Environment.Exit(0); } Dev = card.GetAwaiter().GetResult(); Win.OnFramebufferSize += (_, _) => Dev.MarkSwapchainDirty();
        Type(); Ink.Italic = Italic; R = new Renderer(Dev); R.Early(); Dev.Soft = true; _glfw = new GlfwBackend(Win, GlfwBackend.ClientApi.Vulkan); _bill = new Handbill(Dev, cut.GetAwaiter().GetResult()); Pens(_bill.Pass);
        var models = Task.Run(() => new Models(R)); var cloth = Task.Run(Weave); var sound = Task.Run(() => new Sound()); _step = "Whittling people and horses"; Meanwhile(mark); _mark = mark.Result; Meanwhile(models); M = models.Result; _near = 0.45f;
        _step = "Mixing the light"; for (uint c = 32; c < 256; c += 16) { var from = c; Impress(() => { var baked = Head.GetFontBaked(64); for (var i = from; i < from + 16; i++) baked.FindGlyph(i); }); } Impress(() => T = new Glyphs(Head, 64)); R.Aside = work => Meanwhile(Task.Run(work)); R.Init(T.Px, Glyphs.W, Glyphs.H); R.Aside = null; _near = 0.8f; Impress(); _step = "Tuning the saloon piano"; Meanwhile(cloth); Dress(cloth.Result); Impress(); Scene = new Scene(R, M, T); Impress(); Meanwhile(sound); _sound = sound.Result; Pen(); _near = 1; Impress(); _bill.Drop();
    }
    /// <summary>Any key, click or button is remembered from the moment there is a window, whether or not there is anything to skip yet.</summary>
    void Heedful()
    {
        Win.OnKey += (_, k, _, how, _) => { if (how == GlfwKeyAction.Press && k is not (GlfwKey.F11 or GlfwKey.F12 or GlfwKey.PrintScreen or GlfwKey.LeftAlt or GlfwKey.RightAlt or GlfwKey.LeftSuper or GlfwKey.RightSuper or GlfwKey.Unknown)) _pressed = true; }; Win.OnMouseButton += (_, _, how, _) => { if (how == GlfwButtonAction.Press) _pressed = true; };
        new Thread(() => { while (!_pressed && At == Stage.Splash) { if (Blank.Pad()) _pressed = true; Thread.Sleep(40); } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "gamepad" }.Start();
    }
    /// <summary>For tests: has the driver's own checks look over what the splash screen does.</summary>
    static bool Proofing => Environment.GetEnvironmentVariable("HOWDYSIM_VALIDATE") == "1";
    /// <summary>Keeps the pictures coming until something on another thread is done. What went wrong there goes wrong here, where the crash report is written.</summary>
    void Meanwhile(Task t) { while (!t.IsCompleted) Impress(); t.GetAwaiter().GetResult(); }
    /// <summary>
    /// Has the splash screen turned into machine code while the card is starting, so that its first picture does not have to wait for it, and after that what draws the title
    /// page and the first street, in the order they are needed. <see cref="Warmup"/> does the rest of the game in its own time.
    /// </summary>
    static void Rehearse()
    {
        const BindingFlags All = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance; string[] first = [nameof(Impress), nameof(Engrave), nameof(Letters), nameof(Meanwhile), nameof(Type), nameof(Pens), nameof(Beat), nameof(Even), nameof(Press), nameof(Hands), nameof(Dress), nameof(Turn), nameof(Screen), nameof(Title), nameof(Unveil), nameof(Notes), nameof(Enter)];
        void Learn(Type t, string[] only = null) { foreach (var m in t.GetMethods(All)) if ((only == null || only.Contains(m.Name)) && !m.IsAbstract && !m.ContainsGenericParameters) try { RuntimeHelpers.PrepareMethod(m.MethodHandle); } catch (Exception) { /* then when it is first used */ } if (only == null) foreach (var n in t.GetNestedTypes(All)) if (!n.ContainsGenericParameters) Learn(n); }
        Learn(typeof(Handbill)); Learn(typeof(Stamp)); Learn(typeof(App), first); foreach (var t in new[] { typeof(Ink), typeof(Scene), typeof(Renderer), typeof(Houses), typeof(Figures), typeof(View), typeof(Mb), typeof(Wreck) }) Learn(t);
    }

    /// <summary>One picture of the splash screen, drawn without the renderer.</summary>
    void Impress(Action also = null)
    {
        var open = Dev.BeginFrame(out var cmd, out var image); if (open) _bill.Fit(); Glfw.PollEvents(); if (Win.ShouldClose) { Dev.Device.WaitIdle(); Environment.Exit(0); } Dt = Beat(); _glfw.NewFrame(); _vk.NewFrame(); ImGui.NewFrame(); ImString.SharedStorage.Reset(); also?.Invoke(); var z = ImGui.GetIO().DisplaySize; Ink.Frame(z.X, z.Y, Dt, 1); Hands(); Engrave(); ImGui.Render(); if (!open) { Thread.Sleep(8); return; }
        Letters(); _bill.Print(cmd, c => _vk.RenderDrawData(ImGui.GetDrawData(), c)); Dev.EndFrame(image, _bill.Target);
    }
    (byte[] paper, Stamp.Plate logo) Weave() => (Ink.MakePaper(1024), Stamp.Read("LOGO_BRUTAL_WHT.png"));

    // ------------------------------------------------------------------ the sheet, and what comes after it

    /// <summary>
    /// Moves the engraving on by one picture and draws it behind everything else. Once the game can be played the title page slides in over it;
    /// the train goes on behind that until the town is there to be seen, and then the engraving melts into it.
    /// </summary>
    void Engrave()
    {
        if (At is not (Stage.Splash or Stage.Title)) { Fold(); return; } var z = ImGui.GetIO().DisplaySize; if (!_posed)
        {
            var q = _pace; if (_making == null) _laid = 1; else { _laid = MathF.Max(_laid, q.From); _laid += (q.To - _laid) * (1 - MathF.Exp(-Dt / 1.6f)); } _bill.Done = MathF.Max(_bill.Done, 0.4f * _near + 0.6f * _laid); _bill.Doing = _near < 1 ? _step + "..." : _making != null ? q.Text + "..." : _bill.At < 0.985f ? "Coming into the station..." : "The train is in."; _bill.Step(Dt, z.X, z.Y);
            if (At == Stage.Splash) { if (_near >= 1 && (_bill.T >= Read || _pressed && _bill.Shown >= Least - SlideIn)) { At = Stage.Title; _stageT = 0; _slid = 0; } } else { _slid = MathF.Min(1, _slid + Dt / SlideIn); _bill.Words = MathF.Max(0, _bill.Words - Dt / 0.4f); }
            if (W != null) { _peep = MathF.Min(30, _peep + MathF.Min(Dt, 0.03f) * 32); Scene.Zoom = Scene.ZoomTo = _peep; } // the first look at a street has all its houses made: behind the sheet the eye opens slowly, so that it is a few of them for each picture
            if (W != null && _slid >= 1 && _peep >= 30 && At == Stage.Title) { _aired += Dt; if (_bill.Proof != null) { _bill.Alpha -= Dt / Melt; if (_bill.Alpha <= 0) { Fold(); return; } } else if (_bill.Shown >= Least && (_bill.At >= 0.99f && _aired > 0.5f || _aired > 2.5f)) _bill.Pull = true; }
        }
        if (_mark != null && _bill.MarkWide > 0 && _bill.Mark?.Wide != _bill.MarkWide) Press(ref _bill.Mark, _mark, _bill.MarkWide); _bill.Draw(ImGui.GetBackgroundDrawList());
    }
    /// <summary>Makes a stamp of the logo at the size asked for, in place of the one there was.</summary>
    void Press(ref Stamp s, Stamp.Plate p, int wide) { Scrap(ref s); var high = (int)MathF.Round((float)wide * p.H / p.W); var img = Dev.CreateTexture(wide, high, VkFormat.R8G8B8A8UNorm, Stamp.Shrink(p, wide, high)); s = new Stamp { Img = img, Wide = wide, High = high, Tex = _vk.AddTexture(R.Linear, img.View, VkImageLayout.ShaderReadOnlyOptimal) }; }
    void Scrap(ref Stamp s) { if (s is { } old) Dev.Later(() => { _vk.RemoveTexture(old.Tex); Dev.DestroyImage(old.Img); }); s = null; }
    void Fold() { Scrap(ref _bill.Mark); Scrap(ref _bill.Proof); _bill.Pulp(); _bill = null; _slid = 1; _mark = null; }
    ImTextureRef Hang(GpuImage p) => _vk.AddTexture(R.Linear, p.View, VkImageLayout.ShaderReadOnlyOptimal);

    /// <summary>With the splash screen switched off the printer's mark is on a slip of paper in the corner of the title page instead.</summary>
    void Imprint()
    {
        _mark ??= Stamp.Read("LOGO_BRUTAL_BLK.png"); if (_mark == null) return; var z = ImGui.GetIO().DisplaySize; var s = Ink.S; var wide = (int)MathF.Round(250 * s); if (_corner?.Wide != wide) Press(ref _corner, _mark, wide); float w = wide + 44 * s, h = _corner.High + 38 * s, x = z.X - w - 26 * s, y = z.Y - h - 26 * s; var d = ImGui.GetBackgroundDrawList(); Ink.Sheet_(d, x, y, w, h, 1, false); d.AddRect(Ink.F(x + 6 * s, y + 6 * s), Ink.F(x + w - 6 * s, y + h - 6 * s), Ink.C(Ink.Black, 0.6f), 0, default, MathF.Max(1, 1.3f * s)); _corner.Draw(d, x + (w - _corner.Wide) / 2, y + (h - _corner.High) / 2);
    }

    /// <summary>
    /// For scripts. "splash T [P]" is the sheet T seconds after the start with so much loaded; "title" after that puts the title page over it, and a number after "title" says how much of the
    /// engraving is still there. "splash slip" is the title page with the splash screen switched off, "splash off" ends it. It holds still until it is told otherwise.
    /// </summary>
    void ProofSheet(string[] a)
    {
        _posed = _imprint = false; if (a[1] is "off" or "slip") { if (_bill != null) Fold(); _imprint = a[1] == "slip"; _ui = true; At = Stage.Title; Page = Leaf.None; if (_pen == null) Pen(); return; } var t = N(a[1]); var p = a.Length > 2 ? N(a[2]) : Mx.Sat(t / 6); var k = Array.IndexOf(a, "title"); _bill ??= new Handbill(Dev, Handbill.Cut()); _mark ??= Stamp.Read("LOGO_BRUTAL_BLK.png"); _bill.Restart();
        for (var x = 0f; x < t; x += 1 / 60f) { _bill.Done = p * Mx.Sat((x + 0.6f) / t); _bill.Step(1 / 60f, Dev.SwapWidth, Dev.SwapHeight); } _bill.Done = p; _bill.Doing = p >= 1 ? "The train is in." : Course[Math.Clamp((int)(p * Course.Length), 0, Course.Length - 1)].say + "..."; _bill.Words = k > 0 ? 0 : 1; _bill.Alpha = k > 0 && k + 1 < a.Length ? N(a[k + 1]) : 1; Scrap(ref _bill.Proof); _posed = true; _ui = true; At = k > 0 ? Stage.Title : Stage.Splash; Page = Leaf.None; _stageT = 0; if (_pen == null) Pen(); if (_bill.Alpha < 1) { Frames(3); _bill.Pull = true; Frames(1); }
    }
}
