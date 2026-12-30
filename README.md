# Room Rules Storage

**[Download Room Rules Storage (ZIP)](https://github.com/aovr1234/room-rules-storage/releases/latest/download/RoomRulesStorage-1.1.0.zip)** for RimWorld 1.7. Unzip it into the `Mods` folder; you also need Harmony (see Install).

A RimWorld 1.7 mod: new shelves and other storage take the allowed items and priority of the room's stockpile.

## What it does

- A newly placed storage building copies the stockpile under it, or the nearest stockpile in the same room.
- If the room has no stockpile zone left, it copies the nearest storage building in that room.
- Outdoors, only a stockpile directly under the building counts.
- **Apply room rules** button on storage you have already built. Linked storage changes together.
- In storage rooms (storerooms, or rooms with a stockpile zone), storage with identical rules is linked, so editing one changes all.
- Optional setting: one priority step above the stockpile, so items move onto the new storage.

Copying and linking were tested in game with the standard shelf. The priority setting has not been tested.

## Install

1. Install [Harmony](https://github.com/pardeike/HarmonyRimWorld/releases/latest).
2. Copy this folder into RimWorld's `Mods` folder.
3. In the game's Mods menu, enable Harmony (above Core), then Room Rules Storage, and restart.

## Build

Needs the .NET 10 SDK, the game, and Harmony installed in `Mods/HarmonyMod`.

```
dotnet build Source -c Release -p:RimWorldDir="C:\GOG Games\RimWorld"
```

## Credits

Written with AI assistance (Claude). Uses [Harmony](https://github.com/pardeike/Harmony) by Andreas Pardeike.
Not affiliated with Ludeon Studios.
