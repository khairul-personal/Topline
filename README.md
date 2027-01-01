# Topline

A small black "island" at the top of the Windows 11 screen, in the style of the iPhone and MacBook notch. It is written in C# with WPF and needs no extra packages: it is built with the compiler that comes with Windows.

The program file and the code still use its first name, `TopIsland`.

## What it does

- **Closed notch:** day, time and a small battery ring.
- **Messages:** new notifications open in one slim line and go away once you have read them.
- **Incoming calls:** the caller's name and picture, with Answer and Decline buttons.
- **During a call:** Mute, Camera, End call and Open app, also while you are in another app or tab.
- **WhatsApp:** its call window stays out of the way until you press Show call.
- **Music and video:** play, pause, back 10 seconds and skip 30 seconds.
- **Widgets:** point at the day or the time for volume, brightness, Wi-Fi, Bluetooth and a timer.
- **Small alerts:** charging, Caps Lock, downloads, and drives going in or out.

## Requirements

- Windows 11, 64-bit
- .NET Framework 4.8, which is part of Windows 11

## Build and start

1. Download or clone this repository.
2. Run `build.cmd`. It makes `TopIsland.exe` in the same folder.
3. Start `TopIsland.exe`. Windows may ask you to allow access to notifications.

To add "TopIsland Settings" to the Start menu:

```powershell
powershell -ExecutionPolicy Bypass -File .\add-shortcut.ps1
```

| Command | What it does |
|---|---|
| `TopIsland.exe --settings` | Opens the settings |
| `TopIsland.exe --quit` | Closes the island |

## Good to know

- Call buttons are found by their **English** names, so calls work best when the apps are in English.
- Call controls work by pressing the app's own buttons. An update of WhatsApp, Discord or a browser can break them until the code is adjusted.
- Calls were tried with the WhatsApp and Discord apps. Browser calls were only tested with a pretend Google Meet page, and Teams and Zoom have not been tried.
- A browser shows the buttons of a page only while its tab is visible, so End call may open that tab for a moment.

## Privacy

Everything stays on your computer. Two files are made next to the program, and Git leaves both out:

- `settings.txt`: your settings.
- `presses.txt`: a short technical log of which call buttons were found or pressed, and whether it worked. It holds no messages and no names of people.

## Files

| File | Contents |
|---|---|
| `TopIsland.cs` | The island, messages, music, settings and start of the program |
| `Ring.cs` | Incoming calls and the WhatsApp call window |
| `Desk.cs` | Mute, camera and end call in the apps |
| `Live.cs`, `Ears.cs` | Which app uses the microphone or camera, and sound |
| `Here.cs` | Which app or browser tab is in front |
| `Parts.cs`, `Look.cs`, `More.cs` | Building blocks, looks and extras |

## License

[MIT](LICENSE)
