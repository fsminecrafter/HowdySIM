# Letting friends in from elsewhere

Friends in your own house need none of this: they see your world in the list under **Play with friends**. For everybody else, pick one of these.

| Your situation | What to do |
|---|---|
| You want the way that nearly always works | A free tunnel, [playit.gg](#playitgg-step-by-step). Your router is left alone |
| Your router is willing | In the world press **Esc**, **Who is here**, then **Ask the router to let them in**. That is all |
| You can change your router's settings yourself | [Forward a port by hand](#forwarding-a-port-by-hand) |
| You already share a private network such as Tailscale | Nothing. The code works there as it is |

## playit.gg, step by step

playit.gg gives your computer an address that can be reached from anywhere, and passes everything on to the game. Only the one who opens the world needs it. Friends install nothing but the game.

Tunnels for **UDP are free**. Tunnels for TCP need their paid plan, so leave the game on **UDP only**.

**1. Start playit.** Get the program from [playit.gg/download](https://playit.gg/download) and start it on the computer that opens the world. It shows a link. Open it, sign in or make an account, and accept this computer. Leave the program running.

**2. Look up your port.** In the game choose **Play with friends**, then **How friends get in**. It should say **UDP only** and port **41899**.

![The page with UDP, TCP, the port and the address of the tunnel](pictures/how-friends-get-in.jpg)

**3. Make the tunnel.** On playit.gg open **Tunnels**, make a new one, and pick **Other software** (or a custom UDP tunnel). Fill in:

| They ask for | You enter |
|---|---|
| Name | anything, for instance `HowdySim` |
| Protocol or type | `UDP` |
| Port your program uses, or local port | `41899`, the same number as in the game |
| Port count, if asked | `1` |
| Local address, if asked | `127.0.0.1` |
| Proxy protocol, if asked | none |
| Computer or agent | the one you accepted in step 1 |

**4. Give the game the address.** Copy the address of the tunnel. It looks like `some-name.at.ply.gg:12345`, and its number is a different one than 41899, which is right. Paste it into **Address of your tunnel** and press **Use this address**.

**5. Open your world** and send your friends the code from **Who is here**. The way through the tunnel is already in it.

**Your friends** choose **Play with friends**, paste the code and press **Go there**. They set nothing else.

The game remembers the address. Next time, start playit, open your world, and the code from last time still works as long as the tunnel keeps its address.

## With the server

`Start server.cmd` takes the same settings from the game, so if you did the steps above, just start it. You can also say it yourself:

```powershell
& ".\Start server.cmd" --udp --port 41899 --address some-name.at.ply.gg:12345
```

| Add this | What it does |
|---|---|
| `--udp`, `--tcp` or `--both` | What friends come by |
| `--port 41899` | The port, from 1024 to 65535 |
| `--address some-name.at.ply.gg:12345` | The address of your tunnel. It goes into the code |
| `--address none` | Leaves out the address that is set in the game |

## UDP, TCP or both

| | Take it when | Mind that |
|---|---|---|
| **UDP only** | always, unless something stops you. It is the smoothest, and free with playit.gg | |
| **TCP only** | your tunnel or network lets only TCP through | your world is not in the list on the local network, so friends in the house need the code too |
| **Both** | some friends can only use one, and some only the other | a tunnel or router must be told about both |

Friends never choose. Their game tries UDP, and TCP as well if nobody answers.

## Another port

The usual port is 41899. Choose another one if a program already uses it, or if your tunnel wants a certain number. Any number from 1024 to 65535 will do, but it must be **the same in the game and in the tunnel**. What you change counts from the next time you open the gates.

If you chose a port yourself, or use a tunnel, the game takes exactly that port. If another program has it, the game says so.

## Forwarding a port by hand

1. In your router, forward port 41899 (UDP, or TCP if you chose that) to this computer.
2. Find your public address. Your router shows it.
3. In the game write it with the port into **Address of your tunnel**, for example `203.0.113.7:41899`.

If the address your router shows starts with `100.64` to `100.127`, `10.` or `192.168.`, your provider shares one address between many homes. Forwarding cannot work then. Use playit.gg.

## If it does not work

| What you see | What to check |
|---|---|
| *Nobody answered* | Is playit running, and does their website show your computer as online? Is your world open? Do the port **and** UDP or TCP match in the game and the tunnel? |
| *Nobody answered*, and all of that is right | Did you copy the code **after** you pressed **Use this address**? The older code does not know the tunnel |
| *There is no address called ...* | A typing mistake in the address, or this computer is not online |
| *Port 41899 is taken by another program* | The game or its server is open twice. Close one of them, or choose another port in the game and in the tunnel |
| Friends are asked for the code | They typed the address of the tunnel. Send them the code instead, or set a password when you open the gates |
| It worked yesterday | The tunnel may have got a new address. Copy it again, then send the new code |
| playit says your computer is offline | A firewall or virus scanner may be stopping the playit program |
| *The host has another version of the game* | Everybody needs the same version of the game |

## Is that safe?

- With a tunnel nobody gets in without the code or the password, not even people in your own network.
- The game encrypts everything it sends. playit.gg can see that something is sent and how much, but not what.
- Close the gates and nobody can come in. To be rid of the tunnel, delete it on their website.

playit.gg is a company of its own and has nothing to do with this game. These steps were written on 25 December 2026 from its own guides ([Windows program](https://playit.gg/download/windows), [what is free and what is paid](https://playit.gg/support/playit-premium/), [an example for UDP](https://playit.gg/support/killingfloor-server-windows/)). Their pages may look a little different by now.
