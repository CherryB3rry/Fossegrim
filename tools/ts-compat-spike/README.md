# TeamSpeak compatibility spike

Throwaway console program from ticket 01. Two TSLib full clients connect to one server,
meet in a temporary channel, send a chat message in both directions, and client A
streams three seconds of Opus music that client B must receive. Every step prints
`PASS`, `FAIL` or `INFO`. The exit code is `0` when nothing failed.

The project is not part of the solution, so building the solution does not check it.
Delete it once the integration tests of the TeamSpeak adapter exist.

## Start the test servers

Rootless Podman, official images, voice ports moved away from the default `9987`:

```sh
podman run -d --name fossegrim-ts3 -p 19987:9987/udp \
  -e TS3SERVER_LICENSE=accept docker.io/library/teamspeak:3.13.9
podman run -d --name fossegrim-ts6 -p 29987:9987/udp \
  -e TSSERVER_LICENSE_ACCEPTED=accept docker.io/teamspeaksystems/teamspeak6-server:6.0.0-beta14
```

The licence variables accept the TeamSpeak server licence for these local test servers.

## Run

```sh
dotnet run --project tools/ts-compat-spike -- 127.0.0.1:19987   # TeamSpeak 3
dotnet run --project tools/ts-compat-spike -- 127.0.0.1:29987   # TeamSpeak 6
```

Add `--verbose` for TSLib's trace log (every packet and command). To compare which
fields the two servers send, save one verbose log per server and run:

```sh
python3 tools/ts-compat-spike/diff-fields.py ts3.log ts6.log
```

## Clean up

```sh
podman rm -f fossegrim-ts3 fossegrim-ts6
```
