# Churrion

[![Support Churrion on Patreon](https://img.shields.io/badge/Support%20Churrion-Patreon-F96854?style=for-the-badge&logo=patreon&logoColor=white)](https://www.patreon.com/cw/CaptainFuncio) [![Follow on X](https://img.shields.io/badge/Follow-@CaptainFuncio-000000?style=for-the-badge&logo=x&logoColor=white)](https://x.com/CaptainFuncio)
[![Latest release](https://img.shields.io/github/v/release/CaptainFuncio/churrion?style=for-the-badge&color=F28C28)](https://github.com/CaptainFuncio/churrion/releases/latest)

A console-style game launcher for Windows handhelds. Churrion replaces the desktop with a controller-first interface that brings every store, every game and the most common system controls into one place, so you never have to reach for the touchscreen or the Windows desktop.

Built and tested on the ROG Ally X. It works on any Windows 11 handheld or PC with an XInput controller: ROG Ally / Xbox Ally, Legion Go, MSI Claw, Steam Deck on Windows, Zotac Zone, AYANEO, GPD, OneXPlayer and others.

![Home](docs/screenshots/home.png)

## Screenshots

| Library | Game details |
|---|---|
| ![Library with a tab per store, including PC Game Pass](docs/screenshots/library.png) | ![Game details with playtime, achievements and screenshots](docs/screenshots/details.png) |
| **Control center** | **Menu** |
| ![Control center with quick toggles, refresh rate and volume](docs/screenshots/control.png) | ![Side menu](docs/screenshots/menu.png) |

## Highlights

- **One library for every store.** Steam, Epic Games, GOG, Xbox / Microsoft Store, EA app, Ubisoft Connect, Battle.net and any executable you add yourself.
- **Owned games, not just installed ones.** Steam, Epic, GOG and your Microsoft account games appear under *To install*, with a tab per store, and can be installed from inside the interface.
- **PC Game Pass section.** Browse the current PC Game Pass catalog next to your Xbox games and mark any title as yours.
- **Control center.** Wi‑Fi, Bluetooth, volume with a per-app mixer, brightness, refresh rate, performance overlay and power options, all reachable with Start.
- **Per-game profiles.** Refresh rate and Lossless Scaling presets are applied when a game starts and restored when it closes.
- **Performance overlay.** FPS, frame time, GPU, CPU, RAM, temperature and battery on top of any game, fully configurable.
- **Deep customization.** Themes, layouts, animations, title placement and saved profiles, with a live preview. See [Customization](#customization).
- **Feels like a console.** System sounds, controller rumble, stacked notifications you can navigate with the pad, an on-screen keyboard, a screen saver and an app switcher.
- **Xbox full screen experience.** Packaged as an MSIX with the `windows.gamingApp` extension, so Windows can use Churrion as its full screen home.

## Customization

Make Churrion look the way you want. Every change applies instantly, and the menu shows a live preview that highlights exactly which part of the screen you are changing.

![Customize menu with live preview](docs/screenshots/customize.png)

| Wide layout | Deck animation with the Sakura theme |
|---|---|
| ![Wide home layout with landscape cards](docs/screenshots/layout-wide.png) | ![Deck focus animation with the Sakura theme](docs/screenshots/deck-sakura.png) |

- **Style.** Themes, light and dark mode, accent color, corner style, text size and panel opacity.
- **Home layout.** Classic, Compact, Large or Wide cards, with adjustable size, spacing, row position and fine-grained row height.
- **Selected game animation.** Lift, bounce, frame only, spring, float, pulse, tilt, depth, curved carousel, 3D card, deck and wave.
- **Scrolling.** Smooth, fast, slow, elastic or instant.
- **Titles.** Show the name under the selected game, under every game or nowhere, and place the row title left, centered, right or hide it.
- **Game info.** Game logo or title, info card style, and left, centered or right placement.
- **Background.** Game artwork, blurred artwork or theme color, adjustable dimming, and transitions such as fade, slide, zoom, parallax and drift.
- **Top bar and guides.** Choose which status icons appear, the clock format, the battery percentage and whether the button guide is shown.
- **Profiles.** Save the whole look as a profile and switch between profiles at any time.

## Stores

| Store | Installed games | Owned games | Install from Churrion |
|---|---|---|---|
| Steam | Library folders and app manifests | Local license and app info cache (no account or API key needed) | Yes, silently through the Steam client |
| Epic Games | Launcher manifests | Launcher cache (old and new launcher) | Through the Epic launcher |
| GOG | GOG Galaxy | GOG Galaxy database | Through GOG Galaxy |
| Xbox / Microsoft Store | Installed game packages | Microsoft account play history (sign in with a code or QR) | Through the Xbox app |
| PC Game Pass | — | Public PC Game Pass catalog | Through the Xbox app |
| EA app, Ubisoft Connect, Battle.net | Installed games | — | — |
| Manual | Any executable you add | — | — |

Missing store launchers can be installed from **Menu › Stores** (uses `winget`).

> Microsoft only exposes the games you have played, not a full purchase history, and it does not say whether a game was bought or played through Game Pass. Games currently in PC Game Pass are listed in their own section; use **It's mine** in a game's options to correct any title.

## Controls

| Controller | Keyboard | Action |
|---|---|---|
| D-pad / left stick | Arrow keys | Move |
| A | Enter | Select / Play |
| B | Esc | Back, or close the latest notification |
| X | O | Game options |
| Y | F | Search |
| LB / RB | Page Up / Page Down | Switch section or store |
| LT / RT | Home / End | Switch library filter |
| View (⧉) | Tab, M | Menu |
| Menu (≡) | Q | Control center |

From the top bar, press down to reach your notifications: A runs a notification's action, X closes it and Y closes them all. Every notification also has a close button for touch.

## Requirements

- Windows 11 24H2 or later
- Optional: [RivaTuner Statistics Server](https://www.guru3d.com/download/rtss-rivatuner-statistics-server-download/) for FPS and frame time in the performance overlay
- Optional: [Lossless Scaling](https://store.steampowered.com/app/993090/Lossless_Scaling/) for per-game scaling and frame generation

## Installation

Download the latest `ChurrionSetup.exe` from the [releases](https://github.com/CaptainFuncio/churrion/releases) and run it on the device. The installer can set Churrion as the home app of the Windows full screen experience; you can also choose it later in **Settings › Gaming › Full screen experience**. New versions are offered inside Churrion and install themselves, and Churrion is uninstalled from **Settings › Apps**.

## Issues and suggestions

Found a bug or have an idea? [Open an issue](https://github.com/CaptainFuncio/churrion/issues/new/choose). You can also do it from the device: **Menu › Help** shows a QR code that takes you there on your phone.

When reporting a bug, include your device, your Windows version, the Churrion version (**Menu › Settings › Updates**) and the steps to reproduce it. Logs in `%APPDATA%\HandheldLauncher` help a lot.

Pull requests are not accepted (see [License](#license)), but every report and suggestion is read.

## SteamGridDB artwork

Covers, heroes and logos come from [SteamGridDB](https://www.steamgriddb.com/). Add your free API key in **Menu › Settings**.

## Project structure

```
src/Churrion/            The app (WPF, .NET 8)
  App.xaml, MainWindow.xaml
  Features/              MainWindow split by feature: library, grid, menu, popups, details, Xbox, notifications…
  Controls/              Custom controls: game row, glass panels, overlays, empty states…
  Models/                Game, store, profile and menu models
  Services/              Store scanners, system services, theming, localization and settings
  Assets/                Fonts and images bundled with the app
src/Churrion.Setup/      ChurrionSetup, the installer that wraps the MSIX package
packaging/msix/          Package manifest, capability file and package assets
branding/                Logo and icon sources
docs/screenshots/        Screenshots used in this README
Churrion.sln             Solution with both projects
```

## Data and privacy

Settings and caches live in `%APPDATA%\HandheldLauncher`. API keys and the Microsoft account session are encrypted with your Windows user (DPAPI) and never leave the device except to talk to the service they belong to. There is no telemetry; diagnostics are written to local log files only.

## Languages

English and Spanish. Strings live in `Services/Loc.cs`.

## Support development

Churrion is free and will stay free. It's built by one person in their spare time, so if it makes your handheld feel more like a console, consider buying me a virtual plate of churros on **[Patreon](https://www.patreon.com/cw/CaptainFuncio)**. Every supporter directly decides how much time goes into new features, more handhelds and bug fixes. Thank you! 🧡

## Official channels

The only official places for Churrion are:

- **GitHub**: [github.com/CaptainFuncio/churrion](https://github.com/CaptainFuncio/churrion), for downloads, source code and issues
- **Patreon**: [patreon.com/cw/CaptainFuncio](https://www.patreon.com/cw/CaptainFuncio)
- **X (Twitter)**: [@CaptainFuncio](https://x.com/CaptainFuncio)

Any other account, website or download claiming to be Churrion is not official. Only download Churrion from the GitHub releases page.

## Why "Churrion"?

The name comes from **churros**, the fried dough snack that Spain has for breakfast, usually dipped in thick hot chocolate. Churrion is a playful, Spanish-sounding take on the word: a launcher that serves up your games the way a churrería serves churros, hot and ready the moment you sit down.

The icon is a **churro wheel** (*rueda de churros*): in Spanish churrerías the dough is piped straight into the hot oil as one long spiral, fried in a single piece and then cut into portions. One spiral, many churros, just like one launcher holding all your games.

## Disclaimer

Churrion is an independent project and is not affiliated with, endorsed by or sponsored by Valve, Epic Games, GOG, Microsoft, Electronic Arts, Ubisoft, Blizzard, ASUS or any other company mentioned. All trademarks and game artwork shown in the screenshots belong to their respective owners.

## License

Churrion is **source-available, not open source**. You may read the code and use official releases for personal use, but you may not modify it, redistribute it or use any part of it as the basis for other work. See [LICENSE](LICENSE) for the full terms.
