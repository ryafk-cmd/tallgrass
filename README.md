# Tallgrass

A free, fully offline Windows app for playing and looking after **your own** Pokémon game dumps: Generations 1 to 7 on
Game Boy, Game Boy Color, Game Boy Advance, DS and 3DS, plus ROM hacks. No accounts, no internet, no ads.

> **Status:** a personal project in active development. Version 1.95.1 is the newest build; 2.0 is nearly finished.
> There is no downloadable release yet, so you build it from source. Windows 10/11 (x64) only.

## What it does

- **Library:** add a folder of your games and Tallgrass recognises each one from its ROM header. Covers come from your
  own image files, with a designed stand-in when a game has none.
- **Play:** a separate player window built on libretro cores, with 10 save-state slots with pictures, Undo load and
  Undo save, fast-forward, per-system display presets, keyboard shortcuts you can change and controller support.
- **Big Picture:** a full-screen mode you can drive with a controller.
- **Your Pokémon:** reads your saves (via PKHeX.Core) to show your team, a Dex and a Vault of every Pokémon across your
  games, with offline sprites decoded from your own ROMs.
- **Challenge runs:** a Nuzlocke and Soul Link tracker with custom rules, a graveyard and undo.
- **Battle tools:** a damage calculator and an in-game battle helper for supported games.
- **ROM hacks:** apply a hack's patch file to your own clean dump and keep the result in your library.
- **Safety first:** saves and states are written atomically, backed up automatically, and backed up again before
  every update.

The full history of changes is in [CHANGELOG.md](CHANGELOG.md).

## What it does not do

Tallgrass never includes, downloads or links to games, BIOS files, firmware or keys, and it does not decrypt anything.
It does not ship or scrape box art. You supply games you own and dumped yourself.

## Built with

- C# on .NET 10, with an [Avalonia 12](https://avaloniaui.net/) user interface
- An SDL3 player process running libretro cores: mGBA, gpSP, SameBoy, Gambatte, melonDS, melonDS DS and Azahar
- [PKHeX.Core](https://github.com/kwsch/PKHeX) for reading saves

## Building from source

You need Windows 10 or 11 (x64) and the .NET 10 SDK.

```bash
dotnet build Tallgrass.sln -c Release
dotnet test Tallgrass.sln
```

To play games you also need the emulator cores and SDL3, which are not stored in this repository.
[tools/DOWNLOADS.md](tools/DOWNLOADS.md) lists every third-party binary with its pinned source and SHA-256. The cores are
built from pinned source commits in Docker (Docker Desktop required):

```bash
powershell -ExecutionPolicy Bypass -File tools/win/get-cores.ps1
```

`build-melonds.ps1`, `build-azahar.ps1` (in `tools/win/`) and `tools/docker/melondsds/build.ps1` build the DS and 3DS
cores. Some tests need real game files and pass without checking when those are missing.

## How it is made

Tallgrass is a solo project built with a small team of AI coding agents ([Claude Code](https://claude.com/claude-code)):
a manager agent plans and reviews, builder agents write and test the code, and an independent reviewer checks each
release. Every change runs through automated tests: on 16 Nov 2026, 4,354 of 4,354 logic tests, 913 of 913 interface
tests, 164 of 164 player tests and 13 of 13 Windows platform tests passed.

## Legal

Tallgrass is not affiliated with or endorsed by Nintendo, Game Freak, Creatures or The Pokémon Company. Pokémon and the
names of the games and consoles are trademarks of their owners. Use Tallgrass only with games you own.

## License

Tallgrass is free software under the [GNU General Public License v3.0](LICENSE). Third-party components keep their own
licences: see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) and the [licenses](licenses/) folder.
