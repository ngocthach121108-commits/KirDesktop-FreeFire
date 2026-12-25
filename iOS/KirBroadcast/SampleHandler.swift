import ReplayKit
import Network
import CoreImage
import ImageIO
import UniformTypeIdentifiers

/// Broadcast Upload Extension. The companion app stores hostIPv4 and hostPort
/// in the shared App Group before the user starts the system broadcast picker.
final class SampleHandler: RPBroadcastSampleHandler {
    private let appGroup = "group.com.kirdesktop.shared"
    private let networkQueue = DispatchQueue(label: "kir.broadcast.network")
    private let ciContext = CIContext(options: [
        .useSoftwareRenderer: false,
        .cacheIntermediates: false
    ])
    private var connection: NWConnection?
    private var isReady = false
    private var isSending = false
    private var pendingPacket: Data?
    private var hasFinished = false
    private var lastFrameTimestamp: CFTimeInterval = 0
    private let minFrameInterval: CFTimeInterval = 1.0 / 35.0 // Cap ~35fps to stay under ReplayKit's 50MB RAM limit

    override func broadcastStarted(withSetupInfo setupInfo: [String : NSObject]?) {
        guard let defaults = UserDefaults(suiteName: appGroup) else {
            finish(with: "App Group (\(appGroup)) is not configured. Check the host app and extension entitlements.", code: 1)
            return
        }
        let host = (defaults.string(forKey: "hostIPv4") ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        let storedPort = defaults.integer(forKey: "hostPort")
        let portValue = storedPort == 0 ? 47821 : storedPort
        guard !host.isEmpty, (1024...65535).contains(portValue), let portRaw = UInt16(exactly: portValue), let port = NWEndpoint.Port(rawValue: portRaw) else {
            finish(with: "Enter the Windows PC IPv4 address and a valid port in Kir Broadcast first.", code: 2)
            return
        }

        let params = NWParameters.tcp
        params.allowLocalEndpointReuse = true
        let connection = NWConnection(host: NWEndpoint.Host(host), port: port, using: params)
        self.connection = connection
        connection.stateUpdateHandler = { [weak self] state in
            guard let self else { return }
            switch state {
            case .ready:
                self.networkQueue.async { self.isReady = true }
            case .failed(let error):
                self.finish(with: "Connection failed: \(error.localizedDescription)", code: 3)
            case .cancelled:
                break
            default:
                break
            }
        }
        connection.start(queue: networkQueue)
    }

    override func broadcastPaused() { }
    override func broadcastResumed() { }

    override func broadcastFinished() {
        connection?.cancel()
        connection = nil
        networkQueue.sync {
            isReady = false
            isSending = false
            pendingPacket = nil
        }
    }

    override func processSampleBuffer(_ sampleBuffer: CMSampleBuffer,
                                      with sampleBufferType: RPSampleBufferType) {
        guard sampleBufferType == .video, !hasFinished else { return }

        let now = CACurrentMediaTime()
        if now - lastFrameTimestamp < minFrameInterval { return }
        lastFrameTimestamp = now

        guard let imageBuffer = CMSampleBufferGetImageBuffer(sampleBuffer) else { return }

        // Autoreleasepool is critical in ReplayKit extensions (50 MB memory cap).
        let packetData: Data? = autoreleasepool {
            var ciImage = CIImage(cvPixelBuffer: imageBuffer)
            let extent = ciImage.extent
            let maxDimension: CGFloat = 1280.0
            let longestSide = max(extent.width, extent.height)
            if longestSide > maxDimension {
                let scale = maxDimension / longestSide
                ciImage = ciImage.transformed(by: CGAffineTransform(scaleX: scale, y: scale))
            }

            guard let cgImage = ciContext.createCGImage(ciImage, from: ciImage.extent) else { return nil }
            let jpegData = NSMutableData()
            guard let destination = CGImageDestinationCreateWithData(jpegData, UTType.jpeg.identifier as CFString, 1, nil) else { return nil }
            CGImageDestinationAddImage(destination, cgImage, [kCGImageDestinationLossyCompressionQuality: 0.62] as CFDictionary)
            guard CGImageDestinationFinalize(destination) else { return nil }

            let payload = jpegData as Data
            guard payload.count >= 4, payload.count <= 16 * 1024 * 1024 else { return nil }

            var size = UInt32(payload.count).bigEndian
            var packet = Data(bytes: &size, count: 4)
            packet.append(payload)
            return packet
        }

        guard let packet = packetData else { return }

        // Keep only the newest waiting frame to avoid backlog when Wi-Fi is congested.
        networkQueue.async { [weak self] in
            guard let self, self.isReady, !self.hasFinished else { return }
            if self.isSending {
                self.pendingPacket = packet
            } else {
                self.send(packet)
            }
        }
    }

    private func send(_ packet: Data) {
        guard let connection, isReady, !hasFinished else { return }
        isSending = true
        connection.send(content: packet, completion: .contentProcessed { [weak self] error in
            guard let self else { return }
            self.networkQueue.async {
                if let error {
                    self.finish(with: "Frame transmission failed: \(error.localizedDescription)", code: 4)
                    return
                }
                self.isSending = false
                if let newest = self.pendingPacket {
                    self.pendingPacket = nil
                    self.send(newest)
                }
            }
        })
    }

    private func finish(with message: String, code: Int) {
        guard !hasFinished else { return }
        hasFinished = true
        connection?.cancel()
        connection = nil
        finishBroadcastWithError(NSError(domain: "KirDesktop", code: code,
            userInfo: [NSLocalizedDescriptionKey: message]))
    }
}
