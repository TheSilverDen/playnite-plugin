<!-- trunk-ignore-all(markdownlint/MD033) -->
<!-- trunk-ignore(markdownlint/MD041) -->
<div align="center">

  <img src=".github/resources/isotipo.png" height="180px" width="auto" alt="romm-muos logo">
    <h3 style="font-size: 25px;">
    A beautiful, powerful, RomM plugin for Playnite.
  </h3>

<br>

[![license-badge-img]][license-badge]
[![release-badge-img]][release-badge]
[![discord-badge-img]][discord-badge]

<!-- [![wiki-badge-img]][wiki] -->

  </div>
</div>

# Overview

This plugin allows you to import your RomM library into Playnite. It queries the RomM API to create Playnite library entries for each of your games. Installing a game in Playnite will download it from RomM and store it on your system, allowing you to launch it in your emulator of choice.

> [!WARNING]
> The plugin requires a RomM instance set up with IGDB API credentials, otherwise it won't work. You can find more information on how to generate and set credentials in the [docs](https://docs.romm.app/latest/Getting-Started/Generate-API-Keys/).

# Installation

To install and configure the RomM Playnite plugin, check out the [Installation Guide][docs-installation-guide]

# Save sync

On RomM 5.5 and newer, save sync uses RomM Channels and snapshots, matching RomP's channel format. The in-game
save and RetroArch state slots are carried in the same snapshot; RomP's `slot-1` through `slot-5` map to
RomM's `0` through `4`. Older RomM servers use the device sync API. RetroArch remains automatic. For other emulators, the plugin uses
[argosy-sigil](https://github.com/rommapp/argosy-sigil) to identify a game's saves without replacing the RomM
sync protocol. Sigil knows layouts for many common emulators and systems, including Dolphin, PCSX2, DuckStation,
PPSSPP, RPCS3, Ryujinx, Citra/Azahar, and libretro cores.

To configure one, open **Add-ons → Extensions → RomM**, expand the matching platform mapping, then open **Save sync
(sigil)**. **Auto configure** recognizes common standalone emulators including DuckStation, PCSX2, Dolphin, PPSSPP,
Vita3K, RPCS3, Cemu, Ryujinx, Citra/Azahar, melonDS, DeSmuME, Project64, and mGBA. It selects a documented layout
and checks only known Windows data folders for an existing save root. If **Save root** is empty, the game's ROM
folder is used; this matches mGBA's adjacent `.sav` files and is the fallback for every configured layout. Review
the result; use **Browse** when the emulator keeps saves in a shared data folder. The platform slug defaults to the selected RomM platform;
layout options are optional `Key=Value` pairs separated with semicolons. Sigil's supported layouts and coverage are
listed in its [platform guide](https://github.com/rommapp/argosy-sigil/blob/v2.3.0/docs/platforms/README.md).

Sync conflicts are left unchanged. Before a download replaces a local save, the plugin keeps a backup; the last five
sigil save units are stored under Playnite's RomM extension data. RetroArch save states use the configured
`savestate_directory` (or the ROM folder when empty). Standalone emulator state paths are not guessed.

Each push to `main` builds and packages a Windows `.pext` in GitHub Actions. Download the `playnite-romm-plugin-windows`
artifact from the **Build Playnite plugin for download** workflow run.

# Code signing policy

> [!NOTE]
> Releases are not signed yet. This policy applies from the first signed release onwards.

Free code signing provided by [SignPath.io](https://signpath.io), certificate by [SignPath Foundation](https://signpath.org).

Only `RomM.dll` is signed. It is built from this repository by [GitHub Actions](./.github/workflows/build.yml), and every release needs manual approval before it is signed. Third-party libraries are included as published by their authors, and some of them are unsigned.

- Committers and reviewers: [Core developers](https://github.com/orgs/rommapp/teams/core-developers)
- Approvers: [Organization owners](https://github.com/orgs/rommapp/people?query=role%3Aowner)

**Privacy policy:** This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. The plugin communicates with the RomM server that you configure, including to sync saves when you enable that feature.

# Contributing

To contribute to RomM Playnite plugin, please check [Contribution Guide](./CONTRIBUTING.md)

For setting up a local development environment (building, deploying, and debugging the plugin), see the [Development Guide](./DEVELOPMENT.md).

# Community

Join us on Discord, where you can ask questions, submit ideas, get help, showcase your collection, and discuss RomM with other users.

[![discord-invite]][discord-invite-url]

# Technical Support

If you have any issues with the plugin, please [open an issue](https://github.com/rommapp/playnite-plugin/issues/new) in this repository. If the issue is with RomM itself, open an issue in the [RomM repository](https://github.com/rommapp/romm/issues/new/choose).

# Project Support

Consider supporting the development of this project on Open Collective.

[![oc-donate-img]][oc-donate]

# Acknowledgement

This plugin is **very heavily** inspired by the excellent [Playnite EmuLibrary](https://github.com/psychonic/Playnite-EmuLibrary) by [@psychonic](https://github.com/psychonic).

<!-- Badges -->

[license-badge-img]: https://img.shields.io/github/license/rommapp/playnite-plugin?style=for-the-badge&color=a32d2a&kill_cache=2
[license-badge]: LICENSE
[release-badge-img]: https://img.shields.io/github/v/release/rommapp/playnite-plugin?style=for-the-badge&kill_cache=2
[release-badge]: https://github.com/rommapp/playnite-plugin/releases
[discord-badge-img]: https://img.shields.io/badge/discord-7289da?style=for-the-badge
[discord-badge]: https://discord.gg/P5HtHnhUDH

<!-- Links -->

[docs-installation-guide]: https://docs.romm.app/latest/Integrations/Playnite-plugin/
[discord-invite]: https://invidget.switchblade.xyz/P5HtHnhUDH
[discord-invite-url]: https://discord.gg/P5HtHnhUDH
[oc-donate-img]: https://opencollective.com/romm/donate/button.png?color=blue
[oc-donate]: https://opencollective.com/romm
