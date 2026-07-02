# Skyrim Config Migrator

A Windows desktop tool to copy and/or validate mod configuration files — `.ini`, `.json`, `.xml`, `.nlset`, and any other extensions you add — from an old Skyrim installation into a fresh one.

Reinstalling Skyrim (or wiping mods and starting over) usually resets every mod that saves its settings to disk: MCM settings, SKSE plugin configs, ImGui window layouts, quest caches, and more. This tool scans your old install for files matching a configurable extension list and, for each one found in the new install too, tells you whether it's safe to leave alone or worth a closer look.

## What it does

For every matching file in the **old** directory:

- **Missing from the new install** → copied over automatically, preserving the original folder structure, and logged.
- **Identical in both** → skipped, no action needed.
- **Different in both** → flagged as a conflict for you to review — old and new content shown side by side with differences highlighted, the new side directly editable, and a one-click way to take the old version wholesale (individually or in bulk across multiple selected files).

Any time a file in the new install gets overwritten, the original is backed up first — nothing is lost. A full changelog of everything done in a session is shown in-app and saved to disk.

## Recommended workflow

1. Purge all mods via Vortex/MO2 before reinstalling.
2. Rename your current Skyrim install folder to mark it as a backup — for example, `Skyrim Special Edition Backup`.
3. Install a fresh copy of Skyrim via Steam (or your preferred method).
4. Run Skyrim Config Migrator, pointing **Old** at the renamed backup folder and **New** at the fresh install, then scan.

## Features

- Configurable file-extension list (defaults to `.json`, `.xml`, `.ini`, `.nlset`, with a hint icon suggesting others to try)
- Configurable folder-exclusion list, matched at any depth (not just top-level) — browse to pick a specific nested folder to skip, e.g. `Data\Textures`, with a hint icon suggesting common non-config folders to exclude
- Side-by-side diff viewer with color-coded highlighting that stays readable for color-blind users (blue/orange, not red/green) and text `-`/`+` markers as a color-independent backup signal
- Multi-select bulk actions: copy the old version over for many files at once, or bulk-skip
- Automatic backup of any file before it's overwritten
- In-app and on-disk changelog for every session
- Remembers your directories and settings between runs

## Download

Grab the latest build from the [Releases page](../../releases) and unzip it. It's self-contained — no .NET runtime install required. Run `SkyrimConfigMigrator.exe`.

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet build -c Release
```

To produce a standalone single-file build like the one on the Releases page:

```
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

## License

MIT — see [LICENSE](LICENSE).
