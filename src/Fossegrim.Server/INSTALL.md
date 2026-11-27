# Installing Fossegrim on a server

`fossegrim-server` is the whole server in one file. On a server it runs as a service of the operating system: it
starts at boot, runs without a logged-in user and without admin rights, and comes back after a crash. The service
needs admin rights once, to be set up.

## What has to be there

- **ffmpeg**, from the package manager of the system (for example `sudo apt install ffmpeg`). The server finds it on
  the search path.
- **Deno** 2.3.0 or newer, which yt-dlp uses to run the JavaScript of YouTube. Without it YouTube works with fewer
  formats for now. See [Deno and the service](#deno-and-the-service).
- yt-dlp is not needed: the server downloads the official release itself and keeps it up to date.

## With install-service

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

## By hand, with the example unit

`fossegrim.service` next to this file is the systemd unit that install-service writes for the defaults.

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

## Pairing more devices

```text
sudo /opt/fossegrim/fossegrim-server pair --data-dir /var/lib/fossegrim
```

prints a link for a new Operator device, `pair --owner` one for an Owner. On Windows, run
`& "C:\Program Files\Fossegrim\fossegrim-server.exe" pair --data-dir C:\ProgramData\Fossegrim` as administrator.

## Deno and the service

The unit has `ProtectHome=true`, so the service sees nothing in home directories. A Deno in `~/.deno/bin`, where Deno's
install script puts it, is invisible to the service, even with its path set. Install Deno outside of home
directories: on the search path, for example in `/usr/local/bin`, or in a directory such as `/opt/deno`, and set that
path in the server settings of the app.

## When the service does not start

- Linux: `journalctl -u fossegrim.service`
- Windows: the Event Viewer, under Windows Logs > Application
