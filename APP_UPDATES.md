# DRX Packer App Updates

This note tracks the planned updater for DRX Packer itself.

This is separate from the existing `Update Mods` button:

- `Update Mods` updates the Minecraft pack by running Packwiz.
- `Update App` should update the DRX Packer Windows app so users do not need to manually download new builds.

## Recommended Approach

Use Velopack for DRX Packer self-updates.

Velopack is a desktop app install/update framework that handles:

- installing the app for users
- checking for newer app versions
- downloading update packages
- replacing app files safely
- restarting into the updated version
- hosting releases from GitHub Releases or any static HTTP host

Avoid writing a custom updater that downloads a new `.exe` and replaces the running app. Replacing a running Windows executable is fragile, and a broken updater would make support harder.

## User Flow

Recommended UI flow:

```text
Check App Update
-> Version x.y.z is available
-> Download and Restart
```

Do not silently force app updates. Users should know when the updater app itself is changing, especially because this tool is used for troubleshooting.

## UI Placement

Add app update controls away from the pack update controls to avoid confusion.

Recommended location:

- Settings tab, near future app version/release information.

Avoid placing it directly beside `Update Mods`, because that button updates the Minecraft pack, not DRX Packer.

## Implementation Plan

1. Add the Velopack NuGet package to `DrxPacker`.
2. Convert WPF startup to use an explicit `Main` method.
3. Call Velopack as early as possible in app startup.
4. Add an `AppUpdateService` for app update checks/downloads/restarts.
5. Add a `Check App Update` button to the Settings tab.
6. Log app update activity in the existing Logs tab.
7. Add app update state/details to debug reports.
8. Update the release process to package with Velopack.

## Startup Shape

Velopack should run before the WPF window is created.

Example shape:

```csharp
[STAThread]
private static void Main(string[] args)
{
    VelopackApp.Build().Run();

    var app = new App();
    app.InitializeComponent();
    app.Run();
}
```

The project file will also need to point startup at the `App` class and treat `App.xaml` as a page instead of the generated WPF application entrypoint.

## Service Shape

Add a dedicated service, separate from `UpdaterService`.

Suggested name:

```text
Services/AppUpdateService.cs
```

Responsibilities:

- check configured update source
- report when no update is available
- download available update
- apply update and restart
- log failures clearly

Keep Minecraft pack update logic in `UpdaterService`.

## Hosting Options

Velopack release files can be hosted from:

- GitHub Releases
- Cloudflare Pages/Workers
- any static HTTP file host

Using the existing Cloudflare-hosted `drx-mods-client` infrastructure is possible, but app update files should have a clearly separate path from Minecraft pack files.

Example:

```text
https://example-host/drx-packer/releases/
```

## Release Process

Current release process is Visual Studio publish plus zip.

Future release process should be:

```text
dotnet publish DrxPacker/DrxPacker/DrxPacker.csproj -c Release --self-contained -r win-x64 -o publish
vpk pack --packId DRX.Packer --packVersion x.y.z --packDir publish --mainExe DrxPacker.exe
```

Then upload the Velopack-generated release files to the configured update host.

The app version in `DrxPacker.csproj` must be incremented for each app release.

## Open Decisions

- Choose the final app update host URL.
- Decide whether releases are hosted on GitHub Releases or Cloudflare.
- Decide whether to show release notes before download.
- Decide whether app update checks should run only on button click or also on startup.
