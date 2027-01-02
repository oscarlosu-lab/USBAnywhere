# Privacy Policy — USBAnywhere

🌐 **Language / Idioma:** **English** | [Español](PRIVACY_ES.md)

**Last updated:** 2027-01-02

This policy covers the USBAnywhere client for Windows (the `OscarLosu.USBAnywhere` package) and for Linux. It also covers the USBAnywhere servers for Windows, Linux, macOS and Android that the client connects to. Where versions behave differently, the text says so.

## Summary

- There is no account, no advertising, no analytics and no telemetry. The developer runs no server that receives your data.
- USB traffic goes directly between your client and the USB/IP server you choose. It does not pass through the developer.
- The standard USB/IP connection is **not encrypted**. Use it only on a network you trust, or through a VPN.
- With the default settings, other computers on your network can ask a server for any of its USB devices. Section 6 explains how to restrict this.
- Settings and logs stay on your own devices.
- The apps contact GitHub to look for updates and to download them.

## 1. Data the apps access or transmit

### USB device information
To list and connect devices, the client and the server exchange: bus and port number, vendor and product ID, device and manufacturer name, device class, speed, interfaces, and the other standard USB descriptors, which can include the **serial number**.

### USB content
While a device is connected, everything it sends or receives travels between the server and the client. Depending on the device, that can be keystrokes, files, audio, camera images, print jobs or security-key exchanges. USBAnywhere only forwards this content. It does not analyze it, store it, write it to its logs or send it anywhere else.

### Computer name and network address
- The client sends the **name of your computer** to the server when you pair, when it connects or keeps a device, and when it asks for a device that someone else is using. The server and its other users can see it, so that they know who is using each device.
- Client and server see each other's IP address, as in any network connection.
- A server answers discovery messages on the local network with its name. The Android server answers with the phone model. Linux, macOS and Android servers can also announce themselves through mDNS.

## 2. Network connections

| Destination | When | What is sent |
|---|---|---|
| Your USB/IP server, TCP 3240 | Listing and using devices | USB device information and USB content |
| Your server, TCP 3241 | Pairing, sharing and releasing devices | Commands, device identifiers, computer name and, if the server uses one, its access token |
| Your server, TCP 3243 | Encrypted connections, if enabled | The same USB traffic, inside TLS |
| Your local network, UDP 3241 and TCP 3240/3241 | Searching for servers. By default, also when the app starts | A discovery message and connection attempts to local addresses |
| `api.github.com` | Update check | App name and version. GitHub also sees your IP address |
| `github.com` and GitHub download hosts | Downloading an update you accepted | A normal download request |
| `raw.githubusercontent.com` | Setting up a Linux server | The Linux server downloads the setup files. See section 3 |

The client can also read the device list of Tailscale, ZeroTier or WireGuard by running those programs on your own computer, to suggest servers. It does not send that list anywhere.

**Third parties.** The developer uses no data processors for the apps. GitHub provides downloads, updates, the project website and the issue tracker, and handles the data it receives under the [GitHub Privacy Statement](https://docs.github.com/site-policy/privacy-policies/github-privacy-statement). The website shows a video thumbnail that your browser loads from YouTube (Google). If you use a VPN, its provider's own policy applies.

## 3. SSH and server setup

The **SSH** window helps you prepare a Linux server. It is optional and only acts when you press its buttons.

- It opens the `ssh` program of Windows in a terminal, with the user and address you typed. Any password or key is entered in that terminal. USBAnywhere does not see, ask for or store it. The `ssh` program itself may remember the server in its `known_hosts` file.
- **Auto setup** connects to that server, downloads `install-server.sh` from this project's GitHub repository and runs it there with administrator rights (`sudo`).
- That script installs the USB/IP packages from the server's own Linux distribution, adds the `usbanywhere-ctl` tool, creates system services and device rules, and stores its settings in `/etc/usbanywhere`.

You can read [the script](scripts/install-server.sh) first, or copy the command and run it yourself.

## 4. What is stored, where and for how long

| Data | Location | Kept |
|---|---|---|
| Client settings: language, options, last server and network range, favorites (server address, device name, IDs and serial number), custom names, paired servers and their access tokens | Windows: `%AppData%\USBAnywhere\config.json`. Portable: `data` folder next to the app. Linux: `~/.config/usbanywhere/config.json` | Until you delete it |
| Client logs (Windows): app events, errors, server addresses, device names and identifiers | `%AppData%\USBAnywhere\logs` | Files older than 7 days are deleted when the app starts |
| Pairing identity used with phones (4.x) | Private key in the Windows key store of your user, marked as non-exportable. Certificate in `%AppData%\USBAnywhere` | Until you delete it |
| Devices set to reconnect without the app | Settings of the USB/IP driver on Windows | Until you turn that option off |
| Windows server settings: shared devices, custom device names, allowed addresses, PIN, access token | `%AppData%\USBAnywhere-Server\data\settings.json`. Portable: `data` folder next to the app | Until you delete it |
| Windows server logs | `%AppData%\USBAnywhere-Server\logs`. Portable: `logs` folder next to the app | Files older than 7 days are deleted when the app starts |
| Linux server settings and service logs | `/etc/usbanywhere` and the system journal | Settings until you delete them. Logs as configured in your system |
| macOS server settings | Preferences of the app | Until you delete them |
| Android settings, paired computers and device history | Private storage of the app, excluded from Android cloud backup. A direct transfer to a new phone may copy it | Until you clear the app's data or uninstall it |

The settings files are **not encrypted**. They are protected by the permissions of your user account, so do not share them: they can hold access tokens.

### Diagnostic reports
Diagnostic reports are created only when you ask for one, and are saved on your device. **Nothing is uploaded automatically.** In version 4.x, common private details such as user folders, private IP addresses, tokens, email addresses and MAC addresses are masked. Masking is automatic and cannot recognize everything, for example device names or public addresses. **Versions 3.6.6 and earlier do not mask the report.** Always review a report before sharing it.

If you choose to open a GitHub issue, your browser opens a form. In the Windows apps of version 4.x, that form can already contain part of the masked report, which GitHub receives when the form opens. What you publish there is public.

### How to delete your data
1. To remove one server or device, delete its pairing or favorite in the app.
2. To remove everything from Windows, uninstall the app and then delete the `%AppData%\USBAnywhere` and `%AppData%\USBAnywhere-Server` folders. For a portable version, delete its folder. Uninstalling the client does not delete its folder, so that a reinstall keeps your settings. The pairing key stays in your Windows key store, and Windows may keep the USB driver packages.
3. On Linux, delete `~/.config/usbanywhere` on the client and `/etc/usbanywhere` on the server.
4. On Android, clear the app's data or uninstall it.
5. Delete any diagnostic report you saved.

The developer holds no copy of this data, so there is nothing to request or delete on the developer's side, except what you publish in the issue tracker.

## 5. Updates and telemetry

- **Telemetry:** none. The apps send no usage statistics, crash reports or unique identifiers.
- **Update checks in version 4.x:** the app asks GitHub for the latest version when it starts and while it stays open, at most once every 12 hours. This is **on by default**. You can turn it off with the automatic update check option. In the Windows client, it is in the menu of the notification-area icon.
- **Update checks in version 3.6.6:** only when you press the update button.
- **Installation:** an update is downloaded and installed only if you accept it. The Windows client downloads only from GitHub over HTTPS and compares the file with the published SHA-256 value before using it.

## 6. Encryption, authentication and access control

- **Standard connection (ports 3240 and 3241): no encryption.** The USB/IP protocol has neither encryption nor sign-in of its own. Anyone who can observe that network can read the traffic, including access tokens.
- **Encrypted connection (port 3243):** optional TLS. On the Windows server you have to turn it on. The client checks the server certificate against the fingerprint received when pairing.
- **Secure pairing with Android phones (4.x):** both sides identify themselves with their own certificate (mutual TLS), and the phone accepts only the computers you approved.
- **Default access:** a new server has no access token and no list of allowed addresses. Any computer that can reach it can see its USB devices and ask to use them, **including devices you have not shared yet**. On Android, the system still asks for your permission before the app opens a device.
- **How to restrict access:** on the Windows server, you can turn on the option to show only explicitly shared devices, limit access to a list of addresses, or pair computers with a 6-digit code. Pairing creates an access token that the server then requires for control commands. The Linux server has equivalent options for shared devices and tokens. The token does not protect devices that are already shared on port 3240.
- **Firewall:** the rules that the Windows server creates apply to private and domain networks, not to networks marked as public.
- **Local API (off by default):** if you turn it on, other programs on the same computer can control the client through `127.0.0.1` with a token that the app creates. It is not reachable from the network.

**Do not open ports 3240 or 3241 to the Internet.** To connect from outside your network, use a VPN such as Tailscale, ZeroTier or WireGuard.

## 7. Sensitive devices

Sharing a device gives the other computer the same control as if it were plugged in there. Take particular care with:

- **Security keys and smart cards:** the other computer can send requests to them while they are connected.
- **Cameras and microphones:** the other computer can receive images and sound. Ask the people who may be recorded.
- **Storage drives:** the other computer can read, change or delete all files that the drive allows.
- **Keyboards:** everything typed, including passwords, travels over the network.
- **Phones and medical or other personal devices:** they may hold private information about you or other people.

USBAnywhere does not recognize which content is sensitive and does not block these devices for you. Share only what you need, stop sharing when you finish, and use TLS or a VPN.

## 8. Your choices and consent

- On the server, you can share devices yourself. With the default settings, a client on your network can also ask for a device that you have not shared. To prevent this, use the options in section 6.
- On the client, a device is connected when you connect it, or automatically if you saved it as a favorite. Remove the favorite to stop this.
- The client searches the local network when it starts. There is no switch for this in the app. To turn it off, close the app and set `AutoScanOnStart` to `false` in `config.json`.
- In version 4.x, automatic update checks are on by default and you can turn them off.
- SSH setup, TLS, pairing, the local API and diagnostic reports are used only if you choose them.
- On Android, the system asks for your permission before the app can open a USB device. The camera permission is there because Android requires it to open USB cameras. The app does not use the phone's own camera.

If you share devices that belong to other people or carry their data, you are responsible for having their permission.

## 9. Changes and contact

Changes to this policy are published on this page with a new date, and [earlier versions](https://github.com/oscarlosu-lab/USBAnywhere/commits/main/PRIVACY.md) remain available.

USBAnywhere is developed by OscarLosu (SnakeFoxu). For questions, open an [issue](https://github.com/oscarlosu-lab/USBAnywhere/issues), which is public, and do not include private data. To report a security or privacy problem in private, use a [security advisory](https://github.com/oscarlosu-lab/USBAnywhere/security/advisories/new).
