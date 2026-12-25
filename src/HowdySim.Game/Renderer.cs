using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.Numerics;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using HowdySim.Sim;

namespace HowdySim.Game;

[StructLayout(LayoutKind.Sequential, Pack = 4)] public struct Inst { public Vector4 M0, M1, M2; public uint Tint; public float Lit, Fade, Id; }
[StructLayout(LayoutKind.Sequential, Pack = 4)] public struct Puff { public Vector3 P; public float R; public Vector4 C; public float Spin, Kind, Glow, Stretch; }

/// <summary>A mesh with its own buffers, for things there is only one of, such as a building.</summary>
public sealed class Model { public GpuBuffer Vb, Ib, Tb; public Hull[] Trees; public int TextN; public List<(int first, int n)> Parts = new(); public int Version; }

public sealed class View
{
    public Vector3 Focus; public float HalfH = 16, Yaw = -MathF.PI / 4, Pitch = 0.72f, Aspect = 1.6f; public int W, H;
    public Vector3 Fwd, Right, Up; public float Range => 320; /// <summary>How far in front of the middle things are still drawn. The looking glass cuts away whatever stands closer.</summary>
    public float Near = 320;

    public void Solve()
    {
        float c = MathF.Cos(Pitch), s = MathF.Sin(Pitch), x = MathF.Cos(Yaw), y = MathF.Sin(Yaw);
        Fwd = new(x * c, y * c, -s); Right = new(-y, x, 0); Up = new(x * s, y * s, c);
    }

    /// <summary>A projection that squashes a box along the three axes into clip space.</summary>
    public static Matrix4x4 Ortho(Vector3 r, Vector3 u, Vector3 f, Vector3 eye, float hw, float hh, float range) => new(
        r.X / hw, -u.X / hh, f.X / (2 * range), 0,
        r.Y / hw, -u.Y / hh, f.Y / (2 * range), 0,
        r.Z / hw, -u.Z / hh, f.Z / (2 * range), 0,
        -Vector3.Dot(r, eye) / hw, Vector3.Dot(u, eye) / hh, 0.5f - Vector3.Dot(f, eye) / (2 * range), 1);

    /// <summary>For tests: when it is not zero every face moves a fifth of a millimetre toward the eye or away from it, each number another way. Nothing should look different, unless two surfaces share a place.</summary>
    public static float Jolt;
    /// <summary>For tests: slides the picture over the screen, in halves of its size.</summary>
    public static Vector2 Nudge;
    /// <summary>
    /// Where the card counts from. Two hundred kilometres out a plain number is only good to a centimetre and a half, and sums done
    /// with such numbers would crumple every model, so the card is only ever told how far things are from a point nearby. It lies
    /// on a round number, so that the wrapping ground does not care, and it moves seldom. Small maps never need it.
    /// </summary>
    public Vector2 Datum; public void Survey() { const float Far = 16384; if (World.S <= 16384) { Datum = default; return; } if (MathF.Abs(Focus.X - Datum.X) > Far * 0.75f || MathF.Abs(Focus.Y - Datum.Y) > Far * 0.75f) Datum = new(MathF.Round(Focus.X / Far) * Far, MathF.Round(Focus.Y / Far) * Far); }
    public Vector3 Here => Focus - new Vector3(Datum, 0);
    public Matrix4x4 Matrix { get { var m = Ortho(Right, Up, Fwd, Here + Fwd * (Range - Near), HalfH * Aspect, HalfH, Range); m.M41 += Nudge.X; m.M42 += Nudge.Y; return m; } }
    public Vector2 Project(Vector3 p) { var d = p - Focus; return new((Vector3.Dot(d, Right) / (HalfH * Aspect) * 0.5f + 0.5f) * W, (-Vector3.Dot(d, Up) / HalfH * 0.5f + 0.5f) * H); }

    /// <summary>Where a screen point meets the level plane at height z.</summary>
    public Vector3 Pick(float mx, float my, float z)
    {
        var p = Focus + Right * ((mx / W * 2 - 1) * HalfH * Aspect) - Up * ((my / H * 2 - 1) * HalfH);
        return p + Fwd * ((z - p.Z) / Fwd.Z);
    }
    public bool Sees(Vector3 p, float r) { var d = p - Focus; return MathF.Abs(Vector3.Dot(d, Right)) < HalfH * Aspect + r && MathF.Abs(Vector3.Dot(d, Up)) < HalfH + r; }
}

/// <summary>
/// Draws one frame: shadows, ground, everything solid, pen lines, then water, see-through buildings, signs, smoke and
/// weather, and finally bloom, colour and edge smoothing. The scene decides what is drawn; this class only knows how.
/// </summary>
public sealed unsafe partial class Renderer
{
    const int FrameVec = 8 + 16 + 128 + LampsX * LampsY / 2 + RayVec, LampsX = 48, LampsY = 30;
    const VkFormat Hdr = VkFormat.R16G16B16A16SFloat, Nrm = VkFormat.R8G8B8A8UNorm, Dep = VkFormat.D32SFloat, Ldr = VkFormat.R8G8B8A8UNorm;
    const VkImageLayout Un = VkImageLayout.Undefined, Rd = VkImageLayout.ShaderReadOnlyOptimal, Ca = VkImageLayout.ColorAttachmentOptimal, Da = VkImageLayout.DepthStencilAttachmentOptimal, Td = VkImageLayout.TransferDstOptimal;

    public readonly Gpu G; /* so far out nothing would show it */ public const float RayFar = 400; public const int ShadowFull = 4096; /* a card without shadows keeps a scrap that says light everywhere */ public int ShadowSize => _shadow?.Width ?? ShadowFull; public float Scale = 1; public bool Shadows = true;
    GpuImage _color, _normal, _depth, _shadow, _height, _ctl, _coarse, _glyph, _noise, _mirror, _bloomA, _bloomB, _ldr; public GpuImage Final; int _w, _h;
    VkSampler _linear, _wrap, _near, _cmp; public VkSampler Linear => _linear;
    VkDescriptorSetLayout _dsl; VkDescriptorPool _pool; readonly VkDescriptorSet[,] _sets = new VkDescriptorSet[Gpu.FramesInFlight, 2]; VkPipelineLayout _layout;
    VkPipeline _mesh, _meshShadow, _terrain, _ink, _water, _ghostZ, _ghost, _text, _puffs, _sky, _bright, _blurH, _blurV, _grade, _fxaa, _look, _sheen;
    /// <summary>Whether puddles, wet streets and rivers mirror what stands beside them, and how high the rivers stand.</summary>
    public bool Mirrors = true; public float River = -0.45f; bool _mirroring;
    public VkRenderPass UiPass; VkFramebuffer _uiFb;
    GpuBuffer _grid64, _grid32, _pv, _pi; int _n64, _n32;
    readonly Mb _proto = new(); readonly List<(int first, int n)> _models = new(); readonly List<List<Inst>> _batch = new(); readonly List<bool> _casts = new(), _solid = new();

    public readonly List<Vector4> LightP = new(), LightC = new(); public readonly List<Puff> Puffs = new(), Marks = new(); // marks lie flat on the ground and need no sorting
    readonly List<(Model m, int part, Inst at, bool cast)> _static = new(); readonly List<(Model m, Vector3 at, float a)> _texts = new(); readonly List<(float order, Model m, Inst at, List<int> parts)> _ghosts = new();
    readonly List<(Model m, int part, Inst at)> _glass = new();

    // what the sky is doing; the scene fills this in
    public Vector3 SunDir = new(0.4f, 0.5f, 0.75f), SunCol = new(2.2f, 2.0f, 1.7f), SkyCol = new(0.45f, 0.52f, 0.62f), GndCol = new(0.30f, 0.26f, 0.21f), FogCol = new(0.7f, 0.68f, 0.62f);
    public Vector4 Tim, Wind, Wet, Ply, Box; public Vector2 Drift; public float Vignette = 1, Hurt, Grey, Black; public int FallN, HailN; public float FallKind, Breeze = 1; public Vector2 Blown; // how far the wind has carried what is falling; how much loose cloth stirs
    public int Drawn, Tris;

    public Renderer(Gpu g) { G = g; }

    // ------------------------------------------------------------------ setting up

    public int Add(Action<Mb> build, bool cast = true)
    {
        var f = _proto.Mark; _proto.Home(); _proto.Map = null; _proto.Ranks(0, true); build(_proto);
        _models.Add((f, _proto.Mark - f)); _batch.Add(new()); _casts.Add(cast); _solid.Add(cast && Firm(f)); return _models.Count - 1;
    }

    /// <summary>Whether most of a model hides what is behind it. Leaves and grass do not.</summary>
    bool Firm(int from) { int firm = 0, all = 0; for (var i = from; i < _proto.I.Count; i += 3) { all++; if ((_proto.V[(int)_proto.I[i]].C >> 24) is not (10 or 16)) firm++; } return firm * 2 > all; }

    /// <summary>Set by whoever wants to keep the window alive meanwhile: it is handed the slow part of the setting up and has to see it done before it returns.</summary>
    public Action<Action> Aside;

    /// <summary>The parts that do not depend on which world is loaded.</summary>
    public void Init(byte[] glyphs, int gw, int gh)
    {
        _linear = Sampler(VkFilter.Linear, false); _wrap = Sampler(VkFilter.Linear, false, true); _near = Sampler(VkFilter.Nearest, false); _cmp = Sampler(VkFilter.Linear, true);
        ShadowMap();
        _height = G.CreateTexture(Win, Win, VkFormat.R32SFloat, new byte[Win * Win * 4]);
        _ctl = G.CreateTexture(Win, Win, VkFormat.R8G8B8A8UNorm, new byte[Win * Win * 4]);
        _coarse = G.CreateTexture(WinC, WinC, VkFormat.R8G8B8A8UNorm, new byte[WinC * WinC * 4]);
        _glyph = G.CreateTexture(gw, gh, VkFormat.R8UNorm, glyphs); { var luck = new Random(1886); var dots = new ushort[512 * 512]; for (var i = 0; i < dots.Length; i++) dots[i] = (ushort)luck.Next(65536); _noise = G.CreateTexture(512, 512, VkFormat.R16UNorm, MemoryMarshal.AsBytes(dots.AsSpan())); }
        _leafy = _models.Select(m => { for (var i = m.first; i < m.first + m.n; i++) if (_proto.V[(int)_proto.I[i]].C >> 24 == 10) return true; return false; }).ToArray(); _pv = G.CreateStatic<Vtx>(CollectionsMarshal.AsSpan(_proto.V), VkBufferUsageFlags.VertexBufferBit | G.ForRays); _pi = G.CreateStatic<uint>(CollectionsMarshal.AsSpan(_proto.I), VkBufferUsageFlags.IndexBufferBit | G.ForRays); _proto.V.Clear(); _proto.V.Capacity = 0; _proto.I.Clear(); _proto.I.Capacity = 0; // the card has them now
        _grid64 = Grid(64, out _n64); _grid32 = Grid(32, out _n32);

        var binds = new VkDescriptorSetLayoutBinding[13];
        for (var i = 0; i < 13; i++) binds[i] = new VkDescriptorSetLayoutBinding { Binding = i, DescriptorCount = 1, DescriptorType = i == 0 ? VkDescriptorType.UniformBufferDynamic : VkDescriptorType.CombinedImageSampler, StageFlags = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit };
        fixed (VkDescriptorSetLayoutBinding* p = binds) _dsl = G.Device.CreateDescriptorSetLayout(new VkDescriptorSetLayoutCreateInfo { BindingCount = 13, Bindings = p }, null);
        var sizes = stackalloc VkDescriptorPoolSize[2];
        sizes[0] = new VkDescriptorPoolSize { Type = VkDescriptorType.UniformBufferDynamic, DescriptorCount = 8 }; sizes[1] = new VkDescriptorPoolSize { Type = VkDescriptorType.CombinedImageSampler, DescriptorCount = 96 };
        _pool = G.Device.CreateDescriptorPool(new VkDescriptorPoolCreateInfo { MaxSets = 8, PoolSizeCount = 2, PoolSizes = sizes }, null);
        var one = new VkDescriptorSet[1];
        for (var f = 0; f < Gpu.FramesInFlight; f++) for (var k = 0; k < 2; k++)
        {
            fixed (VkDescriptorSetLayout* l = &_dsl) G.Device.AllocateDescriptorSets(new VkDescriptorSetAllocateInfo { DescriptorPool = _pool, DescriptorSetCount = 1, SetLayouts = l }, one);
            _sets[f, k] = one[0];
        }
        _layout = G.Device.CreatePipelineLayout([_dsl], [new VkPushConstantRange { StageFlags = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, Offset = new ByteSize32(0), Size = new ByteSize32(32) }], null);
        MakeUiPass(); if (Aside != null) Aside(Pipelines); else Pipelines(); Resize();
    }

    /// <summary>Sixteen bits are steps of eight millimetres over the depth it covers, a twentieth of what the comparison allows for.</summary>
    const VkFormat ShadowDep = VkFormat.D16UNorm;
    void ShadowMap() { var n = Shadows && !(RaysOn && RaySun) ? ShadowFull : 64; if (_shadow?.Width == n) return; if (_shadow != null) { G.Device.WaitIdle(); G.DestroyImage(_shadow); } _shadow = G.CreateImage(n, n, ShadowDep, VkImageUsageFlags.DepthStencilAttachmentBit | VkImageUsageFlags.SampledBit, VkImageAspectFlags.DepthBit); G.Immediate(c => Gpu.Barrier(c, _shadow.Handle, Un, Rd, VkImageAspectFlags.DepthBit)); }
    void MirrorImage()
    {
        int w = Mirrors ? _w : 64, h = Mirrors ? _h : 64; if (_mirror is { Gone: false } && _mirror.Width == w && _mirror.Height == h) return; if (_mirror is { Gone: false }) { G.Device.WaitIdle(); G.DestroyImage(_mirror); }
        _mirror = G.CreateImage(w, h, Hdr, VkImageUsageFlags.ColorAttachmentBit | VkImageUsageFlags.SampledBit, VkImageAspectFlags.ColorBit); var m = _mirror; G.Immediate(c => Gpu.Barrier(c, m.Handle, Un, Rd, VkImageAspectFlags.ColorBit));
    }
    /// <summary>The pictures only some settings need come and go with them. Between two frames only.</summary>
    public void Suit() { var (s, m) = (_shadow, _mirror); ShadowMap(); MirrorImage(); if (s != _shadow || m != _mirror) { G.Device.WaitIdle(); WriteSets(); } SuitRays(); }

    GpuBuffer Grid(int n, out int count)
    {
        var l = new List<uint>();
        for (var y = 0; y < n; y++) for (var x = 0; x < n; x++) { uint a = (uint)(y * (n + 1) + x), b = a + 1, c = a + (uint)n + 1, d = c + 1; l.AddRange([a, b, d, a, d, c]); }
        count = l.Count; return G.CreateStatic<uint>(CollectionsMarshal.AsSpan(l), VkBufferUsageFlags.IndexBufferBit);
    }

    VkSampler Sampler(VkFilter f, bool cmp, bool wrap = false) => G.Device.CreateSampler(new VkSamplerCreateInfo
    {
        MagFilter = f, MinFilter = f, AddressModeU = wrap ? VkSamplerAddressMode.Repeat : VkSamplerAddressMode.ClampToEdge, AddressModeV = wrap ? VkSamplerAddressMode.Repeat : VkSamplerAddressMode.ClampToEdge, AddressModeW = VkSamplerAddressMode.ClampToEdge,
        CompareEnable = cmp, CompareOp = VkCompareOp.LessOrEqual, MaxLod = 1,
    }, null);

    void MakeUiPass()
    {
        var att = new VkAttachmentDescription
        {
            Format = Ldr, Samples = VkSampleCountFlags._1Bit, LoadOp = VkAttachmentLoadOp.Load, StoreOp = VkAttachmentStoreOp.Store, StencilLoadOp = VkAttachmentLoadOp.DontCare,
            StencilStoreOp = VkAttachmentStoreOp.DontCare, InitialLayout = Ca, FinalLayout = VkImageLayout.TransferSrcOptimal,
        };
        var re = new VkAttachmentReference { Attachment = 0, Layout = Ca };
        var sub = new VkSubpassDescription { PipelineBindPoint = VkPipelineBindPoint.Graphics, ColorAttachmentCount = 1, ColorAttachments = &re };
        UiPass = G.Device.CreateRenderPass(new VkRenderPassCreateInfo { AttachmentCount = 1, Attachments = &att, SubpassCount = 1, Subpasses = &sub }, null);
    }

    enum Blend { None, Alpha, Multiply, Off }
    enum In { None, Mesh, Tile, Text, Puff }

    VkPipeline _first; VkPipelineCache _cache;
    /// <summary>The shader for solid things, changed for what can be seen through.</summary>
    static string GhostFs => Shaders.MeshFs.Replace(" layout(location=1) out vec4 o1;", "").Replace(" o1 = vec4(n * 0.5 + 0.5, m == 16 ? 1.0 : x.z);", "").Replace("+ em, wp), x.y);", "+ em * (pc.A.y > 0.5 ? mix(-0.28, 1.0, x.y) : 1.0), wp), pc.A.y > 0.5 && m != 8 ? clamp((x.y - 0.3) / 0.7, 0.0, 1.0) : x.y);");
    void Pipelines()
    {
        _cache = Plates.Open(G.Device);
        VkShaderModule V(string n, string src) => G.Compile(n, src, ShaderKind.VertexShader);
        VkShaderModule F(string n, string src) => G.Compile(n, src, ShaderKind.FragmentShader);
        var full = V("full.vert", Shaders.FullVs); var mv = V("mesh.vert", Shaders.MeshVs); var mf = F("mesh.frag", Shaders.MeshFs); var none = F("shadow.frag", Shaders.ShadowFs); var mg = F("ghost.frag", GhostFs);
        _mesh = Pipe(mv, mf, In.Mesh, [Hdr, Nrm], [Blend.None, Blend.None], true, true);
        _meshShadow = Pipe(mv, none, In.Mesh, [], [], true, true, true);
        _terrain = Pipe(V("terrain.vert", Shaders.TerrainVs), F("terrain.frag", Shaders.TerrainFs), In.Tile, [Hdr, Nrm], [Blend.None, Blend.None], true, true);
        _ink = Pipe(full, F("ink.frag", Shaders.InkFs), In.None, [Hdr], [Blend.Multiply], false, false, depthFmt: false);
        _water = Pipe(V("water.vert", Shaders.WaterVs), F("water.frag", Shaders.WaterFs), In.Tile, [Hdr], [Blend.Alpha], true, true);
        _first = Pipe(mv, none, In.Mesh, [Hdr, Nrm], [Blend.Off, Blend.Off], true, true);
        _ghostZ = Pipe(mv, none, In.Mesh, [Hdr], [Blend.Off], true, true);
        _ghost = Pipe(mv, mg, In.Mesh, [Hdr], [Blend.Alpha], true, false);
        _text = Pipe(V("text.vert", Shaders.TextVs), F("text.frag", Shaders.TextFs), In.Text, [Hdr], [Blend.Alpha], true, false);
        _puffs = Pipe(V("puff.vert", Shaders.PuffVs), F("puff.frag", Shaders.PuffFs), In.Puff, [Hdr], [Blend.Alpha], true, false);
        _sky = Pipe(V("sky.vert", Shaders.SkyfallVs), F("sky.frag", Shaders.SkyfallFs), In.None, [Hdr], [Blend.Alpha], true, false);
        _look = Pipe(full, F("mirror.frag", Shaders.MirrorFs), In.None, [Hdr], [Blend.None], false, false, depthFmt: false);
        _sheen = Pipe(full, F("sheen.frag", Shaders.SheenFs), In.None, [Hdr], [Blend.Alpha], false, false, depthFmt: false);
        _bright = Pipe(full, F("bright.frag", Shaders.BrightFs), In.None, [Hdr], [Blend.None], false, false, depthFmt: false);
        _blurH = Pipe(full, F("blurh.frag", Shaders.BlurFs.Replace("SRC", "BloomT")), In.None, [Hdr], [Blend.None], false, false, depthFmt: false);
        _blurV = Pipe(full, F("blurv.frag", Shaders.BlurFs.Replace("SRC", "LdrT")), In.None, [Hdr], [Blend.None], false, false, depthFmt: false);
        _grade = Pipe(full, F("grade.frag", Shaders.GradeFs), In.None, [Ldr], [Blend.None], false, false, depthFmt: false);
        _fxaa = Pipe(full, F("fxaa.frag", Shaders.FxaaFs), In.None, [Ldr], [Blend.None], false, false, depthFmt: false);
        Plates.Close(G.Device, _cache); _cache = VkPipelineCache.NullHandle; G.DropModules();
    }

    VkPipeline Pipe(VkShaderModule vs, VkShaderModule fs, In input, VkFormat[] colors, Blend[] blends, bool test, bool write, bool bias = false, bool depthFmt = true, VkPipelineLayout? lay = null)
    {
        var main = stackalloc byte[5]; "main\0"u8.CopyTo(new Span<byte>(main, 5));
        var stages = stackalloc VkPipelineShaderStageCreateInfo[2];
        stages[0] = new VkPipelineShaderStageCreateInfo { Stage = VkShaderStageFlags.VertexBit, Module = vs, Name = main };
        stages[1] = new VkPipelineShaderStageCreateInfo { Stage = VkShaderStageFlags.FragmentBit, Module = fs, Name = main };

        var b = new List<VkVertexInputBindingDescription>(); var a = new List<VkVertexInputAttributeDescription>();
        void Bind(int i, int stride, bool inst) => b.Add(new VkVertexInputBindingDescription { Binding = i, Stride = new ByteSize32((uint)stride), InputRate = inst ? VkVertexInputRate.Instance : VkVertexInputRate.Vertex });
        void At(int loc, int bind, VkFormat f, int off) => a.Add(new VkVertexInputAttributeDescription { Location = loc, Binding = bind, Format = f, Offset = new ByteSize32((uint)off) });
        const VkFormat F4 = VkFormat.R32G32B32A32SFloat, F3 = VkFormat.R32G32B32SFloat, F2 = VkFormat.R32G32SFloat, U4 = VkFormat.R8G8B8A8UNorm, S4 = VkFormat.R8G8B8A8SNorm;
        switch (input)
        {
            case In.Mesh: Bind(0, sizeof(Vtx), false); Bind(1, sizeof(Inst), true); At(0, 0, F3, 0); At(1, 0, S4, 12); At(2, 0, U4, 16); At(3, 1, F4, 0); At(4, 1, F4, 16); At(5, 1, F4, 32); At(6, 1, U4, 48); At(7, 1, F3, 52); break;
            case In.Tile: Bind(0, 8, true); At(0, 0, F2, 0); break;
            case In.Text: Bind(0, sizeof(TxtVtx), false); At(0, 0, F3, 0); At(1, 0, F2, 12); At(2, 0, U4, 20); break;
            case In.Puff: Bind(0, sizeof(Puff), true); At(0, 0, F4, 0); At(1, 0, F4, 16); At(2, 0, F4, 32); break;
        }
        const VkColorComponentFlags all = VkColorComponentFlags.RBit | VkColorComponentFlags.GBit | VkColorComponentFlags.BBit | VkColorComponentFlags.ABit;
        var ba = b.ToArray(); var aa = a.ToArray(); var ca = new VkPipelineColorBlendAttachmentState[Math.Max(1, blends.Length)];
        for (var i = 0; i < blends.Length; i++) ca[i] = blends[i] switch
        {
            Blend.Alpha => new VkPipelineColorBlendAttachmentState { BlendEnable = true, SrcColorBlendFactor = VkBlendFactor.SrcAlpha, DstColorBlendFactor = VkBlendFactor.OneMinusSrcAlpha, SrcAlphaBlendFactor = VkBlendFactor.Zero, DstAlphaBlendFactor = VkBlendFactor.One, ColorWriteMask = all }, // the alpha of the picture says how the ground mirrors, and nothing laid over it may change that
            Blend.Multiply => new VkPipelineColorBlendAttachmentState { BlendEnable = true, SrcColorBlendFactor = VkBlendFactor.DstColor, DstColorBlendFactor = VkBlendFactor.Zero, SrcAlphaBlendFactor = VkBlendFactor.Zero, DstAlphaBlendFactor = VkBlendFactor.One, ColorWriteMask = all },
            Blend.Off => new VkPipelineColorBlendAttachmentState(),
            _ => new VkPipelineColorBlendAttachmentState { ColorWriteMask = all },
        };
        var dyn = stackalloc VkDynamicState[2]; dyn[0] = VkDynamicState.Viewport; dyn[1] = VkDynamicState.Scissor;
        var ds = new VkPipelineDynamicStateCreateInfo { DynamicStateCount = 2, DynamicStates = dyn };
        var vp = new VkPipelineViewportStateCreateInfo { ViewportCount = 1, ScissorCount = 1 };
        var ia = new VkPipelineInputAssemblyStateCreateInfo { Topology = VkPrimitiveTopology.TriangleList };
        var rs = new VkPipelineRasterizationStateCreateInfo { CullMode = VkCullModeFlags.None, LineWidth = 1, DepthBiasEnable = bias, DepthBiasConstantFactor = bias ? 1.5f : 0, DepthBiasSlopeFactor = bias ? 2.2f : 0 };
        var ms = new VkPipelineMultisampleStateCreateInfo { RasterizationSamples = VkSampleCountFlags._1Bit };
        var dz = new VkPipelineDepthStencilStateCreateInfo { DepthTestEnable = test, DepthWriteEnable = write, DepthCompareOp = VkCompareOp.LessOrEqual };
        fixed (VkVertexInputBindingDescription* pb = ba) fixed (VkVertexInputAttributeDescription* pa = aa) fixed (VkPipelineColorBlendAttachmentState* pc = ca) fixed (VkFormat* pf = colors)
        {
            var vi = new VkPipelineVertexInputStateCreateInfo { VertexBindingDescriptionCount = ba.Length, VertexBindingDescriptions = pb, VertexAttributeDescriptionCount = aa.Length, VertexAttributeDescriptions = pa };
            var cb = new VkPipelineColorBlendStateCreateInfo { AttachmentCount = blends.Length, Attachments = pc };
            var rn = new VkPipelineRenderingCreateInfo { ColorAttachmentCount = colors.Length, ColorAttachmentFormats = pf, DepthAttachmentFormat = !depthFmt ? VkFormat.Undefined : colors.Length == 0 ? ShadowDep : Dep };
            return G.Device.CreateGraphicsPipeline(_cache, new VkGraphicsPipelineCreateInfo
            {
                Next = &rn, StageCount = 2, Stages = stages, VertexInputState = &vi, InputAssemblyState = &ia, ViewportState = &vp, RasterizationState = &rs,
                MultisampleState = &ms, DepthStencilState = &dz, ColorBlendState = &cb, DynamicState = &ds, Layout = lay ?? _layout,
            }, null);
        }
    }

    /// <summary>Makes the picture buffers again whenever the window or the render scale changes.</summary>
    public void Resize()
    {
        G.Device.WaitIdle();
        foreach (var i in new[] { _color, _mirror, _normal, _depth, _bloomA, _bloomB, _ldr, Final }) G.DestroyImage(i);
        if (_uiFb.IsNotNull()) G.Device.DestroyFramebuffer(_uiFb, null);
        _w = Math.Max(64, (int)(G.SwapWidth * Scale)); _h = Math.Max(64, (int)(G.SwapHeight * Scale));
        const VkImageUsageFlags ct = VkImageUsageFlags.ColorAttachmentBit | VkImageUsageFlags.SampledBit; const VkImageAspectFlags col = VkImageAspectFlags.ColorBit;
        _color = G.CreateImage(_w, _h, Hdr, ct, col); MirrorImage(); _normal = G.CreateImage(_w, _h, Nrm, ct, col);
        _depth = G.CreateImage(_w, _h, Dep, VkImageUsageFlags.DepthStencilAttachmentBit | VkImageUsageFlags.SampledBit, VkImageAspectFlags.DepthBit);
        _bloomA = G.CreateImage(_w / 4, _h / 4, Hdr, ct, col); _bloomB = G.CreateImage(_w / 4, _h / 4, Hdr, ct, col); _ldr = G.CreateImage(_w, _h, Ldr, ct, col);
        Final = G.CreateImage(G.SwapWidth, G.SwapHeight, Ldr, VkImageUsageFlags.ColorAttachmentBit | VkImageUsageFlags.TransferSrcBit | VkImageUsageFlags.SampledBit, col);
        var v = Final.View;
        _uiFb = G.Device.CreateFramebuffer(new VkFramebufferCreateInfo { RenderPass = UiPass, AttachmentCount = 1, Attachments = &v, Width = G.SwapWidth, Height = G.SwapHeight, Layers = 1 }, null);
        WriteSets();
    }

    void WriteRing(int f, int k) { var bi = new VkDescriptorBufferInfo { Buffer = G.Frames[f].Ring.Handle, Offset = new ByteSize64(0), Range = new ByteSize64(FrameVec * 16) }; G.Device.UpdateDescriptorSets([new VkWriteDescriptorSet { DstSet = _sets[f, k], DstBinding = 0, DescriptorCount = 1, DescriptorType = VkDescriptorType.UniformBufferDynamic, BufferInfo = &bi }], []); }
    /// <summary>What the rest of this picture hands over, besides the ground.</summary>
    int _rest; void Reserve(int ground) { if (G.Reserve(_rest + ground)) { WriteRing(G.FrameIndex, 0); WriteRing(G.FrameIndex, 1); } }
    void WriteSets()
    {
        for (var f = 0; f < Gpu.FramesInFlight; f++) for (var k = 0; k < 2; k++)
        {
            var set = _sets[f, k]; WriteRing(f, k);
            void Img(int b, GpuImage i, VkSampler s)
            {
                var ii = new VkDescriptorImageInfo { Sampler = s, ImageView = i.View, ImageLayout = Rd };
                G.Device.UpdateDescriptorSets([new VkWriteDescriptorSet { DstSet = set, DstBinding = b, DescriptorCount = 1, DescriptorType = VkDescriptorType.CombinedImageSampler, ImageInfo = &ii }], []);
            }
            Img(1, _shadow, _cmp); Img(2, _height, _wrap); Img(3, _ctl, _near); Img(4, _coarse, _wrap); Img(5, _glyph, _linear);
            Img(6, _color, _linear); Img(7, _normal, _near); Img(8, _depth, _near); Img(9, _bloomA, _linear); Img(10, k == 0 ? _bloomB : _ldr, _linear); Img(11, _noise, _wrap); Img(12, _mirror, _near);
        }
    }

    // ------------------------------------------------------------------ what to draw this frame

    public void Clear() { foreach (var l in _batch) l.Clear(); _static.Clear(); _glass.Clear(); _texts.Clear(); _ghosts.Clear(); LightP.Clear(); LightC.Clear(); Puffs.Clear(); Marks.Clear(); }

    public void Put(int model, in Matrix4x4 m, uint tint = 0xFFFFFFFF, float lit = 0, float id = 0, float fade = 1) => _batch[model].Add(Pack(m, tint, lit, id, fade));
    public void Put(int model, in Inst i) => _batch[model].Add(i);
    /// <summary>The tint of things that take on soot: houses by the place they stand on, trees up to the height of a grass fire.</summary>
    public const uint Sooty = 0xC0FFFFFF; public static uint Singed(uint tint) => tint & 0xFFFFFF | 0xA0000000;
    public static Inst Pack(in Matrix4x4 m, uint tint, float lit, float id, float fade) => new() { M0 = new(m.M11, m.M21, m.M31, m.M41), M1 = new(m.M12, m.M22, m.M32, m.M42), M2 = new(m.M13, m.M23, m.M33, m.M43), Tint = tint, Lit = lit, Fade = fade, Id = id };
    public void Static(Model m, int part, Vector3 at, float lit, float id, bool cast = true, float fade = 1) { if (part < m.Parts.Count && m.Parts[part].n > 0) _static.Add((m, part, Pack(Matrix4x4.CreateTranslation(at), Sooty, lit, id, fade), cast)); }
    public void Static(Model m, int part, in Matrix4x4 at, float lit, float id, bool cast = true, float fade = 1) { if (part < m.Parts.Count && m.Parts[part].n > 0) _static.Add((m, part, Pack(at, Sooty, lit, id, fade), cast)); }
    public void Ghost(Model m, List<int> parts, in Matrix4x4 at, float lit, float id, float fade, float order, uint tint = Sooty) => _ghosts.Add((order, m, Pack(at, tint, lit, id, fade), parts));
    public void Ghost(Model m, List<int> parts, Vector3 at, float lit, float id, float fade, float order, uint tint = Sooty) => _ghosts.Add((order, m, Pack(Matrix4x4.CreateTranslation(at), tint, lit, id, fade), parts));
    /// <summary>Window panes drawn after everything solid. At 1 they are the dark mirrors seen from far off, lower they let the room behind show.</summary>
    public void Glass(Model m, int part, Vector3 at, float lit, float id, float fade) { if (part < m.Parts.Count && m.Parts[part].n > 0) _glass.Add((m, part, Pack(Matrix4x4.CreateTranslation(at), Sooty, lit, id, fade))); }
    public void Text(Model m, Vector3 at, float a) { if (m.TextN > 0) _texts.Add((m, at, a)); }
    /// <param name="gap">how far around it nothing keeps its light in, so that a lamp does not stand in its own light; less than nothing for a light that is only there for the look of it and throws no shadows</param>
    public void Light(Vector3 p, float r, Vector3 c, float gap = 0.42f) { if (LightP.Count < 400) { LightP.Add(new(p, r)); LightC.Add(new(c, gap)); } }

    /// <param name="quick">for a model that will be replaced again in a moment: it is written straight into shared memory instead of waiting for the card</param>
    public Model Upload(Mb m, List<int> marks, List<TxtVtx> text)
    {
        var o = new Model();
        if (m.I.Count > 0) { o.Vb = G.CreateStatic<Vtx>(CollectionsMarshal.AsSpan(m.V), VkBufferUsageFlags.VertexBufferBit | G.ForRays); o.Ib = G.CreateStatic<uint>(CollectionsMarshal.AsSpan(m.I), VkBufferUsageFlags.IndexBufferBit | G.ForRays); }
        for (var i = 0; i + 1 < marks.Count; i++) o.Parts.Add((marks[i], marks[i + 1] - marks[i]));
        if (text is { Count: > 0 }) { o.Tb = G.CreateStatic<TxtVtx>(CollectionsMarshal.AsSpan(text), VkBufferUsageFlags.VertexBufferBit); o.TextN = text.Count; }
        return o;
    }
    public void Free(Model m) { if (m == null) return; Uproot(m); G.Destroy(m.Vb); G.Destroy(m.Ib); G.Destroy(m.Tb); }

    // ------------------------------------------------------------------ drawing

    CommandBuffer _c; VkDescriptorSet _set0, _set1; uint _ubo; int _sweep;

    void Bind(VkPipeline p, bool post = false)
    {
        _c.BindPipeline(VkPipelineBindPoint.Graphics, p); Span<ByteSize32> o = [new ByteSize32(_ubo)];
        _c.BindDescriptorSets(VkPipelineBindPoint.Graphics, _layout, 0, [post ? _set1 : _set0], o);
    }
    void Push(Vector4 a, Vector4 b = default) { Span<Vector4> v = [a, b]; ReadOnlySpan<byte> raw = MemoryMarshal.AsBytes(v); _c.PushConstants(_layout, VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, 0, raw); }

    void Pass(int w, int h, GpuImage[] col, GpuImage depth, bool clear, bool clearDepth)
    {
        var at = stackalloc VkRenderingAttachmentInfo[3];
        for (var i = 0; i < col.Length; i++)
        {
            at[i] = new VkRenderingAttachmentInfo { ImageView = col[i].View, ImageLayout = Ca, LoadOp = clear ? VkAttachmentLoadOp.Clear : VkAttachmentLoadOp.Load, StoreOp = VkAttachmentStoreOp.Store };
            if (i == 0) at[i].ClearValue.Color.Float32 = new float4(FogCol.X * 0.5f, FogCol.Y * 0.5f, FogCol.Z * 0.5f, 1);
        }
        VkRenderingAttachmentInfo d = default;
        if (depth != null) { d = new VkRenderingAttachmentInfo { ImageView = depth.View, ImageLayout = Da, LoadOp = clearDepth ? VkAttachmentLoadOp.Clear : VkAttachmentLoadOp.Load, StoreOp = VkAttachmentStoreOp.Store }; d.ClearValue.DepthStencil.Depth = 1; }
        _c.BeginRendering(new VkRenderingInfo { RenderArea = new VkRect2D(new VkExtent2D(w, h)), LayerCount = 1, ColorAttachmentCount = col.Length, ColorAttachments = at, DepthAttachment = depth != null ? &d : null });
        _c.SetViewport(0, [new VkViewport { Width = w, Height = h, MaxDepth = 1 }]); _c.SetScissor(0, [new VkRect2D(new VkExtent2D(w, h))]);
    }
    void To(GpuImage i, VkImageLayout a, VkImageLayout b) => Gpu.Barrier(_c, i.Handle, a, b, i.Format is Dep or ShadowDep ? VkImageAspectFlags.DepthBit : VkImageAspectFlags.ColorBit);

    void Full(VkPipeline p, GpuImage to, Vector4 a, Vector4 b, bool post)
    {
        To(to, Un, Ca); Pass(to.Width, to.Height, [to], null, true, false); Bind(p, post); Push(a, b); _c.Draw(3, 1, 0, 0); _c.EndRendering(); To(to, Ca, Rd);
    }

    static ByteSize64 O(long b) => new((ulong)b);

    /// <summary>Only the user interface, over whatever colour is asked for. Used before there is a world to look at.</summary>
    public void DrawPlain(CommandBuffer cmd, Vector3 back, Action<CommandBuffer> ui)
    {
        G.Flush(cmd); _c = cmd; var keep = FogCol; FogCol = back * 2; To(Final, Un, Ca); Pass(Final.Width, Final.Height, [Final], null, true, false); _c.EndRendering(); FogCol = keep; Ui(ui);
    }
    void Ui(Action<CommandBuffer> ui)
    {
        Gpu.Barrier(_c, Final.Handle, Ca, Ca, VkImageAspectFlags.ColorBit);
        _c.BeginRenderPass(new VkRenderPassBeginInfo { RenderPass = UiPass, Framebuffer = _uiFb, RenderArea = new VkRect2D(new VkExtent2D(Final.Width, Final.Height)) }, VkSubpassContents.Inline);
        ui?.Invoke(_c); _c.EndRenderPass();
    }

    public void Draw(CommandBuffer cmd, World w, View v, List<Vector2> tiles, List<Vector2> wet, Action<CommandBuffer> ui)
    {
        G.Flush(cmd); _c = cmd; _set0 = _sets[G.FrameIndex, 0]; _set1 = _sets[G.FrameIndex, 1]; var total = _static.Count + _ghosts.Count + _glass.Count; foreach (var l in _batch) total += l.Count; _tracing = RaysOn && v.HalfH < RayFar; _rest = (_tracing ? StandBytes(total) : 0) + 8 * 256 + (total + 1) * sizeof(Inst) + (tiles.Count * 2 + wet.Count) * sizeof(Vector2) + (Marks.Count + Puffs.Count) * sizeof(Puff) + FrameVec * 16; Ground(w, v.Focus, tiles); Drawn = Tris = 0; v.Survey(); _mirroring = Mirrors && v.Near == v.Range && (wet.Count > 0 || Wet.X > 0.02f || _anyWet); var datum = v.Datum; var low = new Vector3(datum, 0); Uniforms(v);
        // everything instanced goes into the ring once and is used by both the shadow and the picture
        var inst = G.RingAlloc<Inst>(Math.Max(1, total), out var io); var at = new int[_batch.Count]; var n = 0;
        for (var i = 0; i < _batch.Count; i++) { at[i] = n; CollectionsMarshal.AsSpan(_batch[i]).CopyTo(inst[n..]); n += _batch[i].Count; }
        var sAt = n; foreach (var s in _static) inst[n++] = s.at; _ghosts.Sort((a, b) => a.order.CompareTo(b.order)); var gAt = n; foreach (var s in _ghosts) inst[n++] = s.at; var wAt = n; foreach (var s in _glass) inst[n++] = s.at; if (datum != default) for (var i = 0; i < n; i++) { inst[i].M0.W -= datum.X; inst[i].M1.W -= datum.Y; }
        if (_tracing) { Stand(datum); RaySets(); } var ring = G.Current.Ring.Handle; const VkIndexType U32 = VkIndexType.UInt32;

        void Meshes(bool shadow, bool first = false)
        {
            _c.BindVertexBuffers(0, [_pv.Handle, ring], [O(0), O(io)]); _c.BindIndexBuffer(_pi.Handle, O(0), U32);
            for (var i = 0; i < _batch.Count; i++) if (_batch[i].Count > 0 && (!shadow || _casts[i]) && (!first || _solid[i])) { _c.DrawIndexed(_models[i].n, _batch[i].Count, _models[i].first, 0, at[i]); Drawn++; Tris += _models[i].n / 3 * _batch[i].Count; }
            Model bound = null;
            for (var i = 0; i < _static.Count; i++)
            {
                var s = _static[i]; if (shadow && !s.cast || first && s.at.Fade < 0.999f) continue;
                if (bound != s.m) { bound = s.m; _c.BindVertexBuffers(0, [s.m.Vb.Handle, ring], [O(0), O(io)]); _c.BindIndexBuffer(s.m.Ib.Handle, O(0), U32); } var (from, len) = (s.m.Parts[s.part].first, s.m.Parts[s.part].n); var me = i; while (i + 1 < _static.Count && _static[i + 1] is var q && q.m == s.m && (!shadow || q.cast) && q.m.Parts[q.part].first == from + len && q.at.M0 == s.at.M0 && q.at.M1 == s.at.M1 && q.at.M2 == s.at.M2 && (shadow || first && q.at.Fade >= 0.999f || q.at.Lit == s.at.Lit && q.at.Fade == s.at.Fade && q.at.Id == s.at.Id && q.at.Tint == s.at.Tint)) { len += q.m.Parts[q.part].n; i++; } /* what hangs together goes out together */ _c.DrawIndexed(len, 1, from, 0, sAt + me); Drawn++; Tris += len / 3;
            }
        }
        void Ghosts(int i)
        {
            var s = _ghosts[i]; _c.BindVertexBuffers(0, [s.m.Vb.Handle, ring], [O(0), O(io)]); _c.BindIndexBuffer(s.m.Ib.Handle, O(0), U32);
            foreach (var p in s.parts) if (p < s.m.Parts.Count && s.m.Parts[p].n > 0) _c.DrawIndexed(s.m.Parts[p].n, 1, s.m.Parts[p].first, 0, gAt + i);
        }
        void Words(Model m, Vector3 p, float a) { Bind(_text, _kit?.Text ?? default); Push(new(p - low, a)); _c.BindVertexBuffers(0, [m.Tb.Handle], [O(0)]); _c.Draw(m.TextN, 1, 0, 0); }

        To(_shadow, Un, Da); Pass(ShadowSize, ShadowSize, [], _shadow, true, true);
        if (Shadows && !(_tracing && RaySun)) { Bind(_meshShadow); Push(new(1, 0, 0, 0)); Meshes(true); for (var i = 0; i < _ghosts.Count; i++) Ghosts(i); }
        _c.EndRendering(); To(_shadow, Da, Rd);
        void Land(VkPipeline p, VkPipeline ray)
        {
            if (tiles.Count == 0) return; var ts = G.RingAlloc<Vector2>(tiles.Count, out var to); for (var i = 0; i < ts.Length; i++) ts[i] = tiles[i] - datum; var far = v.HalfH > 70;
            Bind(p, ray); Push(new(0, far ? 32 : 64, far ? 2 : 1, 0), new(World.S - 1 - datum.X, World.S - 1 - datum.Y, 0, 0)); _c.BindVertexBuffers(0, [ring], [O(to)]); _c.BindIndexBuffer((far ? _grid32 : _grid64).Handle, O(0), U32); _c.DrawIndexed(far ? _n32 : _n64, tiles.Count, 0, 0, 0);
        }
        To(_color, Un, Ca); To(_normal, Un, Ca); To(_depth, Un, Da);
        if (_tracing) // where everything is, then the light, then the paint
        {
            Pass(_w, _h, [_color, _normal], _depth, true, true); BindRay(_kit.First); Push(default); Meshes(false); Land(default, _kit.FirstLand); _c.EndRendering(); To(_depth, Da, Rd); To(_normal, Ca, Rd); To(_color, Ca, Rd); CastRays(); To(_depth, Rd, Da); To(_normal, Rd, Ca); To(_color, Rd, Ca);
        }
        G.Stamp(_c); Pass(_w, _h, [_color, _normal], _depth, true, !_tracing);
        if (!_tracing) { Bind(_first); Push(new(0, 0, 0, 1)); Meshes(false, true); } // the depth of everything solid, so that no dot is painted twice
        Bind(_mesh, _kit?.Mesh ?? default); Push(default); Meshes(false); // first what stands on the ground, so that the ground under it need not be painted
        Land(_terrain, _kit?.Terrain ?? default); _c.EndRendering(); G.Stamp(_c);

        To(_depth, Da, Rd); To(_normal, Ca, Rd); Gpu.Barrier(_c, _color.Handle, Ca, Ca, VkImageAspectFlags.ColorBit);
        Pass(_w, _h, [_color], null, false, false); Bind(_ink); Push(default); _c.Draw(3, 1, 0, 0); _c.EndRendering();

        To(_depth, Rd, Da); Gpu.Barrier(_c, _color.Handle, Ca, Ca, VkImageAspectFlags.ColorBit); Pass(_w, _h, [_color], _depth, false, false);
        if (wet.Count > 0)
        {
            var ts = G.RingAlloc<Vector2>(wet.Count, out var to); for (var i = 0; i < ts.Length; i++) ts[i] = wet[i] - datum;
            Bind(_water, _kit?.Water ?? default); Push(default); _c.BindVertexBuffers(0, [ring], [O(to)]); _c.Draw(6, wet.Count, 0, 0);
        }
        foreach (var (m, p, a) in _texts) if (a >= 0.99f) Words(m, p, a);
        if (Marks.Count > 0) { var ms = G.RingAlloc<Puff>(Marks.Count, out var mo); CollectionsMarshal.AsSpan(Marks).CopyTo(ms); if (datum != default) foreach (ref var q in ms) q.P -= low; Bind(_puffs); Push(default); _c.BindVertexBuffers(0, [ring], [O(mo)]); _c.Draw(6, Marks.Count, 0, 0); }
        if (_glass.Count > 0)
        {
            Bind(_ghost, _kit?.Ghost ?? default); Push(new(0, 1, 1, 0)); for (var i = 0; i < _glass.Count; i++) { var s = _glass[i]; _c.BindVertexBuffers(0, [s.m.Vb.Handle, ring], [O(0), O(io)]); _c.BindIndexBuffer(s.m.Ib.Handle, O(0), U32); _c.DrawIndexed(s.m.Parts[s.part].n, 1, s.m.Parts[s.part].first, 0, wAt + i); Drawn++; }
        }
        if (_mirroring)
        {
            _c.EndRendering(); To(_depth, Da, Rd); To(_color, Ca, Rd); if (_tracing && RayMirror) RayFull(_kit.Look, Step.Main, _mirror, default); else Full(_look, _mirror, default, default, false); To(_color, Rd, Ca);
            Pass(_w, _h, [_color], null, false, false); Bind(_sheen); Push(default); _c.Draw(3, 1, 0, 0); _c.EndRendering(); Gpu.Barrier(_c, _color.Handle, Ca, Ca, VkImageAspectFlags.ColorBit); To(_depth, Rd, Da); Pass(_w, _h, [_color], _depth, false, false);
        }
        for (var i = 0; i < _ghosts.Count; i++) { Bind(_ghostZ); Push(new(0, 0, 1, 0)); Ghosts(i); Bind(_ghost, _kit?.Ghost ?? default); Push(new(0, 0, 1, 0)); Ghosts(i); }
        foreach (var (m, p, a) in _texts) if (a < 0.99f) Words(m, p, a);
        if (Puffs.Count > 0)
        {
            var f = v.Fwd; Puffs.Sort((a, b) => Vector3.Dot(b.P, f).CompareTo(Vector3.Dot(a.P, f)));
            var ps = G.RingAlloc<Puff>(Puffs.Count, out var po); CollectionsMarshal.AsSpan(Puffs).CopyTo(ps); if (datum != default) foreach (ref var q in ps) q.P -= low; Bind(_puffs); Push(default); _c.BindVertexBuffers(0, [ring], [O(po)]); _c.Draw(6, Puffs.Count, 0, 0);
        }
        if (FallN > 0) { Bind(_sky); Push(new(FallKind, Blown.X, Blown.Y, 0)); _c.Draw(6, FallN, 0, 0); if (HailN > 0) { Push(new(3, Blown.X * 0.4f, Blown.Y * 0.4f, 0)); _c.Draw(6, HailN, 0, 0); } }
        _c.EndRendering(); To(_depth, Da, Rd); To(_color, Ca, Rd); G.Stamp(_c);

        Full(_bright, _bloomA, new(0, 1f / _w, 1f / _h, 0), default, false); Full(_blurH, _bloomB, new(1, 4f / _w, 4f / _h, 0), default, false);
        Full(_blurV, _bloomA, new(2, 4f / _w, 4f / _h, 0), default, false); Full(_grade, _ldr, default, new(Vignette, Hurt, Grey, Black), false);
        To(Final, Un, Ca); Pass(Final.Width, Final.Height, [Final], null, true, false); Bind(_fxaa, true); Push(default); _c.Draw(3, 1, 0, 0); _c.EndRendering(); G.Stamp(_c); Ui(ui);
    }

    void Uniforms(View v)
    {
        var u = G.RingAlloc<Vector4>(FrameVec, out var o); _ubo = (uint)o; u.Clear(); var k = 8;
        static void Mat(Span<Vector4> d, Matrix4x4 m) { d[0] = new(m.M11, m.M12, m.M13, m.M14); d[1] = new(m.M21, m.M22, m.M23, m.M24); d[2] = new(m.M31, m.M32, m.M33, m.M34); d[3] = new(m.M41, m.M42, m.M43, m.M44); }
        static Vector4 V(Vector3 q, float s = 0) => new(q, s);
        Mat(u[0..4], v.Matrix);

        var deep = v.HalfH / MathF.Sin(v.Pitch); var rad = MathF.Sqrt(v.HalfH * v.HalfH * v.Aspect * v.Aspect + deep * deep) * 1.04f + 4;
        var f = -SunDir; var r = Vector3.Normalize(Vector3.Cross(f, MathF.Abs(f.Z) > 0.98f ? Vector3.UnitX : Vector3.UnitZ)); var up = Vector3.Cross(r, f);
        var tx = 2 * rad / ShadowFull; var c = v.Here; float a = Vector3.Dot(c, r), b = Vector3.Dot(c, up);
        c += r * (MathF.Floor(a / tx) * tx - a) + up * (MathF.Floor(b / tx) * tx - b); // step by whole shadow pixels, so edges do not crawl
        Mat(u[4..8], View.Ortho(r, up, f, c, rad, rad, 260));

        u[k++] = V(v.Right, _mirroring ? 1 : 0); u[k++] = V(v.Up, View.Jolt); u[k++] = V(v.Fwd, v.Range); u[k++] = V(v.Here, v.HalfH);
        u[k++] = V(SunDir, Breeze); u[k++] = V(SunCol, River); u[k++] = V(SkyCol); u[k++] = V(GndCol);
        u[k++] = Tim; u[k++] = Wind; u[k++] = Wet; u[k++] = new(_w, _h, 1f / _w, 1f / _h); u[k++] = Ply - new Vector4(v.Datum, 0, 0); u[k++] = Box - new Vector4(v.Datum, v.Datum.X, v.Datum.Y); u[k++] = V(FogCol);

        // the lamps nearest the middle of the picture win when there are too many
        var n = Math.Min(Shaders.MaxLights, LightP.Count);
        if (LightP.Count > n)
        {
            var idx = Enumerable.Range(0, LightP.Count).OrderBy(i => Vector3.DistanceSquared(new(LightP[i].X, LightP[i].Y, LightP[i].Z), v.Focus)).Take(n).ToArray();
            var p = idx.Select(i => LightP[i]).ToArray(); var q = idx.Select(i => LightC[i]).ToArray(); LightP.Clear(); LightP.AddRange(p); LightC.Clear(); LightC.AddRange(q);
        }
        u[k++] = new(n, tx, Drift.X, Drift.Y); for (var i = 0; i < n; i++) { u[k + i] = LightP[i] - new Vector4(v.Datum, 0, 0); u[k + 64 + i] = LightC[i]; }
        if (_tracing) RayUniforms(u.Slice(k + 128 + LampsX * LampsY / 2, RayVec), v);
        // which lamps reach which square of the picture, so that a dot only asks those near it
        var held = MemoryMarshal.Cast<Vector4, ulong>(u.Slice(k + 128, LampsX * LampsY / 2)); float wide = v.HalfH * v.Aspect;
        for (var i = 0; i < n; i++)
        {
            var l = u[k + i]; var c0 = Vector4.Transform(new Vector4(l.X, l.Y, l.Z, 1), v.Matrix); float cx = (c0.X / c0.W * 0.5f + 0.5f) * LampsX, cy = (c0.Y / c0.W * 0.5f + 0.5f) * LampsY, rx = l.W / wide * 0.5f * LampsX, ry = l.W / v.HalfH * 0.5f * LampsY;
            for (var y = Math.Max(0, (int)MathF.Floor(cy - ry - 0.1f)); y <= Math.Min(LampsY - 1, (int)MathF.Floor(cy + ry + 0.1f)); y++)
            {
                var dy = MathF.Max(0, MathF.Max(y - 0.1f - cy, cy - y - 1.1f)) / ry; if (dy >= 1) continue; var half = rx * MathF.Sqrt(1 - dy * dy) + 0.1f; for (var x = Math.Max(0, (int)MathF.Floor(cx - half)); x <= Math.Min(LampsX - 1, (int)MathF.Floor(cx + half)); x++) held[y * LampsX + x] |= 1ul << i;
            }
        }
    }
}
