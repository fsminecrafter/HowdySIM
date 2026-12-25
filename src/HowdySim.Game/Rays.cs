using System.Numerics;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.Pointers;
using Brutal.ShaderCApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using HowdySim.Sim;

namespace HowdySim.Game;

/// <summary>What rays search instead of a list of triangles. One for every part of a model.</summary>
public sealed class Hull { public GpuBuffer Buf; public VkAccelerationStructureKHR As; public ulong At, Vb, Ib; public int First; public uint Seen; }

/// <summary>
/// Light by rays, for cards that can. The picture is first laid down as depth and direction. Then every dot asks one ray
/// whether the sun reaches it and another whether a lamp near it does, picked by how much light it would give. What comes
/// of that is speckled, so it is gathered over several pictures and smoothed along the surfaces, and only then is the
/// picture painted. Nothing here exists while it is switched off.
/// </summary>
public sealed unsafe partial class Renderer
{
    /// <summary>What somebody wants. Whether it happens is another matter: see <see cref="RaysOn"/>.</summary>
    public bool Rays, RayLamps = true, RaySun = true, RayMirror = true, RayBounce = true;
    /// <summary>Whether the card, the driver and the shaders are ready.</summary>
    public bool RaysOn => Rays && _kit != null && _rawLit != null; public string RayTrouble; public int TreesBuilt, TreesWaiting, RayThings; public long TreeBytes;
    bool _tracing;

    const int RayVec = 8; /* how much the uniform block holds for this */
    sealed class Kit { public VkPipeline Mesh, Terrain, Water, Ghost, Text, First, FirstLand, Trace, Gather, Smooth, Look, Bounce, BounceGather, BounceSmooth; }
    Kit _kit; Task<Kit> _making; VkDescriptorSetLayout _rsl; VkDescriptorPool _rayPool; VkPipelineLayout _rayLayout; VkDescriptorSet[,] _raySets;
    enum Step { Main, Trace, Gather, SmoothA, SmoothB, BounceGather, BounceA, BounceB, Count }

    GpuImage _rawLit, _softLit, _glow, _rawGlow, _softGlow; readonly GpuImage[] _pastGlow = new GpuImage[2], _counts = new GpuImage[2]; readonly GpuImage[] _past = new GpuImage[2]; int _turn, _seen; Matrix4x4 _oldView; Vector2 _oldDatum; uint _beat;
    Hull[] _trees; bool[] _leafy; readonly HashSet<Model> _grown = new(); readonly Hull[] _tops = new Hull[Gpu.FramesInFlight]; readonly int[] _room = new int[Gpu.FramesInFlight]; GpuBuffer _scratch; ushort[] _dots;

    // ------------------------------------------------------------------ coming and going

    static string Traced(string src, bool through = false) => src.Replace("#version 450", "#version 460\n#extension GL_EXT_ray_query : require\n#extension GL_EXT_buffer_reference : require\n#extension GL_EXT_buffer_reference_uvec2 : require\n#define RAYS 1" + (through ? "\n#define THROUGH 1" : ""));

    Kit MakeKit()
    {
        _cache = Plates.Open(G.Device); var k = new Kit(); VkShaderModule V(string n, string s) => G.Compile(n, s, ShaderKind.VertexShader); VkShaderModule F(string n, string s, bool through = false) => G.Compile(n, Traced(s, through), ShaderKind.FragmentShader, true);
        var full = V("full.vert", Shaders.FullVs); var mv = V("mesh.vert", Shaders.MeshVs); var tv = V("rterrain.vert", Shaders.TerrainVs.Replace("layout(location=0) out vec3 wp;", "layout(location=0) out vec3 wp; invariant gl_Position;"));
        k.Mesh = Pipe(mv, F("rmesh.frag", Shaders.MeshFs), In.Mesh, [Hdr, Nrm], [Blend.None, Blend.None], true, true, lay: _rayLayout);
        k.Terrain = Pipe(tv, F("rterrain.frag", Shaders.TerrainFs), In.Tile, [Hdr, Nrm], [Blend.None, Blend.None], true, true, lay: _rayLayout);
        k.First = Pipe(mv, F("rfirst.frag", Shaders.FirstFs), In.Mesh, [Hdr, Nrm], [Blend.None, Blend.None], true, true, lay: _rayLayout);
        k.FirstLand = Pipe(tv, F("rland.frag", Shaders.FirstLandFs), In.Tile, [Hdr, Nrm], [Blend.None, Blend.None], true, true, lay: _rayLayout);
        k.Water = Pipe(V("water.vert", Shaders.WaterVs), F("rwater.frag", Shaders.WaterFs, true), In.Tile, [Hdr], [Blend.Alpha], true, true, lay: _rayLayout);
        k.Ghost = Pipe(mv, F("rghost.frag", GhostFs, true), In.Mesh, [Hdr], [Blend.Alpha], true, false, lay: _rayLayout);
        k.Text = Pipe(V("text.vert", Shaders.TextVs), F("rtext.frag", Shaders.TextFs), In.Text, [Hdr], [Blend.Alpha], true, false, lay: _rayLayout);
        k.Trace = Pipe(full, F("rtrace.frag", Shaders.TraceFs), In.None, [Lit], [Blend.None], false, false, depthFmt: false, lay: _rayLayout);
        k.Gather = Pipe(full, F("rgather.frag", Shaders.GatherFs), In.None, [Hdr], [Blend.None], false, false, depthFmt: false, lay: _rayLayout);
        k.Smooth = Pipe(full, F("rsmooth.frag", Shaders.SmoothFs), In.None, [Lit], [Blend.None], false, false, depthFmt: false, lay: _rayLayout);
        k.Look = Pipe(full, F("rmirror.frag", Shaders.MirrorFs), In.None, [Hdr], [Blend.None], false, false, depthFmt: false, lay: _rayLayout);
        k.Bounce = Pipe(full, F("rbounce.frag", Shaders.BounceFs), In.None, [Hdr], [Blend.None], false, false, depthFmt: false, lay: _rayLayout);
        k.BounceGather = Pipe(full, F("rbgather.frag", Shaders.BounceGatherFs), In.None, [Hdr, Two], [Blend.None, Blend.None], false, false, depthFmt: false, lay: _rayLayout);
        k.BounceSmooth = Pipe(full, F("rbsmooth.frag", Shaders.BounceSmoothFs), In.None, [Hdr], [Blend.None], false, false, depthFmt: false, lay: _rayLayout);
        Plates.Close(G.Device, _cache); _cache = VkPipelineCache.NullHandle; G.DropModules(); return k;
    }
    const VkFormat Lit = VkFormat.R8G8B8A8UNorm, Two = VkFormat.R16G16SFloat;

    /// <summary>Makes ready what is wanted, or lets go of what is not. Between two frames only. The shaders are made aside; until they are, everything looks as it always did.</summary>
    void SuitRays()
    {
        if (!Rays || !G.CanTrace) { if (_rawLit != null || _trees != null) { G.Device.WaitIdle(); DropRayImages(); DropTrees(); } return; }
        if (_kit == null)
        {
            if (_making == null)
            {
                if (_rsl.IsNull())
                {
                    var b = stackalloc VkDescriptorSetLayoutBinding[5]; for (var i = 0; i < 5; i++) b[i] = new VkDescriptorSetLayoutBinding { Binding = i, DescriptorCount = 1, DescriptorType = i == 0 ? VkDescriptorType.AccelerationStructureKHR : VkDescriptorType.CombinedImageSampler, StageFlags = VkShaderStageFlags.FragmentBit };
                    _rsl = G.Device.CreateDescriptorSetLayout(new VkDescriptorSetLayoutCreateInfo { BindingCount = 5, Bindings = b }, null); const int sets = Gpu.FramesInFlight * (int)Step.Count;
                    var z = stackalloc VkDescriptorPoolSize[2]; z[0] = new VkDescriptorPoolSize { Type = VkDescriptorType.AccelerationStructureKHR, DescriptorCount = sets }; z[1] = new VkDescriptorPoolSize { Type = VkDescriptorType.CombinedImageSampler, DescriptorCount = sets * 4 };
                    _rayPool = G.Device.CreateDescriptorPool(new VkDescriptorPoolCreateInfo { MaxSets = sets, PoolSizeCount = 2, PoolSizes = z }, null); _raySets = new VkDescriptorSet[Gpu.FramesInFlight, (int)Step.Count]; var one = new VkDescriptorSet[1];
                    fixed (VkDescriptorSetLayout* l = &_rsl) for (var f = 0; f < Gpu.FramesInFlight; f++) for (var s = 0; s < (int)Step.Count; s++) { G.Device.AllocateDescriptorSets(new VkDescriptorSetAllocateInfo { DescriptorPool = _rayPool, DescriptorSetCount = 1, SetLayouts = l }, one); _raySets[f, s] = one[0]; }
                    _rayLayout = G.Device.CreatePipelineLayout([_dsl, _rsl], [new VkPushConstantRange { StageFlags = VkShaderStageFlags.VertexBit | VkShaderStageFlags.FragmentBit, Offset = new ByteSize32(0), Size = new ByteSize32(32) }], null);
                }
                RayTrouble = null; _making = Task.Run(MakeKit); return;
            }
            if (!_making.IsCompleted) return; if (_making.IsFaulted) { RayTrouble = _making.Exception!.InnerException!.Message; Console.Error.WriteLine("Raytracing: " + RayTrouble); Rays = false; _making = null; return; } _kit = _making.Result; _making = null;
        }
        if (_rawLit == null || _rawLit.Width != _w || _rawLit.Height != _h || RayBounce != (_glow != null)) { G.Device.WaitIdle(); DropRayImages(); RayImages(); }
        if (_trees == null) { _trees = new Hull[_models.Count]; var luck = new Random(1886); _dots = new ushort[512 * 512]; for (var i = 0; i < _dots.Length; i++) _dots[i] = (ushort)luck.Next(65536); }
    }
    /// <summary>Waits for shaders still being made: a program must not end while the driver is busy for it.</summary>
    public void Settle() { try { _making?.Wait(15000); } catch (AggregateException) { } }
    /// <summary>Whether the shaders for it are still being made.</summary>
    public bool RaysComing => Rays && G.CanTrace && !RaysOn;

    void RayImages()
    {
        const VkImageUsageFlags ct = VkImageUsageFlags.ColorAttachmentBit | VkImageUsageFlags.SampledBit; const VkImageAspectFlags col = VkImageAspectFlags.ColorBit;
        _rawLit = G.CreateImage(_w, _h, Lit, ct, col); _softLit = G.CreateImage(_w, _h, Lit, ct, col); for (var i = 0; i < 2; i++) _past[i] = G.CreateImage(_w, _h, Hdr, ct, col);
        if (RayBounce) { int w = (_w + 1) / 2, h = (_h + 1) / 2; _glow = G.CreateImage(_w, _h, Hdr, ct, col); _rawGlow = G.CreateImage(w, h, Hdr, ct, col); _softGlow = G.CreateImage(w, h, Hdr, ct, col); for (var i = 0; i < 2; i++) { _pastGlow[i] = G.CreateImage(w, h, Hdr, ct, col); _counts[i] = G.CreateImage(w, h, Two, ct, col); } }
        G.Immediate(c => { foreach (var i in RayPictures()) Gpu.Barrier(c, i.Handle, Un, Rd, col); }); _seen = 0;
    }
    IEnumerable<GpuImage> RayPictures() => new[] { _rawLit, _softLit, _past[0], _past[1], _glow, _rawGlow, _softGlow, _pastGlow[0], _pastGlow[1], _counts[0], _counts[1] }.Where(i => i != null);
    void DropRayImages() { foreach (var i in RayPictures()) G.DestroyImage(i); _rawLit = _softLit = _glow = _rawGlow = _softGlow = null; for (var i = 0; i < 2; i++) _past[i] = _pastGlow[i] = _counts[i] = null; }
    void Fell(Hull t) { if (t == null) return; TreeBytes -= t.Buf.Size; TreesBuilt--; G.Device.DestroyAccelerationStructureKHR(t.As, null); G.DestroyNow(t.Buf); }
    void DropTrees()
    {
        foreach (var t in _trees ?? []) Fell(t); _trees = null; _dots = null; foreach (var m in _grown) { foreach (var t in m.Trees) Fell(t); m.Trees = null; } _grown.Clear();
        for (var i = 0; i < _tops.Length; i++) { Fell(_tops[i]); _tops[i] = null; _room[i] = 0; } if (_scratch != null) { G.DestroyNow(_scratch); _scratch = null; }
    }
    /// <summary>A model goes, and with it what rays knew of it.</summary>
    void Uproot(Model m) { if (m.Trees == null) return; _grown.Remove(m); var gone = m.Trees; m.Trees = null; G.Later(() => { foreach (var t in gone) Fell(t); }); }

    // ------------------------------------------------------------------ what stands where

    ulong Where(GpuBuffer b) => G.Device.GetBufferDeviceAddress(b.Handle).Value;
    const VkBuildAccelerationStructureFlagsKHR Fine = VkBuildAccelerationStructureFlagsKHR.PreferFastTraceBitKHR, Quick = VkBuildAccelerationStructureFlagsKHR.PreferFastBuildBitKHR;

    readonly record struct Wish(GpuBuffer Vb, GpuBuffer Ib, int First, int N, Action<Hull> Done);
    readonly List<Wish> _wishes = new();

    Hull NewTree(ulong size, bool top)
    {
        var t = new Hull { Buf = G.CreateBuffer((int)size, VkBufferUsageFlags.AccelerationStructureStorageBitKHR | VkBufferUsageFlags.ShaderDeviceAddressBit, false) }; TreeBytes += t.Buf.Size; TreesBuilt++;
        var ci = new VkAccelerationStructureCreateInfoKHR { Buffer = t.Buf.Handle, Size = new ByteSize64(size), Type = top ? VkAccelerationStructureTypeKHR.TopLevelKHR : VkAccelerationStructureTypeKHR.BottomLevelKHR };
        t.As = G.Device.CreateAccelerationStructureKHR(in ci, null); var di = new VkAccelerationStructureDeviceAddressInfoKHR { AccelerationStructure = t.As }; t.At = G.Device.GetAccelerationStructureDeviceAddressKHR(in di).Value; return t;
    }
    void Fence(VkAccessFlags from, VkAccessFlags to, VkPipelineStageFlags a, VkPipelineStageFlags b) => _c.PipelineBarrier(a, b, VkDependencyFlags.None, [new VkMemoryBarrier { SrcAccessMask = from, DstAccessMask = to }], [], []);

    /// <summary>Builds what is still missing, a little every picture. Until then a new house simply casts no shadow.</summary>
    void Plant()
    {
        TreesWaiting = _wishes.Count; if (_wishes.Count == 0) return; var tris = 0; ulong used = 0; const ulong Align = 256; var n = 0; const int Most = 96;
        var geo = stackalloc VkAccelerationStructureGeometryKHR[Most]; var range = stackalloc VkAccelerationStructureBuildRangeInfoKHR[Most]; var infos = new VkAccelerationStructureBuildGeometryInfoKHR[Most]; var ranges = new Ptr<VkAccelerationStructureBuildRangeInfoKHR>[Most];
        foreach (var q in _wishes)
        {
            if (n == Most || tris > 60000) break; geo[n] = new VkAccelerationStructureGeometryKHR { GeometryType = VkGeometryTypeKHR.TrianglesKHR, Flags = VkGeometryFlagsKHR.OpaqueBitKHR };
            geo[n].Geometry.Triangles = new VkAccelerationStructureGeometryTrianglesDataKHR { VertexFormat = VkFormat.R32G32B32SFloat, VertexStride = new ByteSize64((ulong)sizeof(Vtx)), MaxVertex = q.Vb.Size / sizeof(Vtx) - 1, IndexType = VkIndexType.UInt32 };
            geo[n].Geometry.Triangles.VertexData.DeviceAddress = new VkDeviceAddress { Value = Where(q.Vb) }; geo[n].Geometry.Triangles.IndexData.DeviceAddress = new VkDeviceAddress { Value = Where(q.Ib) };
            var info = new VkAccelerationStructureBuildGeometryInfoKHR { Type = VkAccelerationStructureTypeKHR.BottomLevelKHR, Flags = Fine, Mode = VkBuildAccelerationStructureModeKHR.BuildKHR, GeometryCount = 1, Geometries = geo + n };
            var size = new VkAccelerationStructureBuildSizesInfoKHR(); G.Device.GetAccelerationStructureBuildSizesKHR(VkAccelerationStructureBuildTypeKHR.DeviceKHR, in info, [q.N / 3], ref size); ulong need = (size.BuildScratchSize.Bytes + Align - 1) / Align * Align;
            if (used + need + Align > (ulong)(_scratch?.Size ?? 0)) { if (n > 0) break; if (_scratch != null) G.Destroy(_scratch); _scratch = G.CreateBuffer((int)Math.Max(4 << 20, need + Align * 2), VkBufferUsageFlags.StorageBufferBit | VkBufferUsageFlags.ShaderDeviceAddressBit, false); }
            var t = NewTree(size.AccelerationStructureSize.Bytes, false); (t.Vb, t.Ib, t.First) = (Where(q.Vb), Where(q.Ib), q.First); info.DstAccelerationStructure = t.As; info.ScratchData.DeviceAddress = new VkDeviceAddress { Value = (Where(_scratch) + Align - 1) / Align * Align + used }; used += need;
            range[n] = new VkAccelerationStructureBuildRangeInfoKHR { PrimitiveCount = q.N / 3, PrimitiveOffset = q.First * 4 }; infos[n] = info; ranges[n] = range + n; tris += q.N / 3; n++; t.Seen = _beat; q.Done(t);
        }
        _c.BuildAccelerationStructuresKHR(infos.AsSpan(0, n), ranges.AsSpan(0, n)); TreesWaiting -= n;
        Fence(VkAccessFlags.AccelerationStructureWriteBitKHR | VkAccessFlags.AccelerationStructureReadBitKHR, VkAccessFlags.AccelerationStructureReadBitKHR | VkAccessFlags.AccelerationStructureWriteBitKHR, VkPipelineStageFlags.AccelerationStructureBuildBitKHR, VkPipelineStageFlags.AccelerationStructureBuildBitKHR);
    }

    float Vn(float x, float y) { float ix = MathF.Floor(x), iy = MathF.Floor(y), fx = x - ix, fy = y - iy; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); int a = (int)ix & 511, b = (int)iy & 511, c = a + 1 & 511, d = b + 1 & 511; return Mx.Lerp(Mx.Lerp(_dots[b * 512 + a], _dots[b * 512 + c], fx), Mx.Lerp(_dots[d * 512 + a], _dots[d * 512 + c], fx), fy) / 65535f; }
    /// <summary>Trees bend in the shader, where rays cannot follow. This leans the whole tree about as far as its crown goes.</summary>
    void Lean(ref Inst i)
    {
        float x = i.M0.W, y = i.M1.W, qx = x - Drift.X, qy = y - Drift.Y, t = Tim.X, up = Wind.Z; var gust = Mx.Smooth(0.34f, 0.74f, Vn(qx * 0.045f, qy * 0.045f) * 0.62f + Vn(qx * 0.13f + 4.7f, qy * 0.13f + 4.7f) * 0.38f);
        var g = 0.30f + 1.05f * gust + (MathF.Sin(t * 1.9f + x * 0.45f + y * 0.31f) * 0.16f + MathF.Sin(t * 4.3f + x * 1.3f + y * 0.9f) * 0.10f) * (0.6f + 0.12f * up); var lean = MathF.Min(1.05f, g * (0.05f + up * 0.075f)); var w = Vector2.Normalize(new Vector2(Wind.X + 1e-4f, Wind.Y + 1e-4f)); const float b = 0.055f + 0.45f / 6;
        i.M0.Z += w.X * lean * b; i.M1.Z += w.Y * lean * b; i.M2.Z -= 0.10f * lean * lean * b;
    }

    /// <summary>Lets go of what no ray has asked about for some ten seconds. It is quickly built again.</summary>
    void Thin()
    {
        var gone = new List<Hull>(); void Old(Hull[] a) { for (var i = 0; i < a.Length; i++) if (a[i] is { } t && _beat - t.Seen > 600) { gone.Add(t); a[i] = null; } }
        Old(_trees); foreach (var m in _grown) Old(m.Trees); if (gone.Count > 0) G.Later(() => { foreach (var t in gone) Fell(t); });
    }
    /// <summary>The list of what stands where in this picture. The first mark is for what keeps the sun off, the second for what stands in the way of a lamp, the third for what can be seen in a mirror.</summary>
    bool Stand(Vector2 datum)
    {
        _wishes.Clear(); if (_beat % 128 == 0) Thin();
        var most = _static.Count + 1; for (var i = 0; i < _batch.Count; i++) if (_casts[i]) most += _batch[i].Count; foreach (var g in _ghosts) most += g.parts.Count; most += _glass.Count;
        var list = G.RingAlloc<VkAccelerationStructureInstanceKHR>(most, out var off); var n = 0; var tells = RayMirror && _mirroring || RayBounce; var facts = tells ? G.RingAlloc<Fact>(most, out _facts) : default; *_told = tells ? Where(G.Current.Ring) + (ulong)_facts : 0;
        void Set(Span<VkAccelerationStructureInstanceKHR> to, Span<Fact> of, in Inst at, Hull t, int mask)
        {
            t.Seen = _beat; if (of.Length > 0) of[n] = new Fact { Vb = t.Vb, Ib = t.Ib, First = (uint)t.First, Tint = at.Tint, Lit = at.Lit };
            var o = new VkAccelerationStructureInstanceKHR(); o.Transform.X = new(at.M0.X, at.M0.Y, at.M0.Z, at.M0.W); o.Transform.Y = new(at.M1.X, at.M1.Y, at.M1.Z, at.M1.W); o.Transform.Z = new(at.M2.X, at.M2.Y, at.M2.Z, at.M2.W);
            o.InstanceCustomIndex = n; o.Mask = mask; o.Flags = VkGeometryInstanceFlagsKHR.TriangleFacingCullDisableBitKHR; o.AccelerationStructureReference = (nint)t.At; to[n++] = o;
        }
        for (var i = 0; i < _batch.Count; i++)
        {
            if (_batch[i].Count == 0 || !_casts[i] || _models[i].n < 3) continue; if (_trees[i] is not { } t) { var k = i; _wishes.Add(new(_pv, _pi, _models[i].first, _models[i].n, q => _trees[k] = q)); continue; }
            foreach (ref var s in CollectionsMarshal.AsSpan(_batch[i])) { var at = s; at.M0.W -= datum.X; at.M1.W -= datum.Y; if (_leafy[i]) Lean(ref at); Set(list, facts, at, t, 7); }
        }
        void Part(Span<VkAccelerationStructureInstanceKHR> to, Span<Fact> of, Model m, int p, in Inst s, int mask)
        {
            if (p >= m.Parts.Count || m.Parts[p].n < 3) return; if (m.Trees == null) { m.Trees = new Hull[m.Parts.Count]; _grown.Add(m); } if (m.Trees[p] is not { } t) { m.Trees[p] = null; foreach (var q in _wishes) if (q.Vb == m.Vb && q.First == m.Parts[p].first) return; _wishes.Add(new(m.Vb, m.Ib, m.Parts[p].first, m.Parts[p].n, q => m.Trees[p] = q)); return; }
            var at = s; at.M0.W -= datum.X; at.M1.W -= datum.Y; Set(to, of, at, t, mask);
        }
        foreach (var s in _static) Part(list, facts, s.m, s.part, s.at, s.cast ? 7 : 6); if (tells) foreach (var s in _glass) Part(list, facts, s.m, s.part, s.at, 4);
        foreach (var (_, m, at, parts) in _ghosts) foreach (var p in parts) Part(list, facts, m, p, at, 3);
        RayThings = n; Fence(VkAccessFlags.MemoryWriteBit, VkAccessFlags.MemoryReadBit | VkAccessFlags.MemoryWriteBit, VkPipelineStageFlags.AllCommandsBit, VkPipelineStageFlags.AccelerationStructureBuildBitKHR | VkPipelineStageFlags.FragmentShaderBit); Plant();

        var f = G.FrameIndex; var geo = new VkAccelerationStructureGeometryKHR { GeometryType = VkGeometryTypeKHR.InstancesKHR, Flags = VkGeometryFlagsKHR.OpaqueBitKHR }; geo.Geometry.Instances = new VkAccelerationStructureGeometryInstancesDataKHR(); geo.Geometry.Instances.Data.DeviceAddress = new VkDeviceAddress { Value = Where(G.Current.Ring) + (ulong)off };
        var info = new VkAccelerationStructureBuildGeometryInfoKHR { Type = VkAccelerationStructureTypeKHR.TopLevelKHR, Flags = Quick, Mode = VkBuildAccelerationStructureModeKHR.BuildKHR, GeometryCount = 1, Geometries = &geo };
        if (_tops[f] == null || _room[f] < n) { _room[f] = Math.Max(512, n * 3 / 2); var old = _tops[f]; Fell(old); }
        var size = new VkAccelerationStructureBuildSizesInfoKHR(); G.Device.GetAccelerationStructureBuildSizesKHR(VkAccelerationStructureBuildTypeKHR.DeviceKHR, in info, [_room[f]], ref size); if (_tops[f] == null || (ulong)_tops[f].Buf.Size < size.AccelerationStructureSize.Bytes || _tops[f].Buf.Gone) _tops[f] = NewTree(size.AccelerationStructureSize.Bytes, true);
        var need = size.BuildScratchSize.Bytes + 512; if (_scratch == null || (ulong)_scratch.Size < need) { if (_scratch != null) G.Destroy(_scratch); _scratch = G.CreateBuffer((int)Math.Max(4 << 20, need), VkBufferUsageFlags.StorageBufferBit | VkBufferUsageFlags.ShaderDeviceAddressBit, false); }
        info.DstAccelerationStructure = _tops[f].As; info.ScratchData.DeviceAddress = new VkDeviceAddress { Value = (Where(_scratch) + 255) / 256 * 256 }; var range = new VkAccelerationStructureBuildRangeInfoKHR { PrimitiveCount = n };
        _c.BuildAccelerationStructuresKHR([info], [&range]); Fence(VkAccessFlags.AccelerationStructureWriteBitKHR, VkAccessFlags.AccelerationStructureReadBitKHR, VkPipelineStageFlags.AccelerationStructureBuildBitKHR, VkPipelineStageFlags.FragmentShaderBit); return true;
    }
    /// <summary>What the list takes of the hand-over buffer.</summary>
    int StandBytes(int total) { foreach (var g in _ghosts) total += g.parts.Count; return (total + 2) * (sizeof(VkAccelerationStructureInstanceKHR) + sizeof(Fact)) + 1024; }
    /// <summary>What a ray that meets something can look up about it.</summary>
    [StructLayout(LayoutKind.Sequential)] struct Fact { public ulong Vb, Ib; public uint Tint; public float Lit; public uint First, Spare; }
    int _facts; /* where in this picture's settings its address belongs. The settings are written before the list is, so the list puts it there itself */ ulong* _told;

    // ------------------------------------------------------------------ the light itself

    void RayUniforms(Span<Vector4> u, View v)
    {
        _beat++; u[0] = new(RayLamps ? 1 : 0, RaySun && Shadows ? 1 : 0, RayMirror ? 1 : 0, RayBounce ? 1 : 0); var old = Matrix4x4.CreateTranslation(new Vector3(v.Datum - _oldDatum, 0)) * _oldView;
        u[1] = new(old.M11, old.M12, old.M13, old.M14); u[2] = new(old.M21, old.M22, old.M23, old.M24); u[3] = new(old.M31, old.M32, old.M33, old.M34); u[4] = new(old.M41, old.M42, old.M43, old.M44);
        u[5] = new(_beat % 1024, _seen > 0 ? 1 : 0, 2 * v.HalfH / _h, 0.022f); _told = (ulong*)System.Runtime.CompilerServices.Unsafe.AsPointer(ref u[6]); _oldView = v.Matrix; _oldDatum = v.Datum; _seen++;
    }
    void RaySets()
    {
        var f = G.FrameIndex; var top = _tops[f].As; GpuImage now = _past[_turn], was = _past[1 - _turn];
        void Fill(Step s, GpuImage a, GpuImage b = null, GpuImage c = null, GpuImage d = null)
        {
            var set = _raySets[f, (int)s]; var one = top; var w = new VkWriteDescriptorSetAccelerationStructureKHR { AccelerationStructureCount = 1, AccelerationStructures = &one }; G.Device.UpdateDescriptorSets([new VkWriteDescriptorSet { Next = &w, DstSet = set, DstBinding = 0, DescriptorCount = 1, DescriptorType = VkDescriptorType.AccelerationStructureKHR }], []);
            var pics = new[] { a, b ?? _noise, c ?? _noise, d ?? _noise }; for (var i = 0; i < 4; i++) { var ii = new VkDescriptorImageInfo { Sampler = _linear, ImageView = pics[i].View, ImageLayout = Rd }; G.Device.UpdateDescriptorSets([new VkWriteDescriptorSet { DstSet = set, DstBinding = 1 + i, DescriptorCount = 1, DescriptorType = VkDescriptorType.CombinedImageSampler, ImageInfo = &ii }], []); }
        }
        Fill(Step.Main, _rawLit, _glow); Fill(Step.Trace, _noise); Fill(Step.Gather, _rawLit, null, was); Fill(Step.SmoothA, now); Fill(Step.SmoothB, _softLit, null, now);
        if (_glow != null) { Fill(Step.BounceGather, _rawGlow, null, _pastGlow[1 - _turn], _counts[1 - _turn]); Fill(Step.BounceA, _pastGlow[_turn]); Fill(Step.BounceB, _softGlow); }
    }
    void BindRay(VkPipeline p, Step s = Step.Main) { _c.BindPipeline(VkPipelineBindPoint.Graphics, p); Span<ByteSize32> o = [new ByteSize32(_ubo)]; _c.BindDescriptorSets(VkPipelineBindPoint.Graphics, _rayLayout, 0, [_set0, _raySets[G.FrameIndex, (int)s]], o); }
    /// <summary>The usual way of drawing something, or the way with rays.</summary>
    void Bind(VkPipeline plain, VkPipeline ray) { if (_tracing) BindRay(ray); else Bind(plain); }
    void RayFull(VkPipeline p, Step s, GpuImage to, Vector4 a) { To(to, Un, Ca); Pass(to.Width, to.Height, [to], null, true, false); BindRay(p, s); Push(a); _c.Draw(3, 1, 0, 0); _c.EndRendering(); To(to, Ca, Rd); }

    /// <summary>Asks the rays, gathers and smooths. The depth, direction and colour pictures hold what was laid down first.</summary>
    void CastRays()
    {
        RayFull(_kit.Trace, Step.Trace, _rawLit, default); RayFull(_kit.Gather, Step.Gather, _past[_turn], default);
        RayFull(_kit.Smooth, Step.SmoothA, _softLit, new(2.4f, 0, 0, 0)); RayFull(_kit.Smooth, Step.SmoothB, _rawLit, new(1, 1, 0, 0));
        if (_glow != null)
        {
            RayFull(_kit.Bounce, Step.Trace, _rawGlow, default); GpuImage a = _pastGlow[_turn], b = _counts[_turn]; To(a, Un, Ca); To(b, Un, Ca); Pass(a.Width, a.Height, [a, b], null, true, false); BindRay(_kit.BounceGather, Step.BounceGather); Push(default); _c.Draw(3, 1, 0, 0); _c.EndRendering(); To(a, Ca, Rd); To(b, Ca, Rd);
            RayFull(_kit.BounceSmooth, Step.BounceA, _softGlow, new(9, 0, 0, 0)); RayFull(_kit.BounceSmooth, Step.BounceB, _glow, new(3.2f, 0, 0, 0));
        }
        _turn = 1 - _turn;
    }
}
