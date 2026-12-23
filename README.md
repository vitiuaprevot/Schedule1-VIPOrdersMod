# VIP Orders for Schedule I

A mod for [Schedule I](https://store.steampowered.com/app/3164500/Schedule_I/) where rich clients text you custom orders to work out, mix and deliver in person. Some of them are undercover cops.

This is an unofficial fan-made mod. It isn't made or supported by the game's developer.

**Status: 0.1 is a co-op test, not the real mod yet.** It has one test client, one order and one police chase, to find out whether meeting a client in person works with two players. The order, handoff and payment work solo. The police chase and co-op haven't been confirmed yet, so back up your saves first.

## Try the test version

Everyone in the game needs the same version of all of these. You need the normal Steam version of the game (not the `alternate` beta branch).

1. Install [MelonLoader](https://github.com/LavaGang/MelonLoader/releases) 0.7.3.
2. Install [S1API (Forked)](https://github.com/ifBars/S1API/releases) 3.2.5 by copying its `Mods` and `Plugins` folders into your Schedule I folder.
3. Download [`SteamNetworkLib-IL2Cpp.dll`](https://github.com/ifBars/SteamNetworkLib/releases/tag/v1.6.0) 1.6.0, **rename it to `SteamNetworkLib.dll`**, and put it in the `UserLibs` folder (not `Mods`).
4. Put [`VipOrders.dll`](download/VipOrders.dll) in the `Mods` folder.

Then, in a loaded save, the host presses **F7** for a real client or **F8** for an undercover cop:

1. A text arrives. Tap **I'm in**, and the client appears in front of the host.
2. Either player talks to them while carrying 5 units of any packaged product.
3. A real client pays $500. A cop takes the product, and a real officer takes their place and tries to arrest whoever handed it over.

Saves are in `%USERPROFILE%\AppData\LocalLow\TVGS\Schedule I\Saves`.

## What's planned

- **Custom orders:** a client texts you the effects they want, the ones they don't, a price and a deadline.
- **Meet in person:** you hand the order over face to face.
- **Undercover cops:** some clients are setting you up, and their texts have small giveaways.
- **Made for co-op:** the whole crew shares the same orders.

Pairs well with [Mix Calculator](https://github.com/vitiuaprevot/Schedule1-MixCalculatorMod), which helps you work out the mix.

## Build it yourself

You need a recent .NET SDK, the .NET 6 runtime, and the game with everything above installed. Start the game once first, so MelonLoader can create the files the build needs.

```
dotnet build src/VipOrders.csproj -c Release
```

Run the tests (they don't need the game, but they do need .NET 10):

```
dotnet run --project tests
```
