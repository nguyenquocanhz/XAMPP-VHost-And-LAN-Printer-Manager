using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace XAMPPVHostManager
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                LogException(args.ExceptionObject as Exception);
            };

            DispatcherUnhandledException += (s, args) =>
            {
                LogException(args.Exception);
                args.Handled = true;
            };
        }

        private static void LogException(Exception? ex)
        {
            if (ex == null) return;
            string errorLog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "vhost-manager-error.log");
            string content = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}]\nMessage: {ex.Message}\nStackTrace:\n{ex.StackTrace}\n\nInnerException:\n{ex.InnerException}\n\n=========================================\n\n";
            File.AppendAllText(errorLog, content);
            MessageBox.Show($"Đã xảy ra lỗi khởi chạy:\n{ex.Message}\n\nChi tiết xem tại: {errorLog}", "Lỗi XAMPP VHost Manager", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
