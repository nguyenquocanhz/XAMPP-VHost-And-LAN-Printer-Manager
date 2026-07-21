using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace XAMPPVHostManager
{
    public class VirtualHostModel
    {
        public string Domain { get; set; } = string.Empty;
        public string DocumentRoot { get; set; } = string.Empty;
        public string SSLStatus { get; set; } = string.Empty;
    }

    public class CertificateModel
    {
        public string Domain { get; set; } = string.Empty;
        public string Issuer { get; set; } = string.Empty;
        public string NotAfter { get; set; } = string.Empty;
    }

    public partial class MainWindow : Window
    {
        private const string XAMPP_DIR = @"C:\xampp";
        private const string APACHE_DIR = @"C:\xampp\apache";
        private const string HOSTS_FILE = @"C:\Windows\System32\drivers\etc\hosts";
        private const string VHOSTS_CONF = @"C:\xampp\apache\conf\extra\httpd-vhosts.conf";
        private const string OPENSSL_EXE = @"C:\xampp\apache\bin\openssl.exe";
        private const string SSL_CRT_DIR = @"C:\xampp\apache\conf\ssl.crt\domains";
        private const string SSL_KEY_DIR = @"C:\xampp\apache\conf\ssl.key\domains";
        private const string SSL_CSR_DIR = @"C:\xampp\apache\conf\ssl.csr\domains";
        private const string CA_KEY = @"C:\xampp\apache\conf\ssl.key\localRootCA.key";
        private const string CA_CERT = @"C:\xampp\apache\conf\ssl.crt\localRootCA.crt";

        private DispatcherTimer _statusTimer;
        private ObservableCollection<VirtualHostModel> _allVHosts = new();
        private ObservableCollection<VirtualHostModel> _filteredVHosts = new();
        private ObservableCollection<CertificateModel> _certificates = new();
        private Process? _tunnelProcess;

        public MainWindow()
        {
            InitializeComponent();
            DgVHosts.ItemsSource = _filteredVHosts;
            DgCerts.ItemsSource = _certificates;

            _statusTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(3)
            };
            _statusTimer.Tick += (s, e) => RefreshServiceStatuses();
            _statusTimer.Start();

            RefreshServiceStatuses();
            RefreshVirtualHostsList();
            RefreshCertificatesList();
        }

        #region Service Status & Controls

        private void RefreshServiceStatuses()
        {
            // Apache
            bool apacheRunning = Process.GetProcessesByName("httpd").Length > 0;
            ApacheStatusText.Text = apacheRunning ? "RUNNING" : "STOPPED";
            ApacheStatusText.Foreground = (Brush)FindResource(apacheRunning ? "StatusSuccess" : "StatusDanger");
            ApacheStatusDot.Fill = (Brush)FindResource(apacheRunning ? "StatusSuccess" : "StatusDanger");
            BtnApacheToggle.Content = apacheRunning ? "Stop" : "Start";
            BtnApacheToggle.Background = (Brush)(new BrushConverter().ConvertFrom(apacheRunning ? "#7F1D1D" : "#059669")!);

            // MySQL
            bool mysqlRunning = Process.GetProcessesByName("mysqld").Length > 0;
            MySQLStatusText.Text = mysqlRunning ? "RUNNING" : "STOPPED";
            MySQLStatusText.Foreground = (Brush)FindResource(mysqlRunning ? "StatusSuccess" : "StatusDanger");
            MySQLStatusDot.Fill = (Brush)FindResource(mysqlRunning ? "StatusSuccess" : "StatusDanger");
            BtnMySQLToggle.Content = mysqlRunning ? "Stop" : "Start";
            BtnMySQLToggle.Background = (Brush)(new BrushConverter().ConvertFrom(mysqlRunning ? "#7F1D1D" : "#059669")!);
        }

        private void BtnStartApache_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                bool apacheRunning = Process.GetProcessesByName("httpd").Length > 0;
                if (apacheRunning)
                {
                    SetStatus("Đang dừng Apache...");
                    foreach (var p in Process.GetProcessesByName("httpd"))
                    {
                        try { p.Kill(); } catch { }
                    }
                    Task.Delay(800).ContinueWith(_ => Dispatcher.Invoke(RefreshServiceStatuses));
                }
                else
                {
                    string httpdExe = Path.Combine(APACHE_DIR, "bin", "httpd.exe");
                    if (File.Exists(httpdExe))
                    {
                        ProcessStartInfo psi = new(httpdExe) { CreateNoWindow = true, UseShellExecute = false };
                        Process.Start(psi);
                        SetStatus("Đang khởi động Apache...");
                        Task.Delay(1000).ContinueWith(_ => Dispatcher.Invoke(RefreshServiceStatuses));
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi thao tác Apache: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnRestartApache_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                SetStatus("Đang khởi động lại Apache...");
                var procs = Process.GetProcessesByName("httpd");
                foreach (var p in procs)
                {
                    try { p.Kill(); } catch { }
                }
                Task.Delay(800).ContinueWith(_ =>
                {
                    string httpdExe = Path.Combine(APACHE_DIR, "bin", "httpd.exe");
                    if (File.Exists(httpdExe))
                    {
                        ProcessStartInfo psi = new(httpdExe) { CreateNoWindow = true, UseShellExecute = false };
                        Process.Start(psi);
                    }
                    Dispatcher.Invoke(() =>
                    {
                        RefreshServiceStatuses();
                        SetStatus("Đã restart Apache thành công.");
                    });
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi restart Apache: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnStartMySQL_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                bool mysqlRunning = Process.GetProcessesByName("mysqld").Length > 0;
                if (mysqlRunning)
                {
                    SetStatus("Đang dừng MySQL...");
                    foreach (var p in Process.GetProcessesByName("mysqld"))
                    {
                        try { p.Kill(); } catch { }
                    }
                    Task.Delay(800).ContinueWith(_ => Dispatcher.Invoke(RefreshServiceStatuses));
                }
                else
                {
                    string mysqlExe = Path.Combine(XAMPP_DIR, "mysql", "bin", "mysqld.exe");
                    if (File.Exists(mysqlExe))
                    {
                        ProcessStartInfo psi = new(mysqlExe) { CreateNoWindow = true, UseShellExecute = false };
                        Process.Start(psi);
                        SetStatus("Đang khởi động MySQL...");
                        Task.Delay(1000).ContinueWith(_ => Dispatcher.Invoke(RefreshServiceStatuses));
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi thao tác MySQL: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnRestartMySQL_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                SetStatus("Đang khởi động lại MySQL...");
                foreach (var p in Process.GetProcessesByName("mysqld"))
                {
                    try { p.Kill(); } catch { }
                }
                Task.Delay(800).ContinueWith(_ =>
                {
                    string mysqlExe = Path.Combine(XAMPP_DIR, "mysql", "bin", "mysqld.exe");
                    if (File.Exists(mysqlExe))
                    {
                        ProcessStartInfo psi = new(mysqlExe) { CreateNoWindow = true, UseShellExecute = false };
                        Process.Start(psi);
                    }
                    Dispatcher.Invoke(() =>
                    {
                        RefreshServiceStatuses();
                        SetStatus("Đã restart MySQL thành công.");
                    });
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi restart MySQL: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region Virtual Hosts Management

        private void RefreshVirtualHostsList()
        {
            _allVHosts.Clear();
            if (File.Exists(VHOSTS_CONF))
            {
                string content = File.ReadAllText(VHOSTS_CONF);
                var matches = Regex.Matches(content, @"(?m)^[ \t]*<VirtualHost\s+\*:80>(.*?)</VirtualHost>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                foreach (Match m in matches)
                {
                    string block = m.Groups[1].Value;
                    var serverNameMatch = Regex.Match(block, @"ServerName\s+([^\s]+)", RegexOptions.IgnoreCase);
                    var docRootMatch = Regex.Match(block, @"DocumentRoot\s+""?([^""\r\n]+)""?", RegexOptions.IgnoreCase);

                    if (serverNameMatch.Success)
                    {
                        string domain = serverNameMatch.Groups[1].Value.Trim();
                        if (domain.Contains("dummy-host", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        string docRoot = docRootMatch.Success ? docRootMatch.Groups[1].Value.Trim() : string.Empty;
                        bool hasSSL = File.Exists(Path.Combine(SSL_CRT_DIR, $"{domain}.crt"));

                        _allVHosts.Add(new VirtualHostModel
                        {
                            Domain = domain,
                            DocumentRoot = docRoot,
                            SSLStatus = hasSSL ? "🔒 HTTPS (SSL)" : "🌐 HTTP"
                        });
                    }
                }
            }
            ApplySearchFilter();
            SetStatus($"Đã tải {_allVHosts.Count} Virtual Hosts.");
        }

        private void ApplySearchFilter()
        {
            _filteredVHosts.Clear();
            string query = TxtSearchHost.Text.Trim().ToLower();
            foreach (var item in _allVHosts)
            {
                if (string.IsNullOrEmpty(query) || item.Domain.ToLower().Contains(query) || item.DocumentRoot.ToLower().Contains(query))
                {
                    _filteredVHosts.Add(item);
                }
            }
        }

        private void TxtSearchHost_TextChanged(object sender, TextChangedEventArgs e)
        {
            ApplySearchFilter();
        }

        private void BtnRefreshVHosts_Click(object sender, RoutedEventArgs e)
        {
            RefreshVirtualHostsList();
        }

        private void BtnOpenWeb_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is VirtualHostModel host)
            {
                string url = host.SSLStatus.Contains("HTTPS") ? $"https://{host.Domain}" : $"http://{host.Domain}";
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
        }

        private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is VirtualHostModel host)
            {
                string folder = host.DocumentRoot.Replace("/", "\\");
                if (Directory.Exists(folder))
                {
                    Process.Start("explorer.exe", folder);
                }
                else
                {
                    MessageBox.Show($"Thư mục không tồn tại: {folder}", "Cảnh báo", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void BtnTunnelHost_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is VirtualHostModel host)
            {
                TxtTunnelDomain.Text = host.Domain;
                SetStatus($"Đã chọn tên miền '{host.Domain}' cho Cloudflare Tunnel.");
            }
        }

        private void BtnDeleteHost_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.DataContext is VirtualHostModel host)
            {
                var confirm = MessageBox.Show($"Bạn có chắc chắn muốn XÓA Virtual Host '{host.Domain}' khỏi Apache và file hosts không?", "Xác nhận xóa", MessageBoxButton.YesNo, MessageBoxImage.Question);
                if (confirm == MessageBoxResult.Yes)
                {
                    try
                    {
                        // 1. Remove from vhosts.conf
                        if (File.Exists(VHOSTS_CONF))
                        {
                            string content = File.ReadAllText(VHOSTS_CONF);
                            string pattern80 = @"<VirtualHost\s+\*:80>\s*DocumentRoot\s+""?[^""]*""?\s*ServerName\s+" + Regex.Escape(host.Domain) + @".*?</VirtualHost>";
                            string pattern443 = @"<VirtualHost\s+\*:443>\s*DocumentRoot\s+""?[^""]*""?\s*ServerName\s+" + Regex.Escape(host.Domain) + @".*?</VirtualHost>";

                            content = Regex.Replace(content, pattern80, "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                            content = Regex.Replace(content, pattern443, "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                            File.WriteAllText(VHOSTS_CONF, content, Encoding.UTF8);
                        }

                        // 2. Remove from Hosts file
                        if (File.Exists(HOSTS_FILE))
                        {
                            var lines = File.ReadAllLines(HOSTS_FILE);
                            var newLines = lines.Where(l => !Regex.IsMatch(l, @"(?i)\b" + Regex.Escape(host.Domain) + @"\b")).ToArray();
                            File.WriteAllLines(HOSTS_FILE, newLines, Encoding.UTF8);
                        }

                        // 3. Remove CRT/KEY files if exists
                        string crt = Path.Combine(SSL_CRT_DIR, $"{host.Domain}.crt");
                        string key = Path.Combine(SSL_KEY_DIR, $"{host.Domain}.key");
                        if (File.Exists(crt)) File.Delete(crt);
                        if (File.Exists(key)) File.Delete(key);

                        RefreshVirtualHostsList();
                        BtnRestartApache_Click(sender, e);
                        MessageBox.Show($"Đã xóa Virtual Host '{host.Domain}' thành công!", "Thành công", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show($"Lỗi xóa Virtual Host: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
        }

        #endregion

        #region Create New Virtual Host

        private void BtnBrowseDocRoot_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                SelectedPath = Path.Combine(XAMPP_DIR, "htdocs")
            };
            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
            {
                TxtNewDocRoot.Text = dialog.SelectedPath;
            }
        }

        private void BtnCreateVHost_Click(object sender, RoutedEventArgs e)
        {
            string domain = TxtNewDomain.Text.Trim().ToLower();
            if (string.IsNullOrEmpty(domain) || !Regex.IsMatch(domain, @"^([a-z0-9]+(-[a-z0-9]+)*\.)+[a-z]{2,}$"))
            {
                MessageBox.Show("Tên miền không hợp lệ (Ví dụ hợp lệ: myapp.test, doithe5s.co)", "Lỗi nhập liệu", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string docRoot = TxtNewDocRoot.Text.Trim();
            if (string.IsNullOrEmpty(docRoot))
            {
                docRoot = Path.Combine(XAMPP_DIR, "htdocs", domain);
            }
            docRoot = docRoot.Replace("\\", "/");

            try
            {
                // Create directory
                if (!Directory.Exists(docRoot))
                {
                    Directory.CreateDirectory(docRoot);
                    string indexFile = Path.Combine(docRoot, "index.php");
                    if (!File.Exists(indexFile))
                    {
                        string indexContent = $"<?php\necho '<h1>Welcome to {domain}</h1>';\necho '<p>Document Root: ' . __DIR__ . '</p>';\n?>";
                        File.WriteAllText(indexFile, indexContent, Encoding.UTF8);
                    }
                }

                // Add to hosts file
                if (File.Exists(HOSTS_FILE))
                {
                    string hostsText = File.ReadAllText(HOSTS_FILE);
                    string newEntries = "";
                    if (!Regex.IsMatch(hostsText, @"(?m)^\s*127\.0\.0\.1\s+" + Regex.Escape(domain) + @"\b"))
                    {
                        newEntries += $"\r\n127.0.0.1 {domain}";
                    }
                    if (!Regex.IsMatch(hostsText, @"(?m)^\s*127\.0\.0\.1\s+www\." + Regex.Escape(domain) + @"\b"))
                    {
                        newEntries += $"\r\n127.0.0.1 www.{domain}";
                    }
                    if (!string.IsNullOrEmpty(newEntries))
                    {
                        File.WriteAllText(HOSTS_FILE, hostsText + newEntries, Encoding.UTF8);
                    }
                }

                // Add to vhosts.conf
                string vhostConfig = $"\n\n<VirtualHost *:80>\n    DocumentRoot \"{docRoot}\"\n    ServerName {domain}\n    ServerAlias www.{domain}\n    <Directory \"{docRoot}\">\n        Options Indexes FollowSymLinks Includes ExecCGI\n        AllowOverride All\n        Require all granted\n    </Directory>\n</VirtualHost>";
                File.AppendAllText(VHOSTS_CONF, vhostConfig, Encoding.UTF8);

                // SSL Config
                if (RbSSLSelfSigned.IsChecked == true)
                {
                    GenerateSelfSignedSSL(domain, docRoot);
                }

                RefreshVirtualHostsList();
                BtnRestartApache_Click(sender, e);
                MessageBox.Show($"Đã khởi tạo Virtual Host '{domain}' thành công!", "Hoàn tất", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi tạo Virtual Host: {ex.Message}", "Lỗi hệ thống", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void GenerateSelfSignedSSL(string domain, string docRoot)
        {
            try
            {
                Directory.CreateDirectory(SSL_CRT_DIR);
                Directory.CreateDirectory(SSL_KEY_DIR);

                string crtFile = Path.Combine(SSL_CRT_DIR, $"{domain}.crt").Replace("\\", "/");
                string keyFile = Path.Combine(SSL_KEY_DIR, $"{domain}.key").Replace("\\", "/");

                if (File.Exists(OPENSSL_EXE))
                {
                    string opensslConf = Path.Combine(APACHE_DIR, "conf", "openssl.cnf");
                    ProcessStartInfo psi = new(OPENSSL_EXE, $"req -x509 -nodes -days 365 -newkey rsa:2048 -keyout \"{keyFile}\" -out \"{crtFile}\" -subj \"/CN={domain}\" -config \"{opensslConf}\"")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    var proc = Process.Start(psi);
                    proc?.WaitForExit();

                    string sslVHost = $"\n\n<VirtualHost *:443>\n    DocumentRoot \"{docRoot}\"\n    ServerName {domain}\n    SSLEngine on\n    SSLCertificateFile \"{crtFile}\"\n    SSLCertificateKeyFile \"{keyFile}\"\n    <Directory \"{docRoot}\">\n        Options Indexes FollowSymLinks\n        AllowOverride All\n        Require all granted\n    </Directory>\n</VirtualHost>";
                    File.AppendAllText(VHOSTS_CONF, sslVHost, Encoding.UTF8);
                }
            }
            catch { }
        }

        #endregion

        #region SSL & Certificate Management

        private void RefreshCertificatesList()
        {
            _certificates.Clear();
            if (Directory.Exists(SSL_CRT_DIR))
            {
                foreach (var file in Directory.GetFiles(SSL_CRT_DIR, "*.crt"))
                {
                    try
                    {
                        var cert = new X509Certificate2(file);
                        _certificates.Add(new CertificateModel
                        {
                            Domain = Path.GetFileNameWithoutExtension(file),
                            Issuer = cert.Issuer,
                            NotAfter = cert.NotAfter.ToString("dd/MM/yyyy HH:mm")
                        });
                    }
                    catch
                    {
                        _certificates.Add(new CertificateModel
                        {
                            Domain = Path.GetFileNameWithoutExtension(file),
                            Issuer = "Self-Signed",
                            NotAfter = "Unknown"
                        });
                    }
                }
            }
        }

        private void BtnInitRootCA_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(CA_KEY)!);
                Directory.CreateDirectory(Path.GetDirectoryName(CA_CERT)!);

                if (File.Exists(OPENSSL_EXE))
                {
                    string opensslConf = Path.Combine(APACHE_DIR, "conf", "openssl.cnf");
                    ProcessStartInfo psi = new(OPENSSL_EXE, $"req -x509 -nodes -days 3650 -newkey rsa:2048 -keyout \"{CA_KEY}\" -out \"{CA_CERT}\" -subj \"/CN=XAMPP Local Root CA\" -config \"{opensslConf}\"")
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false
                    };
                    var proc = Process.Start(psi);
                    proc?.WaitForExit();

                    // Import to Windows Root Store
                    var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine);
                    store.Open(OpenFlags.ReadWrite);
                    store.Add(new X509Certificate2(CA_CERT));
                    store.Close();

                    MessageBox.Show("Đã khởi tạo và Trust XAMPP Local Root CA vào Windows thành công!", "Thành công", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi cài đặt CA: {ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region Cloudflare Tunnel

        private void BtnStartTunnel_Click(object sender, RoutedEventArgs e)
        {
            string domain = TxtTunnelDomain.Text.Trim();
            if (string.IsNullOrEmpty(domain)) return;

            string cloudflaredExe = Path.Combine(XAMPP_DIR, "cloudflared.exe");
            if (!File.Exists(cloudflaredExe))
            {
                TxtTunnelStatus.Text = "Đang tải cloudflared.exe từ Cloudflare...";
                Task.Run(async () =>
                {
                    try
                    {
                        using var client = new HttpClient();
                        var bytes = await client.GetByteArrayAsync("https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe");
                        await File.WriteAllBytesAsync(cloudflaredExe, bytes);
                        Dispatcher.Invoke(() => StartCloudflaredTunnel(cloudflaredExe, domain));
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.Invoke(() => TxtTunnelStatus.Text = $"Lỗi tải cloudflared: {ex.Message}");
                    }
                });
            }
            else
            {
                StartCloudflaredTunnel(cloudflaredExe, domain);
            }
        }

        private void StartCloudflaredTunnel(string cloudflaredExe, string domain)
        {
            try
            {
                if (_tunnelProcess != null && !_tunnelProcess.HasExited)
                {
                    _tunnelProcess.Kill();
                }

                TxtTunnelStatus.Text = $"Đang khởi tạo Tunnel cho http://{domain}...\n";
                ProcessStartInfo psi = new(cloudflaredExe, $"tunnel --url http://{domain}")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true
                };

                _tunnelProcess = new Process { StartInfo = psi };
                _tunnelProcess.ErrorDataReceived += (s, args) =>
                {
                    if (args.Data != null)
                    {
                        Dispatcher.Invoke(() =>
                        {
                            TxtTunnelStatus.AppendText(args.Data + "\n");
                            TxtTunnelStatus.ScrollToEnd();
                        });
                    }
                };
                _tunnelProcess.Start();
                _tunnelProcess.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                TxtTunnelStatus.Text = $"Lỗi khởi tạo Tunnel: {ex.Message}";
            }
        }

        #endregion

        private void SetStatus(string message)
        {
            TxtStatusLog.Text = $"[{DateTime.Now:HH:mm:ss}] {message}";
        }
    }
}
