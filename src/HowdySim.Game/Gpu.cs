using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Brutal;
using Brutal.GlfwApi;
using Brutal.Numerics;
using Brutal.ShaderCApi;
using Brutal.Strings;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Brutal.VulkanApi.Vma;

namespace HowdySim.Game;

/// <summary>A VMA-backed buffer. Mapped is non-null for host-visible buffers.</summary>
public unsafe class GpuBuffer
{
    public VkBuffer Handle;
    public VmaAllocation Alloc;
    public byte* Mapped;
    public int Size; public bool Gone; internal string What;
}

public class GpuImage
{
    public VkImage Handle;
    public VkImageView View;
    public VmaAllocation Alloc;
    public VkFormat Format;
    public int Width, Height;
    public VkSampleCountFlags Samples; public bool Gone; internal string What; internal long Bytes;
}

/// <summary>
/// The whole Vulkan backend: device, swapchain, frames in flight, a per-frame ring buffer for dynamic data, and
/// small helpers for buffers, images and pipelines. Everything game specific lives in <see cref="Renderer"/>.
/// </summary>
public unsafe class Gpu : IDisposable
{
    public const int FramesInFlight = 2;
    /// <summary>What a picture may hand over to begin with. It grows as soon as one needs more.</summary>
    const int RingSize = 2 * 1024 * 1024;

    public GlfwWindow Window;
    public Instance Instance;
    public PhysicalDevice Physical;
    public DeviceEx Device;
    public Queue Queue;
    public int QueueFamily;
    public VmaAllocator Vma;
    public string AdapterName, Driver = "";
    /// <summary>Whether the card reads pictures in its own small format.</summary>
    public bool Packs;
    /// <summary>Whether the card can follow rays, and if not, why.</summary>
    public bool CanTrace; public string NoTrace = "";
    /// <summary>What a buffer of corners has to allow for rays to find the triangles in it.</summary>
    public VkBufferUsageFlags ForRays => CanTrace ? VkBufferUsageFlags.ShaderDeviceAddressBit | VkBufferUsageFlags.AccelerationStructureBuildInputReadOnlyBitKHR : VkBufferUsageFlags.None;

    VkSurfaceKHR _surface;
    VkSwapchainKHR _swapchain;
    VkImage[] _swapImages = [];
    VkSemaphore[] _renderFinished = [];
    VkFormat _swapFormat;
    VkColorSpaceKHR _swapColorSpace;
    public int SwapWidth, SwapHeight, SwapCount;
    public bool VSync = true;
    bool _swapDirty;

    public class Frame
    {
        public VkCommandPool Pool;
        public CommandBuffer Cmd;
        public VkFence Fence;
        public VkSemaphore Acquired;
        public GpuBuffer Ring;
        public int RingHead, RingMost, RingQuiet;
        /// <summary>The number this picture was handed over under.</summary>
        public long Sent;
    }

    public Frame[] Frames = new Frame[FramesInFlight];
    public int FrameIndex;
    public long FrameNumber;
    public Frame Current => Frames[FrameIndex];

    VkCommandPool _immPool;
    VkFence _immFence;
    /// <summary>What the card itself needed for each part of a picture, in thousandths of a second: ground and shadows, the scene, the finish, the pages and handing over.</summary>
    public const int Marks = 6; public readonly double[] CardMs = new double[Marks]; VkQueryPool _clock; readonly bool[] _timed = new bool[FramesInFlight]; double _tickMs; int _marked;
    /// <summary>Notes the moment on the card's own clock. Call it in the same order in every picture.</summary>
    public void Stamp(CommandBuffer cmd) { if (_marked < Marks) cmd.WriteTimestamp(VkPipelineStageFlags.BottomOfPipeBit, _clock, FrameIndex * Marks + _marked++); }

    public Gpu(GlfwWindow window, bool validation)
    {
        Window = window;
        var instExt = new HashSet<string>();
        VulkanHelpers.AddPlatformRequiredExtensions(instExt);
        var glfwExt = Glfw.GetRequiredInstanceExtensions(out var extCount);
        for (var i = 0; i < extCount; i++) instExt.Add(Utf8.GetString(glfwExt[i]));
        var layers = new HashSet<string>();
        if (validation) layers.Add("VK_LAYER_KHRONOS_validation");

        Instance = Vulkan.CreateInstance(new Instance.CreateInfo
        {
            AppInfo = new VkApplicationInfo { ApiVersion = (int)VulkanHelpers.Api.VERSION_1_3 },
            Flags = VulkanHelpers.GetPlatformRequiredInstanceCreateFlags(),
            EnabledExtensions = instExt,
            EnabledLayers = layers,
        });

        if (Glfw.CreateWindowSurface(Instance.VkHandle, window, out var sh) != (int)VkResult.Success)
            throw new InvalidOperationException("Failed to create a Vulkan surface for the window");
        _surface = new VkSurfaceKHR((nint)sh);

        // Prefer a discrete GPU that can both draw and present.
        var bestScore = -1;
        foreach (var cand in Instance.PhysicalDevices)
        {
            var fams = new VkQueueFamilyProperties[cand.GetQueueFamilyProperties_Count()];
            cand.GetQueueFamilyProperties_Write(fams);
            for (var i = 0; i < fams.Length; i++)
            {
                if ((fams[i].QueueFlags & VkQueueFlags.GraphicsBit) == 0 || !cand.GetSurfaceSupportKHR(i, _surface)) continue;
                var p = cand.GetProperties();
                var score = p.DeviceType == VkPhysicalDeviceType.DiscreteGpu ? 2 : p.DeviceType == VkPhysicalDeviceType.IntegratedGpu ? 1 : 0;
                if (score > bestScore)
                {
                    bestScore = score; Physical = cand; QueueFamily = i;
                    AdapterName = DeviceNameOf(p); var d = (uint)p.DriverVersion; Driver = p.VendorID == 0x10DE ? $"{d >> 22}.{d >> 14 & 255:00}" : $"{d >> 22}.{d >> 12 & 1023}.{d & 4095}";
                }
                break;
            }
        }
        if (Physical is null) throw new InvalidOperationException("No Vulkan 1.3 device can draw and present to this window");

        var devExt = new HashSet<string>();
        VulkanHelpers.AddSwapchainExtensions(devExt);
        VulkanHelpers.AddMandatoryIfSupportedDeviceExtensions(devExt, Physical);
        var prio = 1f;
        var f13 = new VkPhysicalDeviceVulkan13Features { DynamicRendering = true }; var able = Physical.GetFeatures(); Packs = able.TextureCompressionBC; var use = new VkPhysicalDeviceFeatures { TextureCompressionBC = able.TextureCompressionBC };
        var rq = new VkPhysicalDeviceRayQueryFeaturesKHR(); var tr = new VkPhysicalDeviceAccelerationStructureFeaturesKHR { Next = &rq }; var ad = new VkPhysicalDeviceBufferDeviceAddressFeatures { Next = &tr }; string[] rayExt = ["VK_KHR_acceleration_structure", "VK_KHR_ray_query", "VK_KHR_deferred_host_operations"];
        if (Environment.GetEnvironmentVariable("HOWDYSIM_RAYS") == "off") NoTrace = "Switched off from outside."; else if (!rayExt.All(Physical.SupportsExtension)) NoTrace = "This graphics card or its driver cannot follow rays.";
        else { var f2 = new VkPhysicalDeviceFeatures2 { Next = &ad }; Physical.GetFeatures2(ref f2); CanTrace = rq.RayQuery && tr.AccelerationStructure && ad.BufferDeviceAddress; if (!CanTrace) NoTrace = "The driver of this graphics card does not offer it."; }
        if (CanTrace) { rq = new() { RayQuery = true }; tr = new() { AccelerationStructure = true, Next = &rq }; ad = new() { BufferDeviceAddress = true, Next = &tr }; f13.Next = &ad; f13.ShaderDemoteToHelperInvocation = true; devExt.UnionWith(rayExt); }
        // While something else keeps the card busy, a game's pictures should not have to queue behind it. The driver may say no; then it is an ordinary queue.
        var asked = Environment.GetEnvironmentVariable("HOWDYSIM_PRIORITY"); const string Prior = "VK_KHR_global_priority"; var can = asked != "off" && Physical.SupportsExtension(Prior);
        foreach (var level in can ? new VkQueueGlobalPriority?[] { VkQueueGlobalPriority.High, null } : [null])
        {
            var gp = new VkDeviceQueueGlobalPriorityCreateInfo { GlobalPriority = level ?? VkQueueGlobalPriority.Medium }; var ext = new HashSet<string>(devExt); if (level != null) ext.Add(Prior);
            try
            {
                Device = Physical.CreateDevice(new DeviceEx.CreateInfo { Features = &use, Extensions = ext, QueueCreateInfos = [new VkDeviceQueueCreateInfo { QueueFamilyIndex = QueueFamily, QueueCount = 1, QueuePriorities = &prio, Next = level != null ? &gp : null }], Next = &f13 }); if (Device is null || (nint)Device.VkHandle == 0) throw new InvalidOperationException("the driver gave no device"); Priority = level?.ToString() ?? "ordinary"; break;
            }
            catch (Exception e) when (level != null) { Priority = "refused: " + e.Message; }
        }
        if (asked != "off" && OperatingSystem.IsWindows()) try { var r = D3DKMTSetProcessSchedulingPriorityClass(-1, 3); D3DKMTGetProcessSchedulingPriorityClass(-1, out var now); Priority += $", Windows class {now} (answer {r:X})"; } catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { } // 3 is a little above normal, which needs no special rights
        Queue = Device.GetQueue(QueueFamily, 0);
        Vma = Device.CreateVmaAllocator(new VmaAllocatorCreateInfo
        {
            Instance = Instance, PhysicalDevice = Physical, Device = Device, VulkanApiVersion = (uint)VulkanHelpers.Api.VERSION_1_3, Flags = CanTrace ? VmaAllocatorCreateFlags.BufferDeviceAddressBit : VmaAllocatorCreateFlags.None,
            PreferredLargeHeapBlockSize = (ByteSize)(32 << 20), // set aside in smaller helpings, less of which lies idle
        });

        _immPool = Device.CreateCommandPool(new VkCommandPoolCreateInfo { QueueFamilyIndex = QueueFamily, Flags = VkCommandPoolCreateFlags.ResetCommandBufferBit }, null);
        _immFence = Device.CreateFence(VkFenceCreateFlags.None, null); _clock = Device.CreateQueryPool(new VkQueryPoolCreateInfo { QueryType = VkQueryType.Timestamp, QueryCount = Marks * FramesInFlight }, null); _tickMs = Physical.GetProperties().Limits.TimestampPeriod / 1e6;

        for (var i = 0; i < FramesInFlight; i++)
        {
            var f = Frames[i] = new Frame();
            f.Pool = Device.CreateCommandPool(new VkCommandPoolCreateInfo { QueueFamilyIndex = QueueFamily, Flags = VkCommandPoolCreateFlags.ResetCommandBufferBit }, null);
            f.Cmd = Device.AllocateCommandBuffer(new VkCommandBufferAllocateInfo { CommandPool = f.Pool, Level = VkCommandBufferLevel.Primary });
            f.Fence = Device.CreateFence(VkFenceCreateFlags.SignaledBit, null);
            f.Acquired = Device.CreateSemaphore(new VkSemaphoreCreateInfo(), null);
            f.Ring = NewRing(RingSize);
        }
        CreateSwapchain();
    }

    [DllImport("gdi32.dll")] static extern int D3DKMTSetProcessSchedulingPriorityClass(nint process, int level);
    [DllImport("gdi32.dll")] static extern int D3DKMTGetProcessSchedulingPriorityClass(nint process, out int level);
    /// <summary>What the driver allowed: a queue that goes first, or an ordinary one.</summary>
    public string Priority = "";

    static string DeviceNameOf(VkPhysicalDeviceProperties p)
    {
        var bytes = new ReadOnlySpan<byte>(p.DeviceName, 256);
        var end = bytes.IndexOf((byte)0);
        return System.Text.Encoding.UTF8.GetString(bytes[..(end < 0 ? 256 : end)]);
    }

    // ------------------------------------------------------------------ swapchain

    void CreateSwapchain()
    {
        var caps = Physical.GetSurfaceCapabilitiesKHR(_surface);
        var ext = caps.CurrentExtent;
        if (ext.Width == -1)
        {
            var fb = Window.FramebufferSize;
            ext = new VkExtent2D(Math.Clamp(fb.X, caps.MinImageExtent.Width, caps.MaxImageExtent.Width), Math.Clamp(fb.Y, caps.MinImageExtent.Height, caps.MaxImageExtent.Height));
        }
        SwapWidth = ext.Width; SwapHeight = ext.Height;
        if (SwapWidth == 0 || SwapHeight == 0) { _swapDirty = true; return; }

        var count = Math.Max(caps.MinImageCount, FramesInFlight + 1);
        if (caps.MaxImageCount > 0) count = Math.Min(count, caps.MaxImageCount);

        Span<VkSurfaceFormatKHR> formats = new VkSurfaceFormatKHR[Physical.GetSurfaceFormatsKHR_Count(_surface)];
        Physical.GetSurfaceFormatsKHR_Write(_surface, formats);
        // We tonemap and gamma encode in the post shader, so the swapchain must be a plain UNORM format.
        var pick = formats[0];
        foreach (var f in formats)
            if (f.Format is VkFormat.B8G8R8A8UNorm or VkFormat.R8G8B8A8UNorm) { pick = f; break; }
        _swapFormat = pick.Format; _swapColorSpace = pick.ColorSpace;

        var mode = VkPresentModeKHR.FifoKHR;
        if (!VSync)
        {
            Span<VkPresentModeKHR> modes = new VkPresentModeKHR[Physical.GetSurfacePresentModesKHR_Count(_surface)];
            Physical.GetSurfacePresentModesKHR_Write(_surface, modes);
            foreach (var m in modes) if (m == VkPresentModeKHR.MailboxKHR) mode = m;
        }

        var old = _swapchain;
        _swapchain = Device.CreateSwapchainKHR(new VkSwapchainCreateInfoKHR
        {
            Surface = _surface, MinImageCount = count, ImageFormat = _swapFormat, ImageColorSpace = _swapColorSpace, ImageExtent = ext,
            ImageArrayLayers = 1, ImageUsage = VkImageUsageFlags.ColorAttachmentBit | VkImageUsageFlags.TransferDstBit,
            ImageSharingMode = VkSharingMode.Exclusive, PreTransform = caps.CurrentTransform, CompositeAlpha = VkCompositeAlphaFlagsKHR.OpaqueBitKHR,
            PresentMode = mode, Clipped = true, OldSwapchain = old,
        }, null);
        if (old.IsNotNull()) Device.DestroySwapchainKHR(old, null);
        foreach (var s in _renderFinished) Device.DestroySemaphore(s, null);

        _swapImages = new VkImage[Device.GetSwapchainImagesKHR_Count(_swapchain)];
        Device.GetSwapchainImagesKHR_Write(_swapchain, _swapImages);
        _renderFinished = _swapImages.Select(_ => Device.CreateSemaphore(new VkSemaphoreCreateInfo(), null)).ToArray();
        SwapCount = _swapImages.Length;
        _swapDirty = false;
    }

    /// <summary>For measuring: when every picture was finished, by the card's own clock.</summary>
    public List<double> Ready;
    /// <summary>Lets the finished pictures go to a screen that asks for one every so many ms, and says how often it had to show the old one again.</summary>
    public static (int late, double worst) Shown(List<double> ready, double every = 1000 / 60.0)
    {
        var best = (late: int.MaxValue, worst: 0.0); for (var k = 0; k < 16; k++) { var t = ready[0] + every * k / 16; var late = 0; var worst = every; for (var i = 1; i < ready.Count; i++) { var next = t + every; while (next < ready[i]) next += every; if (next - t > every * 1.5) late++; worst = Math.Max(worst, next - t); t = next; } if (late < best.late) best = (late, worst); } return best;
    }
    public void MarkSwapchainDirty() => _swapDirty = true;
    /// <summary>Has the window only changed under us? Going to another window from full screen, minimising and resizing all do that, and the answer is to make new pictures for it.</summary>
    static bool Stale(Exception e) { var s = e.ToString(); return s.Contains("OUT_OF_DATE") || s.Contains("OutOfDate") || s.Contains("EXCLUSIVE_MODE_LOST"); }

    /// <summary>Starts a frame. Returns false when there is nothing to draw to (minimised window).</summary>
    public bool BeginFrame(out CommandBuffer cmd, out int imageIndex)
    {
        imageIndex = -1; cmd = default;
        var f = Current;
        Device.WaitForFence(f.Fence, -1);
        // pictures are finished in the order they were handed over, so with this one every earlier one is done as well
        while (_garbage.TryPeek(out var g) && g.after <= f.Sent) { _garbage.Dequeue(); g.free(); }

        if (_swapDirty) { Device.WaitIdle(); try { CreateSwapchain(); } catch (Exception e) when (Stale(e) || e.ToString().Contains("INITIALIZATION_FAILED") || e.ToString().Contains("IN_USE")) { _swapDirty = true; } if (_swapDirty) return false; }
        try
        {
            var r = Device.AcquireNextImageKHR(_swapchain, -1, f.Acquired, VkFence.NullHandle, out imageIndex);
            if (r == VkResult.SuboptimalKHR) _swapDirty = true;
        }
        catch (Exception e) when (Stale(e))
        {
            _swapDirty = true; return false;
        }
        Device.ResetFences([f.Fence]);
        f.RingHead = 0;
        f.Cmd.Reset();
        f.Cmd.Begin(VkCommandBufferUsageFlags.OneTimeSubmitBit);
        cmd = f.Cmd; if (_timed[FrameIndex]) { Span<ulong> at = stackalloc ulong[Marks]; if (Device.GetQueryPoolResults(_clock, FrameIndex * Marks, Marks, MemoryMarshal.AsBytes(at), new ByteSize64(8), VkQueryResultFlags._64Bit) == VkResult.Success) { Ready?.Add(at[Marks - 1] * _tickMs); for (var i = 1; i < Marks; i++) CardMs[i] = at[i] > at[i - 1] ? (at[i] - at[i - 1]) * _tickMs : 0; } CardMs[0] = CardMs.AsSpan(1).ToArray().Sum(); }
        cmd.ResetQueryPool(_clock, FrameIndex * Marks, Marks); _marked = 0; Stamp(cmd); _timed[FrameIndex] = true;
        return true;
    }

    /// <summary>Copies the finished picture to the swapchain image, submits and presents.</summary>
    public void EndFrame(int imageIndex, GpuImage final)
    {
        var f = Current; var cmd = f.Cmd;
        var dst = _swapImages[imageIndex];
        Barrier(cmd, final.Handle, VkImageLayout.TransferSrcOptimal, VkImageLayout.TransferSrcOptimal, VkImageAspectFlags.ColorBit); // the pages have to be on it before it is copied
        Barrier(cmd, dst, VkImageLayout.Undefined, VkImageLayout.TransferDstOptimal, VkImageAspectFlags.ColorBit);
        var sub = new VkImageSubresourceLayers { AspectMask = VkImageAspectFlags.ColorBit, LayerCount = 1 };
        var blit = new VkImageBlit { SrcSubresource = sub, DstSubresource = sub };
        blit.SrcOffsets[1] = new VkOffset3D { X = final.Width, Y = final.Height, Z = 1 };
        blit.DstOffsets[1] = new VkOffset3D { X = SwapWidth, Y = SwapHeight, Z = 1 };
        cmd.BlitImage(final.Handle, VkImageLayout.TransferSrcOptimal, dst, VkImageLayout.TransferDstOptimal, [blit], VkFilter.Linear);
        Barrier(cmd, dst, VkImageLayout.TransferDstOptimal, VkImageLayout.PresentSrcKHR, VkImageAspectFlags.ColorBit);
        while (_marked < Marks) Stamp(cmd); cmd.End();

        var signal = _renderFinished[imageIndex];
        f.Sent = ++_sent; Queue.Submit([f.Acquired], [VkPipelineStageFlags.TransferBit | VkPipelineStageFlags.ColorAttachmentOutputBit], [cmd], [signal], f.Fence);
        try
        {
            fixed (VkSwapchainKHR* sc = &_swapchain)
            {
                var r = Queue.PresentKHR(new VkPresentInfoKHR { WaitSemaphoreCount = 1, WaitSemaphores = &signal, SwapchainCount = 1, Swapchains = sc, ImageIndices = &imageIndex });
                if (r == VkResult.SuboptimalKHR) _swapDirty = true;
            }
        }
        catch (Exception e) when (Stale(e)) { _swapDirty = true; }
        FrameIndex = (FrameIndex + 1) % FramesInFlight;
        FrameNumber++;
    }

    // ------------------------------------------------------------------ memory

    public GpuBuffer CreateBuffer(int size, VkBufferUsageFlags usage, bool hostVisible)
    {
        var b = new GpuBuffer { Size = size };
        Vma.CreateBuffer(
            new VkBufferCreateInfo { Size = new ByteSize64((ulong)size), Usage = usage | VkBufferUsageFlags.TransferDstBit },
            new VmaAllocationCreateInfo
            {
                Usage = VmaMemoryUsage.Auto,
                Flags = !hostVisible ? VmaAllocationCreateFlags.None : VmaAllocationCreateFlags.HostAccessRandomBit | VmaAllocationCreateFlags.MappedBit | (size >= 1 << 20 ? VmaAllocationCreateFlags.DedicatedMemoryBit : VmaAllocationCreateFlags.None), // a big one goes back to Windows as soon as it is done with
            },
            out b.Handle, out b.Alloc, out var info);
        if (hostVisible) b.Mapped = (byte*)(void*)info.PMappedData;
        b.What = !hostVisible ? "models" : size >= 4 << 20 && usage != VkBufferUsageFlags.TransferSrcBit ? "hand-over" : "on the way"; Tally.Count(b.What, size); return b;
    }

    public GpuBuffer CreateStatic<T>(ReadOnlySpan<T> data, VkBufferUsageFlags usage) where T : unmanaged
    {
        var bytes = MemoryMarshal.AsBytes(data);
        var buf = CreateBuffer(Math.Max(bytes.Length, 16), usage, false);
        if (bytes.Length > 0) Upload(buf, bytes);
        return buf;
    }

    public void Upload(GpuBuffer dst, ReadOnlySpan<byte> bytes)
    {
        var staging = CreateBuffer(bytes.Length, VkBufferUsageFlags.TransferSrcBit, true);
        bytes.CopyTo(new Span<byte>(staging.Mapped, bytes.Length));
        var n = bytes.Length; if (Soft) { _copies.Add((staging, dst, n)); return; }
        Immediate(cmd => cmd.CopyBuffer(staging.Handle, dst.Handle, [new VkBufferCopy { Size = new ByteSize64((ulong)n) }]));
        DestroyNow(staging);
    }

    /// <summary>While playing, new models travel to the card at the head of the next picture. Waiting for the card to finish what it is doing first would cost a whole frame each.</summary>
    public bool Soft; readonly List<(GpuBuffer from, GpuBuffer to, int n)> _copies = new();
    readonly List<(GpuBuffer from, GpuImage to, int x, int y, int w, int h, bool fresh)> _pics = new();
    /// <summary>Room to write something in that is then to be copied into a picture. Any thread may ask.</summary>
    public Span<byte> Stage(int size, out GpuBuffer from) { from = CreateBuffer(size, VkBufferUsageFlags.TransferSrcBit, true); return new Span<byte>(from.Mapped, size); }
    /// <summary>Puts new pixels into part of a texture, at the head of the next picture.</summary>
    public void Patch(GpuImage to, GpuBuffer from, int x, int y, int w, int h) => _pics.Add((from, to, x, y, w, h, false));
    public void Flush(CommandBuffer cmd)
    {
        foreach (var (from, to, x, y, w, h, fresh) in _pics)
        {
            if (!to.Gone) { Barrier(cmd, to.Handle, fresh ? VkImageLayout.Undefined : VkImageLayout.ShaderReadOnlyOptimal, VkImageLayout.TransferDstOptimal, VkImageAspectFlags.ColorBit); CopyToImage(cmd, from.Handle, 0, to.Handle, x, y, w, h, w); Barrier(cmd, to.Handle, VkImageLayout.TransferDstOptimal, VkImageLayout.ShaderReadOnlyOptimal, VkImageAspectFlags.ColorBit); } Destroy(from);
        }
        _pics.Clear();
        if (_copies.Count == 0) return; foreach (var (from, to, n) in _copies) { if (!to.Gone) cmd.CopyBuffer(from.Handle, to.Handle, [new VkBufferCopy { Size = new ByteSize64((ulong)n) }]); Destroy(from); } _copies.Clear();
        cmd.PipelineBarrier(VkPipelineStageFlags.TransferBit, VkPipelineStageFlags.VertexInputBit, VkDependencyFlags.None, [new VkMemoryBarrier { SrcAccessMask = VkAccessFlags.TransferWriteBit, DstAccessMask = VkAccessFlags.VertexAttributeReadBit | VkAccessFlags.IndexReadBit }], [], []);
    }

    /// <summary>
    /// What is to be freed, and the picture that has to be finished before that. It goes by the pictures themselves and not by how often one was begun: when the window
    /// changes to or from full screen, a picture may be begun several times without any being handed over, while the card is still at work on the one before.
    /// </summary>
    readonly Queue<(long after, Action free)> _garbage = new(); long _sent;

    /// <summary>Frees the buffer once no frame in flight can still be using it.</summary>
    public void Destroy(GpuBuffer b)
    {
        if (b is not null) Later(() => DestroyNow(b));
    }

    /// <summary>Does something once the card is done with everything it has been given so far.</summary>
    public void Later(Action a) => _garbage.Enqueue((_sent + 1 + FramesInFlight, a));
    public void DestroyNow(GpuBuffer b) { b.Gone = true; Tally.Count(b.What, -b.Size); Vma.DestroyBuffer(b.Handle, b.Alloc); }

    public string KindOf(int i) { var m = Physical.GetMemoryProperties(); return $"{m.MemoryTypes[i].PropertyFlags}"; }

    GpuBuffer NewRing(int size) { var b = CreateBuffer(size, VkBufferUsageFlags.VertexBufferBit | VkBufferUsageFlags.IndexBufferBit | VkBufferUsageFlags.UniformBufferBit | VkBufferUsageFlags.StorageBufferBit | VkBufferUsageFlags.TransferSrcBit | ForRays, true); Tally.Count(b.What, -size); b.What = "hand-over"; Tally.Count(b.What, size); return b; }
    /// <summary>Makes sure this picture can hand over so many bytes. Only before anything has been: the card is done with this buffer by then, so another can take its place. True if it did.</summary>
    public bool Reserve(int bytes)
    {
        var f = Current; f.RingMost = Math.Max(f.RingMost, bytes); int Fit(int n) => (int)Math.Min(int.MaxValue & ~0xFFFFF, ((long)n * 3 / 2 >> 20) + 1 << 20); int want;
        if (bytes > f.Ring.Size) want = Fit(bytes); else if (++f.RingQuiet < 900) return false; else { want = Math.Max(RingSize, Fit(f.RingMost)); f.RingMost = f.RingQuiet = 0; if (want > f.Ring.Size / 2) return false; } // a peak long gone gives its room back
        if (f.RingHead > 0) throw new InvalidOperationException("The hand-over buffer cannot change in the middle of a picture"); DestroyNow(f.Ring); f.Ring = NewRing(want); return true;
    }

    /// <summary>Sub-allocates from this frame's ring buffer. Data written there lives until the frame completes.</summary>
    public Span<T> RingAlloc<T>(int count, out int offset) where T : unmanaged
    {
        var f = Current;
        var size = count * sizeof(T);
        offset = (f.RingHead + 255) & ~255;
        if (offset + size > f.Ring.Size) throw new InvalidOperationException($"Frame ring buffer exhausted ({size} bytes requested)");
        f.RingHead = offset + size;
        return new Span<T>(f.Ring.Mapped + offset, count);
    }

    public GpuImage CreateImage(int w, int h, VkFormat fmt, VkImageUsageFlags usage, VkImageAspectFlags aspect, VkSampleCountFlags samples = VkSampleCountFlags._1Bit)
    {
        var img = new GpuImage { Width = w, Height = h, Format = fmt, Samples = samples };
        Vma.CreateImage(
            new VkImageCreateInfo
            {
                ImageType = VkImageType._2D, Format = fmt, Extent = new VkExtent3D { Width = w, Height = h, Depth = 1 }, MipLevels = 1, ArrayLayers = 1,
                Samples = samples, Tiling = VkImageTiling.Optimal, Usage = usage, SharingMode = VkSharingMode.Exclusive, InitialLayout = VkImageLayout.Undefined,
            },
            new VmaAllocationCreateInfo { Usage = VmaMemoryUsage.Auto },
            out img.Handle, out img.Alloc, out _);
        img.View = Device.CreateImageView(new VkImageViewCreateInfo
        {
            Image = img.Handle, ViewType = VkImageViewType._2D, Format = fmt,
            SubresourceRange = new VkImageSubresourceRange { AspectMask = aspect, LevelCount = 1, LayerCount = 1 },
        }, null);
        img.What = (usage & VkImageUsageFlags.TransferDstBit) != 0 ? "textures" : (usage & VkImageUsageFlags.DepthStencilAttachmentBit) != 0 && w == h ? "shadow map" : "screen"; img.Bytes = (long)w * h * (fmt switch { VkFormat.R16G16B16A16SFloat => 8, VkFormat.R8UNorm or VkFormat.Bc7UNormBlock => 1, VkFormat.R16UNorm or VkFormat.D16UNorm => 2, _ => 4 }); Tally.Count(img.What, img.Bytes); return img;
    }

    public void DestroyImage(GpuImage i)
    {
        if (i is null) return; i.Gone = true; Tally.Count(i.What, -i.Bytes);
        Device.DestroyImageView(i.View, null);
        Vma.DestroyImage(i.Handle, i.Alloc);
    }

    /// <summary>Creates a sampled texture from tightly packed pixels.</summary>
    public GpuImage CreateTexture(int w, int h, VkFormat fmt, ReadOnlySpan<byte> pixels)
    {
        if (Soft) { pixels.CopyTo(Stage(pixels.Length, out var from)); var o = CreateTexture(w, h, fmt); Fill(o, from); return o; }
        var img = CreateImage(w, h, fmt, VkImageUsageFlags.SampledBit | VkImageUsageFlags.TransferDstBit, VkImageAspectFlags.ColorBit);
        var staging = CreateBuffer(pixels.Length, VkBufferUsageFlags.TransferSrcBit, true);
        pixels.CopyTo(new Span<byte>(staging.Mapped, pixels.Length));
        Immediate(cmd =>
        {
            Barrier(cmd, img.Handle, VkImageLayout.Undefined, VkImageLayout.TransferDstOptimal, VkImageAspectFlags.ColorBit);
            CopyToImage(cmd, staging.Handle, 0, img.Handle, 0, 0, w, h, w);
            Barrier(cmd, img.Handle, VkImageLayout.TransferDstOptimal, VkImageLayout.ShaderReadOnlyOptimal, VkImageAspectFlags.ColorBit);
        });
        DestroyNow(staging);
        return img;
    }

    /// <summary>A texture with nothing on it yet. Any thread may ask.</summary>
    public GpuImage CreateTexture(int w, int h, VkFormat fmt) => CreateImage(w, h, fmt, VkImageUsageFlags.SampledBit | VkImageUsageFlags.TransferDstBit, VkImageAspectFlags.ColorBit);
    /// <summary>Gives a new texture its pixels, which lie ready in shared memory. They travel at the head of the next picture.</summary>
    public void Fill(GpuImage to, GpuBuffer from) => _pics.Add((from, to, 0, 0, to.Width, to.Height, true));

    public static void CopyToImage(CommandBuffer cmd, VkBuffer src, int offset, VkImage dst, int x, int y, int w, int h, int rowLength)
    {
        cmd.CopyBufferToImage(src, dst, VkImageLayout.TransferDstOptimal, [new VkBufferImageCopy
        {
            BufferOffset = new ByteSize64((ulong)offset), BufferRowLength = rowLength,
            ImageSubresource = new VkImageSubresourceLayers { AspectMask = VkImageAspectFlags.ColorBit, LayerCount = 1 },
            ImageOffset = new VkOffset3D { X = x, Y = y }, ImageExtent = new VkExtent3D { Width = w, Height = h, Depth = 1 },
        }]);
    }

    /// <summary>A deliberately blunt full barrier. There are about a dozen a frame, so precision would buy nothing.</summary>
    public static void Barrier(CommandBuffer cmd, VkImage image, VkImageLayout from, VkImageLayout to, VkImageAspectFlags aspect)
    {
        cmd.PipelineBarrier(VkPipelineStageFlags.AllCommandsBit, VkPipelineStageFlags.AllCommandsBit, VkDependencyFlags.None, [], [],
        [
            new VkImageMemoryBarrier
            {
                SrcAccessMask = VkAccessFlags.MemoryWriteBit, DstAccessMask = VkAccessFlags.MemoryReadBit | VkAccessFlags.MemoryWriteBit,
                OldLayout = from, NewLayout = to, SrcQueueFamilyIndex = VK.QUEUE_FAMILY_IGNORED, DstQueueFamilyIndex = VK.QUEUE_FAMILY_IGNORED,
                Image = image, SubresourceRange = new VkImageSubresourceRange { AspectMask = aspect, LevelCount = 1, LayerCount = 1 },
            },
        ]);
    }

    public void Immediate(Action<CommandBuffer> record)
    {
        var cmd = Device.AllocateCommandBuffer(new VkCommandBufferAllocateInfo { CommandPool = _immPool, Level = VkCommandBufferLevel.Primary });
        cmd.Begin(VkCommandBufferUsageFlags.OneTimeSubmitBit);
        record(cmd);
        cmd.End();
        Queue.Submit([], [], [cmd], [], _immFence);
        Device.WaitForFence(_immFence, -1);
        Device.ResetFences([_immFence]);
        Device.FreeCommandBuffers(_immPool, [cmd]);
    }

    /// <summary>Reads an RGBA8 image that is in TransferSrcOptimal layout back to the CPU.</summary>
    public byte[] ReadBack(GpuImage img)
    {
        Device.WaitIdle();
        var n = img.Width * img.Height * 4;
        var buf = CreateBuffer(n, VkBufferUsageFlags.TransferDstBit, true);
        Immediate(cmd => cmd.CopyImageToBuffer(img.Handle, VkImageLayout.TransferSrcOptimal, buf.Handle, [new VkBufferImageCopy
        {
            ImageSubresource = new VkImageSubresourceLayers { AspectMask = VkImageAspectFlags.ColorBit, LayerCount = 1 },
            ImageExtent = new VkExtent3D { Width = img.Width, Height = img.Height, Depth = 1 },
        }]));
        var data = new Span<byte>(buf.Mapped, n).ToArray();
        DestroyNow(buf);
        return data;
    }

    // ------------------------------------------------------------------ shaders

    readonly List<VkShaderModule> _modules = new();
    public VkShaderModule Compile(string name, string glsl, ShaderKind kind, bool rays = false) { var m = ShaderModuleExtensions.FromSpirv(Device, Plates.Spirv(name, glsl, kind, rays), null); lock (_modules) _modules.Add(m); return m; }
    /// <summary>Once the pipelines stand, the shaders they were made from are no longer needed.</summary>
    public void DropModules() { lock (_modules) { foreach (var m in _modules) Device.DestroyShaderModule(m, null); _modules.Clear(); } }

    public void Dispose()
    {
        Device.WaitIdle();
    }
}
