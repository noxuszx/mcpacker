# Project Notes

DRX Reforged client pack source:

- Prism instance: `C:\Users\uhabc\AppData\Roaming\PrismLauncher\instances\DRX - Reforged (Client)`
- Packwiz root inside that instance: `minecraft/`
- Hosted pack URL: `https://noxuszx.github.io/drx-mods-client/minecraft/pack.toml`

Packwiz/client updater notes:

- Use the hosted pack URL above when configuring packwiz-installer or the future wrapper app.
- Run `packwiz refresh` from the Prism instance's `minecraft/` folder before committing pack changes.
- The GitHub Pages URL includes `/minecraft/pack.toml` because the Git repo root is the whole Prism instance, while the packwiz root is `minecraft/`.

Updater UI checklist:

- [x] Move path/launcher browse fields to a Settings tab.
- [x] Add a visible loading/progress state for compare/update actions.
- [x] Replace column list boxes with stacked sections using header plus helper text.
- [x] Separate mod status from config/datapack/other pack file status.
- [ ] Keep detailed hashes, URLs, and stack traces in Logs/debug reports instead of the main Status tab.
