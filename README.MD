![HercWorks Engine logo](Branding/HercWorks%20Engine%20Logo%20Solid%20600.png)

# HercWorks Engine

HercWorks Engine is a modified build of the unofficial [HERCULAN](https://github.com/kevinfoley/Herculan) engine and modding toolkit for _[Metaltech: Earthsiege](https://en.wikipedia.org/wiki/Metaltech:_Earthsiege)_ (ES1) and _[Earthsiege 2](https://en.wikipedia.org/wiki/Earthsiege_2)_ (ES2), the classic mech simulator games developed by Dynamix and published by Sierra in 1994 and 1996. The source code for these games has never been released, so everything here was constructed through reverse engineering. This repository is not the official HERCULAN project.

This fork supports **Earthsiege 2 LAN multiplayer** and **enhanced graphics**: higher-resolution terrain and structure textures, remeshed HERC models, and replacement texture packs. The graphics pack ships with the engine.

The project has two major components:

- **HercWorks Engine**, for playing the games on modern computers.
- **HercWorks CSharp**, a modding toolkit for viewing, and in some cases editing, the games' data files.

## HercWorks Engine

HercWorks Engine is a cross-platform reimplementation of the engine used in _Earthsiege_ and _Earthsiege 2_. It can be used with the original game files to play on current operating systems with modern joysticks and controllers.

### Features

- Play _Earthsiege_ (base game only) and _Earthsiege 2_, at any resolution, with support for widescreen/ultra-widescreen (menus render at 4:3).
- Supports modern joysticks and gamepads, with customizable bindings (the original keyboard bindings are not currently customizable).
- Hardware-accelerated rendering that almost perfectly matches the original software renderers, with enhanced graphics for Earthsiege 2.
- Earthsiege 2 LAN multiplayer for up to four players.
- Runs on Windows and Linux, with potential macOS support in the future.
- Full support for the original file formats, including saved games.
- Compatible with real CDs and with disc images (`.iso`, `.bin`, `.cue`; no mounting required).
- Built-in installer for copying the game files from a CD or disc image to your drive.
- Video files play with custom decoders implemented in-engine - no more dependency on outdated and unsafe codecs.
- A Tweaks menu to optionally fix vanilla bugs and add minor QoL tweaks.
- Support for English, French, and German in the HercWorks UI. In-game support requires a compatible game version; see below.
- ES2-only features:
    - Support for playing music from the original CD or a compatible disc image, and caching it to your computer.
    - Custom WinHelp (.HLP) parser; view the original "On-line manual" interactively in your browser.
    - A Mission Editor (currently in beta).
    - LAN co-op for up to four players. Joiners fly the host's squadmates.
    - Enhanced terrain and structure textures and remeshed HERC models, with the replacement pack included in the build.

### Screenshots

<div align="center">
  <figure>
    <img src="Images/ES1%20Gameplay.png" alt="ES1 Gameplay" width="400">
    <p><em>ES1 Gameplay, piloting the Colossus.</em></p>
  </figure>
</div>

<div align="center">
  <figure>
    <img src="Images/Samson%20Cockpit.png" alt="ES2 Gameplay" width="400">
    <p><em>ES2 Gameplay, piloting the Samson.</em></p>
  </figure>
</div>

<div align="center">
  <figure>
    <img src="Images/Mission%20Editor.png" alt="Mission Editor" width="400">
    <p><em>The Mission Editor</em></p>
  </figure>
</div>

### Getting started

#### System requirements

- A 64-bit (x86-64) PC with a graphics driver that supports OpenGL 3.3.
- **Windows:** Windows 10 or later.
- **Linux:** a distribution with glibc 2.34 or newer. That covers Ubuntu 22.04, Debian 12, Fedora 35, RHEL 9 and Linux Mint 21 or later, as well as rolling distributions such as Arch and SteamOS 3 (Steam Deck). Older releases such as Ubuntu 20.04 and Debian 11 are not supported; the engine fails at startup with ``version `GLIBC_2.34' not found``. Distributions built on musl instead of glibc, such as Alpine, are not supported.

On Linux, the engine also requires the following components, included with most desktop environments:

- An OpenGL 3.3 driver: Mesa or an NVIDIA proprietary driver.
- An X11 or Wayland desktop session.
- ICU, a Unicode library (package `libicu` or `icu`, depending on the distribution).
- A sound system: PipeWire, PulseAudio or ALSA.

#### 1. Get the original game

To use HercWorks Engine, you will need a copy of the original game files. _Metaltech: Earthsiege_ and _Earthsiege 2_ are copyrighted works. I do not have a license to distribute the original game files and they are not included in this repository. Current copyright owner Hi-Rez Studios previously released the games as freeware downloads from their website. While the original website is no longer available, the download links still work as of December 2026:
- https://webcdn.hirezstudios.com/tribes-universe/iso/Earthsiege.iso
- https://webcdn.hirezstudios.com/tribes-universe/iso/Earthsiege2.iso

If you find that the above links are not working, there are mirrors and other websites which still have the files available. Always consult local law before downloading the game from third-party websites, and use caution when downloading files from "abandonware" websites, as they could be infected with malware. Alternatively, you can purchase an original retail CD-ROM (no longer manufactured, but still available from some online markets). I am not aware of any digital marketplace that sells either game.

HercWorks Engine supports the following versions of the original games:

- _Metaltech: Earthsiege_ version 1.0 (tested with the 1996 CD re-release; the original 1994 release should work as well). The expansion is _not_ currently supported.
- _Earthsiege 2_ version 1.0 (either the 1996 CD or the Hi-Rez ISO) and version 1.10 (the 1997 "Gold Games 2" release).

HercWorks Engine can use an existing install already on your computer, an original CD, or a compatible disc image (`.iso`, `.bin`, `.cue`).

**Abandonware releases which do not use the original file structure are not supported**.

#### 2. Download HercWorks Engine

Download the engine for your platform from the [Releases](https://github.com/perfectsine/Herculan/releases) page. You don't need to install .NET; the runtime is built into the executable.

- **Windows:** unzip `HercWorks-<version>-win-x64.zip` anywhere and run `HercWorks.exe`. The same page has `HercWorksCSharp-<version>-win-x64.zip` for the HercWorks CSharp tools, which are Windows-only.
- **Linux:** extract `HercWorks-<version>-linux-x64.tar.gz` anywhere (`tar xzf HercWorks-<version>-linux-x64.tar.gz`) and run `HercWorks/HercWorks`.

#### 3. First launch

After you select which game you want to play, HercWorks Engine will look for an existing install. If an existing install isn't found, it will give you the option of manually locating an existing install, or creating a new install from a CD or disc image.

An install from a disc leaves some files on the disc, such as the movies and _Earthsiege 2_'s music, so keep the CD or disc image where it is after installing.

### Playing

#### The menu bar

HercWorks Engine has a custom menu bar which is normally hidden. To open the menu bar, do any of the following:
- While in the shell (menus), move the cursor to the top-left of the window.
- Press Shift+Esc.
- On a gamepad, press the button formerly known as Select (modern gamepads may label this "Back", "View", "-", or a variety of other names).

From the menu bar, you can access Settings, Controller, Tweaks, Accessibility, Multiplayer, and more (some functions are disabled during gameplay).

#### LAN co-op

Earthsiege 2 LAN co-op is available from the menu bar's **Multiplayer** window, or with `--host` and `--join` on the command line. The host flies the player HERC. Each joiner flies one of the host's squadmates. A session holds the host plus up to three joiners.

1. Every player needs the same Earthsiege 2 install. The host refuses a joiner whose `DBSIM.EXE` size does not match.
2. The host opens Multiplayer, leaves the port at 7777 unless that port is taken, and clicks **Host**. The window then shows the host's LAN address.
3. Each joiner opens Multiplayer, enters that address, and clicks **Join**.
4. The host starts the mission from the shell as usual. Joiners wait in the lobby until that launch.

In a campaign, the host owns the career. Joiners share the hangar: repairs, weapons, builds, and crew. Only the host starts or loads a career, saves, and launches the mission. After a mission the host debriefs and joiners receive the updated career.

Allow UDP port 7777 through the host's firewall. Sessions are LAN-only, and every player needs this engine. The host ticks and sends a full snapshot 60 times a second.

```
HercWorks --host
HercWorks --host 7777
HercWorks --join 192.168.1.10
HercWorks --join 192.168.1.10:7777
```

#### Enhanced graphics and textures

These Earthsiege 2 tweaks are on by default. The simulation stays the same. Turn any of them off in the Tweaks menu.

- **Enhanced terrain** draws the ground from higher-resolution colour textures. The build ships replacement frames in `ENHANCED\terrain\<bank>\` beside the executable, one folder per theater bank, as numbered PNG frames. If the build has no pack, a folder of the same name under the Earthsiege 2 install is used. Without either, the original ground is enlarged.
- **Enhanced HERCs** draws a chassis from a remeshed glTF. The build ships each chassis in `ENHANCED\hercs\<NAME>\` as `<NAME>.gltf`, with its `.bin` and `.png` beside it. A missing remesh falls back to the original mesh. Hardpoints and damage cells stay as they are. Fitted weapons keep the original palette shading.
- **Enhanced structures** draws bases and structure vehicles from higher-resolution colour textures. The build ships replacement frames in `ENHANCED\structures\<bank>\` beside the executable, one folder per structure bank (`BASETEX`, `VEHTEX`, `RAZORTEX`), as numbered PNG frames. If the build has no pack, a folder of the same name under the Earthsiege 2 install is used. Without either, the original structure textures are enlarged. Lattice cutouts stay holes.
- **Terrain flora** scatters plants over open ground. Optional replacement cards go in `ENHANCED\flora\<bank>\` beside the executable, or under the install if the build has none.
- **Extended terrain distance** draws and fogs the ground half again as far as the TERRAIN DISTANCE setting. Enemy HERCs also see, engage, and take targets half again as far.

The engine reads `ENHANCED` beside the executable first, then the Earthsiege 2 install. It does not write either folder. Lunar maps have no replacement terrain frames yet, so Enhanced terrain enlarges the original Moon ground.

#### Languages

HercWorks Engine's own UI comes with support for English, French, and German. The text lives in the `.lang` files in the `Localization` folder; custom languages can be added to this folder after installation.

Version 1.10 of _Earthsiege 2_ supports French and German in-game (though some voiceover audio is always in English); by default, HercWorks Engine will synchronize your language selection when possible.

### What this fork supports

This fork keeps the original games playable and adds Earthsiege 2 LAN multiplayer plus enhanced graphics: remeshed HERC models, higher-resolution terrain and structure textures, and the replacement pack that ships with the engine. See [LAN co-op](#lan-co-op) and [Enhanced graphics and textures](#enhanced-graphics-and-textures).

## HercWorks CSharp

HercWorks CSharp is a toolset for reading and writing data files from _Earthsiege_ and _Earthsiege 2_. It is a C#/.NET rewrite and extension of [herc-works-mdk](https://github.com/Subject9x/herc-works-mdk), originally by Subject9x. HercWorks CSharp builds upon the original Java library, fixing bugs and expanding the scope of the reverse-engineering work. Unlike the original Java library, HercWorks CSharp currently does not support exporting data to JSON.

HercWorks CSharp is used as a library by HercWorks Engine for reading the original data files. Additionally, HercWorks CSharp is offered as a standalone application with a graphical user interface built with Windows Forms (and therefore only available on Windows devices for now).

### Screenshots

<div align="center">
  <figure>
    <img src="Images/VOL%20Browser.png" alt="VOL Browser" width="400">
    <p><em>HercWorks UI for browsing VOL archives</em></p>
  </figure>
</div>

<div align="center">
  <figure>
    <img src="Images/Campaign%20Resources%20Editor.png" alt="Campaign Resources Editor" width="400">
    <p><em>Campaign Resources Editor</em></p>
  </figure>
</div>

<div align="center">
  <figure>
    <img src="Images/DTS%20Viewer.png" alt="DTS Viewer" width="400">
    <p><em>DTS (3D model) Viewer</em></p>
  </figure>
</div>

<div align="center">
  <figure>
    <img src="Images/Herc%20Stats%20Editor.png" alt="Herc Stats Editor" width="400">
    <p><em>Herc Stats Editor</em></p>
  </figure>
</div>

<div align="center">
  <figure>
    <img src="Images/Texture%20Viewer.png" alt="Texture Viewer" width="400">
    <p><em>Texture Viewer</em></p>
  </figure>
</div>

## Documentation

This repository includes extensive documentation on both games, most of it technical: file formats, how the original programs behave, and how HERCULAN is built. _Earthsiege_ is covered in [`docs/es1`](Herculan/docs/es1) and _Earthsiege 2_ is covered in [`docs/retail`](Herculan/docs/retail).

Some less technical docs that may interest players and fans of the series:

### Earthsiege 2

- [Key bindings](Herculan/docs/retail/key-bindings.md): every key in the original game, most of which HERCULAN implements as well.
- [Campaign continuity](Herculan/docs/retail/campaign-continuity.md): how a campaign mission's result carries forward to later missions.
- [Cut content](Herculan/docs/retail/cut-content.md): unfinished features left in the game's code and data.
- [Launch options](Herculan/docs/retail/launch-options.md): the original game's command-line options, including the all-important `-eggplant` flag.
- [Retail builds](Herculan/docs/retail/retail-builds.md): the differences between v1.0 and v1.10 (more technical).
- [Known issues](Herculan/KNOWN_ISSUES_ES2.md): bugs and other mistakes in the original game (of which there are _many_), and where HERCULAN differs.

### Metaltech: Earthsiege

- [Cut content](Herculan/docs/es1/cut-content.md): unfinished features left in the game's code and data.
- [Known issues](Herculan/KNOWN_ISSUES_ES1.md): bugs in the original game, and where HERCULAN differs.

## Building from source

Building needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). From the `Herculan` folder:

```
dotnet build HerculanEngine.sln
dotnet build HercWorksMDK.sln
```

A normal build needs the .NET 8 runtime on any machine that runs it. To build a copy of the engine that runs with no .NET installed (the same build as a release), publish it with the `win-x64` or `linux-x64` profile, from the command line or from Visual Studio's Publish page:

```
dotnet publish src/Herculan.Engine.Host -p:PublishProfile=win-x64
dotnet publish src/Herculan.Engine.Host -p:PublishProfile=linux-x64
```

The result lands in `Herculan/src/Herculan.Engine.Host/bin/publish/<profile>/`; copy that whole folder. Either profile can be published from Windows or Linux. Windows does not record Linux's execute permission, so a Linux build published on Windows needs `chmod +x HercWorks` before it runs, and has to be packaged on Linux (a zip made on Windows loses the permission again).

## Project structure

- **`Herculan/`** — Main project directory
  - **`HercWorksMDK.sln`** — Visual Studio solution for HercWorks CSharp (WinForms tool)
  - **`HerculanEngine.sln`** — Visual Studio solution for HercWorks Engine
  - **`src/`** — Source code for HercWorks CSharp and HercWorks Engine
  - **`docs/`** — Technical documentation on file formats, reverse-engineering findings, and architecture
- **`tools/`** — Utility scripts and plugins (e.g., Ghidra scripts for binary analysis)
- **`Images/`** — Screenshots of the HercWorks UI and engine
- **`Branding/`** — The HercWorks Engine logo and icon artwork (not MIT-licensed; see its README)

## Acknowledgements

Great thanks to Kevin Foley for the HERCULAN Engine, Subject9x (developer of the original herc-works-mdk repository), Crow, and any other contributors for the initial reverse-engineering work that helped make this possible.

The engine's OPL3 (AdLib/Sound Blaster) music emulation is a C# port of [Nuked-OPL3](https://github.com/nukeykt/Nuked-OPL3) by Nuke.YKT, used under the LGPL 2.1 or later. The engine also ships [OpenAL Soft](https://openal-soft.org), [GLFW](https://www.glfw.org), [Silk.NET](https://github.com/dotnet/Silk.NET), [Dear ImGui](https://github.com/ocornut/imgui) and the [Open Sans](https://github.com/googlefonts/opensans) font; see [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) for their licenses.

## AI disclosure

Development of HercWorks CSharp and the upstream HERCULAN Engine has been largely powered by Claude (with extensive prompting, testing, and feedback from a human). AI-generated documentation and code may contain mistakes. See the accompanying LICENSE file for copyright information.

Custom missions included with the engine were created entirely by human hand.

## License

See the accompanying LICENSE file. The HercWorks Engine logo and icon artwork are not covered by that license; see [Branding/README.md](Branding/README.md) for how they may be used.

HercWorks Engine is not affiliated with or endorsed by Hi-Rez Studios, Dynamix, Sierra, or the official HERCULAN project. _Metaltech_, _Earthsiege_ and related names are trademarks of their respective owners.
