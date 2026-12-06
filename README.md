# FieldKit

FieldKit by DrewDidIt is a small Windows tray app for Foxhole players. When you click
**Copy** on a stockpile in Foxhole, FieldKit keeps that stockpile's contents so you can find
items across your stockpiles, see them on the
[Navigator](https://drewdidit.com/games/foxhole-navigator/) map and on your phone.

Not affiliated with or endorsed by Siege Camp.

**Download:** [FieldKit-win-Setup.exe from the latest release](https://github.com/DrewVollenweider/FieldKit_Public/releases/latest).
Windows may warn about an unknown publisher until FieldKit is code-signed: choose More info,
then Run anyway. It installs for your Windows account only (no administrator rights) and
updates itself from this repository's releases.

## What this repository is

This is the code that decides **what FieldKit reads from your PC**, published so anyone can
check it. The rest of FieldKit (its window, the Navigator and phone links, the updater) is
developed privately.

| Code | What it does |
| --- | --- |
| [`ClipboardWatcher`](src/FieldKit.Readers.Windows/ClipboardWatcher.cs) | Asks Windows to say when the clipboard changes. Nothing is read until then, and then only text. |
| [`ClipboardReader`](src/FieldKit.Readers/ClipboardReader.cs) | The whole rule for that text: is it a Foxhole stockpile copy? If not, it's dropped: not stored, logged or sent anywhere. |
| [`StockpileCsv`](src/FieldKit.Readers/StockpileCsv.cs) | Reads a stockpile copy: hex, town, type, name, position in the hex, and the item counts. |
| [`FoxholeWindow`](src/FieldKit.Readers.Windows/FoxholeWindow.cs) | The only code that looks at the screen. Finds Foxhole's game window and, only while it is the window in front, copies the screen area it covers, like a screenshot, into memory. Nothing else on your screens is captured. |
| [`StockpileWindowFinder`](src/FieldKit.Readers/Screen/StockpileWindowFinder.cs) | Looks in that picture for an open stockpile window, by its shape: rows of grey count boxes on a black body, divider lines, a grey title bar. |
| Item and count reading (coming) | Will read the item icons and numbers in those boxes. |

The screen reader is in testing and isn't used by public releases yet. It will be published
here, finished, before any public release uses it.

[`tests/`](tests/FieldKit.Readers.Tests) shows the rules in action, for example that a
password or a web address on the clipboard is ignored. Every push runs them.

## What FieldKit never does

- Read game memory, send input to the game, draw over the game, or change game files.
- Look at anything on your screens other than the Foxhole window while it's in front.
- Keep anything from the clipboard except Foxhole stockpile copies.
- Send your stockpiles anywhere on the internet. They stay on your PC
  (`%LOCALAPPDATA%\DrewDidIt\FieldKit`, one list per war). drewdidit.com pages open on the
  same PC can read them from FieldKit, and, only if you turn it on, a phone you paired with
  a QR code can read them over your home Wi-Fi, encrypted.

## Each release

Releases are built from FieldKit's private repository, which includes this repository as-is
(a git submodule). Each release's notes name the commit of this repository it was built
with.

## Using FieldKit

1. Install it. It sits in the system tray (black icon, red dot): double-click for the window,
   right-click for the menu.
2. Open the [Navigator](https://drewdidit.com/games/foxhole-navigator/) in a browser on the
   same PC. It shows "FieldKit connected".
3. In game, open a stockpile on the map and click Copy. FieldKit plays a sound, shows a
   notice, and the stockpile shows up in the FieldKit window and on the Navigator map.

FieldKit checks for updates shortly after it starts and every 6 hours, then shows
**Restart to update**. Right-click the tray icon and choose **Check for updates** to check now.
