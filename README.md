# MaoMao Dictation (猫猫听写)

<p align="center"><img src="源码/MaoMaoDictation.png" width="112" alt="MaoMao Dictation cat mascot"></p>

**Tap to start speaking. Tap again to finish.**

MaoMao Dictation is an independent Windows utility that turns the voice button on a Xiaomi Bluetooth Voice Remote 2 Pro (RC003) into a hands-free dictation toggle. Pair the remote, place your cursor in a text field, tap once, speak into your computer microphone, and tap again. The application triggers the configured WeType (微信输入法) voice-input shortcut; WeType performs speech recognition.

[简体中文说明](README.zh-CN.md) · [Windows downloads](https://github.com/shanheyiqiu01-ops/maomao-dictation/tree/downloads-v3.1.2)

## Features

- Tap-to-start / tap-to-stop dictation (no need to hold the voice button).
- Configurable remote button mappings, copy/paste, repeat and alternative gestures.
- Per-device binding and reconnection handling; stale input is discarded when the target changes or the connection is uncertain.
- System tray, optional sign-in startup, portable launch, and in-app registration for the current user.
- Microphone and key self-checks, including a 90-second dictation trial.
- Optional enhanced button support for volume +/- and Back on compatible Windows systems.

The current application interface is Simplified Chinese. This English documentation explains the workflow. No remote microphone audio is captured by this utility: use an actual computer or USB microphone.

## Download v3.1.2

- **[Download Windows EXE](https://github.com/shanheyiqiu01-ops/maomao-dictation/raw/a69f10668f8f7f975a50cf842ce123f9f1f01ccc/MaoMaoDictation-3.1.2-win-x64.exe)** (one-click setup in the app)
- [Download Windows ZIP](https://github.com/shanheyiqiu01-ops/maomao-dictation/raw/a69f10668f8f7f975a50cf842ce123f9f1f01ccc/MaoMaoDictation-3.1.2-win-x64.zip) (includes the setup guide and MIT license)
- [SHA-256 checksums](https://github.com/shanheyiqiu01-ops/maomao-dictation/raw/a69f10668f8f7f975a50cf842ce123f9f1f01ccc/SHA256SUMS.txt) · [License](https://github.com/shanheyiqiu01-ops/maomao-dictation/raw/a69f10668f8f7f975a50cf842ce123f9f1f01ccc/LICENSE.txt)

## Install / first launch

Requirements: Windows 10 version 1903 or later or Windows 11 (x64), .NET Framework 4.8+, Bluetooth LE, Xiaomi RC003, and WeType for voice input.
1. Download **`MaoMaoDictation-3.1.2-win-x64.exe`** from the download links above and launch it, or extract the ZIP and double-click the included executable. The build is unsigned; verify the published SHA-256 before running. No driver or third-party input method is bundled.
2. Click **一键准备** (One-click setup). Pair the remote in Windows Bluetooth settings by holding Home + Menu, then click **一键注册** (Register) to bind it and optionally install a desktop shortcut.
3. Select WeType with Win + Space and verify its global voice-input shortcut. The default is Ctrl + Shift + Win; change the app mapping if necessary. Choose the correct physical microphone in WeType.
4. Open **听写自检** (Dictation self-check) and test. Tap the remote's voice key to start/stop dictation in the current text field.

The app itself is the portable setup executable; step 2 is an explicit user-controlled registration, not a silent install. Enhanced keys may require separate Windows administrator consent. Quit conflicting remappers that use the same remote before testing.

## Default mappings

| Remote key | Default action |
|---|---|
| Voice | Toggle dictation |
| + / − | Copy / paste |
| Long + | Up |
| Back | Backspace |

## Privacy, permissions and limitations

- The utility sends Windows shortcuts; it does not implement speech recognition or guarantee offline recognition. WeType is a separate third-party service with its own privacy policy and network behavior.
- The optional enhanced-key helper reads Windows Bluetooth diagnostic events. Other Bluetooth events may briefly be visible to the diagnostic process; it forwards the bound remote's key/connection state, not raw logs. It does not store or upload those raw events.
- Long-term enhanced mode explicitly asks for administrator consent and creates an on-demand task for a restricted helper. No driver, firmware changes, or system logging changes are installed. Basic functions are available without enhanced mode.
- To remove the optional helper, use **连接 → 撤销长期授权** (Connection → Revoke long-term authorization). Then use **一键准备 → 撤销注册** (Setup → Unregister). This leaves Bluetooth pairing and personal key mappings in place.
- Supported hardware and Bluetooth diagnostics vary by machine. Offline tests do not establish end-to-end microphone, Bluetooth, or transcription performance.

## Build from source

Use Windows x64 with .NET Framework 4.8 and built-in Windows metadata. From the repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File ".\源码\Build.ps1" -Check
.\源码\一键打包.exe
```

The first command compiles the app and its optional helper and runs the isolated offline checks. The second produces the distributable ZIP, including the executable, Chinese setup guide and MIT license. The release was rebuilt on Windows with 24 + 113 offline assertions passing and zero layout warnings. Add `-Pictures` to the build command to render simulated UI screenshots. The executable's internal installed name remains `小米点按听写.exe` for compatibility with prior installs.

## Project scope

This public distribution is based on the existing 3.1.2 implementation. It includes C# source, local build scripts, offline tests, the app mascot, and a neutral schematic remote-control illustration. Actual hardware/voice tests must be run on a compatible Windows PC. No private settings, raw captures, device IDs, or user data are included.

## License

MIT for the project code and included original assets. Windows, Xiaomi/RC003 and WeType are referenced for compatibility only; their trademarks and proprietary software remain their respective owners' property. This project is not affiliated with Microsoft, Xiaomi or Tencent.


