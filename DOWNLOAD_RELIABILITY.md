# Mod Download Reliability

This note tracks possible improvements for mod download failures in DRX Packer.

## Problem

Some users occasionally receive Packwiz's `Failed file downloads` dialog while updating the pack. One observed case failed to download AttributeFix and Prickle with HTTP 401 responses from `edge.forgecdn.net`.

The affected pack metadata and files were valid, and the same CDN URLs worked again later. This suggests an intermittent or user-network-specific CurseForge CDN failure rather than a corrupt pack entry.

Users should not need to install a VPN or troubleshoot networking to update the pack.

At the time this note was written, the pack contained 29 entries using `metadata:curseforge`.

## Recommended Rollout

### 1. Prefer Modrinth for Exact Matching Files

Audit the CurseForge-backed entries and migrate each one to Modrinth when the exact same release is available.

AttributeFix `21.1.3` and Prickle `21.1.11` are confirmed candidates. Their Modrinth files have the same filenames and SHA-1 hashes as the current CurseForge files, so changing the source does not change the installed mod binaries.

Benefits:

- avoids the Forge CDN for dual-hosted mods
- requires no DrxPacker application changes
- retains Packwiz hash verification
- introduces no hosting or bandwidth cost

Some CurseForge-only mods will still need another recovery path.

Remember to run `packwiz refresh` from the Prism instance's `minecraft/` directory after changing pack metadata and before committing pack changes.

### 2. Add a Friendly Retry Flow

When Packwiz exits unsuccessfully, DrxPacker should explain that the download failure may be temporary and offer a prominent `Retry Update` action.

Recommended behavior:

- do not launch the game while required mods remain missing
- offer up to two retries with a short delay between attempts
- rerun Packwiz, which should verify and skip files already downloaded successfully
- show a plain-language summary instead of only `Update failed - see log`
- keep `Copy error details` and `Export debug report` as secondary actions

Constraint: Packwiz currently owns the failure dialog. DrxPacker cannot retry until the user dismisses that dialog and the Packwiz process exits. Removing that interruption would require deeper integration or a custom download stage.

### 3. Add Multiple Download Sources to the DRX Index

Extend `drx-index.json` so a mod can provide ordered download alternatives:

```json
{
  "fileName": "attributefix-neoforge-1.21.1-21.1.3.jar",
  "hashFormat": "sha1",
  "hash": "7aae849f6d2a6cb1368227407ea5deb552e100ba",
  "downloadUrls": [
    "https://cdn.modrinth.com/...",
    "https://edge.forgecdn.net/..."
  ]
}
```

DrxPacker could then:

1. Try the preferred source.
2. Retry temporary HTTP or connection failures.
3. Try an alternate source when available.
4. Verify the downloaded file against the expected hash.
5. Run Packwiz afterward for remaining pack files and normal Packwiz state management.

This provides a controlled in-app experience without requiring DRX to host mod files. It is more development work and only helps when an authorized alternate source exists.

### 4. Consider a First-Party Proxy or Mirror

The existing Cloudflare service could proxy or host selected files that have no reliable public alternative.

Advantages:

- one download domain controlled by DRX
- possible server-side retry and caching
- no direct Forge CDN interaction for users

Costs and risks:

- each mod's license and redistribution terms must be checked
- Cloudflare storage, bandwidth, file-size, and execution limits may apply
- adds operational and release responsibilities
- a proxy can still fail if its upstream request is rejected

Use this only for important CurseForge-only files that repeatedly cause problems and permit redistribution.

### 5. Replace or Fork the Installer

A custom updater or maintained Packwiz fork could integrate progress, retries, alternate sources, and error reporting directly into DrxPacker.

This would provide the cleanest user experience, but it is the largest implementation and maintenance commitment. Prefer the source migration, retry flow, and multi-source index first.

## Suggested Priority

1. Migrate AttributeFix, Prickle, and other exact dual-hosted files to Modrinth.
2. Add a friendly retry screen and block launch when required files are missing.
3. Add ordered fallback URLs and hash-verified downloads to `drx-index.json` and DrxPacker.
4. Consider hosting only for the remaining repeatedly failing CurseForge-only files.
5. Consider replacing Packwiz only if its dialog and retry limitations remain a significant support burden.

## Immediate User Guidance

Until these improvements are implemented, users who see the Packwiz failure dialog should cancel the launch and run `Update Mods` again. They should not continue into the game with required downloads missing.
