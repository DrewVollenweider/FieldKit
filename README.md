# FieldKit

FieldKit by DrewDidIt is a small Windows tray app for Foxhole players. Phase 1 does one
job: when you click **Copy** on a stockpile in Foxhole, FieldKit captures the CSV and the
stockpile flashes on the [Navigator](https://drewdidit.com/games/foxhole-navigator/) map,
with its contents on hover. No alt-tabbing.

Not affiliated with or endorsed by Siege Camp.

## Install

1. Download **FieldKit-win-Setup.exe** from the [latest release](https://github.com/DrewVollenweider/FieldKit/releases/latest)
   and run it. Windows may warn about an unknown publisher until FieldKit is code-signed:
   choose More info, then Run anyway. It installs for your Windows account only (no
   administrator rights) and adds Start menu and desktop shortcuts.
2. FieldKit sits in the system tray (black icon, red dot). Double-click it for the window,
   right-click for the menu.
3. Open the [Navigator](https://drewdidit.com/games/foxhole-navigator/) in a browser on the
   same PC. It shows "FieldKit connected".
4. In game, open a stockpile on the map and click Copy. FieldKit plays a sound, shows a
   notice, and the stockpile flashes on the Navigator map.

## Your regiment's Discord list

FieldKit can keep your regiment's stockpile list in Discord up to date: link it once and
every stockpile you copy is sent to your regiment's list, with your name.

1. In your regiment's Discord server, type `/fieldkit link`. The bot shows you a one-time
   code (only you can see it).
2. In FieldKit, choose **Link to Discord…** (Regiment card) and enter the code.

The code works once and expires after 10 minutes; FieldKit swaps it for its own key, stored
encrypted for your Windows account. You can be linked to one regiment at a time, and to one
side per war. **Unlink** in FieldKit (or `/fieldkit unlink` in Discord) stops it. When
linked, FieldKit sends only the stockpiles you copy (the same CSV the game copies) and the
key; captures made while offline are sent when the connection is back. Your regiment's
admins set it up with the FieldKit bot (see `FIELDKIT_BOT.md` in DrewDidIt).

## Updates

FieldKit updates itself from this repository's releases. It checks shortly after it starts
and every 6 hours, downloads a new version in the background, and then shows **Restart to
update** in its window and tray menu. A downloaded update is also applied the next time
FieldKit starts. Right-click the tray icon and choose **Check for updates** to check now.
A copy that wasn't installed with the installer (for example a bare `FieldKit.exe` from
an older build) doesn't update itself: install once with the Setup file.

## What it does and doesn't do

- Reads the clipboard only when Windows says it changed, and keeps the text only if it is
  a Foxhole stockpile CSV. Anything else you copy is ignored: not stored, logged or sent.
- Never reads game memory, sends input to the game or draws over it.
- Stores stockpiles on this PC in `%LOCALAPPDATA%\DrewDidIt\FieldKit`, one entry per
  stockpile for the current war, replaced on each copy. A new war (from Foxhole's public
  War API) starts a fresh list; the old one is kept as `stockpiles-war<N>.json`.
- Sends stockpiles to your regiment's Discord list only if you link FieldKit to it (above).
- Offers them to the Navigator through a read-only server on `localhost:47810`. It listens
  only on this PC, and only drewdidit.com pages (plus its preview deployments and a page
  served from this PC for development) may read it.

## Code

- `src/FieldKit.Core`: stockpile CSV parser (same format as the Navigator's
  `stockpile.mjs`), the per-war store, the local server and the capture rule. Plain .NET,
  testable on any OS.
- `src/FieldKit`: the Windows tray app (WinForms): tray icon and menu, clipboard listener.
- `src/FieldKit/Updater.cs`: self-updating with [Velopack](https://velopack.io) from this
  repository's GitHub releases.
- `tests/FieldKit.Tests`: `dotnet test tests/FieldKit.Tests`.
- `.github/workflows/build.yml`: every push and pull request runs the tests, builds on
  Windows and runs the built app's self-test (window, clipboard capture, Navigator link).
- `.github/workflows/release.yml`: Actions > Release > Run workflow with a version (or
  pushing a tag such as `v0.2.0`) builds, tests and publishes that version as a release with Velopack (installer, full and delta packages).
  Installed copies pick it up automatically. It cross-builds from Linux with
  `EnableWindowsTargeting`, but the tray app itself only runs on Windows.
