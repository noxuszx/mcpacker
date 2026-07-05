# DRX Packer

Windows updater wrapper for the DRX Reforged Minecraft pack.

The app compares a selected Minecraft folder against the hosted Packwiz source, shows missing/outdated mods, runs `packwiz-installer-bootstrap.jar`, and optionally opens the user's selected launcher.

## Pack Source

Hosted Packwiz URL:

```text
https://raw.githubusercontent.com/noxuszx/drx-mods-client/main/minecraft/pack.toml
```

Pack source repo/layout notes are tracked in `AGENTS.md`.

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

## Portable Release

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

Release 0.1.0 is the first portable build intended for friend testing.
