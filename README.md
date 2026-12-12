# furuscope

furuscope analyzes Furuyoni Digital replays on Windows and macOS. Review your record with each goddess trio, compare both players’ decks, and see which cards dealt the most damage. The app includes matches where each player brought three candidate goddesses and fielded two. [furuscope.com](https://furuscope.com)

<img width="1350" height="805" alt="furuscope showing match history, card statistics, and decks" src="https://github.com/user-attachments/assets/034a77eb-1f39-4aa0-beb4-c1f2b90cbf9c" />

## Getting started

1. Download the artifact from a successful **Build Tauri desktop** run in GitHub Actions. On Windows x64, extract the artifact ZIP and run `furuscope.exe` directly. On Apple Silicon Macs, open the DMG. Windows uses the shared WebView2 runtime. macOS uses the system WebKit runtime.
2. The left panel lists the goddess combinations found in your Steam replays. If Steam is installed on another drive, click **Change folder** and select the game's `replay` folder.
3. Select one of your combinations on the left, then choose a match under **Opponent Goddesses** in the middle panel. The app shows that match's card statistics and both players' decks.

The default Windows Steam replay folder is

```text
C:\Program Files (x86)\Steam\steamapps\common\Furuyoni Digital\replay
```

On macOS you can select an existing replay folder or import files copied from another machine. While the app is open, it checks this folder for MessagePack replay files (`.reply`) every five seconds. To add files from another folder, select them with **Import replays** or drag them onto the window. Files with identical contents count as one match, even if their names or locations differ.

## Reading your match history

**Game statistics** shows each card's life damage, aura damage, play count, and the number of times it was covered to pay for a basic action. Each tab lists cards with a positive value in descending order. Your cards appear on the left and your opponent's on the right. The number at the right of each row is the card's value for the selected statistic.

- To share a single deck, click **📤 Export** beside the goddess names in its header. To share both decks side by side, click **Export** beside the match summary in **Opponent Goddesses**. Each deck header shows the two active goddesses followed by the dimmed, banned goddess. Choose whether to copy the image to the clipboard or save it as a JPEG.
- **Opponent Goddesses** lists matches played with the selected trio, most recent first. The line below the opponent's candidates summarizes the game from your perspective, for example `Went first · Cycle 2, turn 12 · L`. The right edge shows how many days ago you played. Your deck starts on cycle 1 and advances one cycle each time you finish a reshuffle. Select a row to open that match's statistics and decks.
- **ALL** includes every eligible match. Select up to three goddesses to find matches where all of them were among your candidates, including any who sat out. Each goddess filter includes her base and alternate forms. Selecting a fourth goddess clears the earliest selection.
- Each candidate trio appears once in the left panel. A record of `3-1` means three wins and one loss. The teal part of the ring represents your win rate. Draws and interrupted matches are excluded from the calculation. A trio with no wins or losses has a neutral ring.

## Viewing match decks

The circle before a card name shows its main type: red for Attack, blue for Action, and green for Enchantment. A card with the Reaction (purple) or Full Power (yellow) subtype has a circle split along the line from one o'clock to seven o'clock, with the main color above and the subtype color below. The counts beside **Normal cards** and **Special cards** show how many cards have each color combination. A dual-type card counts once. A hollow circle marks an unknown type.

The left panel orders your trios by the last time you played each one and shows all three candidates at full brightness. The middle panel dims the opponent's benched goddess for each match. The right panel shows the two active goddesses and the deck for each player. Selecting another match updates both decks. Hover over a card row to see its name and a larger image. If the image is unavailable, the app displays the card name and identifier.

**Confirmed** and **Partially confirmed** describe how much of a deck the app could identify from the starting card zones. In an AI match where the opponent's starting cards are unavailable, the app shows identifiable cards from the AI configuration and labels them **AI setup list · deck unconfirmed**.

## Card analysis API

The app analyzes MessagePack replays in a Web Worker. Node.js tools can call the same decoder through `core/replay.ts`. Each entry in `Cards` contains the side (0 for you, 1 for your opponent), card ID, aura damage, life damage, plays and basic-action covers. Damage is the net loss of crystals from the target during each resolution interval. Responses suspend the original card and recovery offsets losses from the same resource within the interval. The lower-level `statistics` function also returns the underlying events, including unidentified cards.

```ts
import { readFile } from 'node:fs/promises';
import { analyze } from './core/replay.ts';

const game = analyze(await readFile('match.reply'));
const myLifeDamage = game.Cards.filter(([side, , , life]) => side === 0 && life > 0)
  .sort((a, b) => b[3] - a[3]);
```

## Options and artwork

- Open **Options** on the right of the title bar to select the system language, Korean, Japanese, or English. On first launch, the app uses the system display language and falls back to English for unsupported languages. It remembers an explicit language choice on subsequent launches.
- Zoom ranges from 75% to 200%. Use `Ctrl` + `+` or `Ctrl` + `-` to move one step, and `Ctrl` + `0` to return to 100%. In windowed mode, the window resizes with its contents within the monitor's work area. When maximized, only the contents change size.
- On first launch, the app downloads the official Commons ZIP in the background. You can browse your matches during the download. Thumbnails appear in the open deck when the images are ready. Images are cached in the app data directory’s `commons-cards` subfolder for future launches. Download progress appears at the right of the menu bar and in **Options**.
- The app updates an existing image cache once after an upgrade. When the season in a replay differs from the printed card's season, it uses verified filename mappings. If another printing of the same card is shown, the list and preview indicate **Other edition artwork**. Printed effects can vary between editions.
- If a download is interrupted, use the automatic download and retry option in **Options**. To use official artwork you downloaded yourself, go to **Commons image folder → Choose folder**. A manually selected folder takes priority.
- Language, zoom, and image folder settings are stored in `settings.json` in the app data directory.

This is an unofficial fan tool for [桜降る代に決闘を](https://furuyoni.sekiseiro.com/). Card names are taken from Furuyoni Digital. Artwork credit: **ふるよに再演コモンズ/BakaFire,TOKIAME**. The app loads artwork from its local cache or a folder you choose. [Commons terms of use and downloads](https://furuyoni.sekiseiro.com/re/add-contents/commons/) · [Fan work guidelines](https://furuyoni.sekiseiro.com/re/add-contents/guidelines/)

## Replay storage and read errors

The app data directory is `%LOCALAPPDATA%\furuscope` on Windows and `~/Library/Application Support/furuscope` on macOS. If the new directory does not exist, the app continues using an existing `FuruyoniTracker` directory on Windows or `Furuyoni Tracker` directory on macOS. The app stores the selected replay folder path in `folder.txt` and copies manually imported replays into the adjacent `imports` subfolder, so they remain in your history after a restart or a change of watched folder.

If the game is still writing a replay, the app retries on the next scan. A file that cannot be read does not prevent other matches from appearing in your statistics.

## Building from source

Install Node.js 24, stable Rust, and the [Tauri platform prerequisites](https://v2.tauri.app/start/prerequisites/). Install the CLI with `cargo install tauri-cli --version "^2" --locked`, then run the following from the project root:

```sh
npm ci
npm test
npm start
```

The frontend build generates `out/` from the UI and analysis worker. Tauri embeds those files when packaging.

Run `npm run package` on the target operating system. The standalone Windows executable is `src-tauri/target/release/furuscope.exe`. The macOS disk image is in `src-tauri/target/release/bundle/dmg/`. GitHub Actions packages Windows x64 and Apple Silicon builds. The macOS build is unsigned and has not been notarized.

## Portable Windows releases

Windows x64 checks for updates on launch and from Options. Downloads stay in memory until the user chooses to restart. Closing the app discards a pending download. Keep the executable in a writable folder. A temporary copy beside it verifies the signed release again, replaces the original after exit and waits up to 60 seconds for the journal UI to initialize. On launch failure it restores the previous executable. The profile stays in place. If automatic installation fails, download the [latest executable](https://furuscope.com/downloads/latest/furuscope.exe) manually.

### One-time configuration

1. On Windows, run `npm run package`. The first run creates a Git-ignored `update-key.pem` in the repository root and prints the public key. Later runs reuse the key. Back it up securely outside the checkout before distributing the first build. Keep the same key across machines and releases. If you already have a key, restore it before building. The output files are `src-tauri/target/release/furuscope.exe` and `src-tauri/target/release/version.json`. Upload both as described below. Never distribute the PEM file.
2. Configure the base64 public key as the GitHub Actions variable `FURUSCOPE_UPDATE_PUBLIC_KEY` and the full PEM as the secret `FURUSCOPE_UPDATE_PRIVATE_KEY` in the protected `windows-release` environment for tagged releases. Protect release tags. To sign default-branch builds in `build.yml` with the same key, configure the matching repository variable and secret as well, only in a repository with trusted workflow authors. Without the variable, or for PRs and other refs, the Windows artifact contains a test-only pair signed with a disposable key. Never publish those builds. The `furuscope-windows-x64` artifact contains both files. Distribute the first stable key-enabled exe manually.
3. Install the Windows SDK with MakeAppx for local builds. Configure the Store identity below. Disable stale caching for the website's `downloads/latest/*` paths.

### Publishing

Match the stable version in Cargo.toml, Cargo.lock, tauri.conf.json and the npm package files, then push a matching tag such as `v0.2.0`. The Windows release workflow tests, signs the update manifest and publishes the exe and version.json to GitHub Releases. Publish those same artifacts to the website manually in the following order.

1. Upload the exe to `/downloads/releases/0.2.0/furuscope.exe` using the actual version. Never overwrite a published version. Verify the public file's SHA-256 against version.json.
2. Update `/downloads/latest/furuscope.exe` with the same file or a redirect to it.
3. Publish `/downloads/latest/version.json` last. The app derives the versioned URL from the signed version. If publishing stops midway, complete the missing steps from the original artifacts.

To withdraw a release, restore the previous latest exe and signed manifest. Clients already upgraded require a higher version for a fix. Before broad rollout, test two signed builds in a writable folder, including deferral, restart, profile preservation and a failed launch.

## Microsoft Store (Windows x64)

In Partner Center, open the MSIX product and select **Product management → Product identity**. Copy these values exactly into local environment variables or GitHub Actions repository variables.

| Variable | Partner Center field |
| --- | --- |
| MSIX_IDENTITY_NAME | Package/Identity/Name |
| MSIX_PUBLISHER | Package/Identity/Publisher (include CN=) |
| MSIX_PUBLISHER_DISPLAY_NAME | Package/Properties/PublisherDisplayName |

Run `npm run package` on Windows. Both Windows workflows include `furuscope.msix` alongside the two portable files. The defaults are `furuscope`, publisher `CN=8A82F693-DF8B-4160-8A2D-B28769E75642` and display name `amane-yurina`. Each variable independently overrides its default. Verify all three against Partner Center before submission. To repackage an existing matching build after setting variables, run `.\scripts\package-msix.ps1`.

Submit only `src-tauri/target/release/furuscope.msix` to Partner Center. The package is unsigned locally. Microsoft Store handles signing and distribution. The full-trust desktop capability supports the existing Win32 app and local replay access. Increment the app version for subsequent submissions. The fourth package version component stays zero. With Windows package identity the app disables the portable updater and Microsoft Store manages updates. Verify the Store settings label and replay access on a Store flight before publishing.

### Regression checks

The Node test suite uses generated MessagePack fixtures. To also compare the parser against the captured WPF results for 66 development replays, run the following from the project root:

```sh
node test/parity.ts "/path/to/sample-replays"
```

Only expected results are included in the repository. See [PROGRESS.md](PROGRESS.md) for platform validation and migration status.
