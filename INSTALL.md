# Installing Fossegrim

Fossegrim has two parts: the **server**, which is the bot and connects to TeamSpeak, and the **app**, with which you
control it. The app comes with the server. On your own PC you download only the app; it runs the server in the
background. On a server without a screen you install only the server, and pair the app on your PC with it.

## The downloads

Every release has these files, for `<version>` and the system:

| File | What it is |
|---|---|
| `fossegrim-<version>-win-x64.zip` | The app for Windows, with the server |
| `fossegrim-<version>-osx-arm64.tar.gz` | The app for macOS on Apple silicon (M1 and newer), with the server |
| `fossegrim-<version>-osx-x64.tar.gz` | The app for macOS on Intel, with the server |
| `fossegrim-<version>-linux-x64.tar.gz` | The app for Linux on x64, with the server |
| `fossegrim-<version>-linux-arm64.tar.gz` | The app for Linux on ARM64, with the server |
| `fossegrim-server-<version>-<system>.tar.gz` (`.zip` for Windows) | The server alone, for the same systems; also for a Raspberry Pi with a 64-bit system (`linux-arm64`) |
| `SHA256SUMS.txt` | The SHA-256 checksums of all files above |

Each program has the .NET runtime in it; nothing else of .NET has to be installed.

### Checking a download

`SHA256SUMS.txt` lists the checksum of every file. In the folder with the downloads:

```text
sha256sum --check --ignore-missing SHA256SUMS.txt
```

On macOS, `shasum -a 256 --check --ignore-missing SHA256SUMS.txt`. On Windows, in PowerShell,
`Get-FileHash fossegrim-<version>-win-x64.zip` prints the checksum to compare with the line in `SHA256SUMS.txt`.

## What has to be there

On the machine the server runs on, which is your PC in desktop mode:

- **ffmpeg**. Windows: `winget install Gyan.FFmpeg`, macOS: `brew install ffmpeg`, Linux: from the package manager
  of the system, for example `sudo apt install ffmpeg`. The server finds it on the search path.
- **Deno** 2.3.0 or newer, which yt-dlp uses to run the JavaScript of YouTube. Windows: `winget install DenoLand.Deno`,
  macOS: `brew install deno`, Linux: from the package manager or [deno.com](https://deno.com). Without it YouTube
  works with fewer formats for now. For a service see [Deno and the service](#deno-and-the-service).
- yt-dlp is not needed: the server downloads the official release itself and keeps it up to date.

The setup wizard of the app shows what is missing.

## On your PC

1. Download the app for your system and unpack it.
2. Start it:
   - **Windows:** `fossegrim.exe` in the unpacked folder.
   - **macOS:** move `Fossegrim.app` to the folder Applications and open it there.
   - **Linux:** `./fossegrim` in the unpacked folder.
3. The first start shows a warning, because the builds are not signed; see
   [The warning on the first start](#the-warning-on-the-first-start).
4. The app starts the server in the background, pairs with it by itself and opens the setup wizard.

Keep the folder `server` next to the app (on macOS it is inside `Fossegrim.app`): the app runs the server from there.
The server keeps running when the app is closed; **Stop server** in the app ends it, and with
**Stop server when the app closes** closing the app ends it too. **Start bot when I log in** starts it with your login. The server on your PC is reachable from this PC only, so the firewall needs no change.

To control a bot on another machine instead, choose **Pair with a bot on another machine** and paste the pairing link
that the server there printed.

To update, replace the folder (on macOS `Fossegrim.app`) with the new one. The data of the server and of the app is
kept elsewhere and stays.

## The warning on the first start

The builds of Fossegrim are not code-signed, so Windows and macOS do not know who made them and warn before the
first start.

**Windows** shows "Windows protected your PC". Choose **More info**, then **Run anyway**. Windows asks once.

**macOS** says that Apple could not verify that "Fossegrim" is free of malware. Choose **Done** (not **Move to
Trash**), then:

1. Open System Settings > Privacy & Security.
2. Under Security, Fossegrim is named as blocked. Choose **Open Anyway** and confirm with your password.

On macOS 14 and older it is enough to Control-click `Fossegrim.app`, choose **Open** and confirm. If macOS says
instead that Fossegrim "is damaged and can't be opened", it is the same check of a download without a signature;
remove the mark of the download in the Terminal, then open the app again:

```text
xattr -dr com.apple.quarantine /Applications/Fossegrim.app
```

The same applies to `fossegrim-server` on macOS when it is started from a download in the Finder; in the Terminal,
`xattr -d com.apple.quarantine fossegrim-server`.

**Linux** has no such warning. If the program does not start after unpacking with another tool than `tar`, make it
executable: `chmod +x fossegrim server/fossegrim-server`.

## On a server

`fossegrim-server` is the whole server in one file. On a server it runs as a service of the operating system: it
starts at boot, runs without a logged-in user and without admin rights, and comes back after a crash. The service
needs admin rights once, to be set up. install-service supports Linux with systemd and Windows.

Download the server for the system of the server and unpack it, for example:

```text
tar -xzf fossegrim-server-<version>-linux-x64.tar.gz
cd fossegrim-server-<version>-linux-x64
```

On start, the server unpacks a few native libraries from its file: on Linux and macOS into the folder `.net` in the
home directory of its user, which must be writable, or into the folder that `DOTNET_BUNDLE_EXTRACT_BASE_DIR` names. The
systemd service sets it to `/var/cache/fossegrim`, which systemd creates for the service user.

### With install-service

On Linux with systemd:

```text
sudo ./fossegrim-server install-service --listen 0.0.0.0:5443 --public-address bot.example.net
```

On Windows, in a terminal that runs as administrator:

```text
.\fossegrim-server.exe install-service --listen 0.0.0.0:5443 --public-address bot.example.net
```

install-service

- copies the program to `/opt/fossegrim/fossegrim-server` (Windows: `C:\Program Files\Fossegrim\fossegrim-server.exe`),
- creates the user `fossegrim` without admin rights (Windows: the virtual account `NT SERVICE\Fossegrim`),
- keeps the data in `/var/lib/fossegrim` (Windows: `C:\ProgramData\Fossegrim`), or in `--data-dir <path>`,
- installs and starts the service with autostart, and prints the pairing link for the app.

In the app on your PC, choose **Pair with a bot on another machine** and paste the link.

Running it again updates the program and keeps all data, devices and bots. It then prints a link for a new Operator
device, since the Owner is paired already.

### Listen address and public address

- `--listen <address:port>` is where the server listens. The default, `127.0.0.1:5443`, is reachable from the same
  machine only. Any other address, such as `0.0.0.0:5443` for all addresses of the machine, makes the server
  reachable from the network. It then speaks HTTPS with a certificate of its own; the pairing link carries its
  fingerprint, so the app knows it.
- `--public-address <host>` is the domain or IP address in the pairing links. It is needed when other machines reach the
  server under another name than the machine's own, for example behind a router or with a domain.

### The firewall

Other machines reach Fossegrim on the TCP port of `--listen`, 5443 in the examples. The firewall has to allow it:

```text
sudo ufw allow 5443/tcp
sudo firewall-cmd --permanent --add-port=5443/tcp && sudo firewall-cmd --reload
```

On Windows, in a terminal that runs as administrator:

```text
New-NetFirewallRule -DisplayName "Fossegrim" -Direction Inbound -Protocol TCP -LocalPort 5443 -Action Allow
```

A router in front of the server has to forward the port as well.

### By hand, with the example unit

`fossegrim.service`, next to this guide in the server download, is the systemd unit that install-service writes for
the defaults.

1. Copy `fossegrim-server` to `/opt/fossegrim/`, and change `--listen` and `--public-address` in `fossegrim.service`.
2. Create a user without admin rights:

   ```text
   sudo useradd --system --user-group --no-create-home --home-dir /var/lib/fossegrim --shell /usr/sbin/nologin fossegrim
   ```

3. Copy `fossegrim.service` to `/etc/systemd/system/`, then:

   ```text
   sudo systemctl daemon-reload
   sudo systemctl enable --now fossegrim.service
   ```

4. Allow the port in the firewall, as above.
5. Print a pairing link for the app:

   ```text
   sudo /opt/fossegrim/fossegrim-server pair --owner --data-dir /var/lib/fossegrim
   ```

A port below 1024 needs `AmbientCapabilities=CAP_NET_BIND_SERVICE` and `CapabilityBoundingSet=CAP_NET_BIND_SERVICE`
in the unit; install-service adds them by itself.

### Pairing more devices

```text
sudo /opt/fossegrim/fossegrim-server pair --data-dir /var/lib/fossegrim
```

prints a link for a new Operator device, `pair --owner` one for an Owner. On Windows, run
`& "C:\Program Files\Fossegrim\fossegrim-server.exe" pair --data-dir C:\ProgramData\Fossegrim` as administrator.

### Deno and the service

The unit has `ProtectHome=true`, so the service sees nothing in home directories. A Deno in `~/.deno/bin`, where Deno's
install script puts it, is invisible to the service, even with its path set. Install Deno outside of home
directories: on the search path, for example in `/usr/local/bin`, or in a directory such as `/opt/deno`, and set that
path in the server settings of the app.

### When the service does not start

- Linux: `journalctl -u fossegrim.service`
- Windows: the Event Viewer, under Windows Logs > Application
