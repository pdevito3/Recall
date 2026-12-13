# Install Recall

Recall runs as one container with one volume. All data is in `/data` in the container. You need Docker with Docker Compose.

## Start Recall

1. Get the files:

   ```bash
   git clone https://github.com/pdevito3/Recall.git
   cd Recall
   ```

2. Start the container:

   ```bash
   docker compose up -d
   ```

   If Compose cannot pull the image, for example before the first release, it prints an error and builds the image from this checkout. Keep 5 GB of disk free for the build, and use Docker Engine 25 or later.

3. Open `http://<address of this machine>:8080`. With no login provider, the page says what to set and gives the callback URL.

To use another port, add `RECALL_PORT=8090` to `.env`. See [Connect a login provider](#connect-a-login-provider) for `.env`.

## Keep your data

`/data` holds the database `recall.db`, the stored files in `files/`, the speech model in `models/`, and the keys in `keys/`. A later release adds `logs/` to the same folder.

The stored files include the audio of each Recording. Recall does not encrypt the files or the database at rest. Use an encrypted disk if the machine can leave your control.

## Transcribe audio

The image carries ffmpeg and the speech worker. It does not carry the speech model. The first Recording downloads about 660 MB from Hugging Face into `/data/models`, and Recall checks each file against a pinned SHA-256.

The download is the only network call of local transcription. The audio and the text stay on your server. On a machine with no network, each Recording stays stored with the status `Received` and the problem `WaitingForModel`. Recall tries the download again while a Recording waits, every 15 minutes by default. `Transcription__ModelRetryMinutes` sets this time. Use 1 or more.

To install the model on a machine with no network, copy the files `tokens.txt`, `joiner.int8.onnx`, `decoder.int8.onnx`, and `encoder.int8.onnx` of the model into `/data/models/parakeet-tdt-0.6b-v2-int8`. Recall checks each file against its hash and does not download a file that passes.

One transcription needs up to 1.5 GB of memory, and Recall runs one at a time. It uses 2 CPU threads by default. Set `Transcription__Threads` to change this.

Give the container at least 1 GiB of memory, and add the 1.5 GB of a transcription to it. A Cleanup turns the Markdown of a model into a document, and the largest text that a Draft can hold uses up to about 600 MB while it does so. With a limit of 512 MiB, four such results at the same time stopped the server. With a limit of 1 GiB, each of them was stored.

A person can download the audio until 7 days after the text is saved. Audio that did not become text stays stored until the person deletes the Recording.

The licenses of ffmpeg, sherpa-onnx, ONNX Runtime, the Parakeet model, the SecLists list of common passwords, and the EFF long word list of the temporary passwords are in `/app/ThirdPartyNotices` in the image.

`compose.yaml` keeps `/data` in the Docker volume `recall_recall-data`. `docker compose down` keeps the volume. `docker compose down -v` deletes it, and all of your data with it.

**A run with no `/data` mount loses data.** If you start the image with `docker run` and no `-v` for `/data`, Docker makes an anonymous volume for that one container. A new container does not get that volume, so an upgrade starts with an empty journal. `docker run --rm` deletes the volume when the container stops.

`/data` must be on a local disk of the machine. The Server refuses to start on a network file system, on a folder that a hypervisor or Docker Desktop shares from the host, and on a FUSE file system other than `fuseblk`, because SQLite WAL is safe only on a local disk.

**On Unraid, the path must not be under `/mnt/user`.** It is a FUSE file system. Use a path such as `/mnt/cache/appdata/recall` or `/mnt/disk1/appdata/recall`.

On a Mac, keep the Docker volume. Docker Desktop shows a folder of the Mac as the shared folder type `fakeowner`, so the Server refuses to start on it.

### Use a folder in place of the Docker volume

The container runs as user `1654` and group `1654`, not as root. A new Docker volume gets the correct owner from the image. A folder of the machine keeps its own owner, so you must tell the container who owns the folder.

**A new folder is an empty journal, and the first person who signs in becomes its Owner.** To keep the data of the Docker volume, copy it before step 3. Use your own folder and IDs in this command:

```bash
docker compose stop
docker run --rm -v recall_recall-data:/data:ro -v /volume1/docker/recall:/new alpine sh -c 'cp -a /data/. /new/ && chown -R 1026:100 /new'
```

1. Make the folder. Give the IDs of the user and the group that own it. For example, for user `1026` and group `100`:

   ```bash
   sudo install -d -o 1026 -g 100 /volume1/docker/recall
   ```

2. Add these lines to `.env`:

   ```bash
   RECALL_DATA=/volume1/docker/recall
   PUID=1026
   PGID=100
   ```

3. Run `docker compose up -d`.

After you see your journal in the folder, remove the old volume with `docker volume rm recall_recall-data`. Then no command can use the old copy by mistake.

Do not set `PUID` or `PGID` with the Docker volume. The volume belongs to user `1654`, so another user cannot write to it. The Server then cannot start, and the log says `The data directory /data is not writable`.

A value in your shell beats the same name in `.env`. If your shell exports `PUID`, Compose uses that value. To use the value of `.env`, run `unset PUID PGID`, and run `docker compose up -d` again. If a shell profile exports these names, also remove them from the profile, because the next login sets them again.

## Connect a login provider

Recall has no passwords. A person signs in with your OpenID Connect provider, for example Keycloak.

1. At the provider, make a confidential client that uses the authorization code flow. In Keycloak, turn on **Client authentication** and **Standard flow**.
2. Add the callback URL as a redirect URI of the client. The URL is `http://<address of this machine>:8080/auth/oidc/callback`, and the login page of Recall shows it. Do not use a wildcard.
3. Make the file `.env`. If `.env` exists, this command keeps it, so copy the lines of the provider from `.env.example` into it.

   ```bash
   cp -n .env.example .env
   ```

   In `.env`, remove the `#` in front of each `Auth__Providers__0__` line, except the `AllowHttp` line. Fill in the empty values of `Issuer`, `ClientId`, and `ClientSecret`. With no line turned on, Recall starts with no provider. If a value stays empty, Recall refuses to start, and the log names the setting.

   `Auth__Providers__0__Issuer` is the issuer URL. In Keycloak, it is `https://<keycloak address>/realms/<realm>`. The browser and the container must both reach the provider at this URL. So do not use `localhost`, because in the container `localhost` is the container. For an issuer on `http`, remove the `#` in front of `Auth__Providers__0__AllowHttp=true`. Put a value that has a `$` or a `#` in single quotes.

4. Run `docker compose up -d`. Compose makes a new container with the new values.
5. **Prepare the first login.** The first person who signs in becomes the Owner, an Admin of the journal. If your provider has open registration, a stranger who registers and signs in first owns your journal. Before the first login, turn off open registration, or limit the client to your own account.
6. Open Recall, and sign in.

After the first login, Recall refuses each other person until you set `Auth__OpenSignup=true`. To recover a lost Owner, see [docs/authentication.md](authentication.md#recover-a-lost-owner). The other settings are in [Login providers](authentication.md#login-providers).

`compose.yaml` passes only the names in its `environment` list. To pass another setting, make the file `compose.override.yaml`. Do not edit `compose.yaml`, because a later `git pull` can then stop. For example, this file gives a private CA to the Server, and user `1654` must be able to read `ca.pem`:

```yaml
services:
  recall:
    environment:
      - Auth__Providers__0__CaCertificatePath=/certs/ca.pem
    volumes:
      - ./ca.pem:/certs/ca.pem:ro
```

Compose reads this file when `COMPOSE_FILE` is not set. With Caddy, add the file to the end of `COMPOSE_FILE`: `COMPOSE_FILE=compose.yaml:compose.tls.yaml:compose.override.yaml`.

## Turn on HTTPS

A browser turns on the mic only on HTTPS or on `localhost`. On plain HTTP at a LAN address, Recall says that the mic stays off. Use one of these options.

Each address of Recall needs its own callback URL at the provider. `/auth/status` gives the URL of the address that you open.

### Tailscale serve

This option needs no open port and no domain of your own. Tailscale gets a real certificate for the machine, and the devices of your tailnet can reach Recall through it.

1. Install Tailscale on the machine. In the Tailscale admin console, turn on MagicDNS and HTTPS for your tailnet. HTTPS needs MagicDNS.
2. Run this command on the machine:

   ```bash
   tailscale serve --bg 8080
   ```

   If you set `RECALL_PORT`, use that port.

3. Add these lines to `.env`, with your own port if you use another port, and run `docker compose up -d`:

   ```bash
   TrustedProxies=172.16.0.0/12
   RECALL_PORT=127.0.0.1:8080
   ```

   `TrustedProxies` lets Recall read the address of each client and `https` from Tailscale serve. `RECALL_PORT` closes the port to your LAN, and Tailscale serve still reaches Recall. Without it, a LAN client can write its own `X-Forwarded-For` and get a new wait for each request. [Logins behind a proxy](#logins-behind-a-proxy) gives the reasons and a narrower value.

4. Add `https://<machine>.<tailnet>.ts.net/auth/oidc/callback` as a redirect URI at the provider.
5. Open `https://<machine>.<tailnet>.ts.net`.

### Caddy

`compose.tls.yaml` adds a Caddy container in front of Recall, and it closes the plain HTTP port of Recall. This option needs a domain name that points to the machine. To get a certificate, Caddy answers a challenge on port 80 or port 443, so the internet must reach Caddy on one of these two ports.

1. Add these lines to `.env`:

   ```bash
   COMPOSE_FILE=compose.yaml:compose.tls.yaml
   RECALL_TLS_ORIGIN=https://recall.example.com
   ```

   **Keep `COMPOSE_FILE` in `.env`, and run each `docker compose` command in the Recall folder.** There, `COMPOSE_FILE` makes each command use both files. So `up`, `down`, `stop`, and `start` also cover Caddy, and the plain HTTP port stays closed. With no `COMPOSE_FILE`, or from a subfolder, where Compose ignores it, `docker compose up -d` makes `recall` again with port 8080 open.

2. Add `https://recall.example.com/auth/oidc/callback` as a redirect URI at the provider.
3. Start both containers:

   ```bash
   docker compose up -d
   ```

If Compose stops with an error about the `!reset` tag in `compose.tls.yaml`, update Docker Compose.

`compose.tls.yaml` sets `TrustedProxies=10.0.0.0/8;172.16.0.0/12;192.168.0.0/16`, so Recall reads the address of each client and `https` from Caddy. Recall has no published port in this setup, so only the containers of its compose network reach it, and the private ranges hold each network that Docker can give it. A `TrustedProxies` line in `.env` replaces the value, and an empty line trusts no proxy.

To stop using Caddy, run `docker compose down`, and then remove `COMPOSE_FILE` from `.env`.

If another app has port 443, put the port in the address and set `RECALL_TLS_PORT` to the same port. For example, `RECALL_TLS_ORIGIN=https://recall.example.com:8443` and `RECALL_TLS_PORT=8443`. If another app has port 80, set `RECALL_TLS_HTTP_PORT`. If you move both ports, the challenge still comes to port 80 or port 443 of the internet. So at your router, forward port 80 to `RECALL_TLS_HTTP_PORT`.

### Another proxy

A proxy must keep the original `Host` header, write `X-Forwarded-For` over the value of the client, and set `X-Forwarded-Proto`. Caddy and Tailscale serve do this. Then add the proxy to `TrustedProxies`, as [Logins behind a proxy](#logins-behind-a-proxy) says. See [Keep Host in a proxy](authentication.md#keep-host-in-a-proxy) for nginx.

## Set AllowedHosts

Set `AllowedHosts` when a person that you do not trust can reach Recall, for example through a public domain. Give each name of the server, with `;` between two names and no port:

```bash
AllowedHosts=recall.example.com;192.168.1.10
```

A request with another `Host` header then gets a 400. This stops a forged `Host` from changing the callback URL. See [Register the callback URLs](authentication.md#register-the-callback-urls).

## Logins behind a proxy

The Server limits login starts and wrong passwords for each client address, and it gives a `Secure` cookie only on https. Behind a proxy, such as Tailscale serve or Caddy, each connection comes from the proxy. The proxy gives the address of the client in `X-Forwarded-For` and the scheme in `X-Forwarded-Proto`. The Server reads these two headers only from a peer that the setting `TrustedProxies` holds, and from `X-Forwarded-For` it takes only the last address, which that proxy wrote.

Set `TrustedProxies` in `.env` to the addresses or CIDR networks of your proxies, with `;` between two entries, and run `docker compose up -d`. For Tailscale serve on the machine of the container, use `172.16.0.0/12` and close the port to your LAN, as [Tailscale serve](#tailscale-serve) says. `compose.tls.yaml` sets a value for Caddy, as [Caddy](#caddy) says.

Tailscale serve connects to the published port from the network of the machine, so the container sees the gateway of the compose network as the peer, for example `172.26.0.1`. Docker takes the range of that network from its default pools, first in 172.16.0.0/12 and then in 192.168.0.0/16, and the network can get another range after `docker compose down`. The value `172.16.0.0/12` holds the first pools, so it usually stays correct after that change. If the warning below gives an address outside it, use that address. It also trusts each other container on the machine and each LAN host in that range, and each of them can then give a false client address. To trust only the gateway, set its exact address. This command gives it:

```bash
docker network inspect recall_default -f '{{(index .IPAM.Config 0).Gateway}}'
```

Run the command again each time that you recreate the network.

Docker can also give the gateway as the peer of a connection that reaches the published port from your LAN, for example through `docker-proxy`. So with a trusted gateway, keep `RECALL_PORT=127.0.0.1:8080`, or a LAN client can write its own `X-Forwarded-For` and get a new wait for each request. Docker Desktop on macOS works the same way: with `RECALL_PORT=127.0.0.1:8080`, a connection from the Mac comes from the gateway of the compose network, so use the same value. A connection comes from `192.168.65.1` only when the port is published on each interface, and then each host on the LAN can reach the port.

When a request has a forwarded header from a peer that `TrustedProxies` does not hold, the Server ignores the headers, and it logs one warning that gives the address of that peer. Read it with `docker compose logs recall | grep TrustedProxies`. If that address is your proxy, add it to `TrustedProxies`.

With no value, the Server ignores the forwarded headers from each peer. An install that you upgrade from a version with no `TrustedProxies` setting starts this way, unless it uses `compose.tls.yaml`. Behind a proxy, all clients then have the address of the proxy: a flood of login starts from one client blocks each new login, and the wrong passwords of one client make each client wait. The Server also sees http in place of https. So it does not read the `__Host-recall` session cookie, and each web session stops working until you set `TrustedProxies`. A new sign-in gets a session cookie with no `Secure` flag, and the callback URL that the Server gives a login provider starts with `http://`, so the provider refuses the login. A session of the native app keeps working.

## The health probe

Docker runs `/app/healthcheck.sh` each hour. Run it yourself to see the state now:

```bash
docker compose exec recall /app/healthcheck.sh
```

It prints the answer of `/health`. `Healthy` passes. `Degraded` means that the file store cannot take a write, that the background jobs have a transient store fault, or that the key ring changed, and it fails. A second line can give the cause. `Unhealthy` and `No answer from /health` also fail. A sleeping disk can give a slow answer, so the probe asks up to four times, 10 seconds apart, before it fails.

**The status that `docker compose ps` shows can be as old as the probe interval, which is one hour by default.** It is the result of the last probe, and this command does not change it. After one failed probe, the status stays `unhealthy` until the next probe passes, up to one interval after you correct the cause. Run the command above to see the state now.

During the first 10 minutes, Docker runs the probe again 5 seconds after the last probe ends, until a probe passes, and a failed probe does not count in that time. So a slow start shows `starting` and then `healthy`. After 10 minutes, a server that has not passed shows `starting` until the next probe, up to one interval later. Docker Engine 25 and later do this. An older engine shows `starting` until the first interval ends.

A probe writes to `/data/files` and flushes it to the disk, at most one time in 30 seconds. In a test of 180 seconds on an idle server, `/data/files` changed at each probe with a probe each 30 seconds. So a short interval keeps a NAS disk awake. A probe each hour lets a disk with a shorter sleep timer sleep between two probes, and the probe wakes it one time each hour. To change this, set `RECALL_PROBE_INTERVAL` in `.env`, for example `RECALL_PROBE_INTERVAL=6h`.

Other writes also wake a disk. In two tests of 10 idle minutes after a start, with the default interval, one SQLite WAL checkpoint wrote to the database 5 to 6 minutes after the start, and no other path in `/data` changed. A cleanup of old logins can also write to the database one time each hour.

## Back up and restore

A backup is a copy of `/data` while Recall is stopped. Only such a copy is safe. A copy made while Recall runs, such as a snapshot of a live VM, of ZFS, or of a volume, can miss a write in progress, and after its restore the phones and the browsers cannot tell that the server went back, so a stale copy on a device can undo a change, such as turn location capture on again. The copy holds the journal and the keys, so keep it private. The API keys of a model provider are encrypted with the key ring in `keys/`, so restore `keys/` with the database that it belongs to. If you do not, each API key stops working, and the model providers page and `/health` say that the key ring changed. These commands use the Docker volume. They write `recall-backup.tar.gz` in the current folder, and only you can read that file. If the commands do not print `The backup is complete`, the backup failed. The file of the last backup then stays, and the failed backup stays as `recall-backup.new.tar.gz`.

To back up:

```bash
docker compose stop
(umask 077; docker run --rm -v recall_recall-data:/data:ro alpine tar -C /data -czf - . > recall-backup.new.tar.gz) &&
  tar -tzf recall-backup.new.tar.gz > recall-backup.list &&
  grep -qx './recall.db' recall-backup.list &&
  mv recall-backup.new.tar.gz recall-backup.tar.gz &&
  echo 'The backup is complete'
docker compose start
```

To restore on a new container, first examine the file. This command must print `The backup has a database`. Do not continue if it does not, because the next commands delete the volume.

```bash
tar -tzf recall-backup.tar.gz > recall-backup.list && grep -qx './recall.db' recall-backup.list && echo 'The backup has a database'
```

Then run these commands:

```bash
docker compose down
docker volume rm recall_recall-data
docker compose up --no-start
docker run --rm -i -v recall_recall-data:/data alpine tar -C /data -xzpf - < recall-backup.tar.gz
docker compose up -d
```

With a folder in place of the volume, stop Recall and copy the folder with `sudo cp -a`, which keeps the owners.

## Upgrade

1. Make a backup. An upgrade can change the database, and an older image refuses to start on the changed database. To go back to an older version, restore the backup.
2. Behind Tailscale serve or another proxy that is not the Caddy of `compose.tls.yaml`, set `TrustedProxies` in `.env`, as [Logins behind a proxy](#logins-behind-a-proxy) says. Without it, a version with this setting does not read the web sessions from before the upgrade, and a provider login fails. Both come back when you set it.
3. Get the new version, and start it:

   ```bash
   git pull
   docker compose up -d --build
   ```

The Server runs its migrations at startup, and the volume stays.

After a rollback to a release from before the sync epoch, sign out of Recall on each phone and sign in again, because the older release refuses the sync cursor that the phone holds.

After the first release, you can use the published image in place of a build. Run `docker compose pull` and `docker compose up -d`. To stay on one version, set `RECALL_TAG` in `.env` to that version.

## Troubleshoot

| What you see | Cause | What to do |
|---|---|---|
| `docker compose ps` shows `Restarting`, and `docker compose logs` says `is on the mount` | `/data` is on a file system that the Server refuses. See [Keep your data](#keep-your-data) | Move `/data` to a local disk |
| `docker compose ps` shows `Restarting`, and the log says `is not writable` | The user of the container cannot write to `/data` | With a folder, set `PUID` and `PGID` to its owner. With the Docker volume, remove `PUID` and `PGID` |
| `docker compose ps` shows `Restarting`, and the log says `this version of Recall does not know` | An older image started on a database that a newer image changed | Start the newer image again. To stay on the older version, restore the backup that you made before the upgrade. See [Back up and restore](#back-up-and-restore) |
| `docker compose ps` shows `Restarting`, and the log names `Auth:Providers:0` | A setting of the provider is missing or wrong | Correct the value in `.env`, and run `docker compose up -d` |
| `docker compose ps` shows `Restarting`, and the log names `TrustedProxies` | An entry of `TrustedProxies` is not an IP address or a CIDR network | Correct the entry that the log names, and run `docker compose up -d` |
| Behind a proxy, one person's wrong passwords make each person wait, each web session ended at an upgrade, or the provider gets an `http://` callback URL | `TrustedProxies` does not hold the proxy, and the log has a warning that names `TrustedProxies` and the address of the proxy | Set `TrustedProxies`, as [Logins behind a proxy](#logins-behind-a-proxy) says. Add a proxy only when it writes `X-Forwarded-For` over the value of the client: Tailscale serve and Caddy do, and nginx does only with `proxy_set_header X-Forwarded-For $remote_addr;` |
| `docker compose ps` shows `unhealthy` | The last probe failed. This status can be as old as the probe interval | Run `docker compose exec recall /app/healthcheck.sh`. If it prints `Healthy`, the cause is gone, and the status changes at the next probe of Docker. If it prints another answer, read `docker compose logs recall` |
| The probe prints `Degraded` | The database answers, but the file store cannot take a write, the background jobs have a transient store fault, or the key ring changed | For the key ring, see [The key ring changed](troubleshooting.md#the-key-ring-changed). For the file store, see the next two rows. For the jobs, do not restart: the jobs try again, and the status clears by itself when the store answers. If the probe prints `Unhealthy` and `The background jobs stopped`, see [The background jobs stopped](troubleshooting.md#the-background-jobs-stopped) |
| The log says `The file store root ... cannot take a write` | The Server cannot write to `/data/files`. The line gives the cause, for example a full disk, a disk mounted read-only, or the wrong owner. A new file fails until you correct this | Correct the cause. No restart is necessary. The probe command finds the change in up to 30 seconds, and the status of `docker compose ps` changes at the next probe of Docker |
| The log says `The file store root ... did not finish a write` | A write to `/data/files` took more than 5 seconds. A sleeping disk can do this when it wakes | Run the probe command. If it prints `Healthy`, the disk was only slow, and you do not need to do anything. If it continues to print `Degraded`, examine the disk. If a write stays stuck, restart Recall after you correct the disk |
| The provider says that the redirect URI is not valid | The callback URL of this address is not registered, or a proxy changed `Host` | Register the URL from `/auth/status`, and see [Another proxy](#another-proxy) |
| The page says `This server does not accept new people` | The journal has an Owner, and signup is closed | See [First login and the Owner](authentication.md#first-login-and-the-owner) |
