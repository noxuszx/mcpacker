# Project Notes

DRX Reforged client pack source:

- Prism instance: `C:\Users\uhabc\AppData\Roaming\PrismLauncher\instances\DRX - Reforged (Client)`
- Packwiz root inside that instance: `minecraft/`
- Hosted pack URL: `https://drx-mods-client.blankxv.workers.dev/minecraft/pack.toml`
- App source index URL: `https://drx-mods-client.blankxv.workers.dev/minecraft/drx-index.json`

Packwiz/client updater notes:

- Use the hosted pack URL above when configuring packwiz-installer or updater tooling.
- Run `packwiz refresh` from the Prism instance's `minecraft/` folder before committing pack changes.
- The hosted URL uses Cloudflare Pages/Workers hosting. The path includes `/minecraft/pack.toml` because the packwiz root is `minecraft/`.
- `DrxPacker` derives `drx-index.json` from the pack URL and uses that JSON index for source summary and local mod comparison.

Current app behavior:

- WPF/.NET 8 Windows app.
- Settings tab stores selected Minecraft folder and launcher path; Java path and read-only pack URL are under Advanced.
- Status tab shows one state at a time (setup, not scanned, busy, updates needed, ready, offline, error) with a single primary action; server status is in the title bar.
- Mods tab lists required and extra mods with search and All/Missing/Extra filters (Missing includes outdated).
- Logs tab contains detailed scan/update diagnostics and debug report export.
- Startup checks the pack source and validates local setup.
- `Scan Mods` hashes local required mods and compares them with `drx-index.json`.
- `Update Mods` runs the bundled `tools/packwiz-installer-bootstrap.jar` with Java from the selected Minecraft directory.
- Extra mods can be moved into `disabledmods/`, all at once from Status or selectively from Mods. Outdated mods are fixed by `Update Mods`.

Implementation notes:

- Main UI: `DrxPacker/DrxPacker/Views/MainWindow.xaml`
- Colors and control styles: `DrxPacker/DrxPacker/Views/Theme.xaml` (design reference: `mockups/ui-mockup.html`)
- UI flow/code-behind: `DrxPacker/DrxPacker/Views/MainWindow.xaml.cs`
- Source index reader: `DrxPacker/DrxPacker/Readers/DrxIndexReader.cs`
- Compare logic: `DrxPacker/DrxPacker/Services/CompareService.cs`
- Update/launch/debug report logic: `DrxPacker/DrxPacker/Services/UpdaterService.cs`
- Source summary logic: `DrxPacker/DrxPacker/Services/SourceSummaryService.cs`

Updater UI checklist:

- [x] Move path/launcher browse fields to a Settings tab.
- [x] Add a visible loading/progress state for compare/update actions.
- [x] Replace column list boxes with stacked sections using header plus helper text.
- [x] Separate mod status from config/datapack/other pack file status.
- [x] Keep detailed hashes and URLs in Logs/debug reports instead of the main Status tab.
- [ ] Add full stack traces to debug reports when failures occur.

Known current limitations:

- The compare scan currently checks required mods only.
- Other pack files are displayed as a source summary count, but are not individually listed or compared in the Status tab.
- Building/testing requires a Windows .NET 8 WPF environment; the current WSL shell may not have `dotnet` installed.
- Planned DRX Packer app self-updates are documented in `APP_UPDATES.md`.
