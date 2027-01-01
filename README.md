# Missile-Ing

**Send a file to the phone, or take one from it. Only on the local network.**

Put a file, a video, anything on the PC. A QR appears. Scan it with an iPhone or an Android, and the file moves. The other way works too: the phone sends, the PC receives. Free and open source, for Windows 10 and 11, by ATLAS-XV. **This is an alpha.**

[Ελληνικά](README.el.md) · **[Get it with Com-Manding](https://github.com/ATLAS-XV/Com-Manding/releases/latest/download/Com-Manding-Setup.exe)** · [Website](https://darkhorizonproject.com/missile-ing/) · [All releases](https://github.com/ATLAS-XV/Missile-Ing/releases)

![The Missile-Ing window: a QR for two sample files, ready to scan with a phone](pictures/main.png)

*The picture shows sample files.*

## What it does

- **Send:** choose files, press START, scan the QR. The phone opens a page and downloads them
- **Receive:** press START, scan the QR. The phone picks photos, videos or files and sends them to the folder you chose
- **iPhone and Android:** no app on the phone. The camera opens the page in the browser
- **Local network only:** it listens only on a private address of this PC and on this PC itself. It never listens on a public address, never opens the router, and answers only while the window says SENDING or WAITING

The phone and the PC must be on the same Wi-Fi, or the phone on the Wi-Fi of this PC. Files you receive go to `Downloads\Missile-Ing`, or to a folder you choose.

## Good to know

- If Windows asks about the firewall, allow Missile-Ing. If Windows marked the home Wi-Fi as a public network, allow public networks too, or the phone cannot open the page.
- The phone page says Download video, Download photo, Download audio or Download file. The same page is shown in the window.
- Anyone on the same network who has the QR can open the page, until you press STOP or close Missile-Ing.
- A very large video can take a while. Leave both screens on.
- So far it has been tried on one PC, with Windows 10. Reports are welcome.

## Download

1. Download [Com-Manding-Setup.exe](https://github.com/ATLAS-XV/Com-Manding/releases/latest/download/Com-Manding-Setup.exe) and install it. [Com-Manding](https://github.com/ATLAS-XV/Com-Manding) is the launcher for all apps of ATLAS-XV.
2. In its window, press Install next to Missile-Ing.
3. Press Open. From then on you find Missile-Ing in the Start menu too.

When a new version is out, Com-Manding shows an Update button.

You need Windows 11, or Windows 10, on an ordinary 64-bit PC. It needs no administrator.

**Windows may warn you** that it does not know the app, because it has no paid signature. Do not just click the warning away. First check the file: [the release of Com-Manding](https://github.com/ATLAS-XV/Com-Manding/releases/latest) shows its SHA-256, and this PowerShell command shows the one of your file. Com-Manding checks the files of Missile-Ing by itself.

```powershell
Get-FileHash "$HOME\Downloads\Com-Manding-Setup.exe"
```

If the two differ, delete the file. If they match and you trust this page, choose More info and Run anyway. On a PC with Smart App Control switched on, Windows may block it completely. Please leave that protection on.

**To remove it**, choose More, Remove in Com-Manding. What is left then is the folder `%LOCALAPPDATA%\Missile-Ing`, where it keeps your settings. The files you received stay.

## Build it yourself

You need nothing but Windows: the compiler is already part of it. In this folder run:

```powershell
powershell -ExecutionPolicy Bypass -File src\make-icon.ps1
powershell -ExecutionPolicy Bypass -File src\build.ps1
```

`Missile-Ing.exe` appears next to this file.

`--demo` shows a made-up session and sends nothing. `--en` and `--el` choose the language. `--settings <folder>` keeps the settings apart. `--selftest` checks the QR, a download and an upload, then writes a log in the temp folder.

| File | What it holds |
| --- | --- |
| `src/Net.cs` | The local listener, the phone pages, send and receive |
| `src/Qr.cs` | The QR, following the Nayuki library |
| `src/Shell.cs`, `src/Window.xaml`, `src/Look.cs` | The window |
| `src/App.cs`, `src/SelfTest.cs` | Start, settings, languages, and the self-test |

## Privacy

Missile-Ing makes no connection to the internet and sends nothing to anyone outside your local network. It does not listen outside that network. The files stay on the PC and the phone you scanned with.

## Help

Found a mistake? Open an [issue](https://github.com/ATLAS-XV/Missile-Ing/issues). Everything there is public, so leave out anything you do not want others to see. For a security problem, see [SECURITY.md](SECURITY.md). This is a hobby project: an answer or a fix is not promised.

Its siblings: [Ram-Ming](https://github.com/ATLAS-XV/Ram-Ming), which makes room in the RAM, [Sys-Torming](https://github.com/ATLAS-XV/Sys-Torming), which shows and limits what each app uses, [Rec-Koning](https://github.com/ATLAS-XV/Rec-Koning), which records sound, and [Cap-Turing](https://github.com/ATLAS-XV/Cap-Turing), which records a screen or an app.

## Licence

[MIT](LICENSE), Copyright (c) 2026 ATLAS-XV. You may use, copy, change and share Missile-Ing if the notice stays with it. It comes as is, without warranty of any kind, and as far as the law allows, ATLAS-XV is not liable for damage that comes from using it, such as a file that is missing or incomplete.

The licence covers the code, not the name Missile-Ing or its logo. If you publish a changed version, give it a name and an icon of its own: see [TRADEMARKS.md](TRADEMARKS.md).

The code was made with the help of AI tools. Missile-Ing is not from Microsoft or GitHub and not approved by them. Windows is a trademark of Microsoft. iPhone is a trademark of Apple. Android is a trademark of Google.
