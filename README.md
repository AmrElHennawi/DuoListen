<div align="center">

<img src="docs/assets/logo.svg" width="112" alt="DuoListen logo">

# DuoListen

**One movie, everyone's headphones.**

A free Windows 10/11 app that plays your PC's sound on **two or more Bluetooth headphones at the same time**,<br>
so you can watch a movie together, each with your own earbuds, without waking the house.

[![Latest release](https://img.shields.io/github/v/release/AmrElHennawi/DuoListen?style=flat-square&color=7C5CFF&label=download)](https://github.com/AmrElHennawi/DuoListen/releases/latest)
[![Downloads](https://img.shields.io/github/downloads/AmrElHennawi/DuoListen/total?style=flat-square&color=22D3EE)](https://github.com/AmrElHennawi/DuoListen/releases)
[![Build](https://img.shields.io/github/actions/workflow/status/AmrElHennawi/DuoListen/ci.yml?branch=main&style=flat-square&label=build)](https://github.com/AmrElHennawi/DuoListen/actions/workflows/ci.yml)
[![License: PolyForm Noncommercial](https://img.shields.io/badge/license-PolyForm%20Noncommercial%201.0-blue?style=flat-square)](LICENSE.md)
[![Platform: Windows 10/11](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6?style=flat-square&logo=windows)](#requirements)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square&logo=dotnet)](https://dotnet.microsoft.com/)

[**Website**](https://amrelhennawi.github.io/DuoListen/) ·
[**Download**](https://github.com/AmrElHennawi/DuoListen/releases/latest) ·
[How it works](docs/ARCHITECTURE.md) ·
[Report a bug](https://github.com/AmrElHennawi/DuoListen/issues/new?template=bug_report.yml) ·
[Request a feature](https://github.com/AmrElHennawi/DuoListen/issues/new?template=feature_request.yml)

<a href="https://apps.microsoft.com/detail/9P7L1DRQVP1S?mode=direct"><img src="https://get.microsoft.com/images/en-us%20dark.svg" alt="Download DuoListen from the Microsoft Store" width="200"></a>

<br>

<img src="docs/assets/demo.gif" alt="DuoListen demo: pressing Start shares the PC's sound to two pairs of Bluetooth earbuds, and their level meters move with the music" width="880">

</div>

<br>

## Why DuoListen?

Windows can keep several Bluetooth headphones **connected**, but it only **plays** to one of them.
There is no built-in "dual audio" setting like on some phones. DuoListen adds one: it copies whatever Windows is playing (Netflix, YouTube, VLC, games, anything) to every pair of
headphones you switch on. No drivers, no virtual audio cables, no account.

## Features

<table>
  <tr>
    <td width="50%" valign="top">
      <h3>🎧 Many headphones, one movie</h3>
      Send the same sound to two, three or more Bluetooth earbuds and headphones at once.
    </td>
    <td width="50%" valign="top">
      <h3>🔇 Silent speakers</h3>
      The PC speakers stay quiet while sharing, so only the people wearing headphones hear the movie.
    </td>
  </tr>
  <tr>
    <td valign="top">
      <h3>⏱️ Stays in sync</h3>
      Automatic drift correction keeps everyone together for a whole movie, plus a per-person sync slider.
    </td>
    <td valign="top">
      <h3>🔊 Own volume for everyone</h3>
      Each listener gets their own volume (up to 150%), a live level meter and a test chime.
    </td>
  </tr>
  <tr>
    <td valign="top">
      <h3>📱 Play from your phone</h3>
      Bring an Android phone's sound over a <b>USB cable</b> (steadiest) or over Bluetooth, then share it to everyone.
    </td>
    <td valign="top">
      <h3>🔌 Connect in one click</h3>
      Connect or disconnect paired headphones from the app, without digging through Windows settings.
    </td>
  </tr>
  <tr>
    <td valign="top">
      <h3>📦 Nothing else to install</h3>
      One setup file with everything inside. No admin rights, no .NET install, no extra downloads.
    </td>
    <td valign="top">
      <h3>↩️ Leaves no mess</h3>
      Your speaker volume and default device are put back exactly as they were when you stop.
    </td>
  </tr>
</table>

## Quick start

1. **[Get DuoListen from the Microsoft Store](https://apps.microsoft.com/detail/9P7L1DRQVP1S?mode=direct)** (installs in one click and updates itself),
   or **[download `DuoListen-Setup.exe`](https://github.com/AmrElHennawi/DuoListen/releases/latest/download/DuoListen-Setup.exe)** and run it.
   If the setup shows *"Windows protected your PC"*, click **More info → Run anyway** (the installer isn't code-signed yet).
2. **Pair** everyone's earbuds with the PC once (*Settings → Bluetooth & devices → Add device*, or **Pair new device** in the app).
3. In DuoListen, keep **Audio source = Speakers** and **Keep the source silent** on.
4. Switch on everyone's headphones and press **Start**.
5. Play the movie. If one person hears it a little early, nudge the clock slider on their card.

### Play from an Android phone over USB

A laptop's single Bluetooth radio struggles to carry a phone *and* two pairs of earbuds. Over a cable the phone uses no Bluetooth at all.

1. One time: on the phone, unlock **Developer options** and turn on **USB debugging**.
2. Plug the phone into the PC and press **Start** on **Phone over USB cable**. Tap **Allow** on the phone the first time.
3. Play anything on the phone. Everyone's headphones get it.

> [!NOTE]
> Needs Android 11 or newer. A few apps (such as Netflix) block other apps from capturing their sound; YouTube and most video players work.

## How it works

```mermaid
flowchart LR
    A[Movie, YouTube,<br/>any app] --> S[Speakers<br/>at volume 0]
    P[Phone over USB] --> S
    S -- loopback capture --> D((DuoListen))
    D --> H1[🎧 Headphones 1]
    D --> H2[🎧 Headphones 2]
    D --> H3[🎧 Headphones N]
```

DuoListen records what Windows plays on the source device and replays it on every listener through its own
audio stream, with a small buffer that corrects clock drift. Read the full story in [ARCHITECTURE.md](docs/ARCHITECTURE.md).

Works with any Bluetooth headphones or earbuds (AirPods, Galaxy Buds, Sony, JBL, Bose, Huawei FreeBuds, HONOR and more), and you can mix brands.

## Requirements

| | |
|---|---|
| **OS** | Windows 10 (version 2004 or newer) or Windows 11, 64-bit |
| **Bluetooth** | Built in, or a USB Bluetooth adapter |
| **Disk** | About 110 MB |
| **Phone (optional)** | Android 11+ for the USB cable option |

## FAQ

<details>
<summary><b>The sound cuts out or stutters.</b></summary>

Usually the PC's Bluetooth radio is overloaded. Each pair of headphones is a separate audio stream, and a phone
over Bluetooth is one more. Try: play the movie on the PC (or bring the phone in over USB), use 5 GHz Wi-Fi or
Ethernet instead of 2.4 GHz Wi-Fi, and keep everyone within a few metres of the PC.
</details>

<details>
<summary><b>One person hears the sound earlier than the other.</b></summary>

Different headphones have different built-in delays. Drag the clock slider on the <i>faster</i> person's card to the right until you're in sync.
</details>

<details>
<summary><b>My headphones say "Not connected to this PC".</b></summary>

They're probably connected to your phone. Disconnect them there (or turn off the phone's Bluetooth), then press <b>Connect</b> on their card.
</details>

<details>
<summary><b>What does "Call outputs" do?</b></summary>

Every Bluetooth headset also has a mono "Hands-Free" output for calls. It sounds much worse and uses more Bluetooth bandwidth, so DuoListen hides it. Only turn it on for headsets that have no normal stereo output.
</details>

<details>
<summary><b>Is DuoListen safe? Does it collect data?</b></summary>

It runs entirely on your PC, needs no account and sends nothing anywhere. Settings live in <code>%APPDATA%\DuoListen</code>. The full source code is right here.
</details>

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (or newer) on Windows.

```powershell
git clone https://github.com/AmrElHennawi/DuoListen.git
cd DuoListen
./build.ps1          # → artifacts/DuoListen-Setup.exe
```

`build.ps1` downloads [scrcpy](https://github.com/Genymobile/scrcpy) into `vendor/` and checks its SHA-256 before using it.
To just run the app while developing: `dotnet run --project src/DuoListen`.

## Contributing

Contributions are very welcome: bug reports, ideas, translations, docs and code.
Please read the [contributing guide](CONTRIBUTING.md) and our [code of conduct](CODE_OF_CONDUCT.md) first.
Found a security issue? See [SECURITY.md](SECURITY.md).

## License

DuoListen is **source-available** under the [PolyForm Noncommercial License 1.0.0](LICENSE.md):

- ✅ Free to use, copy and share for any **noncommercial** purpose
- ✅ Free to change it, build on it and share your improvements
- ❌ Not allowed for **commercial** use

Bundled third-party components keep their own licenses. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Acknowledgements

- [NAudio](https://github.com/naudio/NAudio) by Mark Heath, for WASAPI capture and playback
- [scrcpy](https://github.com/Genymobile/scrcpy) by Genymobile, for bringing Android audio over USB

<div align="center">
<br>
If DuoListen made your movie night better, please ⭐ the repo. It helps others find it.
</div>
