import SwiftUI
import ReplayKit
import Network
import UIKit

@main
struct KirBroadcastApp: App {
    var body: some Scene {
        WindowGroup { ContentView() }
    }
}

struct ContentView: View {
    @AppStorage("kir.host") private var host = "192.168.1.100"
    @AppStorage("kir.port") private var port = "47821"
    @State private var status = "Enter the PC IPv4 address shown in Kir Desktop."
    @State private var isTesting = false
    private let appGroup = "group.com.kirdesktop.shared"

    var body: some View {
        NavigationStack {
            Form {
                Section("Windows Receiver") {
                    TextField("PC IPv4 address", text: $host)
                        .textInputAutocapitalization(.never)
                        .autocorrectionDisabled()
                        .keyboardType(.decimalPad)
                    TextField("TCP port", text: $port)
                        .keyboardType(.numberPad)
                    Button("Save connection settings") { saveSettings() }
                    Button(isTesting ? "Testing connection..." : "Test PC Connection") {
                        testConnection()
                    }
                    .disabled(isTesting)
                }
                Section("Broadcast") {
                    BroadcastPicker(preferredExtension: Bundle.main.object(forInfoDictionaryKey: "KirBroadcastExtensionBundleIdentifier") as? String ?? "com.kirdesktop.app.broadcast")
                        .frame(height: 52)
                    Text("1. Tap 'Test PC Connection' first to allow Local Network access.\n2. Tap the broadcast icon above, select Kir Broadcast, and start.")
                        .font(.footnote)
                        .foregroundStyle(.secondary)
                }
                Section("Status") {
                    Text(status)
                        .font(.footnote)
                }
            }
            .navigationTitle("Kir Broadcast")
            .onAppear { saveSettings() }
        }
    }

    private func saveSettings() {
        let trimmedHost = host.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let portNumber = Int(port), (1024...65535).contains(portNumber), !trimmedHost.isEmpty else {
            status = "Check the PC IPv4 address and port (1024–65535)."
            return
        }
        guard let defaults = UserDefaults(suiteName: appGroup) else {
            status = "App Group (\(appGroup)) unavailable. Check entitlements when signing."
            return
        }
        defaults.set(trimmedHost, forKey: "hostIPv4")
        defaults.set(portNumber, forKey: "hostPort")
        status = "Saved \(trimmedHost):\(portNumber). Start the receiver on Windows before broadcasting."
    }

    private func testConnection() {
        saveSettings()
        let trimmedHost = host.trimmingCharacters(in: .whitespacesAndNewlines)
        guard let portNumber = Int(port), let portRaw = UInt16(exactly: portNumber), let nwPort = NWEndpoint.Port(rawValue: portRaw) else {
            return
        }
        isTesting = true
        status = "Connecting to \(trimmedHost):\(portNumber)..."

        let conn = NWConnection(host: NWEndpoint.Host(trimmedHost), port: nwPort, using: .tcp)
        conn.stateUpdateHandler = { state in
            DispatchQueue.main.async {
                switch state {
                case .ready:
                    status = "Success! Windows PC is reachable at \(trimmedHost):\(portNumber)."
                    isTesting = false
                    conn.cancel()
                case .failed(let err):
                    status = "Failed: \(err.localizedDescription). Check Wi-Fi, IP, and Windows Firewall."
                    isTesting = false
                    conn.cancel()
                case .waiting(let err):
                    status = "Waiting (\(err.localizedDescription)). Is KirDesktop.exe receiver started?"
                default:
                    break
                }
            }
        }
        conn.start(queue: DispatchQueue.global(qos: .userInitiated))

        DispatchQueue.main.asyncAfter(deadline: .now() + 5) {
            if isTesting {
                isTesting = false
                conn.cancel()
                status = "Timed out after 5s. Ensure KirDesktop.exe is listening and Private Firewall allows TCP \(portNumber)."
            }
        }
    }
}

struct BroadcastPicker: UIViewRepresentable {
    let preferredExtension: String
    func makeUIView(context: Context) -> RPSystemBroadcastPickerView {
        let picker = RPSystemBroadcastPickerView(frame: .zero)
        picker.preferredExtension = preferredExtension
        picker.showsMicrophoneButton = false
        return picker
    }
    func updateUIView(_ uiView: RPSystemBroadcastPickerView, context: Context) {
        uiView.preferredExtension = preferredExtension
    }
}
