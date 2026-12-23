# VIP Orders for Schedule I

A mod for [Schedule I](https://store.steampowered.com/app/3164500/Schedule_I/) where rich clients text you custom orders to work out, mix and deliver in person. Some of them are undercover cops.

This is an unofficial fan-made mod. It isn't made or supported by the game's developer.

**Status: 0.3.0 is a test version.** Orders, levels, regulars, saving and undercover cops are in. The cops haven't been tried in the game yet, and co-op hasn't been confirmed, so back up your saves first.

## How it works

- **An order arrives by text** once or twice a week, from a regular or a stranger. It says which effects they want, which they don't, how much, the pay and how long you have. You have 12 in-game hours to answer.
- **Every order can be made** from products and ingredients you've unlocked. Any product counts if it has the right effects, but it must be packaged and add up to the exact amount.
- **Meet them in person** at one of the game's deal spots, any day between 4pm and midnight, until the deadline. The spot is marked on both players' maps.
- **Five levels:** finish two orders to go up one, for harder orders and better pay. Miss a deadline and you drop one. Passing is free.
- **Is this client legit?** About 1 in 5 is an undercover cop, but never in your first two orders or twice in a row. Their texts sometimes sound wrong, and you can ask one question before accepting, but real clients can sound odd too.
- **Look around before you hand over.** Every cop has one or two officers waiting 15 to 35 metres away, standing still. Hand it over anyway and they run in after whoever did.
- **Call it off** by text if you don't like it. That's free if it was a cop, but counts as a missed deadline if the client was real. They'll tell you which.
- **Plans change:** about 1 in 4 meetups move to a new place when you first get close.
- **In co-op,** either player can answer the texts, hand over the order and get paid. The first answer counts.

Your orders are kept with the host's save. Removing the mod loses only the current order and your level.

## Install

Everyone in the game needs the same version of all of these. You need the normal Steam version of the game (not the `alternate` beta branch).

1. Install [MelonLoader](https://github.com/LavaGang/MelonLoader/releases) 0.7.3.
2. Install [S1API (Forked)](https://github.com/ifBars/S1API/releases) 3.2.5 by copying its `Mods` and `Plugins` folders into your Schedule I folder.
3. Download [`SteamNetworkLib-IL2Cpp.dll`](https://github.com/ifBars/SteamNetworkLib/releases/tag/v1.6.0) 1.6.0, **rename it to `SteamNetworkLib.dll`**, and put it in the `UserLibs` folder (not `Mods`).
4. Put [`VipOrders.dll`](download/VipOrders.dll) in the `Mods` folder.

The first order arrives the day after you load a save with the mod. To test it sooner, the host can press:

- **F7** for an easy order: 5 units with Calming, which OG Kush already has. The client waits at the nearest deal spot, at any hour
- **Shift+F7** for a real order, also nearby and at any hour
- **F8** for an undercover cop, who asks for something you're carrying (5 units, packaged). **Shift+F8** for one who changes the meeting place
- **F9** to write where you're standing to the log

Saves are in `%USERPROFILE%\AppData\LocalLow\TVGS\Schedule I\Saves`.

## What's planned

- **Robbers and people following you** next, then a full co-op test before 1.0.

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
