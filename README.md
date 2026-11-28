# Fossegrim

> *In Norwegian folklore, the Fossegrim is a water spirit living beneath waterfalls who plays the fiddle so beautifully that trees dance – and who will play for anyone who asks.*

**Fossegrim is a music bot for TeamSpeak.** It joins your channel as its own client, plays YouTube (and other) links you send it in chat and handles them in a queue.

> [!WARNING]
> **Early development.** Fossegrim is currently being restructured from its TS3AudioBot base. Expect breaking changes until `v1.0.0`.

## Goals

- Modern .NET (10+) codebase, native on Linux, Windows and macOS
- Bot server that runs headless, plus a desktop app (Avalonia) as client
- Simple setup without editing config files by hand
- Secure by default

## Building

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download), `ffmpeg` and [`yt-dlp`](https://github.com/yt-dlp/yt-dlp).

```bash
git clone --recurse-submodules https://github.com/CherryB3rry/Fossegrim.git
cd Fossegrim
dotnet test Fossegrim.slnx
```

The downloads of a release are built on any system with:

```bash
dotnet run --project tools/Fossegrim.Release -c Release
```

It publishes the app with its server for linux-x64, linux-arm64, win-x64, osx-x64 and osx-arm64 and writes a server
package and an app package per platform, plus `SHA256SUMS.txt`, to `dist/`. Options go after `--`:
`--runtime <rid>` (repeatable) builds only some platforms, `--output <directory>` writes elsewhere. It uploads nothing.

The current Linux desktop launcher and local control panel live in [`legacy/musikbot`](legacy/musikbot) until the new app replaces them.

## Releases

Releases are built for Linux, Windows and macOS from version tags (`vX.Y.Z`) and published on the [Releases page](../../releases). Versions follow [Semantic Versioning](https://semver.org/).

[INSTALL.md](INSTALL.md), which every download contains, explains the installation on a PC and on a server.

## Contributing

Issues and pull requests are welcome. Fork the repository, create a branch and open a PR against `main`. All PRs need passing CI. See the [PR template](.github/pull_request_template.md).

Security issues: please see [SECURITY.md](SECURITY.md) – do not open public issues for them.

## Credits & License

Fossegrim is based on **[TS3AudioBot](https://github.com/Splamy/TS3AudioBot)** by Splamy and the TS3AudioBot contributors. Its full Git history is preserved in this repository. Many thanks to everyone who built it.

Fossegrim is licensed under the **[Open Software License 3.0](LICENSE)** (OSL-3.0), like the original project. See [NOTICE](NOTICE) and [LICENSE_COMPLETE](LICENSE_COMPLETE) for attribution and third-party licenses. The original README is kept in [docs/TS3AudioBot-README.md](docs/TS3AudioBot-README.md).

TeamSpeak is a registered trademark of TeamSpeak Systems GmbH. Fossegrim is not affiliated with or endorsed by TeamSpeak Systems.
