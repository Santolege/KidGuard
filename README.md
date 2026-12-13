<div align="center">

# 🛡 KidGuard — Parental Control for Games & Gaming Websites

🌐 **English** · **[Русский](README.ru.md)** · **[Українська](README.uk.md)**

**Simple, tamper-resistant parental control for Windows that blocks games and gaming websites — with one-time QR remote control from Android and Windows.**

[![Platform](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D6?logo=windows&logoColor=white)](https://github.com/Santolege/KidGuard/releases)
[![Android](https://img.shields.io/badge/Android-7.0%2B-3DDC84?logo=android&logoColor=white)](https://github.com/Santolege/KidGuard/releases)
[![Release](https://img.shields.io/github/v/release/Santolege/KidGuard?label=Download%20Release&color=107c10)](https://github.com/Santolege/KidGuard/releases/latest)
[![License](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE)

[⬇ Download Latest Release](https://github.com/Santolege/KidGuard/releases/latest) · [📖 Quick Start](#-quick-start) · [📱 Remote Control](#-remote-control-android--windows) · [🛠 Build from Source](#-build-from-source)

</div>

---

## ✨ Features

| Feature | How it works |
|---|---|
| **Tamper & Uninstall Protection** | Runs as a `SYSTEM` Windows Service: cannot be stopped via Services / `sc stop`, auto-restarts on forced termination, runs in Safe Mode, and protects the session agent from Task Manager. Uninstalling requires the parent password. |
| **Multi-Signal Game Detection** | Matches apps not only by filename, but also by internal product metadata, **Authenticode digital publisher signature**, and **SHA-256 file hash**. Renaming or copying a game (e.g., `RustClient.exe → homework.exe`) won't bypass it. |
| **WASD Anti-Bypass Detection** | Even if a child launches an unlisted game or plays in a browser, KidGuard detects sustained `W/A/S/D` gameplay patterns, automatically closes the game (or browser tab), and adds it to the blocklist. Typed text is never logged. |
| **246 Gaming Websites Database (1-Click)** | Built-in categorized catalog across 6 categories: browser/Flash/HTML5 games, `.io` games, major online games, game stores/launchers, developers/publishers, and cloud gaming. Toggle **with one click** or via schedule, plus automatic browser DoH (DNS-over-HTTPS) blocking. |
| **Flexible Schedule (Allow & Block)** | Pick days of the week (`Mon–Sun`, Weekdays, Weekends) and `from … to …` time windows. Supports both **Allowed** play hours and explicit **Blocked** windows (e.g., *Mon–Tue 09:00–18:00 block games and gaming sites*). Explicit blocks always win. Includes a visual weekly grid and 5-minute end warning. |
| **Remote Control (Wi-Fi & Internet)** | **Android Parent App** (+ Mobile PWA) and **Windows Super-Admin Console** to manage all installed PCs from one place. One-time **QR code** pairing, on-demand sync over local Wi-Fi (LAN) or Internet Relay with **AES-256-CBC + HMAC-SHA256** end-to-end encryption. |

---

## 🖼 Screenshots

<details open>
<summary><b>Parent Dashboard & One-Click Gaming Sites Pack</b></summary>

![Dashboard](docs/screenshots/en/home.png)
![Gaming Sites](docs/screenshots/en/sites.png)

</details>

<details open>
<summary><b>Weekly Schedule (green = allowed, red = explicitly blocked)</b></summary>

![Schedule](docs/screenshots/en/schedule.png)

</details>

<details>
<summary><b>Remote Access (One-Time QR Code) & Windows Super-Admin Console</b></summary>

![Remote Access](docs/screenshots/en/remote.png)
![Super-Admin](docs/screenshots/en/admin.png)

</details>

---

## 🚀 Quick Start

Download the pre-built binaries from [**Releases**](https://github.com/Santolege/KidGuard/releases/latest):

- **`KidGuard.exe`** — Main app for the child's PC (Windows 10/11).
- **`KidGuardParent.apk`** — Parent mobile client (Android 7.0+).
- **`KidGuardAdmin.exe`** — Windows Super-Admin client (manage multiple child PCs remotely).

### 1. Install on the Child's PC
1. Sign in to Windows using the **parent's administrator account**.
2. Run `KidGuard.exe` and accept the UAC prompt.
3. Set a parent password, check the child's Windows account(s), and click **Install & Enable Protection**.
4. Open settings anytime via the **KidGuard** shortcut on the Desktop or Start Menu.

> [!IMPORTANT]
> The child's Windows account should be a **Standard** (non-administrator) account, and the parent's administrator account should be password-protected. Otherwise, a child with administrator privileges can bypass any parental control software.

---

## 📱 Remote Control (Android & Windows)

### One-Time QR Code Pairing
1. On the child's PC, open **KidGuard → Remote Access (Удалённый доступ)**.
2. Click:
   - **QR Code for Parent Phone (Android)** — for mobile control;
   - **QR Code for Super-Admin (Windows)** — for full remote management of all PCs.
3. Each QR code expires in **15 minutes** and is **consumed immediately after first use** (strictly one-time).
4. Pair your client:
   - **Android App (`KidGuardParent.apk`):** tap **Scan One-Time QR Code** and point the camera at the screen.
   - **Android Browser (PWA, no APK needed):** open the local URL shown in Remote Access (e.g., `http://192.168.1.42:18455`) in Chrome → tap **Scan QR with Camera**.
   - **Windows Super-Admin (`KidGuardAdmin.exe`):** click **Add PC (QR)** and paste the pairing code.

### Local Wi-Fi (LAN) & Internet Sync
- **At Home (Local Wi-Fi):** clients connect directly to the child's PC over LAN (default port `18455`; firewall rule is added automatically on install). Works with no internet required.
- **Away from Home (Internet Relay):** when the PC is unreachable over local Wi-Fi, clients automatically fall back to the Internet Relay (`relay/server.js`):
  1. Run `node relay/server.js` on any VPS or Node.js host (Render, Railway, Fly.io, etc.).
  2. Enter your relay URL in **Relay URL** under Remote Access on the child's PC.
  3. All payloads are end-to-end encrypted with **AES-256-CBC + HMAC-SHA256** using the key exchanged in the one-time QR code — the relay server never sees settings, passwords, or logs.

---

## 🗂 Project Structure

```text
KidGuard/
├── src/                  # Child PC app & Windows Service (C#, .NET Framework 4.x)
│   ├── Common.cs         # Config model, Allow/Block schedule engine, event journal
│   ├── Catalog.cs        # Popular games catalog + 246 categorized gaming domains
│   ├── Rules.cs          # Filename, product info, Authenticode signature & SHA-256 matcher
│   ├── Service.cs        # SYSTEM Windows service (process, hosts, agent watchdog)
│   ├── Agent.cs          # User-session helper (WASD gameplay detector, toast notifications)
│   ├── QrCode.cs         # Built-in ISO/IEC 18004 QR code generator (zero dependencies)
│   ├── RemoteProto.cs    # AES-256-CBC + HMAC-SHA256 E2EE & LAN/Relay sync client
│   ├── RemoteServer.cs   # Local Wi-Fi HTTP server & Internet Relay long-poll worker
│   └── UI / Pages / ...  # Parent-friendly Windows desktop UI
├── admin/                # Windows Super-Admin client (KidGuardAdmin.exe)
├── android/              # Native Android parent app (Kotlin, CameraX, ML Kit)
├── web/                  # Mobile PWA client (works in Android Chrome)
├── relay/                # Zero-dependency Node.js Internet Relay server
├── docs/screenshots/     # UI screenshots
├── README.ru.md          # Russian documentation (Документация на русском)
├── README.uk.md          # Ukrainian documentation (Документація українською)
└── build.ps1             # Builds KidGuard.exe & KidGuardAdmin.exe without Visual Studio
```

---

## 🛠 Build from Source

### Windows (`KidGuard.exe` & `KidGuardAdmin.exe`)
No Visual Studio or .NET SDK required — uses the built-in Windows C# compiler (.NET Framework 4.x):
```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
Run built-in self-tests:
```powershell
.\bin\KidGuard.exe /selftest
```

### Android (`KidGuardParent.apk`)
Open `android/` in Android Studio or build via Gradle (JDK 17 + Android SDK 35):
```powershell
cd android
gradle assembleDebug
```

### Internet Relay (`relay/server.js`)
Requires Node.js 18+:
```bash
PORT=8080 node relay/server.js
```

---

## 📄 License
Distributed under the [MIT License](LICENSE).
