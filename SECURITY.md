# Security policy

## Supported versions

Only the latest release receives security fixes.

| Version | Supported |
|---|---|
| 1.0.x (latest) | ✅ |
| Older | ❌ |

## Reporting a vulnerability

**Please don't report security problems in public issues.**

Use GitHub's private reporting instead: go to the
[Security tab → Report a vulnerability](../../security/advisories/new). Include:

- what the problem is and what an attacker could do with it,
- the steps to reproduce it,
- the DuoListen version and your Windows version.

You can expect a first reply within a week. Once a fix is released you'll be credited in the release notes,
unless you'd rather stay anonymous.

## What DuoListen does on your PC

So you can judge the risk:

- It runs as your user. It needs no admin rights and installs to `%LOCALAPPDATA%\Programs\DuoListen`.
- It sends nothing over the internet and has no telemetry.
- It changes your speakers' volume and the Windows default output device while sharing, and restores them afterwards.
- For the USB phone feature it runs the bundled, unmodified scrcpy and `adb`, which talk to a phone only after you
  allow USB debugging on that phone.
