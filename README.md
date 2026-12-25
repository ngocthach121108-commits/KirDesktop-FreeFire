# Kir Desktop — Free Fire Edition

Kir Desktop is a Windows screen receiver for an iPhone ReplayKit broadcast. The Windows app displays the incoming screen, reports stream FPS/resolution, and draws an optional visual-only Free Fire key layout.

> This repository is source code, not a pre-verified installer. The Windows app requires .NET 8 to build. The iOS host app and Broadcast Upload Extension require Xcode, an Apple Developer signing team, and matching App Group identifiers.

## Current capabilities

### Windows 11 x64
- WPF/.NET 8 desktop interface with RGB-style dark theme.
- TCP/JPEG receiver on a configurable port (default `47821`).
- Live preview, measured FPS, frame dimensions, connected-client status.
- Active IPv4 adapter selection and copy/refresh controls.
- Single broadcaster at a time; rejects extra clients.
- Frame length/JPEG signature checks and a 16 MiB frame limit.
- Bounded UI frame queue behavior to avoid a growing dispatcher backlog.
- Persistent port/overlay settings under `%LOCALAPPDATA%\KirDesktop\settings.json`.
- Editable JSON visual layout profile, event log export/clear, and diagnostics.

### iPhone
- SwiftUI host-app source under `iOS/KirHost`.
- ReplayKit Broadcast Upload Extension source under `iOS/KirBroadcast`.
- App Group settings pass the Windows IPv4 address and TCP port to the extension.
- JPEG frames are length-prefixed with a 4-byte unsigned big-endian byte count.
- Sender keeps only the newest waiting frame to reduce latency when Wi-Fi is congested.

## Build Windows app

Requirements: Windows 10/11 x64 and the .NET 8 SDK.

1. Open PowerShell in `Windows`.
2. Run `dotnet build .\KirDesktop\KirDesktop.csproj -c Release` for a framework-dependent build.
3. Or run `Set-ExecutionPolicy -Scope Process Bypass` then `./build-release.ps1` for a self-contained single-file x64 publish.
4. The published executable and profile folder are written to `Windows/publish`.

Optional firewall helper: run `Windows/allow-firewall-private.ps1` from an elevated PowerShell window. It creates an inbound TCP rule limited to the Private profile. Remove it with `Windows/remove-firewall-rule.ps1`. Do not expose the receiver port to the public internet.

## Build iOS host app + extension in Xcode

A signed `.ipa` cannot be generated from Windows. Complete these steps on a Mac with a compatible Xcode version:

1. Create an iOS App project named `KirBroadcast` (SwiftUI) and add `iOS/KirHost/KirBroadcastApp.swift` to the app target.
2. Add a **Broadcast Upload Extension** target. Add `iOS/KirBroadcast/SampleHandler.swift` to that extension target.
3. Copy the matching example plist keys from `iOS/KirHost/Info.plist.example` and `iOS/KirBroadcast/Info.plist.example` into each target's Info settings. Ensure the extension principal class is `$(PRODUCT_MODULE_NAME).SampleHandler`.
4. Replace `group.com.example.kirdesktop` in both Swift files with one App Group identifier created for your Apple Developer team. Enable that same App Group capability for both targets.
5. Set `KirBroadcastExtensionBundleIdentifier` in the host app Info.plist to the extension's exact bundle identifier. Set the `preferredExtension` to that same identifier.
6. Set a unique bundle identifier for each target and select your Apple Development team for signing.
7. Add `NSLocalNetworkUsageDescription` to the host app Info.plist. Run on a real iPhone; local-network broadcast behavior should be verified on the target iOS version.

The source files are integration-ready examples, not a generated Xcode project. Provisioning profiles, signing certificates, App Store distribution, and device testing are intentionally not fabricated.

## Connect the iPhone

1. Connect the PC and iPhone to the same trusted Wi-Fi network.
2. Start Kir Desktop's receiver. Choose the active Wi-Fi adapter address shown in the app and note the TCP port.
3. If Windows Firewall prompts, allow the app only on Private networks. The included helper script can create a private-profile-only rule.
4. Open Kir Broadcast on iPhone, enter the PC IPv4 and port, and save.
5. Tap the system broadcast control, select Kir Broadcast, and start broadcasting.
6. Stop broadcasting from the iOS system broadcast UI.

## Protocol

Each frame is sent as:

- 4 bytes: unsigned JPEG payload length, network byte order (big-endian).
- N bytes: JPEG payload.

The receiver accepts payloads from 4 bytes through 16 MiB. It is a local-network receiver and has no authentication or encryption; use only on a trusted private network. Do not port-forward it or expose it to the internet.

## Explicit limitations

- **USB-C data transport is not implemented.** A cable connected for charging does not mean screen data is travelling over USB. A genuine USB route requires a separately engineered and tested Apple-device transport/forwarding component.
- **The key layout is visual only.** It does not inject keyboard, mouse, or touch events into Free Fire. This app does not bypass iOS protections, game protections, or anti-cheat systems.
- **No 60 FPS guarantee.** Actual frame rate depends on ReplayKit, encoding cost, Wi-Fi quality, iPhone thermal state, and Windows decoding/rendering.
- **No end-to-end encryption or pairing authentication.** Keep the receiver on a trusted LAN. Do not use it on public Wi-Fi.
- **No Windows build was executed in the authoring environment.** Compile and test on a Windows machine with .NET 8 before daily use.
