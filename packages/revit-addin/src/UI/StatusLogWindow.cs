using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RevitMCP.Addin.Bridge;
using RevitMCP.Addin.Core;

namespace RevitMCP.Addin.UI
{
    /// <summary>
    /// Pure C# WPF Control Panel for monitoring the Revit MCP Bridge, configuring security toggles,
    /// viewing live activity logs, and copying AI client MCP configuration JSON.
    /// </summary>
    public sealed class StatusLogWindow : Window
    {
        private readonly TcpBridgeServer _server;
        private readonly BridgeSettings _settings;

        private readonly TextBlock _statusText;
        private readonly TextBox _portBox;
        private readonly TextBox _tokenBox;
        private readonly CheckBox _autoStartBox;
        private readonly CheckBox _allowScriptsBox;
        private readonly CheckBox _confirmScriptsBox;
        private readonly CheckBox _confirmDeleteBox;
        private readonly TextBox _logBox;
        private readonly Button _toggleServerBtn;

        public StatusLogWindow(TcpBridgeServer server, BridgeSettings settings)
        {
            _server = server;
            _settings = settings;

            Title = "HTL TOOL — AI Bridge (Revit MCP) Control Panel";
            Width = 760;
            Height = 600;
            MinWidth = 640;
            MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = new SolidColorBrush(Color.FromRgb(248, 250, 252));

            var root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header & Status Card
            var headerBorder = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 12)
            };

            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleStack = new StackPanel();
            titleStack.Children.Add(new TextBlock
            {
                Text = "HTL TOOL — Universal AI Bridge (MCP)",
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42))
            });
            _statusText = new TextBlock
            {
                Margin = new Thickness(0, 4, 0, 0),
                FontSize = 13,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85))
            };
            titleStack.Children.Add(_statusText);
            Grid.SetColumn(titleStack, 0);
            headerGrid.Children.Add(titleStack);

            _toggleServerBtn = new Button
            {
                Padding = new Thickness(14, 8, 14, 8),
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            _toggleServerBtn.Click += (_, _) =>
            {
                if (_server.IsRunning) _server.Stop();
                else _server.Start();
                RefreshStatus();
            };
            Grid.SetColumn(_toggleServerBtn, 1);
            headerGrid.Children.Add(_toggleServerBtn);
            headerBorder.Child = headerGrid;
            Grid.SetRow(headerBorder, 0);
            root.Children.Add(headerBorder);

            // Settings Panel
            var settingsBorder = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 12)
            };

            var settingsStack = new StackPanel();
            var netRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            netRow.Children.Add(new TextBlock { Text = "TCP Port:", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            _portBox = new TextBox { Width = 80, Text = _settings.Port.ToString(), Margin = new Thickness(0, 0, 16, 0) };
            netRow.Children.Add(_portBox);

            netRow.Children.Add(new TextBlock { Text = "Auth Token (tùy chọn):", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
            _tokenBox = new TextBox { Width = 220, Text = _settings.AuthToken, Margin = new Thickness(0, 0, 12, 0) };
            netRow.Children.Add(_tokenBox);

            var saveBtn = new Button { Content = "Lưu cài đặt", Padding = new Thickness(12, 4, 12, 4) };
            saveBtn.Click += (_, _) => SaveSettingsFromUi();
            netRow.Children.Add(saveBtn);
            settingsStack.Children.Add(netRow);

            _autoStartBox = new CheckBox { Content = "Tự động bật AI Bridge khi mở Revit", IsChecked = _settings.AutoStart, Margin = new Thickness(0, 2, 0, 4) };
            _allowScriptsBox = new CheckBox { Content = "Cho phép AI chạy C# Script động (revit_execute_csharp — dùng cho nghiên cứu HTL TOOL / tác vụ nâng cao)", IsChecked = _settings.AllowDynamicScripts, Margin = new Thickness(0, 2, 0, 4) };
            _confirmScriptsBox = new CheckBox { Content = "Hiển thị hộp thoại xác nhận trước mỗi lần chạy C# Script (Khuyến nghị)", IsChecked = _settings.ConfirmDynamicScripts, Margin = new Thickness(0, 2, 0, 4) };
            _confirmDeleteBox = new CheckBox { Content = "Hiển thị hộp thoại xác nhận trước khi AI xóa đối tượng", IsChecked = _settings.ConfirmDestructiveActions, Margin = new Thickness(0, 2, 0, 2) };

            settingsStack.Children.Add(_autoStartBox);
            settingsStack.Children.Add(_allowScriptsBox);
            settingsStack.Children.Add(_confirmScriptsBox);
            settingsStack.Children.Add(_confirmDeleteBox);
            settingsBorder.Child = settingsStack;
            Grid.SetRow(settingsBorder, 1);
            root.Children.Add(settingsBorder);

            // Quick Copy MCP Config bar
            var copyPanel = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            copyPanel.Children.Add(new TextBlock
            {
                Text = "Copy cấu hình MCP:",
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });

            var copyStdioBtn = new Button { Content = "Antigravity / Claude / Cursor (stdio)", Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) };
            copyStdioBtn.Click += (_, _) =>
            {
                string json = BuildStdioConfigSnippet();
                Clipboard.SetText(json);
                MessageBox.Show("Đã copy cấu hình MCP (stdio) vào Clipboard!\nDán vào file cấu hình MCP của Antigravity, Claude Desktop, Claude Code hoặc Cursor.", "HTL TOOL - Revit MCP", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            copyPanel.Children.Add(copyStdioBtn);

            var copyHttpBtn = new Button { Content = "ChatGPT / Remote AI (HTTP)", Padding = new Thickness(10, 5, 10, 5) };
            copyHttpBtn.Click += (_, _) =>
            {
                string cmd = $"npx revit-mcp-server --transport http --port 3333 --revit-port {_settings.Port}" +
                             (string.IsNullOrEmpty(_settings.AuthToken) ? "" : $" --revit-token {_settings.AuthToken}");
                Clipboard.SetText(cmd);
                MessageBox.Show($"Đã copy lệnh khởi chạy HTTP MCP Server cho ChatGPT / Remote AI:\n\n{cmd}", "HTL TOOL - Revit MCP", MessageBoxButton.OK, MessageBoxImage.Information);
            };
            copyPanel.Children.Add(copyHttpBtn);
            Grid.SetRow(copyPanel, 2);
            root.Children.Add(copyPanel);

            // Live Activity Log
            _logBox = new TextBox
            {
                IsReadOnly = true,
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                Padding = new Thickness(10),
                Text = string.Join(Environment.NewLine, BridgeLogger.GetSnapshot().Select(e => e.ToString()))
            };
            Grid.SetRow(_logBox, 3);
            root.Children.Add(_logBox);

            // Footer Buttons
            var footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            var clearBtn = new Button { Content = "Xóa Log", Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
            clearBtn.Click += (_, _) => { BridgeLogger.Clear(); _logBox.Clear(); };
            var closeBtn = new Button { Content = "Đóng", Padding = new Thickness(14, 5, 14, 5) };
            closeBtn.Click += (_, _) => Close();
            footer.Children.Add(clearBtn);
            footer.Children.Add(closeBtn);
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            Content = root;

            RefreshStatus();
            BridgeLogger.OnLogAdded += OnLogAdded;
            _server.StateChanged += OnStateChanged;
            Closed += (_, _) =>
            {
                BridgeLogger.OnLogAdded -= OnLogAdded;
                _server.StateChanged -= OnStateChanged;
            };
        }

        private void OnLogAdded(LogEntry entry)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _logBox.AppendText(entry + Environment.NewLine);
                _logBox.ScrollToEnd();
            }));
        }

        private void OnStateChanged()
        {
            Dispatcher.BeginInvoke(new Action(RefreshStatus));
        }

        private void RefreshStatus()
        {
            string state = _server.IsRunning ? "ĐANG CHẠY (ONLINE)" : "ĐÃ DỪNG (OFFLINE)";
            _statusText.Text = $"Trạng thái: {state}  |  TCP: tcp://{_server.Endpoint}  |  Clients: {_server.ActiveClients}  |  Requests: {_server.TotalRequests}";
            _toggleServerBtn.Content = _server.IsRunning ? "Dừng Bridge" : "Bật Bridge";
        }

        private void SaveSettingsFromUi()
        {
            bool portChanged = false;
            if (int.TryParse(_portBox.Text.Trim(), out int newPort) && newPort >= 1024 && newPort <= 65535)
            {
                if (newPort != _settings.Port)
                {
                    _settings.Port = newPort;
                    portChanged = true;
                }
            }
            else
            {
                MessageBox.Show("TCP Port phải nằm trong khoảng 1024 - 65535.", "HTL TOOL - Revit MCP", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            _settings.AuthToken = _tokenBox.Text.Trim();
            _settings.AutoStart = _autoStartBox.IsChecked == true;
            _settings.AllowDynamicScripts = _allowScriptsBox.IsChecked == true;
            _settings.ConfirmDynamicScripts = _confirmScriptsBox.IsChecked == true;
            _settings.ConfirmDestructiveActions = _confirmDeleteBox.IsChecked == true;
            _settings.Save();

            if (portChanged && _server.IsRunning)
            {
                _server.Stop();
                _server.Start();
            }

            BridgeLogger.Info($"Settings saved (Port={_settings.Port}, AllowScripts={_settings.AllowDynamicScripts}, ConfirmScripts={_settings.ConfirmDynamicScripts}).");
            RefreshStatus();
            MessageBox.Show("Đã lưu cài đặt HTL TOOL AI Bridge.", "HTL TOOL - Revit MCP", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private string BuildStdioConfigSnippet()
        {
            string tokenEnv = string.IsNullOrEmpty(_settings.AuthToken)
                ? ""
                : $",\n        \"REVIT_MCP_TOKEN\": \"{_settings.AuthToken}\"";

            return
$@"{{
  ""mcpServers"": {{
    ""revit-mcp"": {{
      ""command"": ""node"",
      ""args"": [""C:/path/to/revit_mcp/packages/mcp-server/dist/index.js""],
      ""env"": {{
        ""REVIT_MCP_HOST"": ""{_settings.Host}"",
        ""REVIT_MCP_PORT"": ""{_settings.Port}""{tokenEnv}
      }}
    }}
  }}
}}";
        }
    }
}
