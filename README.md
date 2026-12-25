# HowdySim

[![The trailer: a bank bursting into bricks, a gunfight in the street, a hotel coming down, a town on fire at night and a tornado over a farm](docs/pictures/trailer.webp)](https://github.com/fsminecrafter/HowdySIM/raw/main/docs/trailer.mp4)

*Click it to download the [whole trailer with sound](https://github.com/fsminecrafter/HowdySIM/raw/main/docs/trailer.mp4) (10 MB, a little over a minute). All of it was filmed in the game. The song is Schubert's "Ave Maria" from 1825, and that recording was made in code too. Voice by [elevenlabs.io](https://elevenlabs.io) (an AI voice).*

HowdySim is a simulation of the American West that begins in April 1886, seen from above at a slight angle. You step off a train with $25, some bread and a knife. What happens after that is up to you and to the few hundred people who already live there.

![Fort Webb at eight in the evening: a cobbled crossing under electric street lamps, with the domed town hall, a brick hotel and a wagon on its way home](docs/pictures/city-electric-night.jpg)

- **Everything is made by somebody.** When a new world has been laid out, nothing more appears from nowhere. A house is planks, nails, glass, stone and hours of work. The planks were a tree, and somebody felled it, squared it, sawed it and carted it into town. What cannot be made here comes by rail and is paid for.
- **People live their own lives.** They have a trade, a home, a purse, a character and a memory of you. They marry, fall ill, gossip, change jobs and go hungry.
- **The law works from what people saw.** Notices go up, prices rise on your head, and a town can shut itself in to find you.
- **Towns grow, and you can found one.** Buy the ground, fill the chest, lay out the streets and set the taxes.
- **Friends can come in.** Up to eight people share one world, with a short code to join.

The renderer, the shapes, the textures and the sounds are all made in code.

![The splash screen, like an old printed handbill: a rider on a hill watching a steam train cross a trestle in front of a red sun, with HOWDYSIM in big slab letters above](docs/pictures/splash.jpg)

*The game opens on a handbill. The train crosses as the land is made.*

## Start playing

You need Windows, the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and a graphics card with Vulkan 1.3.

Double-click **`Play HowdySim.cmd`**. It builds the game and starts it. The first build needs the internet, because it fetches packages from NuGet.

Or from a terminal in this folder:

    dotnet run -c Release --project src/HowdySim.Game

Choose **Step off the train** on the front page. Press **F1** in the game to see the keys.

## Play with friends

Up to eight people can share one world. One of you opens it, and the others come in with a short code.

![Two friends in the same street, each at their own computer](docs/pictures/together.jpg)

**To open your world**

1. On the front page choose **Play with friends**, then one of your books or a new world. In a world you are already playing, press **Esc** and choose **Open to friends**.
2. The page shows a code such as `06FV-CR04-DC3`. Press **Copy the code** and send it to your friends.

**To join**

1. Choose **Play with friends**, paste the code and press **Go there**. A world that is open in your own house also shows up in the list by itself, without a code (the host can set a password for that).
2. The first time you say who you are. After that your person waits there for you, with everything they own.

![The page with the code and who is here](docs/pictures/who-is-here.jpg)

Good to know:

- Everybody needs the same version of the game.
- Windows may ask whether HowdySim may use the network. Allow it for private networks.
- **Friends who live elsewhere** come in through a free tunnel such as playit.gg, or your router lets them in. **[This guide](docs/playit.md)** shows both, step by step. The page has a button that asks the router. Nothing is opened before you press it, and it is closed again when you close the gates.
- Under **How friends get in** you choose **UDP**, **TCP** or both, and the port. UDP at port 41899 is the usual, and playit.gg carries UDP for free.
- The world lives on the host's computer and is saved there. It is open for as long as the host plays.
- With friends in the world the clock cannot be stopped or hurried. The night passes quickly once everybody is in bed, and the days fly by when everybody is in jail.
- **A friend in jail** can be helped out. Pay the bail at the jail, beat the lawmen and unlock the cell, or open the wall with dynamite. Bail settles it. After a jailbreak you are both in trouble.
- Press **T** to talk to the others.
- If the line drops, the game tries again for thirty seconds, and the host keeps your place.
- Claude speaks only to the host unless the host has an API key of their own and allows it for guests. A claude.ai plan is never used for them.

**A world that is always open**

If nobody wants to leave the game running, start `Start server.cmd` instead. It opens your newest save without a window, prints the code, and keeps the world going until you close it. It saves every five minutes, whenever the last player leaves, and on closing.

| Add this | What it does |
|---|---|
| `"My town"` | Opens the save of that name instead of the newest |
| `--new "Red Mesa" 16` | Makes a new world, here 16 km wide |
| `--as "Mae Tully" --lady` | Together with `--new`: who you are in it yourself |
| `--password silver` | Asks people in your own network for this word. The code works without it |
| `--udp`, `--tcp` or `--both` | What friends come by. UDP unless you say otherwise |
| `--port 41899` | The port |
| `--address name.at.ply.gg:12345` | Where friends come in through a tunnel. It goes into the code. See [the guide](docs/playit.md) |
| `--internet` | Asks your router to let in friends who live elsewhere |
| `--guests 4` | How many may come in at once, eight at most |
| `--help` | Shows the rest |

What you do not say about UDP, TCP, the port and the address, it takes from the settings of the game.

In its window you can type `who`, `code`, `say`, `kick`, `save` and `quit`. When you join your own server from the same computer, you play the person whose world it is. Everybody else gets a person of their own. Don't open that save in the game while the server runs, or whichever of the two saves last wins.

## Controls

| Key | What it does |
| --- | --- |
| W A S D or arrows | walk, ride, or drive a car |
| Shift, Ctrl | run or gallop, go quietly |
| E, then 2 to 7 | do what the list at the bottom says |
| Tab, held | the wheel of weapons and tools; press E while holding it for items |
| Left button, right button | draw and use, aim |
| R, X, Q | reload, next kind of round, back to the last tool |
| G, H held | kerchief on or off, hands up |
| Mouse wheel, Z, C | zoom, turn the view |
| Space, comma, full stop | stop the clock, slower, faster (up to 8 times) |
| I, M, J, N | satchel, map, journal, newspaper (if you have one) |
| B | raise a building |
| T | talk to the friends you play with |
| Esc, F1, F11, F12 | menu, the keys, full screen, photograph |

<details>
<summary>Less common controls</summary>

- **Shift and left button:** fix dynamite to the wall in front of you.
- **Ctrl and left button:** give orders to the people who ride with you.
- **Both mouse buttons:** with a gun in each hand, each button fires one of them.
- **While placing a building:** R or the mouse wheel turns it, and a click stakes it out.
- **On the large map:** wheel to look closer, drag to move, right click to set a mark. The field at the top finds towns, shops, people and goods.
- **In a car:** W is gas, S brakes and backs up, A and D steer. Settings can switch this to pointing with the mouse.

</details>

## The world

### Town life

![A saloon in the evening with its front wall cut away: people at the bar and the card tables, a piano player, and horses waiting outside](docs/pictures/saloon-inside.jpg)

Shops keep hours, workers walk to work, and in the evening the saloons fill up. Walk into a building and its walls open so that you can see inside. A new city lights its streets with gas lamps, lit by hand. If it later earns enough, it builds a power house, and poles, wires and bulbs follow. Break the dynamo or cut the line and the lamps go out.

![A conversation in the saloon, with the answers on the left, things to say on the right, and a line that shows what the person thinks of you](docs/pictures/conversation-saloon.jpg)

You can talk to anybody, from a list or in your own words. A line at the top shows where you stand with them, from nemesis to family. People you have won over can be hired to ride with you, up to six at a time.

### Ways to spend a day

![A red stagecoach with four horses on a dirt road, with the driver and a guard on the box](docs/pictures/stagecoach.jpg)

- **The notice board** hangs in every post office. A load waits for a wagon, a wife looks for a husband who never came home, a hand has not had his wages. Everything on it is true, and whoever pinned it up pays for it.
- **Mail and telegraph.** A letter costs 2 cents and travels in real bags, on trains, coaches and wagons. People write back. A telegram costs 25 cents and is there at once, as long as the wire is whole. Cut it, and the law of the next town hears about you days later.
- **Stagecoaches** go where the rails do not. Buy a seat, sit up on the box with a shotgun for pay, or stop one and ask for the strongbox.
- **Poker** in the saloons is five-card draw against people with their own money and their own nerves. You can cheat. So can they.
- **The river** has fish that run out and come back, and gold below the rock it washes from.

![Four people at a saloon table playing poker, with your hand of cards at the bottom](docs/pictures/poker-table.jpg)

### From raw material to shelf

![A lumber camp: squared timber stacked in the yard, a steam saw under a tin roof, and stumps all round](docs/pictures/lumber-camp-yard.jpg)

| To make | It takes |
| --- | --- |
| a house | 60 planks, 8 nails, 4 glass, 10 stone and 26 hours of work |
| a log cabin | 24 logs, 3 nails and 1 glass |
| a revolver | 3 iron and 1 plank |
| 12 nails | 1 iron and 1 coal |
| a coffin | 4 planks and 1 nail |

Businesses set prices by what things cost them and how scarce they are. They buy where it is cheapest, carriage included, and nothing moves unless somebody carries it. If the only smith dies, nails get dear.

![A copper mine cut open: lamplit galleries held up by timber, miners at the rock, and a cart of ore on the rails](docs/pictures/copper-mine-inside.jpg)

![A farm in July: pigs and sheep in the pen, a pink farmhouse, a barn, and people working between the rows](docs/pictures/farm-summer.jpg)

![A train standing at Fort Webb depot, with people waiting on the platform](docs/pictures/train-at-depot.jpg)

### Weather and seasons

A month has six days, so a year has 72. The north is colder than the south. Snow lies and keeps footprints and wheel tracks, and fire spreads with the wind. Rain fills puddles that mirror houses, people and lamps, and it turns dirt roads to mud that slows wagons. After days of rain the rivers come over their banks. Hail breaks windows and beats down crops, great heat makes people thirsty, and about once a year a tornado crosses the open country.

![Snow in the evening, with lamplight on the white streets and lines of footprints](docs/pictures/city-snow-evening.jpg)

![Rain at night: street lamps, lit windows and a brick hotel mirrored in the wet cobbles](docs/pictures/city-rain-night.jpg)

![A tornado between the fields of a farm, throwing up earth and pieces of fence](docs/pictures/tornado-farm.jpg)

### Guns and the law

![The gunsmith's illustrated catalogue, open at a six-shot revolver for $11.33](docs/pictures/gunsmith-catalogue.png)

The gunsmith sells what is on the rack, and can fit a better barrel, action or sight. Buildings can be damaged too: walls break into boards and bricks, and somebody has to cart the wreckage away.

There are seven levels of being wanted. At first only a word is said to you. From $150 you are shot at if you run, and from $400 on sight. From $800 the town closes itself with barricades, from $1600 its neighbours do too, and from $3200 the whole county. The kerchief hides your face and collects a price of its own. Hold H to give yourself up.

### Maps, and a town of your own

![The map of a county with its capital, four smaller towns, a railroad, a river, desert, hills and woods](docs/pictures/territory-map.png)

The same number and size always make the same land. Sizes run from 2 to 200 km a side.

![Choosing the ground for a new town: green land is good, red is poor or too near another town, and the price is worked out on the right](docs/pictures/found-a-town.png)

To found a town, pick a place on the survey map. Green means good soil or ore, and red means poor ground or a neighbour too close. You pay for the land and put money in the town chest. The first people arrive on foot, camp in tents round a fire, and build from there. You decide on streets, land use and taxes, or hire a mayor to do it.

More about all of this, including houses, farms, mines, the bank, sleeping and friends, is in **[The world in detail](docs/the-world.md)**.

## Claude as storyteller (optional)

The game is complete without it: everybody talks from built-in lines. If you sign in, Claude can write what people say, the newspapers and the stories of the land, and suggest some of what happens. It can only act through tools, and the game's rules decide what is allowed.

It also makes talk lead to something: ask somebody to meet you at the saloon tonight, and if they agree, they will be there. Or put the word out by letter that you are looking for people to rob a bank with, and see who answers.

**Nothing is sent until there is a sign-in.** One thing to know: "Let Claude write" is ticked by default, so if an Anthropic API key or an `ant` profile is already set up on your computer, the game uses it from the start. Untick it in Settings if you do not want that.

- **My claude.ai plan.** The game uses the Claude Code installed on your computer. It never sees your password. Requests count against your plan, with a limit of 400 a sitting that you can change. This way is for your own play only.
- **Claude Console.** You pay for what is written, by signing in with Anthropic's `ant` program or with an API key. A pasted key is stored encrypted by Windows. The limit starts at $0.50 a sitting and can be changed.

What is sent is what you type to people, and facts about the made-up world. Claude Code itself also tells Claude which folder it runs in and what kind of computer it is on. When the limit is reached, people go back to their built-in lines.

The models, the amounts and the sign-in steps are described in [The world in detail](docs/the-world.md#claude-as-storyteller-optional).

## Saving and settings

The game saves once a day and when you leave, and you can keep a moment yourself from the menu. Everything is in `%LOCALAPPDATA%\HowdySim`: `saves`, `territories` (lands kept as templates), `notes`, `crash` and `settings.json`. Set the environment variable `HOWDYSIM_HOME` to use another folder. After a crash the game writes a report and tries to rescue the world into a save of its own, without touching the others.

You can have two copies of the game open at once. The second one says "HowdySim (2)" in its title, keeps its own autosave and counts as a player of its own, so it can join the world of the first.

Settings cover full screen, vertical sync, shadows, reflections, raytracing, sharpness (50 to 150 %), size of print, the maps, Fahrenheit, steering and sound.

### Raytracing

![A lit saloon front in the evening: the railing, the posts and a horse throw soft shadows across the pavement, away from the lamps](docs/pictures/lamplight-raytraced.jpg)

Raytracing is off at first. Switch it on under Settings, Picture. It has four parts, and each has its own tick:

- **Lamps cast shadows.** People, horses, fences and table legs throw shadows away from every lamp, and walls keep the light in.
- **Soft shadows from sun and moon.** They are sharp at the foot of a post and blur farther away.
- **Sharper reflections.** Puddles and rivers mirror things that are hidden from view as well.
- **Light that bounces.** Lit walls and ground give some of their light and colour to what is near them.

It needs a graphics card that can trace rays, such as an RTX 2060 or newer. If yours can't, Settings says so. On an RTX 2060 at 1600 x 1000, a lamp-lit street in a large town took about 5 ms a picture with all four parts, against 2.6 ms without.

## Performance

Larger lands take longer to lay out and need more memory. These are the figures the game itself gives:

| Side | To lay out | Memory |
| --- | --- | --- |
| 2 km | 5 s | 550 MB |
| 8 km (default) | 8 s | 700 MB |
| 16 km | 10 s | 750 MB |
| 64 km | 18 s | 1 GB |
| 200 km | 30 s | 1.2 GB |

The game needs a little more while you play, and about 100 MB more with raytracing on.

From 100 km on, the land keeps a fast processor busy. If the picture is slow, lower the sharpness or turn off raytracing or shadows in Settings.

## For programmers

HowdySim is written in C# on .NET 10 with the BRUTAL framework (Vulkan).

| Folder | What is in it |
| --- | --- |
| `src/HowdySim.Sim` | the world and its rules, without any graphics |
| `src/HowdySim.Game` | renderer, pages, sound and input |
| `src/HowdySim.Narrator` | the connection to Claude |
| `src/HowdySim.Net` | the line between two computers: codes, encryption, lost packets, the router |
| `src/HowdySim.Party` | a shared world: who is in it, and what each of them is told |
| `src/HowdySim.Server` | the server without a window |
| `src/HowdySim.Soak` | the headless tests |

The long test runs a world without graphics and checks every day that all goods and all money are accounted for. It ends with exit code 1 if they are not. The arguments are days, seed and how much to print:

    sh run-soak.sh 8 1899 quiet

The game can also be run from a script, which is how these pictures were taken. The commands are in `src/HowdySim.Game/Script.cs`:

    HowdySim.exe --script file.txt --width 1920 --height 1080

## Known limits

- It runs on Windows only.
- Playing together has been tried with several copies on one computer, with delay and loss added. It has not been tried between two homes yet.
- Some goods are ahead of 1886, such as self-loading pistols and high-velocity rounds.
- Some poor people do starve. That is part of the simulation.

## Credits

BRUTAL game development framework is Copyright (c) 2024 Ahwoo Limited. The full notice is in [NOTICE.txt](src/HowdySim.Game/Assets/NOTICE.txt).
