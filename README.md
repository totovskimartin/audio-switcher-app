# AudioSwitch

AudioSwitch is a small Windows tray app that changes the default playback device with one shortcut.

## What it does

The app stays in the system tray. The icon is a speaker or a pair of headphones, matching the output that is active. A shortcut cycles through your playback devices, and a short popup shows the device that is now active. Click the tray icon to see the current output, change its volume, pick another one, or open Preferences. Each output keeps the volume it had when you left it.

Preferences covers:

- Start with Windows
- The cycle shortcut (the default is Ctrl+Alt+F12; a function key can stand alone)
- A shortcut that returns to the previous output (the default is Ctrl+Alt+F11)
- A mute shortcut (the default is Ctrl+Alt+F10)
- A separate shortcut that cycles microphones (the default is Ctrl+Alt+F9)
- A shortcut for an individual output
- Switching to an output when that device connects, moving the matching microphone with it, and putting both back when it disconnects
- Whether the popup appears, and how long it stays
- Which playback devices the cycle shortcut skips, and which microphones the input shortcut skips (they still appear in the tray menu)

## How it works

On launch, AudioSwitch lists the active Windows playback devices and registers the shortcuts. The cycle shortcut moves the default device to the next one that is included, and sets that device for the console, multimedia, and communications roles. The return shortcut flips back to the output you left. A per-device shortcut selects that output directly. The popup names the new device. If only one device is included, the cycle shortcut shows the current output instead of changing it. The input shortcut does the same for microphones, and it never changes the playback device.

The tray menu shows the current output with a volume slider and mute button, then the current microphone and the other inputs. Playback and recording stay in separate lists. A second copy of the app does not start; it asks the running copy to open the menu.

![Tray menu](docs/menu.png)

![Switch popup](docs/popup.png)

![Preferences](docs/preferences.png)

Settings are stored in `%AppData%\AudioSwitch\settings.json`. Start with Windows is a per-user startup entry for `AudioSwitch.exe`.

## Run

Download [AudioSwitch 1.3.0](https://github.com/totovskimartin/audio-switcher-app/releases/tag/v1.3.0) and unzip it. The archive contains `AudioSwitch.exe`. That build includes the runtime, so .NET does not need to be installed separately.

Windows SmartScreen may warn on the first launch. Choose **More info**, then **Run anyway**.

To build from source, install the .NET 10 SDK and run `build.ps1`. That publishes a framework-dependent build into `dist\`. GitHub Actions publishes the downloadable single-file build.

## Code signing

Free code signing provided by SignPath.io, certificate by SignPath Foundation.

The SignPath application is pending. The current download is not signed yet.

## License

AudioSwitch is released under the [MIT license](LICENSE).
