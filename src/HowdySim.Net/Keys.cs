using System.Security.Cryptography;
using System.Text;

namespace HowdySim.Net;

/// <summary>
/// Who may come in, and the keys for what is said afterwards. Both sides agree on a key with ECDH on P-256, and the join code's
/// secret or the password is mixed into it with HKDF, so listening in gives nothing to try passwords on. Traffic goes under AES-GCM.
/// The guest has to show first that it knows the secret, so a stranger who knocks learns nothing either.
/// </summary>
static class Keys
{
    public const int Proto = 1, Hello = 1, Challenge = 2, Join = 3, Welcome = 4, Refuse = 5, Probe = 6, Answer = 7, Data = 1, Opening = 6;
    /// <summary>A knock is at least as long as any answer to it, so nobody can use a host to flood somebody else.</summary>
    public const int HelloSize = 340, ProbeSize = 280;
    public const int ModeOpen = 0, ModeCode = 1, ModePassword = 2, VersionMax = 32, NameMax = 60, NoteMax = 80, TextMax = 200, KeyMax = 32;
    public static ReadOnlySpan<byte> Magic => "HWDY"u8;

    public static Out Start(Span<byte> into, int type) { var w = new Out(into); w.Put(Magic); w.U8(Proto); w.U8(type); return w; }

    /// <summary>Makes every guess at a password expensive for somebody who poses as the host to collect them.</summary>
    public static byte[] Stretch(ReadOnlySpan<byte> secret, ReadOnlySpan<byte> salt) => Rfc2898DeriveBytes.Pbkdf2(secret, salt, 200_000, HashAlgorithmName.SHA256, 32);
    public static byte[] OfCode(ulong secret, ReadOnlySpan<byte> salt) => Stretch(Encoding.ASCII.GetBytes($"code {secret:x}"), salt);
    public static byte[] OfPassword(string word, ReadOnlySpan<byte> salt) => Stretch(Encoding.UTF8.GetBytes("word " + word), salt);

    public static ECDiffieHellman New() => ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
    public static byte[] Public(ECDiffieHellman k) { var q = k.ExportParameters(false).Q; var b = new byte[64]; q.X.CopyTo(b, 32 - q.X.Length); q.Y.CopyTo(b, 64 - q.Y.Length); return b; }
    /// <summary>Null when the other side's key is not a point on the curve.</summary>
    static byte[] Agree(ECDiffieHellman mine, ReadOnlySpan<byte> theirs)
    {
        try { using var o = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = theirs[..32].ToArray(), Y = theirs[32..].ToArray() } }); return mine.DeriveRawSecretAgreement(o.PublicKey); }
        catch (CryptographicException) { return null; }
    }

    /// <summary>What both sides end up with after the challenge, if both know the same secret.</summary>
    public sealed class Bond
    {
        byte[] _root, _said;
        public static Bond Make(ECDiffieHellman mine, ReadOnlySpan<byte> theirs, byte[] secret, ReadOnlySpan<byte> random, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> cookie, ReadOnlySpan<byte> host, ReadOnlySpan<byte> guest, int mode, string version)
        {
            var z = Agree(mine, theirs); if (z == null) return null; using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); h.AppendData("HowdySim net 1"u8); h.AppendData(random); h.AppendData(salt); h.AppendData(cookie); h.AppendData(host); h.AppendData(guest); h.AppendData([(byte)mode]); h.AppendData(Encoding.UTF8.GetBytes(version));
            var said = h.GetHashAndReset(); return new Bond { _said = said, _root = HKDF.Extract(HashAlgorithmName.SHA256, [.. z, .. secret ?? new byte[32]], said) };
        }
        byte[] Key(string use, ReadOnlySpan<byte> more = default) => HKDF.Expand(HashAlgorithmName.SHA256, _root, 32, [.. Encoding.ASCII.GetBytes(use), .. more]);
        /// <summary>Shows that the guest knows the secret. A plain HMAC and not the tag of AES-GCM, because one ciphertext can be built to fit many keys at once and so try many passwords.</summary>
        public byte[] GuestProof() => HMACSHA256.HashData(Key("guest proof"), _said);
        public byte[] HostProof(ReadOnlySpan<byte> more) => HMACSHA256.HashData(Key("host proof"), (byte[])[.. _said, .. more]);
        public AesGcm Name() => new(Key("name"), 16);
        // the host's fresh random is in these, so that a join played back to it never leads to the same key twice
        public AesGcm Body(ReadOnlySpan<byte> random) => new(Key("welcome", random), 16);
        public AesGcm ToHost(ReadOnlySpan<byte> random) => new(Key("to host", random), 16);
        public AesGcm ToGuest(ReadOnlySpan<byte> random) => new(Key("to guest", random), 16);
    }
}
