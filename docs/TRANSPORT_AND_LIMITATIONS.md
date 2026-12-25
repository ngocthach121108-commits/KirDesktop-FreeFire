# Transport architecture and limitations

## Current Wi-Fi transport

The iOS ReplayKit Broadcast Upload Extension opens a TCP connection to the Windows receiver. Each JPEG frame is prefixed with a 4-byte unsigned big-endian payload length. The Windows app validates the frame size and JPEG markers before decoding. Only one broadcaster is accepted at a time.

The sender keeps at most one pending frame while a previous send is in progress. This favors low latency over delivering every frame when the network is congested. The receiver also avoids queuing a backlog of UI render operations.

## Security

This prototype has no pairing/authentication handshake and no transport encryption. It must remain on a trusted private LAN. Do not port-forward the port, expose it to the public internet, or use it on untrusted public Wi-Fi. The optional Windows Firewall script limits inbound access to the Private firewall profile.

## USB-C

USB-C charging/data capability does not provide a generic TCP channel to an iOS app. A USB transport is not implemented. Do not describe this project as USB screen mirroring until a dedicated Apple-device transport bridge is implemented and validated on the target hardware and iOS release.

## Game input

The Free Fire labels are a visual reference overlay only. There is no keyboard/mouse-to-touch injection, game memory access, anti-cheat bypass, or gameplay automation.

## Performance

The measured FPS is the rate at which the Windows UI receives and renders frames, not a promise of the iPhone's capture frame rate. ReplayKit, JPEG encoding, Wi-Fi throughput, Windows decoding, and thermal conditions all affect the result.
