# DRX Packer

Windows (.NET 8 / WPF) updater for the DRX Reforged client modpack.

## What it does

- Checks pack server availability and displays Minecraft/loader versions.
- Scans your local `mods/` folder against `drx-index.json` hashes to find missing, outdated, and extra mods.
- Moves extra local mods into `disabledmods/` (all at once or selectively).
- Runs the bundled `tools/packwiz-installer-bootstrap.jar` using an auto-detected 64-bit Java 21+ runtime (or a manual path in Settings).
- Launches your configured Minecraft launcher once ready and exports debug reports from the Logs tab.

## Pack source

- **Packwiz URL**: `https://drx-mods-client.blankxv.workers.dev/minecraft/pack.toml`
- **Index URL** (derived automatically): `https://drx-mods-client.blankxv.workers.dev/minecraft/drx-index.json`

## Build & release

- Open `DrxPacker/DrxPacker.sln` in Visual Studio (.NET 8 Windows Desktop / WPF).
- **Publish**: Folder profile, `Release`, `win-x64`, self-contained, single-file. Zip the output and ensure `tools/packwiz-installer-bootstrap.jar` is included.

## Notes

- Settings are stored in `settings.json` next to the executable (legacy GitHub pack URLs migrate automatically).
- Scans currently compare required mods; other pack files are counted in the summary only.
- Planned app self-updates are tracked in `APP_UPDATES.md`.
