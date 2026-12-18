# How DuoListen works

This page is for contributors. For using the app, see the [README](../README.md).

## The problem

Windows can keep several Bluetooth headphones connected at once, but it plays to only **one** default
output device. DuoListen works around that without drivers or virtual audio cables.

## The audio pipeline

```mermaid
flowchart LR
    A[Apps: browser, VLC, Netflix…] -->|play to| S[Source device<br/>e.g. Speakers at volume 0]
    P1[Phone over USB<br/>scrcpy] -->|plays to| S
    P2[Phone over Bluetooth<br/>A2DP sink] -->|plays to| S
    S -->|WASAPI loopback capture| E[MirrorEngine]
    E --> C1[OutputChannel<br/>ring buffer · resampler · gain]
    E --> C2[OutputChannel]
    E --> C3[OutputChannel]
    C1 -->|WASAPI shared| H1[Headphones 1]
    C2 -->|WASAPI shared| H2[Headphones 2]
    C3 -->|WASAPI shared| H3[Headphones N]
```

1. **Capture** – `MirrorEngine` records the source device with WASAPI *loopback* capture. Loopback sees the
   mix *before* the endpoint volume is applied, so the source can sit at volume 0 and nobody hears it.
2. **Fan-out** – every listener has its own `OutputChannel` with a ring buffer, an optional resampler
   (WDL), a 5.1/7.1 → stereo/mono down-mix, a volume ramp and a peak meter.
3. **Render** – each channel plays through its own WASAPI shared-mode stream in the device's mix format.

## Keeping everyone in sync

- **Drift correction.** Every device ticks on its own crystal, so over a two-hour movie the buffers would slowly
  fill or drain. Each channel tracks an average fill level and drops or inserts a few samples when it wanders
  more than 25 ms from its target.
- **Shared cushion.** If audio arrives late and a device runs dry, a cushion shared by *all* listeners grows by
  20 ms (up to 120 ms). Because it is shared, listeners stay in sync with each other.
- **Per-listener delay.** The clock slider adds 0–800 ms to one listener, for headphones that are faster than others.

## Why the source is silenced with volume 0, not mute

A muted endpoint makes Windows stop rendering a connected phone's Bluetooth stream altogether, so loopback
gets silence. Volume 0 keeps the stream (and the copy) flowing. DuoListen remembers the original volume and
mute state, restores them on Stop or exit, and also on the next launch if it ever crashed.

## Phone sources

| Source | How | Notes |
|---|---|---|
| USB cable | Runs bundled **scrcpy** with `--no-video --no-control --no-window --require-audio`. The phone's sound plays on the default device like any app. | Needs Android 11+ and USB debugging. Uses no Bluetooth. |
| Bluetooth | `Windows.Media.Audio.AudioPlaybackConnection` makes the PC an A2DP sink. | A laptop radio often can't carry phone + two earbuds without dropouts. |

## Other details

- **Default device guard** – while sharing, the source is kept as the Windows default (Windows likes to switch to
  newly connected headphones). The previous default is restored on Stop.
- **Connect / Disconnect** – paired headsets are connected through the `KSPROPSETID_BtAudio` one-shot
  reconnect/disconnect properties, reached via `IDeviceTopology` → `IKsControl`.
- **Hands-Free outputs** are hidden by default ("Call outputs"): they are mono call quality and opening them can
  switch a headset out of stereo mode.
- **Single instance** – a named mutex keeps two copies from fighting over the speakers' volume.

## Project layout

```
src/DuoListen/              the app (WPF, .NET 10, NAudio)
  Audio/                    capture, output channels, devices, phone links
  ViewModels/               MVVM view models
  Themes/                   styles and colours
src/DuoListen.Setup/        the installer (embeds the published app)
eng/get-scrcpy.ps1          downloads and checksum-verifies scrcpy into vendor/
build.ps1                   builds everything into artifacts/
docs/                       this documentation and the project website (GitHub Pages)
```
