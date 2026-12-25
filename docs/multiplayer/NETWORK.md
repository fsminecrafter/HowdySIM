# HowdySim.Net: how to use it

One UDP socket for each side, TCP connections if the host wants them, own threads inside, no packages, knows nothing about the game. `using HowdySim.Net;`

**Three rules.** Call `Poll` every frame until it says false. Sending never waits. `Dispose` at the end (it takes up to 0.6 s to say goodbye, and up to 2.5 s more if a port in the router has to be given back).
`Poll` belongs to one thread. Sending may be done from any. Player's mistakes never throw; a channel number that does not exist does.

## Host

```csharp
var host = NetHost.Start(new() { Name = "Cole's world", Note = "Spring 1899", Version = build, Password = null, MaxGuests = 8, Secret = settings.NetSecret });
settings.NetSecret = host.Secret;         // the same secret next time, so friends' old code still works if the addresses are the same
ShowCode(host.Code);                      // changes when Internet does, so read it whenever it is drawn

// once a frame
while (host.Poll(out var e)) switch (e.Kind)
{
    case NetKind.Joined:    if (host.Guests.FirstOrDefault(x => x.Id == e.Guest) is { } g) { session.Come(g.Id, g.Name, g.Key); host.SendBig(g.Id, 0, snapshot); } break;   // null: gone again already, Left follows
    case NetKind.Delivered: session.HasWorld(e.Guest); break;          // the snapshot is over there
    case NetKind.Message:   if (e.Channel == 0) session.Command(e.Guest, e.Data); else session.Chat(e.Guest, e.Data); break;
    case NetKind.Newest:    session.State(e.Guest, e.Data); break;
    case NetKind.Left:      session.Gone(e.Guest, e.Why); break;       // Why.Replaced: the same player came in again, Joined follows
    case NetKind.Internet:  ShowDoor(host.Internet, host.Code); break;
}
// once a tick
foreach (var g in host.Guests) { host.Send(g.Id, 0, differences[g.Id]); host.SendNewest(g.Id, 0, effects[g.Id]); }

host.OpenToInternet();                    // only after the player has clicked for it
host.Kick(id, "No cheating.");
host.Dispose();
```

## Guest

```csharp
var guest = NetGuest.Join(typed, new() { Name = me, Version = build, Password = typedPassword, Key = settings.PlayerKey /* 16 random bytes made once */ });

while (guest.Poll(out var e)) switch (e.Kind)
{
    case NetKind.Joined:   ShowLoading(guest.HostName); break;
    case NetKind.Progress: ShowProgress(e.Done, e.Total); break;
    case NetKind.Big:      OpenWorld(e.Data); break;
    case NetKind.Message:  if (e.Channel == 0) mirror.Hear(e.Data); else if (e.Channel == 1) Answer(e.Data); else Chat(e.Data); break;
    case NetKind.Newest:   Effects(e.Data); break;
    case NetKind.Left:     Say(Plain.Words(e.Why, e.Text)); if (e.Why == Why.Lost) TryAgain(); break;   // a new Join with the same Key takes the old seat over at once
}
guest.SendNewest(0, state); guest.Send(0, command); guest.Leave(); guest.Dispose();
```

`typed` is a join code, or an address or name with or without a port. Nonsense comes back as `Left` with `Why.BadAddress` and plain words in `Text`. Failing to get in is also `Left`, never preceded by `Joined`.

## Games on the local network

```csharp
var list = new LanBrowser();              // while the join page is open; Dispose afterwards
foreach (var g in list.Games) Row(g.Name, g.Note, g.Players, g.MaxPlayers, g.Version, g.NeedsPassword, g.Ms);
NetGuest.Join(list.Games[i], options);
```

## UDP, TCP and tunnels

```csharp
var host = NetHost.Start(new() { ..., By = Carry.Udp /* Tcp, Both */, Port = 41899, Exact = true });   // Exact: this port or a SocketException
host.UseAddress("name.at.ply.gg:12345");  // looked up in the background and again every ten minutes; NetKind.Internet says how it went, host.Trouble and host.Outside too
```

- **TCP carries the very same sealed packets**, each with two bytes of length in front (`Pipe.cs`). `Link` does not know the difference, so order, resending and encryption work as they do by UDP. If the connection breaks, the guest dials again every 0.4 s and the link goes on where it was; it is lost only after `Timeout`.
- By TCP alone there is no UDP socket at all, and the game is in no `LanBrowser` list.
- **Guests need not know.** `GuestOptions.By` is `Both`: UDP first, TCP as well when nobody has answered after 0.7 s. The join code is the same for both.
- A host at a port outside 41899 to 41906 also listens at one of those, only to tell `LanBrowser` where the game is.
- At most 128 TCP connections, 16 from one address. Whoever shows no good key within 8 s is cut off, and the oldest of them goes first when it is full.
- The router is asked for the protocols that are in use.
- **Whoever comes through a tunnel seems to sit at the host's computer.** So nobody from there walks in without the code, except the player whose key is `HostOptions.Owner`. Once `UseAddress` is set, neighbours need the code too. `HostOptions.OpenHere` lifts the first rule, for tests.
- Tests: `soak net tcp`, `net tunnel`, `net port`, and `by=tcp` or `by=both` after any other. The tunnel in them is a stand-in on this computer. The real playit.gg has not been tried.

## Three ways to send

| | Channels | Size | What it promises |
|---|---|---|---|
| `Send` | 0-31 | host to guest 256 KB, guest to host 64 KB | arrives, in order within its channel |
| `SendNewest` | 0-63 | 64000 bytes, best under 1000 | only the newest; never goes backwards; the last one always arrives |
| `SendBig` | 0-3 | host to guest 64 MB, guest to host 4 MB | arrives, behind everything else, with `Progress` there and `Delivered` here. The array is not copied |

Each kind has channel numbers of its own. `false` means it was not sent: nobody there, or too large. If more than 32 MB of messages wait for a guest, the guest is let go (`Why.TooSlow`), because the differences build on each other.
For the design's table: differences `Send` 0, answers `Send` 1, chat `Send` 2, commands `Send` 0, state and effects `SendNewest` 0, snapshot `SendBig` 0.

## Who gets in

- The **join code** always lets in (15 characters for a local network, 22 with an internet address, 27 with Tailscale as well).
- With a **password** everybody else needs that.
- Without one, players **on the same local network walk in**; from anywhere else, and from the same computer, the code is needed. `HostOptions.Neighbours = false` asks neighbours for the code too.
- `Version` must be exactly the same on both sides, so put the build into it.
- `GuestInfo.Key` tells the session who came back. Never show it or send it to other guests.

## Good to know

- `GuestInfo.Line` and `guest.Line`: `Ms`, `InPerSecond`, `OutPerSecond`, `Loss`, `Waiting`, `BigWaiting` (how much of the snapshot is still to go). `Quiet` is the seconds since the last sign of life; above 2 or 3 show "waiting for...". After `Timeout` (10 s) they are lost.
- The line stays up while the game does not poll, for instance while it opens the world. Up to 4 MB wait in the guest, the rest stays with the host.
- Guests are held to 1000 messages and 512 KB a second in the long run (`HostOptions.FromGuests`); a faster one is slowed down, not thrown out.
- `host.Places()` lists the computer's addresses with adapter names, `host.UsePublicAddress` puts an address into the code when the player forwarded the port by hand.
- `Plain.Words(why)` and `Plain.Words(door)` give plain sentences for every case.
- Windows asks about the firewall the first time somebody hosts. If the player says no, nobody can join, so say so on the host page beforehand.
- `BadLine` in the options of both sides makes a bad connection for tests. In tests set `Bind = IPAddress.Loopback`, then Windows does not ask.
- `OpenToInternet` can be called again after a no, for instance when the player has switched on UPnP. `CloseToInternet` gives the port back. `Door.Open` means the router said yes; whether friends really get through also depends on the firewall.
- IPv4 only.

## How late the differences come

Measured on 127.0.0.1 with 100 ms delay each way, up to 20 ms jitter, 2 % loss both ways, four guests, 900 to 1500 bytes ten times a second each, plus state, effects, commands, chat and one guest who fetches 4 MB; 60 s each. The middle is about 30 ms above the line itself; timers and polling are the likely reason (small messages without any delay take 16 ms), but that was not measured apart.

| The host can send | middle | slowest twentieth | worst | to the others while one fetches the world | 4 MB take |
|---|---|---|---|---|---|
| without limit | 141 ms | 350 ms | 1099 ms | 141 ms, worst 492 | 2.1 s |
| 10 Mbit/s | 141 ms | 346 ms | 708 ms | 205 ms, worst 607 | 4.3 s |
| 5 Mbit/s | 142 ms | 349 ms | 728 ms | 222 ms, worst 893 | 8.2 s |

The late ones wait for a lost packet to be sent again (one more round trip, seldom two). So the mirror should expect gaps of half a second now and then, and a second at worst. Run it again with `soak net load 60 [bytes per second]`.
