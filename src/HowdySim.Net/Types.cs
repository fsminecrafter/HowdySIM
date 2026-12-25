using System.Net;

namespace HowdySim.Net;

public enum NetKind
{
    /// <summary>Host: this guest is in. Guest: we are in.</summary>
    Joined,
    /// <summary>Host: this guest is gone. Guest: we are out, or never got in. Why and Text say how it came about.</summary>
    Left,
    /// <summary>A message that is never lost and comes in the order it was sent on its channel.</summary>
    Message,
    /// <summary>The newest state on a channel. Older ones that nobody had read yet are gone.</summary>
    Newest,
    /// <summary>A big transfer is all here.</summary>
    Big,
    /// <summary>A big transfer is coming in: Done of Total bytes so far.</summary>
    Progress,
    /// <summary>A big transfer that we sent has arrived whole on the other side.</summary>
    Delivered,
    /// <summary>Host: what became of the door to the internet, see NetHost.Internet.</summary>
    Internet
}

/// <summary>What carries the packets. UDP is quicker on a bad line. TCP gets through where nothing else is let through, and some tunnels carry only one of them.</summary>
public enum Carry : byte { Udp, Tcp, Both }

/// <summary>Why somebody is out, or never got in.</summary>
public enum Why : byte { None, Left, HostClosed, Kicked, Lost, TooSlow, Broken, NoAnswer, Full, WrongVersion, NeedsPassword, WrongPassword, NeedsCode, WrongCode, TooManyTries, BadAddress, /* the same player came in again */ Replaced }

/// <summary>One thing that happened, as Poll hands it out. Guest is who it is about or from; 0 is the host.</summary>
public readonly record struct NetEvent(NetKind Kind, int Guest, int Channel = 0, byte[] Data = null, Why Why = Why.None, string Text = "", long Done = 0, long Total = 0);

/// <summary>How a line is doing. Loss is the share of packets lost lately, 0 to 1, both ways together. Waiting is what we sent that has not arrived yet, of small messages and of big transfers.</summary>
public sealed record LineState(double Ms, double Jitter, double InPerSecond, double OutPerSecond, double Loss, long Waiting, long BigWaiting)
{
    public static readonly LineState None = new(0, 0, 0, 0, 0, 0, 0);
}

/// <summary>A guest as the host sees them. Quiet is how many seconds ago the last sign of life came; one comes every second even when there is nothing to say, so from two or three on something is wrong.</summary>
public sealed class GuestInfo
{
    internal Link Link; public int Id { get; internal init; }
    public string Name { get; internal init; }
    /// <summary>The key this player's game keeps for them, empty if it sent none. It is what makes them the same person next time, so never show it or pass it on.</summary>
    public byte[] Key { get; internal init; } = [];
    public IPEndPoint Address => Link.At.Point; /// <summary>Whether they came by TCP.</summary>
    public bool ByTcp => Link.At.Tcp;
    public LineState Line => Link.State;
    public double Quiet => Math.Max(0, NetPeer.Now - Link.Heard);
}

/// <summary>A bad connection to try things on. It works on what this side sends, so set it on both sides for both ways.</summary>
public sealed class BadLine
{
    /// <summary>Milliseconds one way, and up to this many more at random, which also puts packets out of order.</summary>
    public double Delay, Jitter;
    /// <summary>Shares from 0 to 1: lost, held up so that later ones overtake them, sent twice.</summary>
    public double Loss, Reorder, Twice;
    /// <summary>Bytes per second the line can carry, 0 for no limit. What would have to queue for longer than QueueMs is lost, as in a router.</summary>
    public double Rate, QueueMs = 250; public int Seed = 1;
}

/// <summary>What one side will take from the other before it hangs up.</summary>
public sealed class NetLimits
{
    /// <summary>The largest Message and the largest Big, in bytes.</summary>
    public int Message = 256 << 10, Big = 64 << 20;
    /// <summary>What may lie unread before the sender is made to wait.</summary>
    public int Unread = 4 << 20;
    /// <summary>Messages and bytes per second in the long run. A sender above it is slowed down, not thrown out. 0 is no limit.</summary>
    public int MessagesPerSecond, BytesPerSecond;
    /// <summary>What may lie unsent for one receiver. Beyond it they cannot keep up and are let go, since a message that is never lost cannot be skipped.</summary>
    public long Unsent = 32 << 20, BigUnsent = 256 << 20;
    /// <summary>What a stranger's computer may send to the host.</summary>
    public static NetLimits FromGuest => new() { Message = 64 << 10, Big = 4 << 20, Unread = 1 << 20, MessagesPerSecond = 1000, BytesPerSecond = 512 << 10 };
}

/// <summary>Plain words for the player, for a game that has none better.</summary>
public static class Plain
{
    public static string Words(Why why, string text = "") => why switch
    {
        Why.Left => "They left the game.",
        Why.HostClosed => "The host closed the game.",
        Why.Kicked => string.IsNullOrEmpty(text) ? "The host sent you away." : $"The host sent you away: {text}",
        Why.Lost => "The connection was lost.",
        Why.TooSlow => "The connection is too slow to keep up with the game.",
        Why.Broken => "The other side sent something that makes no sense. Do both have the same version of the game?",
        Why.NoAnswer => "Nobody answered. Is the game still running there, and did the host allow it through the firewall?",
        Why.Full => "The game is full.",
        Why.WrongVersion => string.IsNullOrEmpty(text) ? "The host has another version of the game." : $"The host has another version of the game: {text}.",
        Why.NeedsPassword => "This game needs a password.",
        Why.WrongPassword => "That is not the password.",
        Why.NeedsCode => "This game needs its join code. Ask the host for it.",
        Why.WrongCode => "That code is from another game. Ask the host for the new one.",
        Why.TooManyTries => "Too many wrong tries. Wait a minute and try again.",
        Why.Replaced => "You joined this game again from another window or computer.",
        Why.BadAddress => string.IsNullOrEmpty(text) ? "That is neither a join code nor an address." : text,
        _ => ""
    };
    public static string Words(Door door) => door switch
    {
        Door.Trying => "Asking the router to let friends in...",
        Door.Open => "Friends can join over the internet with the code.",
        Door.NoRouter => "No router answered. Switch on UPnP in the router, forward the port by hand, or meet over Tailscale or Hamachi.",
        Door.Refused => "The router will not open the port. Switch on UPnP in the router, forward the port by hand, or meet over Tailscale or Hamachi.",
        Door.BehindAnotherNat => "Your internet provider shares one address among several homes, so nobody can reach this computer from outside. Meet over Tailscale or Hamachi, or let a friend host.",
        _ => "Only this local network can join."
    };
}
