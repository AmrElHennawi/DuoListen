# Changelog

All notable changes to DuoListen are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/).

## [Unreleased]

### Added
- MSIX package for the Microsoft Store (`eng/build-msix.ps1`), about half the size of the installer.
- Privacy policy page on the website.

## [1.0.1] - 2026-12-18

### Changed
- Updated NAudio from 2.2.1 to 2.4.0 (tested with two pairs of Bluetooth earbuds and the USB phone source).
- The installer now takes its version number from the build, so it always matches the app.

### Fixed
- The app screenshot on the website no longer looks squeezed on narrow screens.

## [1.0.0] - 2026-12-18

First public release.

### Added
- Play the PC's sound on several Bluetooth headphones at once, each with its own volume and sync delay.
- Silent source: the speakers are held at volume 0 (not muted) while sharing and restored afterwards, even after a crash.
- Automatic clock-drift correction and a shared buffer that grows by itself when audio arrives late.
- Connect and disconnect paired Bluetooth headphones from the app.
- Play from an Android phone over a USB cable (bundled scrcpy 5.1) or over Bluetooth, with a live level meter
  and the phone's own name.
- Test chime per device, live level meters, and plain-language status messages.
- Single-instance app, so two copies never fight over the speakers.
- One-file installer with the .NET runtime built in: per-user install, Start menu and desktop shortcuts,
  Installed apps entry and uninstaller.

[Unreleased]: https://github.com/AmrElHennawi/DuoListen/compare/v1.0.1...HEAD
[1.0.1]: https://github.com/AmrElHennawi/DuoListen/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/AmrElHennawi/DuoListen/releases/tag/v1.0.0
