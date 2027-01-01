# Topline

A Dynamic Island for **Android** and **Windows 11**: messages, calls and music in one small pill at the top of the screen. No ads, no account, no internet permission on the phone.

![Topline on a phone: a message arrives, gets a reply, and a call is answered](docs/demo.gif)

**[Download for Android](https://github.com/khairul-personal/Topline/releases)** (test version) · [Phone version](#phone-version-android) · [Windows version](#windows-version)

## Windows version

A small black "island" at the top of the Windows 11 screen, in the style of the iPhone and MacBook notch. It is written in C# with WPF and needs no extra packages: it is built with the compiler that comes with Windows.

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
2. Run `build.cmd`. It makes `Topline.exe` in the same folder.
3. Start `Topline.exe`. Windows may ask you to allow access to notifications.

To add "Topline Settings" to the Start menu:

```powershell
powershell -ExecutionPolicy Bypass -File .\add-shortcut.ps1
```

| Command | What it does |
|---|---|
| `Topline.exe --settings` | Opens the settings |
| `Topline.exe --quit` | Closes the island |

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
| `Topline.cs` | The island, messages, music, settings and start of the program |
| `Ring.cs` | Incoming calls and the WhatsApp call window |
| `Desk.cs` | Mute, camera and end call in the apps |
| `Live.cs`, `Ears.cs` | Which app uses the microphone or camera, and sound |
| `Here.cs` | Which app or browser tab is in front |
| `Parts.cs`, `Look.cs`, `More.cs` | Building blocks, looks and extras |

## Phone version (Android)

The `android` folder holds a separate app for Android phones, written in Java without extra packages.

- **Hidden in the camera:** the pill stays out of sight and springs out of the front camera when something happens.
- **Messages:** new messages open in the pill, and you can **reply** right there when the app allows it.
- **Calls:** they show Answer and Decline. After that the pill steps aside for the call screen, and comes back with the running time and End call when you go to another app.
- **Music, timers and small alerts:** charging, low battery, torch, silent mode and headphones.
- **Two things at once:** the more important one is in the pill, the other in a small circle beside it. Tap either one to open it.
- **Your choice of apps:** turn off the apps that may not open the pill. Calls always show.
- **Camera in the middle or in a corner:** the pill comes out of the real camera. The corner was only tried with a simulated camera on the right.
- **Top signs:** time, mobile network, Wi-Fi and battery in the style of the iPhone.
- **Colour:** white in the dark theme and black in the light theme, or always black.
- **Lock screen:** the pill shows there too, with the text of messages hidden.
- **Light on the phone:** while nothing happens it draws nothing and uses almost no processor time.

<img src="docs/light.png" alt="The black pill in the light theme: a message, a call, music and a timer" width="420">

### Build and install

You need a JDK, the Android build-tools, an Android platform and platform-tools, all unpacked under one folder. The scripts look in `AndroidTools` in your user folder; use `-Tools` for another place.

```powershell
powershell -ExecutionPolicy Bypass -File .\android\build.ps1
```

This makes `android\out\Topline.apk`. The first build also makes a signing key in the tools folder. Keep that key: updates need the same one.

Install the file on the phone, open Topline and turn on its switches: display over other apps, notification access and accessibility. Accessibility only lets the pill lie above the status bar and on the lock screen; the app does not read the screen. Only during a call it notices which app is in front, so that the pill can step aside.

To hide the phone's own top icons, or bring them back, connect the phone with USB debugging on:

```powershell
powershell -ExecutionPolicy Bypass -File .\android\phone-icons.ps1 hide
powershell -ExecutionPolicy Bypass -File .\android\phone-icons.ps1 show
```

`show` sets these options back to their usual values. Part of `hide` is forgotten when the phone restarts, so run it again then.

### Good to know

- It is built for Android 8 and newer, but was only tried on one phone: an Infinix with Android 13 and a camera in the middle of the screen.
- Tried with real WhatsApp calls, and with the small test app in `android/tester`, which pretends to be a caller, a chat, a music player and a timer. It starts again by itself after a restart of the phone. Headphones and silent mode have not been tested yet.
- The pill sits in the middle of the screen, so it suits phones with the camera in the middle.
- To stop WhatsApp's own call pop-up, turn off **Banners** for its call notifications in the phone's settings.
- The app has no internet permission, so it cannot send anything from the phone.
- **Problem log:** the app notes crashes, hangs, slow movements and its last steps, but never messages, names or numbers. It does note which app a call came from, and what you write in a report. The log stays on the phone; you can read, share, delete or turn it off in the app. Please add it when you [report a problem](https://github.com/khairul-personal/Topline/issues).

## License

[MIT](LICENSE)
