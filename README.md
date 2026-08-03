# DRX Packer

Windows updater wrapper for the DRX Reforged client modpack.

The app is intended for friend testing and support: it checks whether the hosted pack source is online, scans a selected Minecraft instance for required mods, runs the bundled Packwiz installer, and exports a debug report when something goes wrong.

## What It Does

- Fetches the hosted DRX source index derived from the Packwiz pack URL.
- Shows pack source status, Minecraft version, loader version, and required mod count.
- Validates the selected Minecraft instance folder.
- Scans local `mods/` files against the DRX index hashes.
- Shows missing mods, outdated mods, and unknown local mods.
- Moves selected unknown mods into `disabledmods/`.
- Runs `tools/packwiz-installer-bootstrap.jar` with Java to update the pack.
- Stores detailed logs and diagnostics in the Logs tab and debug report.

## Pack Source

Hosted Packwiz URL:

```text
https://drx-mods-client.blankxv.workers.dev/minecraft/pack.toml
```

The app derives the source index URL from the Packwiz URL by replacing `pack.toml` with:

```text
drx-index.json
```

Current default source:

```text
https://drx-mods-client.blankxv.workers.dev/minecraft/drx-index.json
```

## Project Layout

```text
DrxPacker/DrxPacker.sln
DrxPacker/DrxPacker/
  Views/          WPF window and UI event flow
  Services/       update, compare, source summary, and logging services
  Readers/        DRX index reader
  Models/         app state, diagnostics, settings, and scan result models
  Helpers/        filesystem and string helpers
  tools/          bundled packwiz installer bootstrap jar
```

## Development

Open the solution in Visual Studio:

```text
DrxPacker/DrxPacker.sln
```

The app targets:

```text
.NET 8
WPF
Windows
```

The app depends on Java being available on the user's `PATH` when running updates.

## Release Build

Use Visual Studio Publish with:

```text
Target: Folder
Configuration: Release
Target runtime: win-x64
Deployment mode: Self-contained
Produce single file: true
```

Zip the publish output folder, making sure this file is included:

```text
tools/packwiz-installer-bootstrap.jar
```

## Current Notes

- Local settings are loaded from `settings.json` next to the executable when present.
- Old GitHub-hosted pack URLs are migrated to the current Cloudflare-hosted URL automatically.
- The scanner currently compares required mods. Other pack files are summarized from the source index but are not individually compared in the main scan.
- Planned self-updating for the DRX Packer app is tracked in `APP_UPDATES.md`.
