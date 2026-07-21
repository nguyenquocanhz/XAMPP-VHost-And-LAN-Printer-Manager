using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LANPrinterManager
{
    public class PrinterModel
    {
        public string Name { get; set; } = string.Empty;
        public string ShareName { get; set; } = string.Empty;
        public string PortName { get; set; } = string.Empty;
        public bool IsShared { get; set; }
        public bool IsDefault { get; set; }

        public string ShareBadgeText => IsShared ? "🔒 SHARED" : "🚫 PRIVATE";
        public Brush ShareBadgeBg => (Brush)(new BrushConverter().ConvertFrom(IsShared ? "#102A20" : "#2D1A1A")!);
        public Brush ShareBadgeFg => (Brush)(new BrushConverter().ConvertFrom(IsShared ? "#34D399" : "#FCA5A5")!);

        public string DefaultBadgeText => IsDefault ? "⭐ DEFAULT" : "—";
        public Brush DefaultBadgeBg => (Brush)(new BrushConverter().ConvertFrom(IsDefault ? "#1E3A2B" : "#161A26")!);
        public Brush DefaultBadgeFg => (Brush)(new BrushConverter().ConvertFrom(IsDefault ? "#4ADE80" : "#64748B")!);
    }

    public class DiscoveredPrinterModel
    {
        public string IPAddress { get; set; } = string.Empty;
        public string Hostname { get; set; } = string.Empty;
        public string ShareName { get; set; } = string.Empty;
        public string PortInfo { get; set; } = string.Empty;
        public string Latency { get; set; } = string.Empty;
    }

    public partial class MainWindow : Window
    {
        private ObservableCollection<PrinterModel> _allPrinters = new();
        private ObservableCollection<PrinterModel> _filteredPrinters = new();
        private ObservableCollection<DiscoveredPrinterModel> _discoveredPrinters = new();

        public MainWindow()
        {
            InitializeComponent();
            DgLocalPrinters.ItemsSource = _filteredPrinters;
            DgDiscoveredPrinters.ItemsSource = _discoveredPrinters;

            RefreshNetworkInfoAsync();
            RefreshPrintersListAsync();
        }

        private static string EscapePs(string str) => str.Replace("'", "''");

        #region Network Info & Scanning

        private async void RefreshNetworkInfoAsync()
        {
            await Task.Run(() =>
            {
                try
                {
                    var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled = True");
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        string[] ips = (string[])obj["IPAddress"];
                        string[] gateways = (string[])obj["DefaultIPGateway"];

                        if (ips != null && ips.Length > 0)
                        {
                            string localIp = ips[0];
                            if (localIp.StartsWith("169.254") || localIp == "127.0.0.1") continue;

                            string gw = gateways != null && gateways.Length > 0 ? gateways[0] : "Không có Gateway";

                            Dispatcher.Invoke(() =>
                            {
                                TxtHeaderLocalIP.Text = localIp;
                                TxtHeaderRouterIP.Text = gw;
                            });
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() => SetStatus($"Lỗi đọc mạng: {ex.Message}"));
                }
            });
        }

        #endregion

        #region Local Printers Management

        private async void RefreshPrintersListAsync()
        {
            SetStatus("Đang cập nhật danh sách máy in...");
            await Task.Run(() =>
            {
                var printers = new List<PrinterModel>();
                var comboItems = new List<string>();

                try
                {
                    var searcher = new ManagementObjectSearcher("SELECT * FROM Win32_Printer");
                    foreach (ManagementObject obj in searcher.Get())
                    {
                        string name = obj["Name"]?.ToString() ?? "";
                        string shareName = obj["ShareName"]?.ToString() ?? "Không chia sẻ";
                        string portName = obj["PortName"]?.ToString() ?? "";
                        bool isShared = Convert.ToBoolean(obj["Shared"]);
                        bool isDefault = Convert.ToBoolean(obj["Default"]);

                        printers.Add(new PrinterModel
                        {
                            Name = name,
                            ShareName = isShared ? shareName : "Tắt chia sẻ",
                            PortName = portName,
                            IsShared = isShared,
                            IsDefault = isDefault
                        });

                        comboItems.Add(name);
                    }
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() => SetStatus($"Lỗi đọc danh sách máy in: {ex.Message}"));
                }

                Dispatcher.Invoke(() =>
                {
                    _allPrinters.Clear();
                    CboPrinters.Items.Clear();

                    foreach (var p in printers) _allPrinters.Add(p);
                    foreach (var c in comboItems) CboPrinters.Items.Add(c);

                    if (CboPrinters.Items.Count > 0) CboPrinters.SelectedIndex = 0;
                    ApplySearchFilter();
                    SetStatus($"Đã tải {_allPrinters.Count} máy in cục bộ.");
                });
            });
        }

        private void BtnOpenAddSharePanel_Click(object sender, RoutedEventArgs e)
        {
            PanelAddShare.Visibility = PanelAddShare.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        }

        private void BtnCloseAddSharePanel_Click(object sender, RoutedEventArgs e)
        {
            PanelAddShare.Visibility = Visibility.Collapsed;
        }

        private async void BtnSubmitAddShare_Click(object sender, RoutedEventArgs e)
        {
            string printerName = CboPrinters.SelectedItem?.ToString() ?? "";
            string shareName = TxtNewShareName.Text.Trim();
            int permIndex = CboPermission.SelectedIndex;

            if (string.IsNullOrEmpty(printerName) || string.IsNullOrEmpty(shareName))
            {
                MessageBox.Show("Vui lòng chọn Máy in và Nhập Tên Chia Sẻ Mạng!", "Lỗi nhập liệu", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SetStatus($"Đang kích hoạt chia sẻ cho '{printerName}' với tên '{shareName}'...");
            await Task.Run(() =>
            {
                try
                {
                    string escPrinter = EscapePs(printerName);
                    string escShare = EscapePs(shareName);
                    string script = $"Set-Printer -Name '{escPrinter}' -Shared $true -ShareName '{escShare}'";

                    if (permIndex == 1) // Domain Users
                    {
                        script += $"; Set-Printer -Name '{escPrinter}' -PermissionSDDL 'O:BAG:DUD:(A;OICI;0x20004;;;DU)' -ErrorAction SilentlyContinue";
                    }

                    ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                    var p = Process.Start(psi);
                    p?.WaitForExit();

                    Dispatcher.Invoke(() =>
                    {
                        RefreshPrintersListAsync();
                        PanelAddShare.Visibility = Visibility.Collapsed;
                        SetStatus($"Đã chia sẻ thành công máy in '{printerName}' với tên chia sẻ '{shareName}'.");
                        MessageBox.Show($"Đã kích hoạt chia sẻ máy in '{printerName}' qua mạng LAN/Domain với tên '{shareName}' thành công!", "Thành công", MessageBoxButton.OK, MessageBoxImage.Information);
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() => MessageBox.Show($"Lỗi kích hoạt chia sẻ máy in: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                }
            });
        }

        private void ApplySearchFilter()
        {
            _filteredPrinters.Clear();
            string query = TxtSearchPrinter.Text.Trim().ToLower();
            foreach (var p in _allPrinters)
            {
                if (string.IsNullOrEmpty(query) || p.Name.ToLower().Contains(query) || p.ShareName.ToLower().Contains(query))
                {
                    _filteredPrinters.Add(p);
                }
            }
        }

        private void TxtSearchPrinter_TextChanged(object sender, TextChangedEventArgs e)
        {
            ApplySearchFilter();
        }

        private void BtnRefreshPrinters_Click(object sender, RoutedEventArgs e)
        {
            RefreshNetworkInfoAsync();
            RefreshPrintersListAsync();
        }

        private async void BtnRestartSpooler_Click(object sender, RoutedEventArgs e)
        {
            SetStatus("Đang khởi động lại Print Spooler Service...");
            await Task.Run(() =>
            {
                try
                {
                    ProcessStartInfo psi = new("powershell", "-NoProfile -Command \"Restart-Service -Name Spooler -Force\"") { CreateNoWindow = true, UseShellExecute = false };
                    var p = Process.Start(psi);
                    p?.WaitForExit();

                    Dispatcher.Invoke(() =>
                    {
                        SetStatus("Đã khởi động lại Print Spooler Service thành công.");
                        MessageBox.Show("Đã restart Print Spooler Service thành công!", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() => MessageBox.Show($"Lỗi restart Spooler: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                }
            });
        }

        private async void BtnToggleShare_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is PrinterModel printer)
            {
                SetStatus($"Đang thay đổi trạng thái chia sẻ cho '{printer.Name}'...");
                await Task.Run(() =>
                {
                    try
                    {
                        bool newShared = !printer.IsShared;
                        string escPrinter = EscapePs(printer.Name);
                        string shareName = string.IsNullOrEmpty(printer.ShareName) || printer.ShareName == "Tắt chia sẻ" ? printer.Name.Replace(" ", "_") : printer.ShareName;
                        string escShare = EscapePs(shareName);

                        string script = newShared ? $"Set-Printer -Name '{escPrinter}' -Shared $true -ShareName '{escShare}'" : $"Set-Printer -Name '{escPrinter}' -Shared $false";

                        ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                        var p = Process.Start(psi);
                        p?.WaitForExit();

                        Dispatcher.Invoke(() =>
                        {
                            RefreshPrintersListAsync();
                            SetStatus($"Đã thay đổi chia sẻ máy in '{printer.Name}'.");
                        });
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.Invoke(() => MessageBox.Show($"Lỗi đổi trạng thái chia sẻ: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                    }
                });
            }
        }

        private async void BtnSetDefault_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is PrinterModel printer)
            {
                SetStatus($"Đang đặt '{printer.Name}' làm máy in mặc định...");
                await Task.Run(() =>
                {
                    try
                    {
                        string escPrinter = EscapePs(printer.Name);
                        string script = $"$p = Get-WmiObject Win32_Printer | Where-Object {{ $_.Name -eq '{escPrinter}' }}; if ($p) {{ $p.SetDefaultPrinter() }}";

                        ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                        var p = Process.Start(psi);
                        p?.WaitForExit();

                        Dispatcher.Invoke(() =>
                        {
                            RefreshPrintersListAsync();
                            SetStatus($"Đã đặt '{printer.Name}' làm máy in mặc định thành công.");
                        });
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.Invoke(() => MessageBox.Show($"Lỗi đặt máy in mặc định: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                    }
                });
            }
        }

        private async void BtnTestPrint_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is PrinterModel printer)
            {
                SetStatus($"Đang gửi lệnh in thử tới '{printer.Name}'...");
                await Task.Run(() =>
                {
                    try
                    {
                        string escPrinter = EscapePs(printer.Name);
                        string script = $"$p = Get-WmiObject Win32_Printer | Where-Object {{ $_.Name -eq '{escPrinter}' }}; `$p.PrintTestPage()";
                        ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                        Process.Start(psi);

                        Dispatcher.Invoke(() => SetStatus($"Đã gửi trang in thử tới '{printer.Name}'."));
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.Invoke(() => MessageBox.Show($"Lỗi in thử: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                    }
                });
            }
        }

        private async void BtnPrintPdfTest_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is PrinterModel printer)
            {
                var dlg = new Microsoft.Win32.OpenFileDialog
                {
                    Title = "Chọn File PDF để In thử",
                    Filter = "PDF Files (*.pdf)|*.pdf|All Files (*.*)|*.*",
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads"
                };

                if (dlg.ShowDialog() != true) return;

                string pdfPath = dlg.FileName;
                string escPrinter = EscapePs(printer.Name);
                SetStatus($"Đang gửi file PDF '{System.IO.Path.GetFileName(pdfPath)}' tới máy in '{printer.Name}'...");

                await Task.Run(() =>
                {
                    try
                    {
                        // Tìm đường dẫn Edge hoặc Chrome
                        string browserPath = "";
                        string[] candidates = new[]
                        {
                            @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                            @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
                            @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                            @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe"
                        };
                        foreach (var c in candidates)
                        {
                            if (System.IO.File.Exists(c)) { browserPath = c; break; }
                        }

                        if (string.IsNullOrEmpty(browserPath))
                        {
                            // Fallback: dùng PowerShell Out-Printer với nội dung text
                            string script = $"Get-Content '{pdfPath}' | Out-Printer -Name '{escPrinter}'";
                            ProcessStartInfo psi2 = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                            var p2 = Process.Start(psi2);
                            p2?.WaitForExit();
                        }
                        else
                        {
                            // In PDF qua trình duyệt headless (không mở cửa sổ)
                            string args = $"--headless --disable-gpu --print-to-printer=\"{printer.Name}\" \"{pdfPath}\"";
                            ProcessStartInfo psi = new(browserPath, args) { CreateNoWindow = true, UseShellExecute = false };
                            var p = Process.Start(psi);
                            p?.WaitForExit(15000);
                        }

                        Dispatcher.Invoke(() =>
                        {
                            SetStatus($"Đã gửi file PDF tới máy in '{printer.Name}' thành công.");
                            MessageBox.Show($"Đã gửi file PDF '{System.IO.Path.GetFileName(pdfPath)}' tới máy in '{printer.Name}' thành công!", "In PDF", MessageBoxButton.OK, MessageBoxImage.Information);
                        });
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.Invoke(() => MessageBox.Show($"Lỗi in PDF: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                    }
                });
            }
        }

        private async void BtnClearQueue_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is PrinterModel printer)
            {
                SetStatus($"Đang dọn dẹp hàng đợi in của '{printer.Name}'...");
                await Task.Run(() =>
                {
                    try
                    {
                        string escPrinter = EscapePs(printer.Name);
                        string script = $"Get-PrintJob -PrinterName '{escPrinter}' -ErrorAction SilentlyContinue | Remove-PrintJob -ErrorAction SilentlyContinue";
                        ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                        var p = Process.Start(psi);
                        p?.WaitForExit();

                        Dispatcher.Invoke(() =>
                        {
                            SetStatus($"Đã dọn dẹp hàng đợi in của '{printer.Name}'.");
                            MessageBox.Show($"Đã dọn sạch hàng đợi in của máy in '{printer.Name}'!", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                        });
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.Invoke(() => MessageBox.Show($"Lỗi xóa hàng đợi: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                    }
                });
            }
        }

        private async void BtnRemovePrinter_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is PrinterModel printer)
            {
                var confirm = MessageBox.Show($"Bạn có chắc chắn muốn gỡ/xóa máy in '{printer.Name}' khỏi máy tính này không?", "Xác nhận xóa máy in", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (confirm != MessageBoxResult.Yes) return;

                SetStatus($"Đang gỡ bỏ máy in '{printer.Name}'...");
                await Task.Run(() =>
                {
                    try
                    {
                        string escPrinter = EscapePs(printer.Name);
                        string script = $"Remove-Printer -Name '{escPrinter}' -ErrorAction SilentlyContinue";

                        ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                        var p = Process.Start(psi);
                        p?.WaitForExit();

                        Dispatcher.Invoke(() =>
                        {
                            RefreshPrintersListAsync();
                            SetStatus($"Đã gỡ bỏ máy in '{printer.Name}' thành công.");
                            MessageBox.Show($"Đã gỡ bỏ máy in '{printer.Name}' khỏi hệ thống thành công!", "Hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
                        });
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.Invoke(() => MessageBox.Show($"Lỗi gỡ bỏ máy in: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                    }
                });
            }
        }

        #endregion

        #region Config No-Password Sharing (Print Server)

        private async void BtnConfigNoPassword_Click(object sender, RoutedEventArgs e)
        {
            var result = MessageBox.Show(
                "Thao tác này sẽ cấu hình máy này (Print Server) cho phép máy con kết nối chia sẻ máy in KHÔNG cần nhập mật khẩu:\n\n" +
                "1. Tắt chính sách 'Blank Password Console Logon Only'\n" +
                "2. Tắt Password Protected Sharing\n" +
                "3. Bật tài khoản Guest\n" +
                "4. Mở Firewall cho File & Printer Sharing\n\n" +
                "Bạn có muốn tiếp tục?",
                "Cấu hình Chia sẻ không mật khẩu", MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes) return;

            SetStatus("Đang cấu hình cho phép chia sẻ máy in không cần mật khẩu...");

            await Task.Run(() =>
            {
                try
                {
                    string script = @"
# 1. Tắt chính sách giới hạn blank password (cho phép truy cập mạng từ tài khoản không mật khẩu)
Set-ItemProperty -Path 'HKLM:\SYSTEM\CurrentControlSet\Control\Lsa' -Name 'LimitBlankPasswordUse' -Value 0 -Type DWord -Force

# 2. Tắt Password Protected Sharing
$regPath = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
if (-not (Test-Path $regPath)) { New-Item -Path $regPath -Force | Out-Null }
Set-ItemProperty -Path $regPath -Name 'NoConnectedUser' -Value 0 -Type DWord -Force -ErrorAction SilentlyContinue

# Tắt qua Network Sharing Center registry
Set-ItemProperty -Path 'HKLM:\SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters' -Name 'RestrictNullSessAccess' -Value 0 -Type DWord -Force -ErrorAction SilentlyContinue

# 3. Bật tài khoản Guest
net user Guest /active:yes 2>$null

# 4. Cho phép Guest truy cập SMB
Set-ItemProperty -Path 'HKLM:\SYSTEM\CurrentControlSet\Services\LanmanWorkstation\Parameters' -Name 'AllowInsecureGuestAuth' -Value 1 -Type DWord -Force -ErrorAction SilentlyContinue

# 5. Cấu hình Firewall - Mở File and Printer Sharing
Set-NetFirewallRule -DisplayGroup 'File and Printer Sharing' -Enabled True -ErrorAction SilentlyContinue
Set-NetFirewallRule -DisplayGroup 'Network Discovery' -Enabled True -ErrorAction SilentlyContinue

# 6. Bật dịch vụ chia sẻ
Set-Service -Name 'LanmanServer' -StartupType Automatic -ErrorAction SilentlyContinue
Start-Service -Name 'LanmanServer' -ErrorAction SilentlyContinue

Write-Output 'OK'
";
                    ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        Verb = "runas"
                    };
                    var p = Process.Start(psi);
                    string output = p?.StandardOutput.ReadToEnd() ?? "";
                    p?.WaitForExit();

                    Dispatcher.Invoke(() =>
                    {
                        if (output.Contains("OK"))
                        {
                            SetStatus("Đã cấu hình thành công! Máy con có thể kết nối máy in chia sẻ mà không cần mật khẩu.");
                            MessageBox.Show(
                                "✅ Đã cấu hình thành công!\n\n" +
                                "• Tắt giới hạn Blank Password\n" +
                                "• Tắt Password Protected Sharing\n" +
                                "• Bật tài khoản Guest\n" +
                                "• Mở Firewall cho File & Printer Sharing\n\n" +
                                "Các máy con giờ có thể kết nối máy in chia sẻ mà KHÔNG cần nhập Username/Password!",
                                "Cấu hình thành công", MessageBoxButton.OK, MessageBoxImage.Information);
                        }
                        else
                        {
                            SetStatus("Cấu hình có thể chưa hoàn tất. Kiểm tra lại quyền Admin.");
                            MessageBox.Show("Cấu hình có thể chưa hoàn tất.\nHãy chạy ứng dụng với quyền Administrator (Run as Admin).", "Cảnh báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                        }
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() => MessageBox.Show($"Lỗi cấu hình: {ex.Message}\n\nHãy chạy ứng dụng với quyền Administrator!", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                }
            });
        }

        #endregion

        #region Connect LAN Printer Client

        private async void BtnConnectPrinter_Click(object sender, RoutedEventArgs e)
        {
            string serverIp = TxtConnectIP.Text.Trim();
            string shareName = TxtConnectShareName.Text.Trim();
            bool setDefCheck = ChkSetDefault.IsChecked == true;
            string credUser = TxtCredentialUser.Text.Trim();
            string credPass = TxtCredentialPass.Password.Trim();
            bool saveCredential = ChkSaveCredential.IsChecked == true;

            if (string.IsNullOrEmpty(serverIp) || string.IsNullOrEmpty(shareName))
            {
                MessageBox.Show("Vui lòng nhập IP Máy chủ và Tên máy in chia sẻ!", "Lỗi nhập liệu", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string uncPath = $"\\\\{serverIp}\\{shareName}";
            SetStatus($"Đang kết nối tới máy in mạng '{uncPath}'...");

            await Task.Run(() =>
            {
                try
                {
                    // Bước 1: Lưu Credential vào Windows Credential Manager
                    if (!string.IsNullOrEmpty(credUser) && !string.IsNullOrEmpty(credPass))
                    {
                        string persistFlag = saveCredential ? "/persistent:yes" : "/persistent:no";
                        string cmdkeyArgs = $"/add:{serverIp} /user:{credUser} /pass:{credPass} {persistFlag}";
                        ProcessStartInfo cmdkeyPsi = new("cmdkey", cmdkeyArgs) { CreateNoWindow = true, UseShellExecute = false };
                        var cmdkeyProc = Process.Start(cmdkeyPsi);
                        cmdkeyProc?.WaitForExit();

                        // Kết nối SMB trước để xác thực
                        string netUseArgs = $"/c net use \\\\{serverIp}\\IPC$ /user:{credUser} {credPass} /persistent:no";
                        ProcessStartInfo netUsePsi = new("cmd.exe", netUseArgs) { CreateNoWindow = true, UseShellExecute = false };
                        var netUseProc = Process.Start(netUsePsi);
                        netUseProc?.WaitForExit();
                    }

                    // Bước 2: Kết nối máy in
                    string escShare = EscapePs(shareName);
                    string printerName = $"{shareName} ({serverIp})";

                    string script = $@"
                        try {{
                            Add-Printer -ConnectionName '{uncPath}' -ErrorAction Stop
                        }} catch {{
                            Add-PrinterPort -Name '{uncPath}' -ErrorAction SilentlyContinue
                            Add-Printer -Name '{printerName}' -DriverName 'Generic / Text Only' -PortName '{uncPath}' -ErrorAction SilentlyContinue
                        }}
                    ";
                    if (setDefCheck)
                    {
                        script += $"; $p = Get-WmiObject Win32_Printer | Where-Object {{ $_.Name -like '*{escShare}*' -or $_.PortName -eq '{uncPath}' }}; if ($p) {{ $p.SetDefaultPrinter() }}";
                    }

                    ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                    var p = Process.Start(psi);
                    p?.WaitForExit();

                    Dispatcher.Invoke(() =>
                    {
                        MessageBox.Show($"Đã kết nối máy in '{uncPath}' thành công!", "Thành công", MessageBoxButton.OK, MessageBoxImage.Information);
                        SetStatus($"Đã kết nối máy in '{uncPath}'.");
                        RefreshPrintersListAsync();
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() => MessageBox.Show($"Lỗi kết nối máy in mạng: {ex.Message}", "Lỗi hệ thống", MessageBoxButton.OK, MessageBoxImage.Error));
                }
            });
        }

        private async void BtnConnectDirectTcpIp_Click(object sender, RoutedEventArgs e)
        {
            string printerIp = TxtDirectPrinterIP.Text.Trim();
            bool setDef = ChkDirectSetDefault.IsChecked == true;

            if (string.IsNullOrEmpty(printerIp))
            {
                MessageBox.Show("Vui lòng nhập Địa chỉ IP của Máy in Mạng!", "Lỗi nhập liệu", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            SetStatus($"Đang tạo cổng TCP/IP và kết nối tới máy in mạng '{printerIp}'...");
            await Task.Run(() =>
            {
                try
                {
                    string escIp = EscapePs(printerIp);
                    string portName = $"IP_{escIp}";
                    string printerName = $"Printer_{escIp}";

                    string script = $"Add-PrinterPort -Name '{portName}' -PrinterHostAddress '{escIp}' -ErrorAction SilentlyContinue; Add-Printer -Name '{printerName}' -DriverName 'Generic / Text Only' -PortName '{portName}' -ErrorAction SilentlyContinue";
                    if (setDef)
                    {
                        script += $"; $p = Get-WmiObject Win32_Printer | Where-Object {{ $_.Name -eq '{printerName}' }}; if ($p) {{ $p.SetDefaultPrinter() }}";
                    }

                    ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                    var p = Process.Start(psi);
                    p?.WaitForExit();

                    Dispatcher.Invoke(() =>
                    {
                        MessageBox.Show($"Đã tạo Cổng TCP/IP ({portName}) và kết nối máy in '{printerIp}' thành công!", "Thành công", MessageBoxButton.OK, MessageBoxImage.Information);
                        SetStatus($"Đã kết nối máy in IP '{printerIp}'.");
                        RefreshPrintersListAsync();
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() => MessageBox.Show($"Lỗi kết nối máy in IP: {ex.Message}", "Lỗi hệ thống", MessageBoxButton.OK, MessageBoxImage.Error));
                }
            });
        }

        #endregion

        #region Auto LAN Printer Scanner

        private async void BtnEnableDiscoveryServices_Click(object sender, RoutedEventArgs e)
        {
            SetStatus("Đang bật các Dịch vụ Dò tìm (Discovery Services) & Mở Firewall...");
            await Task.Run(() =>
            {
                try
                {
                    string script = @"
                        Set-Service -Name FDResPub -StartupType Automatic -ErrorAction SilentlyContinue; Start-Service -Name FDResPub -ErrorAction SilentlyContinue;
                        Set-Service -Name fdPHost -StartupType Automatic -ErrorAction SilentlyContinue; Start-Service -Name fdPHost -ErrorAction SilentlyContinue;
                        Set-Service -Name SSDPSRV -StartupType Automatic -ErrorAction SilentlyContinue; Start-Service -Name SSDPSRV -ErrorAction SilentlyContinue;
                        Set-Service -Name Spooler -StartupType Automatic -ErrorAction SilentlyContinue; Start-Service -Name Spooler -ErrorAction SilentlyContinue;
                        Enable-NetFirewallRule -DisplayGroup 'File and Printer Sharing' -ErrorAction SilentlyContinue;
                        Enable-NetFirewallRule -DisplayGroup 'Network Discovery' -ErrorAction SilentlyContinue;
                        New-NetFirewallRule -DisplayName 'WSD Printer Discovery (Cổng 3702)' -Direction Inbound -LocalPort 3702 -Protocol UDP -Action Allow -ErrorAction SilentlyContinue;
                        New-NetFirewallRule -DisplayName 'Print Server RAW (Cổng 9100)' -Direction Inbound -LocalPort 9100 -Protocol TCP -Action Allow -ErrorAction SilentlyContinue;
                        New-NetFirewallRule -DisplayName 'Print Server IPP (Cổng 631)' -Direction Inbound -LocalPort 631 -Protocol TCP -Action Allow -ErrorAction SilentlyContinue;
                    ";

                    ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                    var p = Process.Start(psi);
                    p?.WaitForExit();

                    Dispatcher.Invoke(() =>
                    {
                        SetStatus("Đã kích hoạt Dịch vụ Dò tìm & Mở Firewall Máy in thành công.");
                        MessageBox.Show("Đã bật các Dịch vụ Dò tìm (FDResPub, SSDP, Spooler) và mở Firewall cho phép quét máy in trong mạng LAN thành công!", "Hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() => MessageBox.Show($"Lỗi bật Dịch vụ Dò tìm: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                }
            });
        }

        private async void BtnCheckSingleIP_Click(object sender, RoutedEventArgs e)
        {
            string targetIp = TxtSingleTargetIP.Text.Trim();
            if (string.IsNullOrEmpty(targetIp)) return;

            TxtScanProgress.Text = $"Đang kiểm tra IP {targetIp}...";
            SetStatus($"Đang truy vấn chia sẻ máy in tại IP {targetIp}...");

            await Task.Run(async () =>
            {
                var discovered = await InspectIpPrinterAsync(targetIp);
                Dispatcher.Invoke(() =>
                {
                    if (discovered != null && discovered.Count > 0)
                    {
                        foreach (var item in discovered)
                        {
                            var existing = _discoveredPrinters.FirstOrDefault(x => x.IPAddress == item.IPAddress && x.ShareName == item.ShareName);
                            if (existing == null) _discoveredPrinters.Add(item);
                        }
                        TxtScanProgress.Text = $"Đã phát hiện {discovered.Count} chia sẻ máy in tại IP {targetIp}!";
                        SetStatus($"Tìm thấy máy in chia sẻ tại {targetIp}: {discovered[0].ShareName}");
                    }
                    else
                    {
                        TxtScanProgress.Text = $"Không tìm thấy chia sẻ máy in mở tại IP {targetIp}.";
                        MessageBox.Show($"Không tìm thấy máy in chia sẻ mở tại IP {targetIp}.\n\nHãy đảm bảo máy chủ {targetIp} đã bật chia sẻ máy in và mở Firewall cổng 445/139.", "Kết quả quét", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                });
            });
        }

        private async void BtnScanLanPrinters_Click(object sender, RoutedEventArgs e)
        {
            _discoveredPrinters.Clear();
            string localIp = TxtHeaderLocalIP.Text.Trim();
            if (string.IsNullOrEmpty(localIp) || localIp.Contains("X") || localIp == "127.0.0.1")
            {
                MessageBox.Show("Không xác định được dải IP Mạng LAN của máy tính!", "Lỗi mạng", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string baseIp = localIp.Substring(0, localIp.LastIndexOf('.') + 1);
            TxtScanProgress.Text = $"Đang quét toàn bộ dải IP {baseIp}1-254...";
            SetStatus($"Đang tiến hành quét các cổng máy in (445, 9100, 631, 5357) trên dải {baseIp}0/24...");

            await Task.Run(async () =>
            {
                var tasks = new List<Task>();
                for (int i = 1; i <= 254; i++)
                {
                    string targetIp = $"{baseIp}{i}";
                    tasks.Add(Task.Run(async () =>
                    {
                        var discovered = await InspectIpPrinterAsync(targetIp);
                        if (discovered != null && discovered.Count > 0)
                        {
                            Dispatcher.Invoke(() =>
                            {
                                foreach (var item in discovered) _discoveredPrinters.Add(item);
                            });
                        }
                    }));
                }

                await Task.WhenAll(tasks);

                Dispatcher.Invoke(() =>
                {
                    TxtScanProgress.Text = $"Hoàn tất quét! Tìm thấy {_discoveredPrinters.Count} máy in/Print Server.";
                    SetStatus($"Hoàn tất quét mạng LAN. Tìm thấy {_discoveredPrinters.Count} máy in.");
                });
            });
        }

        private static async Task<List<DiscoveredPrinterModel>> InspectIpPrinterAsync(string ip)
        {
            var results = new List<DiscoveredPrinterModel>();
            try
            {
                bool p445 = await CheckPortAsync(ip, 445, 500);
                bool p139 = await CheckPortAsync(ip, 139, 500);
                bool p9100 = await CheckPortAsync(ip, 9100, 500);
                bool p631 = await CheckPortAsync(ip, 631, 500);

                if (p445 || p139)
                {
                    string shareNames = await QueryNetViewSharesAsync(ip);
                    if (!string.IsNullOrEmpty(shareNames))
                    {
                        string[] shares = shareNames.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                        foreach (var s in shares)
                        {
                            results.Add(new DiscoveredPrinterModel
                            {
                                IPAddress = ip,
                                Hostname = GetHostName(ip),
                                ShareName = s.Trim(),
                                PortInfo = "📁 SMB Print Share (445)",
                                Latency = "< 10 ms"
                            });
                        }
                    }
                    else
                    {
                        results.Add(new DiscoveredPrinterModel
                        {
                            IPAddress = ip,
                            Hostname = GetHostName(ip),
                            ShareName = "SMB Print Host (Port 445)",
                            PortInfo = "📁 SMB Share (445)",
                            Latency = "< 10 ms"
                        });
                    }
                }
                else if (p9100)
                {
                    results.Add(new DiscoveredPrinterModel
                    {
                        IPAddress = ip,
                        Hostname = GetHostName(ip),
                        ShareName = "Direct JetDirect Printer",
                        PortInfo = "🔌 RAW 9100",
                        Latency = "< 10 ms"
                    });
                }
                else if (p631)
                {
                    results.Add(new DiscoveredPrinterModel
                    {
                        IPAddress = ip,
                        Hostname = GetHostName(ip),
                        ShareName = "IPP Network Printer",
                        PortInfo = "🌐 IPP 631",
                        Latency = "< 10 ms"
                    });
                }
            }
            catch { }
            return results;
        }

        private static async Task<string> QueryNetViewSharesAsync(string ip)
        {
            return await Task.Run(() =>
            {
                try
                {
                    ProcessStartInfo psi = new("cmd.exe", $"/c net view \\\\{ip}")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        RedirectStandardOutput = true
                    };
                    var proc = Process.Start(psi);
                    if (proc == null) return "";
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit();

                    var printerShares = new List<string>();
                    string[] lines = output.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (var line in lines)
                    {
                        if (line.Contains("Print"))
                        {
                            string share = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)[0];
                            printerShares.Add(share);
                        }
                    }
                    return string.Join("\n", printerShares);
                }
                catch
                {
                    return "";
                }
            });
        }

        private static async Task<bool> CheckPortAsync(string ip, int port, int timeoutMs)
        {
            try
            {
                using var client = new System.Net.Sockets.TcpClient();
                var connectTask = client.ConnectAsync(ip, port);
                var timeoutTask = Task.Delay(timeoutMs);
                var completedTask = await Task.WhenAny(connectTask, timeoutTask);
                return completedTask == connectTask && client.Connected;
            }
            catch
            {
                return false;
            }
        }

        private static string GetHostName(string ip)
        {
            try
            {
                var entry = System.Net.Dns.GetHostEntry(ip);
                return entry.HostName;
            }
            catch
            {
                return "Network Printer Device";
            }
        }

        private async void BtnConnectDiscoveredPrinter_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is DiscoveredPrinterModel printer)
            {
                TxtConnectIP.Text = printer.IPAddress;
                if (!string.IsNullOrEmpty(printer.ShareName) && printer.ShareName != "SMB Print Host (Port 445)")
                {
                    TxtConnectShareName.Text = printer.ShareName;
                }
                TxtDirectPrinterIP.Text = printer.IPAddress;

                if (!string.IsNullOrEmpty(printer.ShareName) && printer.ShareName != "SMB Print Host (Port 445)")
                {
                    string uncPath = $"\\\\{printer.IPAddress}\\{printer.ShareName}";
                    SetStatus($"Đang tự động kết nối máy in mạng '{uncPath}'...");

                    await Task.Run(() =>
                    {
                        try
                        {
                            string escShare = EscapePs(printer.ShareName);
                            string printerName = $"{printer.ShareName} ({printer.IPAddress})";

                            string script = $@"
                                try {{
                                    Add-Printer -ConnectionName '{uncPath}' -ErrorAction Stop
                                }} catch {{
                                    Add-PrinterPort -Name '{uncPath}' -ErrorAction SilentlyContinue
                                    Add-Printer -Name '{printerName}' -DriverName 'Generic / Text Only' -PortName '{uncPath}' -ErrorAction SilentlyContinue
                                }}
                                $p = Get-WmiObject Win32_Printer | Where-Object {{ $_.Name -like '*{escShare}*' -or $_.PortName -eq '{uncPath}' }}; if ($p) {{ $p.SetDefaultPrinter() }}
                            ";

                            ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                            var p = Process.Start(psi);
                            p?.WaitForExit();

                            Dispatcher.Invoke(() =>
                            {
                                MessageBox.Show($"Đã tự động kết nối và nạp máy in '{uncPath}' vào hệ thống Windows thành công!", "Hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
                                SetStatus($"Đã kết nối máy in '{uncPath}'.");
                                RefreshPrintersListAsync();
                            });
                        }
                        catch (Exception ex)
                        {
                            Dispatcher.Invoke(() => MessageBox.Show($"Lỗi kết nối máy in: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                        }
                    });
                }
                else
                {
                    MessageBox.Show($"Đã nạp IP '{printer.IPAddress}' vào Tab 'Kết nối Máy in'. Vui lòng chọn Tab 2 để tạo cổng TCP/IP!", "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
        }

        #endregion

        #region Registry Diagnostics & Fixes

        private async void BtnFixRPCRegistry_Click(object sender, RoutedEventArgs e)
        {
            SetStatus("Đang áp dụng sửa lỗi Registry RPC Print Spooler (0x0000011b)...");
            await Task.Run(() =>
            {
                try
                {
                    string script = "reg add 'HKEY_LOCAL_MACHINE\\System\\CurrentControlSet\\Control\\Print' /v RpcAuthnLevelPrivacyEnabled /t REG_DWORD /d 0 /f; Restart-Service -Name Spooler -Force";
                    ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                    var p = Process.Start(psi);
                    p?.WaitForExit();

                    Dispatcher.Invoke(() =>
                    {
                        MessageBox.Show("Đã áp dụng Registry Fix 0x0000011b & restart Spooler thành công!", "Hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
                        SetStatus("Đã sửa lỗi RPC Print Spooler (0x0000011b).");
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() => MessageBox.Show($"Lỗi sửa Registry: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                }
            });
        }

        private async void BtnFixPointAndPrint_Click(object sender, RoutedEventArgs e)
        {
            SetStatus("Đang tắt yêu cầu Admin Credential Point & Print Restriction...");
            await Task.Run(() =>
            {
                try
                {
                    string script = "reg add 'HKEY_LOCAL_MACHINE\\Software\\Policies\\Microsoft\\Windows NT\\Printers\\PointAndPrint' /v RestrictDriverInstallationToAdministrators /t REG_DWORD /d 0 /f; Restart-Service -Name Spooler -Force";
                    ProcessStartInfo psi = new("powershell", $"-NoProfile -Command \"{script}\"") { CreateNoWindow = true, UseShellExecute = false };
                    var p = Process.Start(psi);
                    p?.WaitForExit();

                    Dispatcher.Invoke(() =>
                    {
                        MessageBox.Show("Đã tắt yêu cầu Admin Credential khi tải Driver máy in mạng thành công!", "Hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
                        SetStatus("Đã tắt Point and Print Restriction.");
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.Invoke(() => MessageBox.Show($"Lỗi sửa Registry: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error));
                }
            });
        }

        #endregion

        private void SetStatus(string message)
        {
            TxtStatusLog.Text = $"[{DateTime.Now:HH:mm:ss}] {message}";
        }
    }
}
