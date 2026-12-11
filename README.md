# Furuyoni Replay Journal

<img width="1350" height="805" alt="image" src="https://github.com/user-attachments/assets/034a77eb-1f39-4aa0-beb4-c1f2b90cbf9c" />


Furuyoni Replay Journal is a Windows desktop app for reviewing Furuyoni Digital matches and card statistics. It imports matches in which each player brought three candidate goddesses and fielded two.

## Getting started

1. Download the `FuruyoniTracker-windows-x64` artifact from a successful **Build Windows app** run in GitHub Actions. Extract `FuruyoniTracker.exe` from the ZIP and run it on 64-bit Windows. The executable includes the .NET desktop runtime and can be copied on its own to another PC.
2. The left panel lists the goddess combinations found in your Steam replays. If Steam is installed on another drive, click **Change folder** and select the game's `replay` folder.
3. Select one of your combinations on the left, then choose a match under **My Games** in the middle panel. The app shows that match's card statistics and both players' decks.

The default Steam replay folder is

```text
C:\Program Files (x86)\Steam\steamapps\common\Furuyoni Digital\replay
```

While the app is open, it checks this folder for MessagePack replay files (`.reply`) every five seconds. To add files from another folder, select them with **Import replays** or drag them onto the window. Files with identical contents count as one match, even if their names or locations differ.

## Reading your match history

**Game statistics** shows each card's life damage, aura damage, play count, and the number of times it was covered to pay for a basic action. Each tab lists cards with a positive value in descending order. Your cards appear on the left and your opponent's on the right. The number at the right of each row is the card's value for the selected statistic.

- To share a single deck, click **📤 Export** beside the goddess names in its header. To share both decks side by side, click **Export** beside the match summary in **My Games**. Each deck header shows the two active goddesses followed by the dimmed, banned goddess. Choose whether to copy the image to the clipboard or save it as a JPEG.
- **My Games** lists matches played with the selected trio, most recent first. The line below the opponent's candidates summarizes the game from your perspective, for example `Went first · Cycle 2, turn 12 · L`. The right edge shows how many days ago you played. Your deck starts on cycle 1 and advances one cycle each time you finish a reshuffle. Select a row to open that match's statistics and decks.
- **ALL** includes every eligible match. Select up to three goddesses to find matches where all of them were among your candidates, including any who sat out. Each goddess filter includes her base and alternate forms. Selecting a fourth goddess clears the earliest selection.
- Each candidate trio appears once in the left panel. A record of `3-1` means three wins and one loss. The teal part of the ring represents your win rate. Draws and interrupted matches are excluded from the calculation. A trio with no wins or losses has a neutral ring.

## Viewing match decks

The circle before a card name shows its main type: red for Attack, blue for Action, and green for Enchantment. A card with the Reaction (purple) or Full Power (yellow) subtype has a circle split along the line from one o'clock to seven o'clock, with the main color above and the subtype color below. The counts beside **Normal cards** and **Special cards** show how many cards have each color combination. A dual-type card counts once. A hollow circle marks an unknown type.

The left panel orders your trios by the last time you played each one and shows all three candidates at full brightness. The middle panel dims the opponent's benched goddess for each match. The right panel shows the two active goddesses and the deck for each player. Selecting another match updates both decks. Hover over a card row to see its name and a larger image. If the image is unavailable, the app displays the card name and identifier.

**Confirmed** and **Partially confirmed** describe how much of a deck the app could identify from the starting card zones. In an AI match where the opponent's starting cards are unavailable, the app shows identifiable cards from the AI configuration and labels them **AI setup list · deck unconfirmed**.

## Card analysis API

Within the app, call `ReplayAnalyzer.Shared.Analyze(game)` to get the analysis for a match. Results are cached by match hash. The first call reads the replay file, so run it on a background thread when calling from the UI. Each entry in `Events` records the replay index range and player perspectives for a card play, a card covered to pay for a basic action, or damage. Observations that cannot be attributed to an identified card, such as hidden cards, are available in `Unidentified`.

```csharp
var match = await Task.Run(() => ReplayAnalyzer.Shared.Analyze(game));
var mostUsed = match.Totals.Rank(CardSide.Mine, CardMetric.Uses).FirstOrDefault();
var mostCovered = match.Totals.Rank(CardSide.Mine, CardMetric.Covers).FirstOrDefault();
var received = match.Totals.Rank(CardSide.Opponent, CardMetric.Damage);
var combined = CardStatistics.Aggregate(selectedMatchResults);
var auraLeaders = combined.Rank(CardSide.Mine, CardMetric.Aura);
```

Damage measures the net loss of cherry blossom crystals from the opponent's aura and life while a card resolves. A reaction splits the resolution into intervals. Within each interval, recovery offsets losses from the same resource. Use `Aura`, `Life`, or `Damage` to rank cards by aura damage, life damage, or their combined total. Use `Mine` for damage your cards dealt to the opponent and `Opponent` for damage their cards dealt to you. Rankings include identified cards with a positive value for the selected metric. Ties are sorted by card ID. When aggregating multiple matches, each match hash counts once.

## Options and artwork

- Open **Options** on the right of the title bar to select the system language, Korean, Japanese, or English. On first launch, the app uses the Windows display language and falls back to English for unsupported languages. It remembers an explicit language choice on subsequent launches.
- Zoom ranges from 75% to 200%. Use `Ctrl` + `+` or `Ctrl` + `-` to move one step, and `Ctrl` + `0` to return to 100%. In windowed mode, the window resizes with its contents within the monitor's work area. When maximized, only the contents change size.
- On first launch, the app downloads the official Commons ZIP in the background. You can browse your matches during the download. Thumbnails appear in the open deck when the images are ready. Images are cached in `%LOCALAPPDATA%\FuruyoniTracker\commons-cards` for future launches. Download progress appears at the right of the menu bar and in **Options**.
- The app updates an existing image cache once after an upgrade. When the season in a replay differs from the printed card's season, it uses verified filename mappings. If another printing of the same card is shown, the list and preview indicate **Other edition artwork**. Printed effects can vary between editions.
- If a download is interrupted, use the automatic download and retry option in **Options**. To use official artwork you downloaded yourself, go to **Commons image folder → Choose folder**. A manually selected folder takes priority.
- Language, zoom, and image folder settings are stored in `%LOCALAPPDATA%\FuruyoniTracker\settings.json`.

This is an unofficial fan tool for [桜降る代に決闘を](https://furuyoni.sekiseiro.com/). Card names are taken from Furuyoni Digital. Artwork credit: **ふるよに再演コモンズ/BakaFire,TOKIAME**. The app loads artwork from its local cache or a folder you choose. [Commons terms of use and downloads](https://furuyoni.sekiseiro.com/re/add-contents/commons/) · [Fan work guidelines](https://furuyoni.sekiseiro.com/re/add-contents/guidelines/)

## Replay storage and read errors

The app stores the selected replay folder path in `%LOCALAPPDATA%\FuruyoniTracker\folder.txt`. Manually imported replays are copied into the adjacent `imports` subfolder, so they remain in your history after a restart or a change of watched folder.

If the game is still writing a replay, the app retries on the next scan. A file that cannot be read does not prevent other matches from appearing in your statistics.

## Building from source

GitHub Actions builds the Windows app on pushes and pull requests. You can also start **Build Windows app** manually from the **Actions** tab. CI checks that the published build contains only the standalone executable before uploading it. CI also compiles the regression checker. Running its replay checks requires the sample described below.

Install the .NET 10 SDK on Windows and run these commands in PowerShell from the project root.

```powershell
dotnet publish .\Tracker\Tracker.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o .\artifacts\windows-x64
.\artifacts\windows-x64\FuruyoniTracker.exe
```

### Regression checks

The [regression checks](Checks/Program.cs) use the original 64-match development sample. Expected results include 34 wins and 30 losses overall, and 11 wins and 5 losses for Yurina and Oboro. If you have this sample, set the first path below to its folder. Use a new folder for the second path, where the checks will store temporary replays and settings.

```powershell
$sampleDir = 'D:\FuruyoniSamples\64-games'
$checkDir = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
dotnet run --project .\Checks\Tracker.Checks.csproj -c Release -- "$sampleDir" "$checkDir"
```
