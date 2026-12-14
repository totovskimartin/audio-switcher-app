# AudioSwitch

AudioSwitch is a small Windows tray app that changes the default playback device with one shortcut.

## What it does

The app stays in the system tray. A shortcut cycles through your playback devices, and a short popup shows the device that is now active. Click the tray icon to see the current output, pick another one, or open Preferences.

Preferences covers:

- Start with Windows
- The shortcut (the default is Ctrl+Alt+F12; a function key can stand alone)
- Whether the popup appears, and how long it stays
- Which devices the shortcut skips (those devices still appear in the tray menu)

## How it works

On launch, AudioSwitch lists the active Windows playback devices and registers the shortcut. Pressing it moves the default device to the next one that is included in the cycle, and sets that device for the console, multimedia, and communications roles. The popup names the new device. If only one device is included, the shortcut shows the current output instead of changing it.

The tray tooltip shows the current device. Opening the tray menu lists every playback device, marks the active one, and offers Preferences and Quit. A second copy of the app does not start; it asks the running copy to open the menu.

Settings are stored in `%AppData%\AudioSwitch\settings.json`. Start with Windows is a per-user startup entry for `AudioSwitch.exe`.

## Run

Download [AudioSwitch 1.0.1](https://github.com/totovskimartin/audio-switcher-app/releases/tag/v1.0.1) and unzip it. The archive contains `AudioSwitch.exe`. That build includes the runtime, so .NET does not need to be installed separately.

Windows SmartScreen may warn on the first launch. Choose **More info**, then **Run anyway**.

To build from source, install the .NET 10 SDK and run `build.ps1`. That publishes a framework-dependent build into `dist\`. GitHub Actions publishes the downloadable single-file build.

## Code signing

Free code signing provided by SignPath.io, certificate by SignPath Foundation.

The SignPath application is pending. The current download is not signed yet.

## License

AudioSwitch is released under the [MIT license](LICENSE).
