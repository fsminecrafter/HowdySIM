# The world of HowdySim in detail

[Back to the README](../README.md)

This is the longer reference text from the earlier README, kept as it was. It has not all been checked against the code again, so where it differs from the game, the game is right.

## The country

A new land is made from a seed: the same number gives the same rivers, lakes, hills and forests. Choose a size from 2 by 2 km to 200 by 200 km.

- **Climate.** It is colder in the north and warmer in the south. Winters differ from year to year. Snow lies, wheels and boots leave tracks in it, and stoves need coal or wood.
- **Rain and water.** Puddles stand in hollows and wheel ruts and dry in sun and wind. Mud slows feet, hooves and wagons; paving, boards and frozen ground stay firm. Rivers rise after long rain and take days to fall. Bridges stay above the water.
- **Hail, tornadoes and heat.** People run for a roof when it hails. Tornadoes come out of violent storms between April and August and keep away from the middle of towns. They tear at houses, fences, crops and trees, and what they break has to be mended. In great heat people and horses need water.
- **Counties.** Towns belong to counties. Rivers and ranges have names, and trains run both ways and pass each other on sidings. If you use Claude, it can decide where counties, towns and sights go. The ground itself always comes from the seed.
- **Size has a price.** A 16 km land is ready in seconds. A 200 km land takes about half a minute to lay out, some ten seconds to open, and about 2 GB of memory.
- **Long ways.** On a train or on a long ride you can let the miles go by.

## Claude as storyteller (optional)

Claude can write what people say, the papers, the place names and the old stories, and decide some of what happens. Without it everybody still talks, from built-in lines.

Choose "Sign in to Claude" on the front page, in the menu or in Settings. The first tab chooses which account it uses. You can switch at any time.

### What it writes

The second tab has five choices. All of them can be changed while you play, and the page estimates what an hour comes to.

- **Model.** Haiku 5.5, Sonnet 5.6, Opus 5.6 or Fable 5.2, from the quickest and cheapest to the best and slowest.
- **Thinking.** Low, medium, high or extra. More thinking means better plots and longer waits.
- **How much it writes.** Each step holds everything in the one before.
  - Low: the names and stories of a new land, once.
  - Medium: what people say when you talk to them, what is to come (every four days) and a newspaper a week.
  - High: people you have met can quit, marry, move or fall out (every two days), the mayors' decisions (every three days) and every number of the local paper.
  - Ultra: what people near you say to each other.
  - Matrix: a past for everybody when the game begins, and each day a one in twenty chance for each person that something in their life takes a turn.
- **Chats.** One chat for everything, or up to five that work side by side. Each keeps a notebook the others can read, and one can wait for another. The notebooks are saved with the game, and lie as text files in `%LOCALAPPDATA%\HowdySim\notes`.
- **Autocompact.** When a chat has grown to 20,000, 50,000 or 90,000 tokens, Claude sums it up and goes on from its notes. A long chat costs more with every request, and Haiku 5.5 costs five times as much per token once a request is over 100,000. You can switch this off.

What people say appears while it is being written.

With High and up Claude can also plan stories that take several days and run in steps, such as a man whose wife is ill, a collection at the chapel, and what comes of it. You are asked in person if you have a part in one. You can leave it alone, and the story goes on without you.

Claude has no way to change the world directly. It asks through tools, and the game's rules decide: a robbery needs a gang that can ride, a mayor can only build what the town can pay for, and a stranger will not become your sweetheart. When a tool says no, Claude is told why and can try something else.

### My claude.ai plan

The game starts the Claude Code on this computer (the `claude` program) and reads its answers. You need a paid claude.ai plan and Claude Code installed. If Claude Code is already signed in, one click is enough. If not, "Have Claude Code sign in" opens Anthropic's own sign-in. The game never sees your password or login.

- Requests count against the same limits as claude.ai and Claude Code. When the plan is used up for now, people go back to their built-in lines, and Claude is asked again later. Claude Code itself also tells Claude which folder it runs in and what kind of computer it is on.
- There is a limit on requests for each sitting (400 to begin with).
- This is for your own play. Anthropic does not let a program offer claude.ai sign-in to other people, so if you hand the game out, use the Console way below.

### Claude Console

Pay for what is written. This account is separate from claude.ai and needs credit on it. There is a spending limit for each sitting ($0.50 to begin with).

- **With your browser.** Download Anthropic's `ant` program from https://github.com/anthropics/anthropic-cli/releases (the file ending in `windows_amd64.zip`), unpack it in Downloads, and press "Sign in with the browser". This runs `ant auth login`.
- **With a key.** Make one in the Claude Console and paste it. Windows encrypts it for your user, in `storyteller.key` beside the settings. Setting `ANTHROPIC_API_KEY` also works.

If you also use Claude Code and it warns that its own `/login` is expiring or has ended, run `/login` there first. Otherwise Claude Code can switch to the browser sign-in without asking, and bill the Console account.

"Ask it to say howdy" makes one tiny request either way, to show that it works.

## The law

- A crime only counts if somebody saw it and lives to tell. The notice goes up in that town first, and reaches the others by wire or by mail.
- **The city has a police force** in uniform: patrolmen on beats, a sergeant, a detective in plain clothes and a chief. They blow whistles for help, try shop doors at night and question witnesses. Guns may not be carried openly there.
- **Small towns have a sheriff**, and swear in anybody who will come when there is trouble. You can ask for a badge too. A town that grows rich enough votes itself a police force.
- **Bounty hunters** come in on the train when a price is high enough. They buy a horse, ask around and follow what they hear. Rob the train, and the railroad sends its own detectives.
- **The kerchief** has a price of its own. Put it on and take it off where nobody sees, and that price never finds your name. If somebody watches you take it off, it does. So can wearing the same coat near an officer, until you change your clothes.
- **Seven levels.** With a small price on you the sheriff takes a while to place your face, but then you are asked to come along. From about $150 they shoot if you run, from $400 on sight. From $800 the town shuts itself up, with barricades, a curfew and searches from house to house, and from $1600 its neighbours do the same. From $3200 it is the whole county.
- **Hold H to surrender.** Nobody shoots at you while your hands are up. Prisoners are walked to jail, fed, and let out when their time is up. Time served settles everything you were wanted for, with and without the kerchief.
- **A friend behind bars** can be bailed out at the jail, for $20 per day still to serve and at least $5. Without money there are the keys: once no lawman there is on their feet, stand at the bars and unlock the cell. Whoever breaks out is wanted again, and so is the helper if somebody saw it.

## Sleeping

Press E at a bed. You sit down on it and choose when to wake: morning (7), noon (12), evening (6) or night (10). Rent a room, or sleep in a house of your own. In somebody else's bed you may be shaken awake. Hunger, shots, explosions and the law wake you too.

## The gun shop

The gunsmith's counter opens an illustrated catalogue: pistols, rifles, shotguns, cartridges and knives, with figures set against the gun you carry and what each has cost lately. What is on the rack was made there from iron and wood. If there is none left, you can pay for one and have it made, and collect it when it is ready.

- **Rounds.** Every gun takes its own: 9mm revolver rounds, 9mm cartridges, repeater and rifle cartridges, 12 gauge shells and more. Many take a second kind, such as soft-nosed, high-velocity or slugs. Choose in the wheel, in the satchel, or with X.
- **Thirty dollars** is the most cash you get off any one person, whether you rob them, pick their pocket or search the body, and however often you try. The rest stays with them, or goes to their family. Tills, safes and valuables are not counted.
- **Pockets** hold 20 of each kind, a bandolier 200, a broad bandolier 300.
- **A second holster** lets you wear two handguns, alike or not, and draw either or both.
- **The bench.** The gunsmith can fit a better barrel, a smoother action and, on rifles and repeaters, a telescopic sight. With the telescope, aim toward the edge of the picture to look farther that way.
- **Heads.** Hold the sights on a head to aim for it. It is a harder shot, and a worse wound.

Self-loading pistols and high-velocity rounds are a few years ahead of 1886.

## Towns

Every town has a side for its works. Smithies, mills, stables and yards stand together near the railroad, a good way from any home. The poorest houses are nearest to them, the finest at the other end of town, and the shops in between.

- **Poor and rich.** A town grows from tar-paper shacks, cabins and workmen's cottages through houses and tenements to brick town houses and villas. Shops come in classes too: a corner shop or an emporium, a grog shop or a music hall, a flophouse or a grand hotel, and the same for bakers and tailors. Poor places are cheaper, and people go where their purse allows.
- **Who builds what** depends on the money they have. When five people have no roof over their heads, somebody may put up a tenement.
- **Old saves** keep the streets and houses they have. Whatever is built from now on follows the new rules.

## A town of your own

One town in the territory is the capital. It has a star on both maps, its name in red, and a hall with a dome.

- **Buy land.** Go to the hall in the capital, if nobody wants you for anything. A map of the territory shows green where the soil is good or there is ore, and red where the ground is bad or another town is too near. Click a place to see what the ground costs, and what a railroad to it would cost: the farther the rails, the dearer.
- **Send settlers.** Any town hall will do. They run the village themselves and pay you back out of the town chest, with a fifth on top.
- **The plan.** In your town, press E at the hall, or where it is to stand. There you place the town hall, have a railroad laid, draw streets, set land aside for homes, shops, workshops, farms and mines, fix the taxes, and order police and electric light. The hall, streets and land come first. The rest is up to you.
- **People come by themselves**, or stay away. "How it goes" lists why. They arrive with savings and a trade in mind, live in tents by the fire at first, and build where there is land for what they want to do.
- **Freight.** Every plank and pane has to be fetched. One wagon is slow, so buy more when loads are waiting.
- **Hire a mayor** and the town runs without you: land, streets, public buildings, police, railroad, light and taxes. Some are careful with the chest and some are in a hurry. The mayor takes a quarter of the day's profit, and never less than $2. Profit is what taxes, fees and fines bring in, less wages and supplies. What goes into building does not count. After three days without pay the mayor leaves. You can still give orders yourself.

## Maps

The small map at the top right shows streets, shops, landmarks and whoever means you harm: an arrow where you see them, a ring where you only hear them. Marks fade a few seconds after you lose them. The large map (M) shows the same shops and landmarks for the whole territory. Settings switches the small map, shops and landmarks on and off. The mouse wheel goes from one street to the whole country, and a bar shows how far a mile is.

Type into the line above the large map to find a shop, a town, a landmark, a person you know or something you want to buy, and click a line to go there on the map. "Stolen" or "illegal" finds those who buy and sell without asking. They have a black mark of their own.

## Friends

A kindness, a gift or a good talk warms somebody to you three times in six hours, and no faster. While Claude writes what people say, talk has no such limit: every good word counts. Offence always counts. The line at the top of a talk shows where you stand, from nemesis through stranger to family or sweetheart.

People do things when asked, if they like you enough: go upstairs and come back, bar the door of a place that is theirs, lend you money out of their own pocket. They remember what you owe them, and grow sour if you do not pay. Say it in your own words, or pick it from the list.

**They remember you.** A gift, a threat, a kept promise or a robbery stays with them, and they bring it up the next time. Their friends and family hear about it too. What each person you know remembers is in the journal under People.

**Your word.** Now and then somebody walks up to you and asks for something they need: medicine, a few loaves, money for the rent. If you agree, it is written down with the day you promised. Hand it over in time and they trust you more. Let the day pass and they will hold it against you. Your open promises are at the top of the People page, and a click shows you the way. All of this works without Claude as well.

**Meet me tonight.** With Claude writing, you can ask somebody to meet you: "Should we meet at this bar here tonight?" If they agree, the place and the hour go into your journal under People and onto the map, and at that hour they really walk there and wait for you. Come, and they trust you more. Leave them sitting, and they remember that too. They can refuse, or offer another hour: they may be at work, the place may be shut, or they may not like you. Something can also keep them, such as a cell or a bullet.

**People for the dirty work.** At the post office, under "Find partners", write what you need: "I need people that will rob banks with me and be loyal." For a dollar the clerk passes it on. After a day or so some of them write back: who they are, whether they have a gun and a horse, and what share they want. Choose who you like and write where to come: "Nice, let's meet at Vogel's bar in Triston City tomorrow at 8." They answer, walk there and wait. Shake hands on it and they ride with you, rob when told, and get their share after a bank. Read the letters well: not everybody is as loyal as they say, and a false partner may run off with the money or go to the sheriff. This works without Claude; with it, the letters are in their own words.

**Shopkeepers know their shelves.** Ask what they have, what it costs or whether they would buy something, and the answer is what is really there. This works without Claude as well.

## Houses

- **Floors.** Indoors you see the floor you are on, and only the doors on that floor. The balcony door shows when you are upstairs, the front door when you are downstairs.
- **Windows.** Stand at one and you see into the room. Shoot one and it cracks, and after a few holes it falls out. Press E to break it, and again to climb in.
- **Drawers.** Homes have trunks, dressers, shelves and cabinets. What is in them belongs to the people who live there, down to the savings in the tin. They notice when it is gone. In your own house you can put things by.
- **Doors** give way to an axe, or more slowly to fists.
- **Dynamite.** Fix sticks to walls or floors. Light a fuse, or put down the blasting machine, run wire to the charges and push the handle. The boards go first, then the frame, and what nothing holds up any more comes down. Every piece falls by itself and stays where it lands, until somebody is paid to clear it away.
- **Repairs** need glass, planks and a carpenter, and somebody to pay for them. A stick or two on the wall of a jail also makes a door, but whoever sits close to that wall gets hurt.

## Lumber

Lumberjacks fell trees and cut them up, and a camp at the edge of the forest squares the logs into lumber. A mill saws the lumber into planks, and builders need the planks. Felled trees grow back slowly. No tree stands on a road.

## Land, farms and mines

- **Plots.** Buy a piece of land, raise what you like on it, fence a field or a pasture, and buy animals from farms that can spare them. If none can, they come by rail.
- **Changing your mind.** Your journal lists what you own, and so does the leaf of a plot. Open a building there to stop work on it, pull it down or sell it as it stands. When you stop, you get back the money set aside and what was delivered. Pulling down saves about three fifths of the timber, brick and iron. An empty plot can be sold again.
- **Farmers** buy more ground by themselves when they have the money and the soil is good.
- **Mines** are dug into the hill as caves. They need props, and they can fall in.
- **Prices** follow what there is. The store can tell you why a thing is dear. When bread runs short people get angry, and a crowd may gather at the bakery.

## Light and fire

Rich towns light their streets with gas, and later with electricity. A power house burns coal and feeds lamps over poles and wire. Cut the wire, or stop the power house, and the street goes dark. Kerosene and matches burn what you would expect. Fire spreads with the wind, through grass, woods and wooden houses. People run from it, beat it out or carry water from the well, and rain puts it out.

## Your own people

Good friends can throw in with you for good. Then you have an outfit, with orders for each rider and a camp of your own to stock.

## The bank

You can put money by, borrow at fifteen in the hundred, and be made to pay it back. You can also rob it: by day at the counter, or at the strongroom with a key, dynamite, or a good ear for the dial.

## Practice

Shooting, reloading, stealth, charisma, health and stamina get better by being used.

## Mail and telegraph

- The post office is the depot, or the store in a town without rails. Ask there for your mail, write to anybody you know, or send a telegram.
- **A letter is a real thing.** It lies in a bag, and the bag goes by train, by coach, on a freight wagon or over your shoulder. If the coach is robbed, the letters and any money in them are gone.
- People call for their letters, read them and often answer. Settlers also write to family back East and hear from them a few days later.
- **The mail bag.** Mail that has to go by road waits for a coach, a wagon, or somebody like you. Take the bag, and you are paid where you hand it in. You can open the letters on the way. Opening them is a crime, and people notice when a letter never comes.
- **The telegraph** follows the railroad. Ask what something costs in another town, send a greeting, or wire money.
- **The wire can be cut**, by you, by a storm or by dynamite. Then nothing gets through until somebody has walked out with a coil and climbed the pole. That goes for the sheriff's warnings too. In towns without a wire, he writes a letter.

## The notice board

It hangs in the post office. You find loads for a wagon, the mail bag, a seat as a coach guard, a broken wire, open positions, and errands from people:

- **Missing.** Somebody has not come home, and nobody in the family knows why. Find them and bring the news, whatever it is.
- **Company wanted.** Somebody with savings has a long road ahead and does not want to go alone.
- **Wages owed.** An employer has not paid. Ask for the money. How that goes depends on what they have, what they are like, and who is asking.

What you have promised is at the top of the board, and a mark on the map shows the way.

## Stagecoaches

- A livery barn opens a line to a town that the rails leave out, once it has built the coach. The fare is 25 cents and a little for the distance.
- The coach has a driver, often a guard, room for passengers, the mail bag, and sometimes a strongbox with bank or county money.
- **Ride:** wait at the stop, pay, and let the miles go by. **Guard:** bring your own gun, and be paid at the other end. **Rob:** stop it and take the box, the bag or the purses. Gangs do the same when somebody has talked.
- When a railroad reaches the town, the line is given up.

## Poker

Five-card draw, for the money people have in their pockets. A poor saloon plays for pennies, a fine one does not. People bet by their character: some bluff, some fold early, and some cheat. You can hide a card in your sleeve or deal from the bottom of the pack. If somebody sees it, the hand is void, your stake is gone and nobody at that table plays with you again for a long time. If you call somebody a cheat, be right.

## Fishing and gold

- Stand by the water and choose "Fish here". Pull when the line jerks. Fish bite best early, late and in the rain, and tackle from the store does better than a bent pin.
- Each stretch of river feeds only so many fish. Take too many and it stands empty until they grow back.
- With a pan you can wash gravel. Gold only lies downstream of gold-bearing rock, and it runs out. When somebody strikes it, word gets round and others come.

## Getting by

- **Rivers.** Bridges carry the roads. Somebody cut off on the wrong bank wades home where it is narrow, which is slow and cold.
- **What you carry.** Your pockets and your back only hold so much. Saddlebags on a horse hold more, and what fits nowhere stays where it is.
- **An inn** has rooms with a register, a bath, and a bed you can rest in while the hours go by.
- **Clothes** come from the tailor, hats from the store, and a shave from the barber. People notice how you look, and wind can take a hat.
- **The salvage yard** buys what nobody else wants, and asks fewer questions than a store.
- **Nothing lies there for ever.** Meat goes bad in a day, bread in two, and then it is gone. A body is bones within the week, and later there is nothing. Frost slows all of it and heat hurries it. Cloth rots, iron rusts, and people pick up what is worth having.
- **Out of breath.** Run until you have nothing left and you stand bent over, hands on your knees, until you have your wind back.
- **Shops keep hours.** Come at night and the door is locked.

People on the road stop at places that sell food, carters eat before a long haul, and anybody with a horse nearby rides it. The penniless can ask at the church, where the town hands out a little money for food.

## Templates

A template is a territory without a player: the land, towns, people, and every name and story in it. Starting a game from one means there is nothing left to name.

- A new land that Claude has named is kept as a template by itself, unless you untick that.
- In a game, the menu has "Keep this territory as a template". Keep it as it was on the first day, or as it stands today without you.
- To use one, choose "Step off the train" and pick it under "Which territory". Each game from it goes its own way.

Talk and newspapers are about what is happening, so Claude still writes those as you play.

## Where things are

- `src/HowdySim.Sim`: the world, with no graphics
- `src/HowdySim.Narrator`: the link to Claude: `Storyteller` decides what is written and when, `Kit` holds the tools
- `src/HowdySim.Game`: renderer, sound and pages, on the BRUTAL framework
- `src/HowdySim.Soak`: runs the world without a window, for testing: `sh run-soak.sh 8 1899 quiet`, or with `law`, `house`, `home`, `arms`, `small`, `wood`, `routes`, `fate` or `tools` for one part of it

Saves, templates and settings are in `%LOCALAPPDATA%\HowdySim`.

BRUTAL game development framework is Copyright (c) 2024 Ahwoo Limited. See `src/HowdySim.Game/Assets/NOTICE.txt`.
