using Brutal.ImGuiApi;
using Brutal.VulkanApi;

namespace HowdySim.Game;

/// <summary>
/// The pages draw each letter in each size the first time it is wanted, on a sheet that then has to go to the card. The
/// library would do that itself, but it stops everything until the card has nothing left to do, which costs a whole picture
/// each time. Here the new letters travel at the head of the picture that needs them.
/// </summary>
public sealed unsafe partial class App
{
    readonly Dictionary<int, (GpuImage img, ImTextureRef tex)> _letters = new();

    void Letters()
    {
        var all = ImGui.GetPlatformIO().Textures;
        for (var i = 0; i < all.Count; i++)
        {
            var t = new ImTextureDataPtr(all[i]); if (t.Status == ImTextureStatus.OK || t.Status == ImTextureStatus.Destroyed) continue; var id = t.UniqueID;
            if (t.Status == ImTextureStatus.WantCreate)
            {
                if (t.BytesPerPixel != 4) continue; var img = Dev.CreateTexture(t.Width, t.Height, VkFormat.R8G8B8A8UNorm, new ReadOnlySpan<byte>((byte*)t.GetPixels(), t.Width * t.Height * 4)); var tex = _vk.AddTexture(R.Linear, img.View, VkImageLayout.ShaderReadOnlyOptimal);
                _letters[id] = (img, tex); t.SetTexID(tex._TexID); t.SetStatus(ImTextureStatus.OK);
            }
            else if (t.Status == ImTextureStatus.WantUpdates && _letters.TryGetValue(id, out var l))
            {
                var q = t.UpdateRect; int x = q.x, y = q.y, w = q.w, h = q.h; if (w > 0 && h > 0) { var to = Dev.Stage(w * h * 4, out var from); for (var j = 0; j < h; j++) new ReadOnlySpan<byte>((byte*)t.GetPixelsAt(x, y + j), w * 4).CopyTo(to.Slice(j * w * 4)); Dev.Patch(l.img, from, x, y, w, h); }
                t.SetStatus(ImTextureStatus.OK);
            }
            else if (t.Status == ImTextureStatus.WantDestroy && t.UnusedFrames >= Gpu.FramesInFlight && _letters.Remove(id, out var old))
            {
                Dev.Later(() => { _vk.RemoveTexture(old.tex); Dev.DestroyImage(old.img); }); t.SetTexID(default); t.SetStatus(ImTextureStatus.Destroyed);
            }
        }
    }
}
