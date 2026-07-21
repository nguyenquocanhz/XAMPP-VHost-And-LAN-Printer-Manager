# 🛠️ XAMPP Virtual Host & LAN Printer Server Manager (Portable WPF)

Bộ công cụ **Single-File Portable Executable** phát triển bằng **.NET 10 WPF & WinUI 3 Fluent Dark Design** giúp tự động hóa quản lý hệ thống Web Server XAMPP, chứng chỉ SSL HTTPS, chia sẻ máy in mạng LAN / Domain Join và sửa lỗi kết nối mạng.

---

## 📦 Danh sách Các Ứng dụng Portable (Single-File EXE)

| Ứng dụng | File Executable | Chức năng chính |
| :--- | :--- | :--- |
| **XAMPP VHost & SSL Manager** | `XAMPP-VHost-Manager.exe` | Quản lý Virtual Hosts Apache, tự động cấp SSL HTTPS, kích hoạt Public Web qua Cloudflare Tunnel |
| **LAN Printer & Network Manager** | `LAN-Printer-Manager.exe` | Quản lý đa máy in, 1-Click chia sẻ LAN/Domain, quét tự động dải IP máy in, sửa lỗi Cisco & Wi-Fi AP Isolation |

---

## 🌟 1. XAMPP Virtual Host & SSL Manager

### Features
* **Virtual Host Engine**: Tự động đọc và ghi cấu hình `<VirtualHost>` trong `httpd-vhosts.conf` và bản ghi Windows `hosts`.
* **SSL Certificate Generator**: Tự động tạo chứng chỉ SSL HTTPS RSA 2048-bit bằng OpenSSL cho từng domain local (Ví dụ: `ekyc.cc`, `mysite.test`).
* **Service Status & Restart**: Bật/Tắt và Restart Apache / MySQL trực tiếp từ ứng dụng.
* **Cloudflare Tunnel**: Kích hoạt Public Link HTTPS ra ngoài Internet cho đồng nghiệp/khách hàng truy cập từ xa.

---

## 🖨️ 2. LAN Printer Server & Network Manager

### Features
* **Quản lý Đa Máy in Cục bộ**: Quét danh sách máy in cắm USB/LAN trên máy chủ.
* **1-Click Chia sẻ Mạng**: Bật/Tắt chia sẻ máy in qua mạng LAN hoặc Active Directory Domain với quyền `Everyone` / `Domain Users`.
* **Gỡ bỏ Máy in**: Gỡ và hủy liên kết máy in lỗi/offline khỏi hệ thống trong 1 giây.
* **Kết nối Máy in Mạng**:
  - Kết nối qua Máy chủ Print Server (`\\192.168.100.194\Xprinter_LBP2900_Share`).
  - Kết nối máy in IP độc lập qua cổng Standard TCP/IP Port (`RAW 9100` / `IPP 631`).
* **Bộ quét Tự động LAN Scanner**: Quét toàn bộ dải IP `192.168.100.1-254` và tự động truy vấn tên máy in chia sẻ qua `net view`.
* **Sửa lỗi Windows Security**: 1-Click sửa lỗi RPC Spooler `0x0000011b` và tắt `Point and Print Restriction` đòi hỏi mật khẩu Admin.

---

## 🚀 Công nghệ & Đóng gói (Tech Stack)

* **Framework**: .NET 10.0 Windows (WPF & WinUI 3 Fluent Token)
* **Packaging**: `PublishSingleFile=true`, `IncludeAllContentForSelfExtract=true` (100% Single File Executable)
* **Architecture**: x64 Single Executable
* **Dependencies**: `System.Management` (WMI Query Engine)

---

## 👤 Author
Developed for **nguyenquocanhz** (`cuibapvh4@gmail.com`)
