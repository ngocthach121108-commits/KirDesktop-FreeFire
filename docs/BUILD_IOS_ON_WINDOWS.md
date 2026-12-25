# Build & Cài App iOS (`KirBroadcast`) Khi Chỉ Có Windows (Không Cần Mac)

Dự án đã được cấu hình sẵn **XcodeGen** ([`iOS/project.yml`](../iOS/project.yml)) và **GitHub Actions** ([`.github/workflows/build-ios.yml`](../.github/workflows/build-ios.yml)) để tự động biên dịch file `.ipa` trên cloud macOS miễn phí.

## Bước 1: Đưa code lên GitHub và Build `.ipa`
1. Tạo một repository mới trên GitHub (Public hoặc Private đều được) và push toàn bộ thư mục dự án `KirDesktop_FreeFire` lên nhánh `main`.
2. Trên GitHub, vào tab **Actions** → chọn workflow **Build iOS KirBroadcast IPA** → bấm **Run workflow**.
   - Nếu dùng tài khoản Apple Developer trả phí: điền đúng `bundle_id` và `app_group` đã đăng ký.
   - Nếu dùng Apple ID miễn phí + Sideloadly: giữ nguyên mặc định (`com.kirdesktop.app` và `group.com.kirdesktop.shared`).
3. Chờ workflow chạy xong (~2–3 phút), tải artifact **`KirBroadcast-unsigned-ipa`** về máy Windows và giải nén để lấy file `KirBroadcast-unsigned.ipa`.

## Bước 2: Cài `.ipa` lên iPhone từ Windows
1. Tải **Sideloadly** (hoặc **AltStore**) trên Windows và cắm iPhone qua cáp USB.
2. Mở Sideloadly, kéo file `KirBroadcast-unsigned.ipa` vào, nhập Apple ID của bạn và bấm **Start**.
   - *Lưu ý quan trọng về App Group / Extension:* ReplayKit Broadcast Upload Extension yêu cầu **Host App** và **Extension** dùng chung **App Group**. Với Apple ID miễn phí, Sideloadly đôi khi không cấp quyền App Group tùy chỉnh (nên màn hình broadcast có thể báo lỗi App Group). Nếu gặp giới hạn này từ Apple, bạn cần tài khoản Apple Developer trả phí hoặc dùng chứng chỉ ký hỗ trợ App Groups.
3. Trên iPhone: vào **Cài đặt → Cài đặt chung → Quản lý VPN & Thiết bị** để **Tin cậy (Trust)** chứng chỉ vừa cài.

## Bước 3: Kết nối với Windows (`KirDesktop.exe`)
1. Đảm bảo iPhone và PC Windows dùng **chung một mạng Wi-Fi**.
2. Chạy [`Windows/publish/KirDesktop.exe`](../Windows/publish/KirDesktop.exe), chọn đúng card mạng Wi-Fi, bấm **START RECEIVER**.
3. Nếu Windows Firewall chặn cổng `47821`, chạy PowerShell (Run as Administrator) với script [`Windows/allow-firewall-private.ps1`](../Windows/allow-firewall-private.ps1).
4. Mở **Kir Broadcast** trên iPhone → nhập địa chỉ IPv4 hiện trên PC → bấm **Test PC Connection** (và chọn **Allow** khi iOS hỏi quyền Local Network).
5. Khi báo thành công, bấm biểu tượng **Broadcast**, chọn **Kir Broadcast** và bắt đầu phát.
