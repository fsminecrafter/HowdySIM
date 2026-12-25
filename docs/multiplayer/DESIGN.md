# HowdySim multiplayer: design

**Built on 2026-12-25.** This is the plan it was built from, and its numbers are from the day before. How it works now is written at the top of each file in `src/HowdySim.Net`, `src/HowdySim.Party` and `src/HowdySim.Server`, and in `src/HowdySim.Sim/Seats.cs`, `Mirror.cs` and `Commands.cs`.

Status 2026-12-24. Design and proof only; nothing in the project itself was changed. All experiments ran in a copy of the source taken that day at about 14:47, so line numbers may have moved.

Marks used below: **[M]** measured, **[R]** read in the code, **[G]** a guess or a design choice not tried.
The machine was busy with other work during all measurements, so times are upper bounds.

## 0. The choice

**The host alone runs the world. Each guest holds a mirror `World` that is fed with differences.** Lockstep is rejected.

Proven by experiment: the difference stream (size, correctness, cost), the joining sizes, and why lockstep fails.
**Not proven:** the seat refactor (several players in one World). It is designed from an audit of the code. The rewriting script was planned but never run, because the work was stopped by the usage limit. Nothing was tried over a real network either.

## 1. Evidence

World used: `lag.howdy`, 16 km, 1799 people, 1923 animals, 700 buildings, 102 655 trees, about 3150 patches, 14.7 MB save. Baseline 3.5 ms a tick including the slow first ticks, ledger faults 0 [M].

### Lockstep
| Question | Result |
|---|---|
| Same save, same commands, two processes, no helper threads, 1800 ticks | identical [M] |
| The same, but run as the game runs it (paced, scout thread, `Between`) | different at the first check, tick 300 [M] |
| Running world against a copy opened from its own save | dice differ at tick 1; after 1800 ticks 954 of 1799 people and 1630 of 1927 animals differ [M] |
| Two copies opened from the same save | identical through 1800 ticks, books byte-identical [M] |
| Math library without FMA3 (stand-in for another processor) | `Math.Sin/Exp` differ, `MathF` same on 2 M samples, the sim stayed identical for 1800 ticks [M] |
| Other Windows or C runtime versions | not tested |

Lockstep would therefore need: the host reopening its save (3.4-4.2 s stop for everybody [M]) at each join, deterministic scouts, player movement by tick instead of by frame, no waking of patches by the camera, and every later change to the game staying deterministic. Too fragile for a game still being worked on.

### Host runs, guests mirror
The prototype really told, packed, read and applied the differences into a second `World`.

| Item | Result [M] |
|---|---|
| Interest radius 130 m, 61-103 people near | 900-1048 B a tick after Brotli, 72-84 kbit/s per guest |
| Interest radius 260 m, 194 people near | 1476 B a tick, 118 kbit/s per guest |
| Largest tick before packing (130 m) | about 2600 B |
| Included | the whole 16 km world swept every 10-20 s |
| Correctness | 0 differences between the mirror and the host's shadow; near people within 0.009 m |
| Host cost per guest | 1.8-2.1 ms a tick, unoptimised, ten times a second |
| Guest cost | 0.04-0.07 ms a tick |
| Ground | 52 patches compared in 0.9-2.5 ms every 20 ticks, 38 B a tick |

Not in these numbers: Fx, bullets, large Harm/Fabric changes, per-seat state, detailed field growth, trees waking, real network overhead.

### Joining
| Item | Result [M] |
|---|---|
| World JSON | 29.0 MB, 3.5 MB at Brotli q1 in 106 ms |
| of which trees | 19.2 MB of JSON; 772 KB in a compact form |
| Patches as saved | 35.2 MB, 10.5 MB packed |
| Patches as differences from what the seed makes | 1616 KB, 339 KB packed; took 9.6 s on one thread, can run in parallel |
| Taking the snapshot (`Hold`) | five chunks: 82 + 12 + 12 + 5 + 1.5 ms |
| Opening on the guest | 3.4-4.2 s |

So a join is about 4 MB instead of 14.8 MB. At 20 Mbit/s that is about 2 s of sending plus about 4 s of opening [G].

## 2. Several players in one World: seats

`Player` is `People[0]` and the literal 0 means "the player" all over the code. The idea in the task holds, with one correction: 0 has **two** meanings, and they need different replacements.

- **This player** becomes `You` (person id of the seat being served).
- **Any player** becomes `Ours(id)`, true for every seat's person. This is the automation that must leave player property alone: Camp, Growth, Husbandry.Tended, Lockdown (Biz.Owner); Backroom, Current, Decay, Keepers, People, Refuse, Seasons, Wildfire (Building.Owner); Capital.Worth, Founding.Planned/MayStand, Towns (Town.Founder); Trade (Project.Payer). First sorting from reading; check each one.

```csharp
public sealed class Seat { public int Body; public PlayerState Me; public Controls Ctl; /* + the fields listed below */ }
Seat _s;                                             // the seat being served
public Person Player => P(_s.Body);
[JsonIgnore] public ref float Pace => ref _s.Pace;   // same for each moved field
public int You => _s.Body;
public bool Ours(int id);                            // any seat's person
void Serve(Seat s) => _s = s;
```

Old names keep working through ref properties, so the uses need no edits: Sim has 353 `Player`, 448 `Me`, 39 `Ctl` and 302 `IsPlayer`; Game has 282, 106, 43 and 61 [M].

**Edits needed** (counted with a Roslyn tool [M], total rounded)
- About 330-350 literal zeros. Largest groups: `Building.Owner` 61, `With(0)` 58, `LikeOf(0)` 25, `PlanStep.A` 22, `Happen(who/whom: 0)` 22, `Town.Founder` 21, `Biz.Owner` 18+, `Person.Quarry` 17, `Warrant.Who` 13, `WorldEvent.Who/Whom` 13.
- 66 methods mix `IsPlayer` of some person with the served seat's state. 26 ask about their own parameter (Feed, Stats, Reload, Shoot, Hurt, Mount, PriceOn, Tally, Looking and so on): serve that person's seat at the top of the method and restore it afterwards. 40 ask about somebody else and need reading one by one (mainly Law.cs, Heist.cs, Kindling.cs, Lockdown.cs, Knacks.Learn).
- `NewLife` and `MakePlayer` renumber person 0 and must be rewritten by hand.
- `Find(0, Station)` is town 0, not a person. Leave it.

**Fields that move into `Seat`**: OffWait OffFor OffFrom OffLoading _fresh _wasOff _threw _bed Woken Paying Planting _planted _peeping _shooed _errand _making _craft _ready _shear _shelf Spilling _seenPour _struck1 BusyX BusyY Breath Blown _still _marked _fired _well _wary _spokenWith _told _stare _watch _found Using UsingT UsingFor Heat NoticedBy Rummaging _caught Live Vel Pace Wheel Bloom Idle _wasFire _letGo _struck _climb _dryT Table Busy BusyId BusyT BusyNeed BusyText _crumb _forced LastStay HitCount HitKilled HitHead LastHand _rowdy Conv _token Toasts (also in `seatfields.txt`). Still to decide: Watched, _bang, _robbed, _tattled, Pouring. Saved on World but really the player's: TrainStop, TrainBy, Plots (no owner field), Gang.Own/Outfit, Person.Fleeced, Tales, Haul.Player, Project.Player. `_aggressor` is a set of ids and stays shared.

**Way of working**: a script driven by symbols, not by text, does the zeros and moves the fields; then the compiler; then the 66 methods by hand. A reflection test fails when a World field is marked neither "seat" nor "shared", so later additions cannot slip through.

**Who is served when**
- Player tick, movement, `Watch`, `StayTick`, `TickPockets`, `Doze`: once per seat.
- A person's tick: serve the seat that concerns them (quarry, foe, captor, talking partner), otherwise the nearest seat.
- `HourLaw`, `DayDebts`, `DayBanks`, `DayCompany`, `TickOrders`, `SetAlerts`: split the shared part (once) from the player part (per seat).
- `Thin/Distant`: far from **every** seat, not only from `_eye1/_eye2`. Patches stay awake around every seat. Cost grows with the number of far-apart players; not measured.

**Saves**: seat 0 keeps the JSON name `Me`; further seats go in a new nullable list that is left out when null. Old saves load, and a single-player save looks the same. Target for single-player: identical hashes to the unmodified copy (`det1.txt`: tick 300 `04FD4384598DAF15`, tick 1800 `97531DFEC631FC2B`).

## 3. The mirror

Prototype: `copy\src\HowdySim.Sim\Wire.cs` (about 150 lines, usable as the core). `Wire<T>.Tell(pen, now, was)` writes only what changed and updates the shadow `was`, so the shadow is always exactly what the guest has. `Hear` applies it. Codecs are compiled per type over all instance fields. `Wires.Rules` sets how closely a field is kept: Exact, Place 1/64 m, Turn 1/256 circle, Rough 1/16, Never.

- One shadow per guest on the host. Memory per shadow not measured.
- Near things every tick, everything else swept over 10-20 s. The guest's own person, seat, money and goods every tick.
- Easy savings: advance `Person.PoseT` locally (253 B a tick before packing); send of `Person.Plan` (144 B) only what the screen reads (`Bodies.cs`, `Notice.cs`).
- `Person.Path`, `Rels` and `Knows` were not sent. The screens read `p.Path` (`Scene.cs:316-318`) and `p.Rels` (`Pages.cs:136`): send `Rels` for the person being looked at, and guard `Path`.
- After hearing, refresh the grids (`_bgrid`, `_tgrid`), spoil patches, `Building.Plan`, `MeshVersion`.
- The mirror never adds trees or wildlife itself (`Adopt/Wake` must not append), and never runs `Tick`.

**The rule that matters most:** on the mirror nothing but the predicted movement of one's own body may change state. A local change the host does not share stays wrong for ever, because the shadow believes the guest is right. Guard: mutating methods return early in mirror mode, and each sweep carries a short checksum per thing; on a mismatch the guest asks for that thing whole.

**Joining**: take a `Hold` snapshot, pack and send in the background, keep a `Twin` copy as the shadow. When the guest has opened it, the normal difference pass brings it up to date. Nobody else waits beyond the `Hold` chunks.

## 4. Commands

| Channel | Direction | Content |
|---|---|---|
| State, newest only | guest to host, each tick | Controls, own position, direction, speed, mount, tick number |
| Commands, reliable | guest to host | number, method id, arguments (things as ids) |
| Answers, reliable | host to guest | number, the text the method returned, toasts |
| World, reliable ordered | host to guest | differences, ground, checksums |
| Fx, newest only | host to guest | effects and shots nearby |
| Bulk | host to guest | snapshot with progress |
| Chat, reliable | both | text, length limited |

World differences must be reliable, because each builds on the shadow. If delay under packet loss turns out bad, move only X/Y/Dir to a newest-only message with full values [G].

**Commands**: the screens call about 95 real player commands outside the dev script `Script.cs` [M, sorted by reading]. They go in one table with argument codecs. On a guest the call is sent instead of run; the page shows the answer when it returns. Direct writes that must become commands: `Land.cs` `Building.Keep`, `Field.Crop`, `Field.Want`. `Roam.cs` (free editing of people and ledger) is host only.

**No cheating money or goods into being**: a guest never sends amounts of what it has, only wishes. The host serves that seat and checks ownership, distance or being inside, ranges, and amounts of at least 0; for `Perform` it builds `Options()` again and requires the option to be in it. Unknown or malformed messages are dropped and counted, and a flood disconnects. Test: a hostile guest sending random commands; ledger faults 0, no exception, no negative stock.

**Walking at 50-150 ms**: the guest runs the same `MovePlayer` each frame. The host runs `MovePlayer(Dt, Dt)` for that seat from the Controls (already how the game works when `!Live` [R]) and takes over the reported position when it is reachable and within about 0.6 m plus speed times delay [G]; otherwise it sends a correction that the guest blends in. Shots are decided on the host; flash and sound play at once on the guest and are not echoed back.

## 5. Rules for playing together (defaults)

- **Coming in**: a new name makes a new character through the existing new-character page. A random player key kept in the guest's settings brings you back to your own character. The host can remove a player.
- **Leaving**: after 30 s without connection the character steps out of the world: not simulated, not robbed, not hungry, with money, goods and property kept and counted in the ledger. In a fight or with the law after them it stays for 2 more minutes, so leaving is no escape. Shops and hired hands carry on.
- **Time**: always speed 1; no pause and no speed keys while anybody else is in. Menus do not stop the world. When **all** players sleep or stay at an inn, the host runs time fast, limited by its own speed. Today's `PassTime` runs `Tick` with a longer stride and clears `Fx` [R]; it may only be used when all seats are away.
- **Death**: `NewLife` for that seat only; the others play on.
- **Shooting each other**: on. It is a crime like any other, with warrants per person (`Warrant.Who`). Players can see and collect each other's bounty.
- **Trade**: hand over money or goods from the talk page; the other player accepts; host moves both sides in one step.
- **Property**: houses, shops, towns, plots and crews belong to one player. Sharing comes later.
- **Saving**: host only, all characters inside the host's world. Guests keep no copy.
- **Claude**: runs only on the host, only when the host switched it on. Guests' talk then uses the host's account and budget, so the host page says so and has a switch "guests may use it", off by default. The recorded choice that the claude.ai plan is for own play only means guests' talk must not use the plan route.
- **Players**: aim for 4, refuse above 8 [G].

## 6. Screens

- **Title page**: "Play with friends" with *Host this world* and *Join*.
- **Host**: pick a world, one button. Shows the join code large with a copy button, plus who is here. From inside a running game: "Open to friends" on the pause page.
- **Join**: worlds found on the local network, one box for the code, recent games. Then a progress bar and the character page.
- **In play**: list of players (name, place, delay) on a key, chat on Enter with fading lines, names over heads for players only, and a line when somebody comes or goes.
- **Lost connection**: "Trying again" for 30 s, then the title page.
- **Reaching the host over the internet** depends on the transport project (`HowdySim.Net`). A join code alone does not open a router. Without port forwarding or a relay it works on the local network or a VPN only. This limit must be shown honestly on the host page.
- **Server without a window**: cheap, since Sim already runs headless in Soak [R]. A small console project `HowdySim.Server`: double-click, opens the last world, prints the code, saves on a timer and on close.

## 7. Work packages

A must come first. B can start beside A, since it only adds new files. After that C and D, then E and F, then G.

| | Files | Interface | Tests | Done when |
|---|---|---|---|---|
| **A Seats** | all of HowdySim.Sim (nobody else in it meanwhile), few in Game | `Seat`, `Serve`, `You`, `Ours`, `AddSeat`, `RemoveSeat`, `Seats` | single-player hashes equal to before; old saves load; two seats acting for 10 minutes | hashes equal, ledger faults 0, tick time not slower |
| **B Mirror** | new `Sim\Wire.cs`, `Sim\Mirror.cs`, `Sim\Snapshot.cs` | `Teller(world, seat).Tell(pen)`, `Mirror.Hear(bytes)`, `Snapshot.Make/Open` | mirror equals shadow; checksum finds a planted error; join while running | at most 100 kbit/s at 130 m, 0 differences after 10 minutes |
| **C Commands** | new `Sim\Commands.cs` | `Send(cmd, args)`, `Run(seat, bytes)` returning an answer | every command once; hostile guest | ledger faults 0, no exceptions |
| **D Session** | new project `HowdySim.Party` | `Host.Start(world)`, `Guest.Join(code)`, events, player list, chat | host and two guests in one test on 127.0.0.1, with delay and loss added | 10 minutes with a leave and a return |
| **E Guest loop** | `App.cs`, `Play.cs` (loop part), `PlayerSide.cs` hooks agreed with A | `IWorldLink`: local, host or guest | walking at 150 ms without visible jumps | single-player loop unchanged |
| **F Screens** | new `Game\Party*.cs`, small hooks in `Teller.cs`, `Play.cs` after E | uses D's events only | screenshots of each page | hosting in one click, joining with one code |
| **G Server and long test** | new `HowdySim.Server`, `Soak\MpTest.cs` | uses D | one hour with three scripted guests | ledger faults 0, memory steady |

`Play.cs` is needed by E and F, so F starts after E. The splash screen work also touches `Teller.cs` and `Play.cs`; agree on the order.

## 8. Risks, worst first

1. **Seats (A)** touch nearly every Sim file and are unproven. A missed zero compiles and quietly blames or pays the wrong player. Guards: symbol-driven script, equal hashes, two-seat test, field-marking test.
2. **Mirror drift** when some screen code changes the mirror. 477 calls in Game to 186 methods are flagged as changing the world [M]; many are false alarms or only in `Script.cs`, but each needs sorting.
3. **Host load**: about 2 ms a tick per guest before optimising, plus more awake patches and near folk for players far apart. Not measured with several guests.
4. **Reaching a host over the internet** without router changes (transport).
5. **Statics** (`World.S`, `World.Dt`, `Cal.First`, `OldLand` and others): one world per process. Host and guest inside one test process work only if both have the same size and settings.
6. **Different versions** of the game: refuse a join when the build differs, since the codecs follow the fields.

## 9. Left open

- Run the seat proof first, in a copy, before touching the real project.
- Not read closely: `Teller.cs`, `Pages.cs`, `Ink.cs`, `Window.cs`, `Mayor.cs`, and most of the talk code. The screens in section 6 are planned from the outside.
- Not measured: several guests at once, shadow memory, Fx and fights in the stream, real delay and loss, other Windows versions.

## 10. Where the proof lies

All in a working folder outside the project (`mp`); the audit and the prototype are kept beside this file:
- `copy\src\HowdySim.Sim\Wire.cs`: the difference prototype
- `copy\src\HowdySim.Soak\MpTest.cs`: tests, `mp math|det|join|wire|size`; start with `soak.sh`
- `audit\Program.cs`: the Roslyn audit (`fields`, `count`, `who`, `calls`, `who2`); no rewriting mode yet
- `fields.txt`, `count.txt`, `zeros.txt`, `zeroctx.txt`, `calls.txt`, `seatfields.txt`: its results
- `det1.txt`, `det2.txt`, `game1.txt`, `game2.txt`: determinism runs

This is a temporary folder. Copy `Wire.cs`, `MpTest.cs`, `audit` and this file elsewhere if they are to be kept.

## 11. Decisions after review (these win over the sections above)

1. **Order.** Seats (A) is done in a copy first and only moves into the project when its checks pass. Until then nobody else edits `src/HowdySim.Sim`. Mirror (B) adds new files only. Then Commands (C) and Session (D), then the guest loop (E), the screens (F), the server and the long test (G).
2. **The rewriting script must be repeatable**, so it can be run again on newer source. Nothing is rewritten by hand that the script can do.
3. **Comparison hashes** in `det1.txt` are out of date. Weather was added after that copy was taken. Make new ones from an unchanged copy of the present source, and compare with those.
4. **State added since:** `World.Twisters`, `LastTwister`, `Sky.River`, `Sky.InFlood`, `Sky.HailUntil`, `Patch.Pool`, `_beltPool`, `Pools` (saves only), `Person.Dry`, `Animal.Thirst`. All of it belongs to the shared world and must reach the guests. `RiverZ` also decides what is wet on the screen.
5. **Reaching a host over the internet.** The join code carries up to four addresses and a secret, and `HowdySim.Net` can ask the router for a port by NAT-PMP or UPnP. It does so only after the player has clicked for it. Where the provider shares one address between customers, or the router refuses, only a local network, a VPN or a forwarded port works, and the page says so in plain words. No relay is built.
6. **What people remember of a player** (`Tale`, `Standing`, `Rels` towards a player) belongs to that player, not to "the player".
7. **Later features** (jobs, mail, telegraph, stagecoaches, poker, fishing, people's memory) are built on seats from the start, so they come after A.
8. **Hosting must be one click and joining one code.** Anything that needs a second decision gets a default.
9. **Claude** runs on the host only. Guests may use it only when the host has switched that on and uses a Console key. The claude.ai plan route is never used for guests.
