# Mixer

A small audio mixer for the Windows 11 system tray. Change volumes per app and drag apps between output devices without opening Windows Settings. If you use FxSound, you can control that from the same place.

<p align="center">
  <img src="docs/flyout.png" alt="The mixer flyout with the FxSound bar and running apps">
</p>

## What it does

- Shows your output devices with volume, mute and a "Set default" button.
- Lists the apps on each device with their own volume and mute.
- Moves an app to another device when you drag it there.
- Keeps an app's volume and mute state when it moves. Windows normally stores those per device.
- Updates live when apps start or stop.
- Follows the Windows light and dark theme.

<p align="center">
  <img src="docs/drag-and-drop.gif" alt="Dragging an app from the speakers to the headset and back">
</p>

## Download

1. Get the latest `Mixer-vX.Y.Z-win-x64.zip` from the [Releases page](https://github.com/viribusegovis/win11-tray-mixer/releases/latest).
2. Unzip it and run `Mixer.exe`. There is no installer and you don't need to install .NET.

You need 64-bit Windows 11. The exe is not signed, so Windows may show a SmartScreen warning the first time.

To start Mixer when you sign in, right-click the tray icon and check "Start with Windows". If you move the exe later, run it once from the new folder and the entry is updated.

## Usage

- Click the tray icon to open the mixer. It may be behind the `^` arrow at first. Click elsewhere or press `Esc` to close it.
- Click a device name to expand or collapse it. Collapsed devices still accept dropped apps.
- Drag an app row onto another device to move its sound there.
- Right-click an app and choose "Reset to default output device" to undo that.
- Right-click the tray icon for "Start with Windows" and "Exit".

<p align="center">
  <img src="docs/devices.png" alt="Two output devices expanded">
</p>

Some apps pick their own output device or only switch after you restart playback. Mixer tells you when an app didn't move.

## FxSound

If [FxSound](https://www.fxsound.com) is installed in its default folder and running, a bar appears at the top with its power button and presets. This needs FxSound 1.2.11 or newer. With older versions, FxSound shows up as a normal output device.

While FxSound is on:

- The device it plays through has an "FxSound" badge, and its apps are listed there.
- "Set default" on another device moves FxSound to that device.
- An app dragged to any other device skips FxSound. Drag it back to use FxSound again.

Changing something in the bar also closes the FxSound window if it is open, and leaves FxSound set to start minimized.

### Auto preset

Turn on **Auto** to switch presets based on what is playing: one for music, one for movies and shows, and a default for everything else. It waits about 2.5 seconds before switching, so short pauses don't matter.

If you pick a preset yourself, Auto pauses until the current media stops or changes.

The rules are in `%APPDATA%\Mixer\preset-rules.json`:

| Setting | Meaning |
| --- | --- |
| `musicPreset`, `moviePreset`, `defaultPreset` | FxSound preset to use for each case |
| `musicApps`, `movieApps` | App or process names, such as `Spotify` or `vlc` |
| `musicSites`, `movieSites` | Site names as they appear in the browser title, such as `Netflix` |

App and site changes load the next time you open the mixer. After changing a preset name, turn Auto off and on.

Browsers report all media as music, so Mixer looks for the site name in the title. If a streaming site gets the music preset, add its name to `movieSites`.

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows.

```powershell
git clone https://github.com/viribusegovis/win11-tray-mixer.git
cd win11-tray-mixer
dotnet run -c Release
```

To build the same single file as the releases:

```powershell
dotnet publish Mixer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

## Notes

Windows has no public API for moving an app to another output device. Mixer uses the same undocumented interface as the Settings app, so a Windows update could break that part. [EarTrumpet](https://github.com/File-New-Project/EarTrumpet) was the reference for how it works.

Mixer is not affiliated with FxSound.

## License

[MIT](LICENSE)
