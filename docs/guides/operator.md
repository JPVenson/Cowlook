# Running cowlook beside mailcow

For administrators of a mailcow server. Read section 1 before the installation, sections 2 to 4 once, and section 5 when something is wrong.

## 1. Install

**You need**

- a host with Docker and Compose: the mailcow host itself or another one, with at least 20 GB free;
- a name for cowlook in DNS, best under the same domain as mailcow, for example `webmail.example.org`. It can have several, see below;
- root on the host, and an administrator of mailcow.

**Steps**

1. Run the set-up of the image. It asks for the names, makes keys and passwords, and writes everything into `/opt/cowlook`:

   ```bash
   docker run --rm -it --user 0 -v /opt/cowlook:/opt/cowlook ghcr.io/jpvenson/cowlook:0.0 setup
   ```

2. It then tells you what to enter in mailcow's administration: an OAuth2 app and a read-write API key. Paste the client ID, the client secret and the key when it asks. Secrets are not shown and never appear in a command line.
3. It tries every connection and says what is wrong and where. Correct it, press Enter, and it tries again. It ends when everything works.
4. Start cowlook: `cd /opt/cowlook && docker compose up -d --wait`. If Docker says that a pool overlaps, a network is taken: change it in `.env`, and the first one in `TrustedProxies` of `config/cowlook.json` too.
5. Follow what the set-up has printed about your reverse proxy. The finished server block is in `proxy/cowlook.conf`.
6. Open cowlook **in a private window** and sign in **with a mailbox**. You are still signed in at mailcow as administrator, and an administrator has no mailbox.

You can run the set-up again at any time. It keeps every setting and secret, goes on with what is missing, and checks every connection.

**Another way:** a [release](https://github.com/JPVenson/Cowlook/releases) also has `cowlook-<version>.tar.gz`. Unpacked in `/opt`, its `./setup.sh` runs the same set-up with Docker's socket (see below). It also finds free networks and starts cowlook at the end. `./setup.sh --check` only checks.

### Over a Docker network, or with other names and ports

Normally cowlook uses the ports mailcow has opened, under mailcow's name. Two things can be different.

**cowlook joins a Docker network and finds mailcow's containers by their names.** This helps if mailcow's ports are closed or are not the usual ones, and if the host has a firewall such as ufw: it often keeps containers away from the ports of their own host, and then the set-up says "no answer in time" for every service. Give the set-up Docker's socket, and it lists the networks, finds the containers and their ports by itself, and shows them before it writes anything:

```bash
docker run --rm -it --user 0 -v /opt/cowlook:/opt/cowlook -v /var/run/docker.sock:/var/run/docker.sock ghcr.io/jpvenson/cowlook:0.0 setup
```

Whoever has that socket is root on the host. The set-up only looks, and lets its own container join the network you choose; cowlook itself never gets the socket. Without it, start the set-up in the network, with `--network <name>` in place of the second `-v`. It then finds the names there as well.

**Do not take mailcow's own network if you can avoid it.** Its `dockerapi` does what anybody in that network tells it, without a password, and it steers Docker. Make a small network with only the three containers cowlook needs:

1. `docker network create --internal cowlook-mail`. **Do not leave out `--internal`:** Docker would send everything mailcow has for the Internet through the new network. With `SNAT_TO_SOURCE` in `mailcow.conf`, mail would then leave from another address than the one other servers know.
2. In mailcow's directory, put this into `docker-compose.override.yml`, which mailcow keeps for you when it updates. If you have that file already, add the lines to it, and leave the networks that are there:

   ```yaml
   services:
     nginx-mailcow:
       networks: [cowlook-mail]
     dovecot-mailcow:
       networks: [cowlook-mail]
     postfix-mailcow:
       networks: [cowlook-mail]
   networks:
     cowlook-mail:
       external: true
   ```

3. `docker compose up -d` there. The three containers are made anew, which takes some seconds.
4. Run the set-up and choose `cowlook-mail`. The API key then needs the subnet of this network in its address list; the set-up prints it.

**A service has a name or a port of its own.** Answer "no" when the set-up shows where it reaches mailcow and asks whether that is right. It then asks for each service: web server, calendars, IMAP, SMTP and filters, for example `imap.example.org:1993`. Every connection stays encrypted, and the certificate has to be for mailcow's name or for the name you enter.

**Your reverse proxy runs in a container.** With Docker's socket the set-up finds the container that has port 443, and proposes its network. Without it, answer `container` when it asks for the reverse proxy, and name the proxy's network. cowlook joins it, and the proxy finds it at `http://cowlook:8080`.

The networks are in `.env` as `MAILCOW_NETWORK` and `PROXY_NETWORK`, and the set-up makes `compose.override.yaml` out of them. If you have such a file already, yours stays, and what belongs into it is in `compose.networks.yaml`.

### Several names for one cowlook

People of several domains can each have their own address for the same cowlook, for example `webmail.example.org` and `post.example.com`. Everybody can sign in at each of them, and sees the same.

1. Each name needs an entry in DNS that leads to your reverse proxy, and a place in its certificate.
2. Enter all of them when the set-up asks for cowlook's name, with commas: `webmail.example.org, post.example.com`. The server block in `proxy/cowlook.conf` then has all of them. If cowlook runs already, add the others to `config/cowlook.json`, run the set-up again for the new server block, and restart cowlook:

   ```json
   "Hosting": {
     "PublicUrl": "https://webmail.example.org/",
     "AdditionalUrls": [ "https://post.example.com/" ]
   }
   ```

**The first name is the main one.** mailcow knows only this one, so the redirect address in its OAuth2 app stays as it is. Whoever signs in at another name is led over the main one for a moment and comes back, so the main one has to be reachable for everybody. Links to published calendars have the main name too. A session belongs to the name it was begun at: whoever opens another one signs in there again.

**If your mailcow has a certificate of an authority of your own**, put the certificate of that authority into `/opt/cowlook/config/ca.pem`; the set-up takes it from there.

**The API key can change everything in mailcow.** mailcow has no key with fewer rights. Use one that nothing else uses, keep its list of allowed addresses short, and never tick "Skip IP check for API". cowlook keeps it in a process of its own that never opens mail.

### Your colour, your logo, your help desk

cowlook can look like your organisation. Put this into `config/cowlook.json`, leave out what you do not need, and restart cowlook:

```json
"Ui": {
  "ProductName": "Example Mail",
  "BrandColor": "#00695c",
  "SupportUrl": "mailto:help@example.org"
}
```

- **Colour.** The header gets exactly this colour. For buttons, links and selected rows cowlook makes it darker or lighter until everything can be read, in the light and in the dark theme. It is the colour for everybody who has not chosen another one under **Settings > General > Appearance**, and for the sign-in page.
- **Logo.** Make a directory `config/branding` and put `logo.svg` or `logo.png` into it, at most 256 KB. It replaces cowlook's own in the header and on the sign-in page. A wide logo is fine; it is shown 34 pixels high and at most 130 wide in the header. If it cannot be seen on a dark ground, add `logo-dark.svg` or `logo-dark.png`: cowlook takes that one on the sign-in page in the dark theme, and in the header whenever its text is white.
- **Help desk.** People find a link "Help from your organisation" on the sign-in page and in the help. It can be a page (`https://`) or a mail address (`mailto:`).

The name is beside the logo, so you can leave it out of the picture. Everybody can see colour, logo and link without signing in. If something is wrong with them, cowlook does not start and says what; `docker compose run --rm cowlook check-config` tells you before.

## 2. What happens in your mailcow

- For each person who signs in, cowlook creates one app password named `cowlook webmail …`. It is deleted when the person chooses "Sign out everywhere" or their access ends. Changing the mailbox password ends all sessions within the hour.
- Whoever saves rules in cowlook gets a filter script named `cowlook`. The filters from SOGo keep running after it, until the person turns them into rules of cowlook or switches them off.
- If you say yes to the question about the quarantine, people see in cowlook what mailcow's spam filter has held back for them, and can have it delivered or delete it. A message with a virus cannot be delivered from there. cowlook cannot tell whom you have forbidden the quarantine in mailcow, so it is for everybody or for nobody. To change it later, write `"Quarantine": { "Enabled": true }` or `false` into the block of your mailcow in `config/cowlook.json` and restart both services. Who had what delivered is in `audit export`.
- The question about temporary addresses is of the same kind: with "yes" people can have mailcow make up addresses such as `kebobu.namik@example.org` for themselves, 100 at most, and end them. In `config/cowlook.json` that is `"TemporaryAddresses": { "Enabled": true }` in the block of your mailcow. `audit export` says whose address one was, also after it was deleted.
- The question about the spam filter is the third of that kind: with "yes" people can say how strict mailcow's filter is for them, whom it always lets through and whom it refuses, how often mailcow writes about held back mail, and whether their mail has to travel encrypted. It is `"SpamFilter": { "Enabled": true }` in the same block. What you have set for a whole domain is shown to them and stays. `audit export` says who has changed what.
- Rooms and equipment you have set up in mailcow under **E-Mail > Configuration > Resources** can be booked in cowlook by everybody of their domain. SOGo accepts for them and refuses a second booking at the same time, if you have given them a limit.
- People can have the mail of an old mailbox fetched, if you set up sources for sync jobs in mailcow and release them for everybody, a domain or single people. They enter user name and password in cowlook, and mailcow does the rest. By default it runs one job at a time for the whole server; when many people move at once, allow more in mailcow's settings.
- SOGo stays. Phones, calendars and address books work as before, and SOGo's web interface stays reachable. How to lead people from mailcow to cowlook, or close SOGo's interface, is in `../architecture/02-mailcow-integration.md`, sections 4.2 and 4.7.

**Moving from SOGo.** People can take their filters, automatic reply, forwarding and signatures over from SOGo by themselves: **Turn SOGo's filters into rules…** is on the page Rules of the settings as long as somebody has filters from SOGo, and **Take over from SOGo…** on the page Compose and reply always. Both lead to the same. cowlook shows first what becomes of each filter, and names those it cannot take over. SOGo's own settings stay as they are.

Filters that are switched on, cowlook finds without help. The names of filters, those that are switched off, and the signatures are only in SOGo's settings, which mailcow gives to nobody but the person's own browser. There are two ways:

- **With one click**, if you let cowlook have them. Copy `proxy/site.cowlook-sogo.custom` to `data/conf/nginx/` in mailcow's directory, and there run `docker compose exec nginx-mailcow nginx -t && docker compose exec nginx-mailcow nginx -s reload`. It opens one address that answers with the SOGo settings of the mailbox that signs in, and of nobody else. Know what that means: whoever has a password of a mailbox for calendars, such as the app password on a phone, can then also read its SOGo settings, and passwords of other mailboxes that somebody has entered in SOGo are among them. Delete the file again when everybody has moved.
- **Without it** cowlook shows people a link to the page with their settings in SOGo. They save that page or copy it, and give it to cowlook. Their browser takes out what is needed and sends nothing else.

**Know these gaps**

- Somebody who was told to set up a second factor but has not done it yet can sign in. mailcow does not tell other programs about it.
- After "login as" a mailbox, cowlook cannot see that it was you. Its session goes on after yours has ended, so sign out of cowlook as well.
- Calendars people have subscribed to in SOGo are refreshed only while somebody opens SOGo. Subscribe to them in cowlook instead.
- SOGo sends invitations in its own words and from the main address of the mailbox.

**Mailboxes of other servers.** People can add mailboxes they have elsewhere, but only of servers you name in `config/cowlook.json`, beside the block of your mailcow:

```json
"partner": {
  "Type": "imap",
  "Linkable": true,
  "DisplayName": "Partner Mail",
  "Imap": { "Host": "imap.partner.example" },
  "Smtp": { "Host": "smtp.partner.example" }
}
```

Usual are port 993 for reading and 587 with STARTTLS for sending; `"Smtp": { "Host": "…", "Security": "Tls" }` takes 465. With `"Sieve": { "Host": "…" }` rules work there too. With `"Dav": { "BaseUrl": "https://dav.partner.example/" }` the calendars, task lists and address books of these mailboxes come along; for another mailcow the address is `https://<its host>/SOGo/dav/`. The provider tells the address under "CalDAV". One that uses different hosts for calendars and address books, as iCloud does, does not work this way; people can still add such calendars one by one in the calendar. Test it with `check-config --probe`. Two things to know: the passwords of these mailboxes are stored in cowlook's database, encrypted with `keys/`, so a backup together with `keys/` can reveal them. And the other server sees everybody here as one caller; cowlook stops a person after five wrong passwords, so that nobody shuts out the others.

**Mailboxes of Outlook.com.** Microsoft lets programs in only if their operator has registered them. You need a Microsoft Entra directory for that; a free Azure account brings one, and Microsoft asks for a phone number and a card there.

1. In the [Microsoft Entra admin centre](https://entra.microsoft.com), under **App registrations**, make a **New registration**. Name: what your people read when they agree, for example "Webmail of example.org". Supported account types: **personal Microsoft accounts only**.
2. Redirect URI: platform **Web**, and exactly the address that `check-config` prints, for example `https://webmail.example.org/auth/link/outlook/callback`.
3. Under **Certificates & secrets**, make a **client secret** and put its value (not its id) into `secrets/outlook-oauth.secret`. It ends after two years at the latest; note the day.
4. Under **API permissions**, add the delegated permissions `IMAP.AccessAsUser.All`, `SMTP.Send`, `Calendars.ReadWrite`, `Contacts.ReadWrite`, `Tasks.ReadWrite`, `offline_access`, `openid`, `email` and `profile` of Microsoft Graph. People agree to them themselves.
5. Add this beside the block of your mailcow, with the **Application (client) ID**, and restart:

```json
"outlook": {
  "Type": "outlook",
  "OAuth2": { "ClientId": "00000000-0000-0000-0000-000000000000" }
}
```

With `"Graph": { "Calendars": false, "Contacts": false, "Tasks": false }` cowlook asks for mail only. Each of the three can be left out by itself, together with its permission. This part was built from Microsoft's documentation and has not been tried with the real service yet. Start with one mailbox of your own. If something does not work, name it under `Diagnostics:ProtocolTrace:Accounts` and restart; for a day the files in `data/traces` show what cowlook and Microsoft say to each other, without contents.

## 3. Every day

| Question | Command, in `/opt/cowlook` |
|---|---|
| Is everything well? | `docker compose exec cowlook /app/Cowlook.Server status` |
| What is wrong with one mailbox? | `docker compose exec cowlook /app/Cowlook.Server diagnose <address>` |
| Who is known, and how much space do they take? | `docker compose exec cowlook /app/Cowlook.Server account list` |
| End all sessions of somebody at once | `docker compose exec cowlook /app/Cowlook.Server session end <address>` |
| Who signed in, forwards mail, shares folders? | `docker compose exec cowlook /app/Cowlook.Server audit export --since 2027-01-01` |

`https://<cowlook>/status` answers `ok` or `degraded` for your monitoring, and nothing else. The log is in `docker compose logs`.

**Backup.** Every day a set is written to `backup/`, and 14 are kept. It holds what only cowlook has: settings, signatures, drafts, waiting messages, categories. Mail and calendars are in mailcow's own backup. Copy `backup/`, `config/`, `secrets/` and `.env` to another machine, because neither backup does that. One more set right now: `docker compose exec cowlook-backup bash bin/cowlook-backup`. How to restore is at the top of `bin/cowlook-restore`; try it once before you need it.

**Who sends in the name of your domain?** Receivers report it once a day, and cowlook makes numbers and advice of these reports:

1. In mailcow, under **E-Mail > Configuration > Aliases**, add `dmarc@example.org` and let it go to your own mailbox.
2. In cowlook, under **Settings > Accounts > DMARC reports**, enter this address.
3. cowlook shows the entry for the DNS. For a domain without one it is a TXT entry named `_dmarc.example.org` with `v=DMARC1; p=none; rua=mailto:dmarc@example.org`. It asks for reports and changes nothing else.
4. For further domains use the same address. Each of them needs the TXT entry `<further domain>._report._dmarc.example.org` with `v=DMARC1` in the DNS of `example.org`, otherwise nobody sends reports there. cowlook says so if it is missing.

Begin with `p=none`. When all your own servers pass, cowlook says that you can go on to `quarantine` and then to `reject`. Only mailboxes with the address see the numbers.

## 4. Updates

- **Corrections** (1.0.3 to 1.0.4): `docker compose pull && docker compose up -d`.
- **A new minor version** (1.0 to 1.1): read its notes, make a backup, change the tag in `.env`, `docker compose pull`, run the set-up of the new image, `docker compose up -d`. If the set-up says that there is a `compose.yaml.new`, compare it with your `compose.yaml` first.
- cowlook looks once a day whether there is a newer version, and says so in `status` and the log. It never updates itself.
- **After every update of mailcow** run the set-up again. It changes nothing and tries every connection.
- **If cowlook has joined a network that was made anew,** for example mailcow's own after `docker compose down`, start cowlook with `docker compose up -d --wait`, not with `docker compose start`. With an old Docker add `--force-recreate`.

There is no way back to an older version once the database has changed, except through the backup.

## 5. When something is wrong

Begin with `status`, then run the set-up again, and for one person `diagnose <address>`.

| What people see | What it usually is |
|---|---|
| Error 502 | cowlook does not run, or the proxy does not reach it. `docker compose ps`, then `docker compose logs cowlook` |
| mailcow says "Please login as mailbox owner" | They are signed in at mailcow as administrator. Use a private window |
| mailcow shows an error instead of the question whether to allow cowlook | The redirect address in the OAuth2 app differs from the one the set-up shows. Every character counts |
| Nobody can sign in, others keep working | The API key was deleted or its address list does not fit. The set-up prints the address mailcow saw when you run it again |
| The set-up says "no answer in time" for every service, and mailcow runs on the same host | A firewall keeps containers away from the ports of the host. Let cowlook reach mailcow over a Docker network, see section 1 |
| The set-up says that Docker does not let its container join a network | It adds what Docker has said. Some builds of Docker cannot put a running container into a second network. Start the set-up in the network, with the command it prints; cowlook itself is not affected, because Compose gives it its networks at the start |
| The set-up says that a name is not known, for example `dovecot-mailcow` | Names of containers are known only in their Docker network. Is `MAILCOW_NETWORK` in `.env` the right one, and is the container in it? `docker network inspect <name>` shows that |
| Somebody was signed out | Their password was changed, or the app password was deleted in mailcow |
| Under a further name people get error 400, or cannot sign in | The name is missing in `AdditionalUrls`, or the proxy does not pass on `Host` unchanged |
| "Take over from SOGo" finds no signatures with one click | The file for mailcow's nginx is missing, or nginx was not reloaded. Without it people bring their settings themselves |
| New mail shows only after a reload | The proxy holds back the event stream: switch its buffering off |
| Mail shows up two minutes late for some, and `status` says that all connections were taken | More people than `Imap:MaxConnections` allows. Raise it, and Dovecot's limit with it |

**For a report to the developers** you can have cowlook write down what it and the mail server say to each other. Name up to five mailboxes in `config/cowlook.json` and restart cowlook:

```json
"Diagnostics": { "ProtocolTrace": { "Accounts": [ "somebody@example.org" ] } }
```

The files are in `data/traces`. They contain no passwords and nothing of what is in a message, but names of folders and addresses, so ask the person first. It ends after 24 hours, and the files are deleted after a week. Remove the lines again afterwards.

The complete lists are in `../architecture/12-configuration-and-operations.md`: every setting in section 4, every message of the check in 6.2, more cases in 7.11.

## 6. Remove cowlook

1. `docker compose exec cowlook-broker /app/Cowlook.Server app-password sweep --all` deletes its app passwords in mailcow.
2. Remove its server block from the proxy, test the proxy's configuration and reload it.
3. Delete the OAuth2 app and the API key in mailcow.
4. `docker compose down -v`, then delete `/opt/cowlook`.

Mail, calendars and contacts stay, because they were never moved. The filter `cowlook` of people who saved rules keeps running; before you remove cowlook, they can go back to their former filter with "Stop managing rules here" in the menu of the rules page.
