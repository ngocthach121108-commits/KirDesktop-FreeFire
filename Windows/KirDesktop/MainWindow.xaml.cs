using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KirDesktop.Models;
using KirDesktop.Networking;
using KirDesktop.Rendering;
using Microsoft.Win32;

namespace KirDesktop;

public partial class MainWindow : Window
{
    private readonly string _profilePath = Path.Combine(AppContext.BaseDirectory, "Profiles", "freefire-default.json");
    private readonly string _settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KirDesktop", "settings.json");

    private readonly ScreenReceiver _receiver = new();
    private readonly DispatcherTimer _metricsTimer;

    private AppSettings _settings = new();
    private ControlProfile _profile = new();
    private bool _loadingAdapters;
    private bool _isFullscreen;
    private WindowState _savedWindowState;
    private WindowStyle _savedWindowStyle;

    private long _frameCount;
    private DateTime _metricsWindowStart = DateTime.UtcNow;
    private DateTime _lastFrameAt = DateTime.MinValue;
    private int _lastPixelWidth;
    private int _lastPixelHeight;

    // Drag state for visual layout editor
    private int _dragIndex = -1;
    private Point _dragOffsetInBadge;
    private Border? _dragBadge;

    public MainWindow()
    {
        InitializeComponent();

        _receiver.FrameReady += OnFrameReady;
        _receiver.ClientConnected += remote => Dispatcher.InvokeAsync(() => OnClientConnected(remote));
        _receiver.ClientDisconnected += () => Dispatcher.InvokeAsync(OnClientDisconnected);
        _receiver.LogMessage += AddLog;
        _receiver.FatalError += err => Dispatcher.InvokeAsync(() =>
        {
            AddLog("Receiver fatal error: " + err);
            StopReceiverUi();
        });

        _metricsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _metricsTimer.Tick += MetricsTimer_Tick;
        _metricsTimer.Start();

        _settings = AppSettings.Load(_settingsPath, AddLog);
        ApplySettingsToUi();
        RefreshAdapters();
        LoadProfile();

        Loaded += (_, _) =>
        {
            DrawVisualProfile();
            if (_settings.AutoStartReceiver)
                StartReceiver();
        };
        Closed += (_, _) =>
        {
            SaveSettingsFromUi();
            _metricsTimer.Stop();
            _receiver.Dispose();
        };

        AddLog("Kir Desktop initialized.");
        AddLog("Transport: TCP/JPEG over trusted local network. USB data bridge is not included.");
    }

    private void ApplySettingsToUi()
    {
        PortText.Text = _settings.Port.ToString();
        OverlayToggle.IsChecked = _settings.ShowOverlay;
        AutoStartToggle.IsChecked = _settings.AutoStartReceiver;
        OpacitySlider.Value = _settings.OverlayOpacity;
        OpacityLabel.Text = $"{Math.Round(_settings.OverlayOpacity * 100):0}%";
        if (OverlayCanvas is not null)
        {
            OverlayCanvas.Visibility = _settings.ShowOverlay ? Visibility.Visible : Visibility.Collapsed;
            OverlayCanvas.Opacity = _settings.OverlayOpacity;
        }
    }

    private void SaveSettingsFromUi()
    {
        if (int.TryParse(PortText.Text.Trim(), out int p) && p is >= 1024 and <= 65535)
            _settings.Port = p;

        _settings.ShowOverlay = OverlayToggle.IsChecked == true;
        _settings.AutoStartReceiver = AutoStartToggle.IsChecked == true;
        _settings.OverlayOpacity = OpacitySlider.Value;
        if (NetworkAdapterCombo.SelectedItem is AdapterEntry entry)
            _settings.SelectedAdapterAddress = entry.Address;

        _settings.Save(_settingsPath, AddLog);
    }

    private void StartButton_Click(object sender, RoutedEventArgs e)
    {
        if (_receiver.IsRunning)
            StopReceiverUi();
        else
            StartReceiver();
    }

    private void StartReceiver()
    {
        if (_receiver.IsRunning) return;
        if (!int.TryParse(PortText.Text.Trim(), out int port) || port is < 1024 or > 65535)
        {
            MessageBox.Show("Enter a TCP port between 1024 and 65535.", "Invalid port", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            _receiver.Start(port);
            SaveSettingsFromUi();
            PortText.IsEnabled = false;
            NetworkAdapterCombo.IsEnabled = false;
            StartButton.Content = "STOP RECEIVER";
            StartButton.Background = new SolidColorBrush(Color.FromRgb(145, 49, 62));
            StartButton.BorderBrush = new SolidColorBrush(Color.FromRgb(196, 77, 92));
            SetConnectionState(true, $"LISTENING · TCP {port}");
            FooterStatus.Text = $"Receiver active · TCP {port}";
            ConnectionHint.Text = "Waiting for the iPhone broadcast. Keep both devices on the same trusted network.";
        }
        catch (SocketException ex)
        {
            AddLog($"Socket error ({ex.SocketErrorCode}): {ex.Message}");
            MessageBox.Show($"Could not start the receiver.\n{ex.Message}\n\nCheck the port and Windows Firewall.", "Receiver error", MessageBoxButton.OK, MessageBoxImage.Error);
            StopReceiverUi();
        }
        catch (Exception ex)
        {
            AddLog("Receiver error: " + ex.Message);
            StopReceiverUi();
        }
    }

    private void StopReceiverUi()
    {
        _receiver.Stop();
        StartButton.Content = "START RECEIVER";
        StartButton.Background = new SolidColorBrush(Color.FromRgb(8, 126, 170));
        StartButton.BorderBrush = new SolidColorBrush(Color.FromRgb(32, 184, 232));
        PortText.IsEnabled = true;
        NetworkAdapterCombo.IsEnabled = true;
        SetConnectionState(false, "SYSTEM STANDBY");
        FooterStatus.Text = "Ready · TCP receiver stopped";
        ClientText.Text = "No device connected";
        PreviewImage.Source = null;
        _lastPixelWidth = 0;
        _lastPixelHeight = 0;
        EmptyHint.Visibility = Visibility.Visible;
        FpsText.Text = "0.0";
        SizeText.Text = "—";
        BitrateText.Text = "0.0 Mbps";
        DroppedText.Text = "0";
        ConnectionHint.Text = "Connect iPhone and PC to the same trusted Wi-Fi.";
        DrawVisualProfile();
    }

    private void OnClientConnected(string remote)
    {
        ClientText.Text = "Connected: " + remote;
        ConnectionHint.Text = "Receiving the iPhone screen stream.";
        SetConnectionState(true, "DEVICE CONNECTED");
        _frameCount = 0;
        _metricsWindowStart = DateTime.UtcNow;
    }

    private void OnClientDisconnected()
    {
        ClientText.Text = "No device connected";
        FpsText.Text = "0.0";
        BitrateText.Text = "0.0 Mbps";
        if (_receiver.IsRunning)
        {
            ConnectionHint.Text = "Waiting for the iPhone broadcast…";
            SetConnectionState(true, $"LISTENING · TCP {PortText.Text}");
        }
    }

    private void OnFrameReady(byte[] jpeg)
    {
        try
        {
            BitmapImage bitmap;
            using (var ms = new MemoryStream(jpeg, writable: false))
            {
                bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bitmap.StreamSource = ms;
                bitmap.EndInit();
                bitmap.Freeze();
            }

            Dispatcher.InvokeAsync(() =>
            {
                bool dimensionsChanged = _lastPixelWidth != bitmap.PixelWidth || _lastPixelHeight != bitmap.PixelHeight;
                _lastPixelWidth = bitmap.PixelWidth;
                _lastPixelHeight = bitmap.PixelHeight;

                PreviewImage.Source = bitmap;
                EmptyHint.Visibility = Visibility.Collapsed;
                SizeText.Text = $"{bitmap.PixelWidth} × {bitmap.PixelHeight}";
                Interlocked.Increment(ref _frameCount);
                _lastFrameAt = DateTime.UtcNow;

                if (dimensionsChanged)
                    DrawVisualProfile();
            });
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or System.Runtime.InteropServices.COMException)
        {
            AddLog("Could not decode a frame: " + ex.Message);
        }
    }

    private void MetricsTimer_Tick(object? sender, EventArgs e)
    {
        DateTime now = DateTime.UtcNow;
        double elapsed = (now - _metricsWindowStart).TotalSeconds;
        if (elapsed < 0.95) return;

        long frames = Interlocked.Exchange(ref _frameCount, 0);
        long bytes = _receiver.ConsumeWindowBytes();
        _metricsWindowStart = now;

        if (_lastFrameAt == DateTime.MinValue || (now - _lastFrameAt).TotalSeconds > 1.5)
        {
            FpsText.Text = "0.0";
            BitrateText.Text = "0.0 Mbps";
        }
        else
        {
            FpsText.Text = (frames / elapsed).ToString("0.0");
            double mbps = (bytes * 8.0) / (elapsed * 1_000_000.0);
            BitrateText.Text = $"{mbps:0.0} Mbps";
        }

        DroppedText.Text = _receiver.TotalDroppedFrames.ToString();
    }

    private void SetConnectionState(bool active, string label)
    {
        StatusDot.Fill = active ? new SolidColorBrush(Color.FromRgb(67, 217, 255)) : new SolidColorBrush(Color.FromRgb(120, 134, 154));
        HeaderStatus.Text = label;
        HeaderStatus.Foreground = active ? new SolidColorBrush(Color.FromRgb(105, 224, 255)) : new SolidColorBrush(Color.FromRgb(184, 200, 218));
    }

    private void CopyIp_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(IpText.Text) || IpText.Text.Contains("No IPv4")) return;
        Clipboard.SetText(IpText.Text);
        AddLog("PC IPv4 copied to clipboard.");
        FooterStatus.Text = "PC IPv4 copied";
    }

    private void RefreshIp_Click(object sender, RoutedEventArgs e) => RefreshAdapters();

    private void RefreshAdapters()
    {
        _loadingAdapters = true;
        NetworkAdapterCombo.Items.Clear();

        var adapters = NetworkInterface.GetAllNetworkInterfaces()
            .Where(a => a.OperationalStatus == OperationalStatus.Up && a.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(a => a.GetIPProperties().UnicastAddresses
                .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(u.Address))
                .Select(u => new AdapterEntry(
                    a.Name,
                    a.Description,
                    u.Address.ToString(),
                    a.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))))
            .OrderByDescending(a => a.HasGateway)
            .ThenBy(a => a.Name)
            .ToList();

        foreach (var adapter in adapters)
            NetworkAdapterCombo.Items.Add(adapter);

        if (adapters.Count > 0)
        {
            int savedIdx = !string.IsNullOrEmpty(_settings.SelectedAdapterAddress)
                ? adapters.FindIndex(a => a.Address == _settings.SelectedAdapterAddress)
                : -1;
            NetworkAdapterCombo.SelectedIndex = savedIdx >= 0 ? savedIdx : 0;
        }
        else
        {
            IpText.Text = "No IPv4 found";
        }

        _loadingAdapters = false;
        UpdateSelectedIp();
        AddLog(adapters.Count == 0 ? "No active IPv4 network adapter found." : $"Detected {adapters.Count} active IPv4 address(es).");
    }

    private void NetworkAdapterCombo_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_loadingAdapters) UpdateSelectedIp();
    }

    private void UpdateSelectedIp()
    {
        if (NetworkAdapterCombo.SelectedItem is AdapterEntry entry)
        {
            IpText.Text = entry.Address;
            ConnectionHint.Text = $"Network: {entry.Description}. Use this address in the iPhone app.";
        }
    }

    private void AutoStartToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        SaveSettingsFromUi();
    }

    private void OverlayToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (OverlayCanvas is null) return;
        OverlayCanvas.Visibility = OverlayToggle.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (IsLoaded) SaveSettingsFromUi();
    }

    private void EditLayoutToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (OverlayCanvas is null) return;
        bool editing = EditLayoutToggle.IsChecked == true;
        OverlayCanvas.IsHitTestVisible = editing;
        if (editing && OverlayToggle.IsChecked != true)
            OverlayToggle.IsChecked = true;
        PreviewBadgeText.Text = editing ? "EDIT LAYOUT MODE (DRAG KEYS)" : "LIVE PREVIEW";
        DrawVisualProfile();
    }

    private void OpacitySlider_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (OverlayCanvas is null || OpacityLabel is null) return;
        OverlayCanvas.Opacity = OpacitySlider.Value;
        OpacityLabel.Text = $"{Math.Round(OpacitySlider.Value * 100):0}%";
        if (IsLoaded) SaveSettingsFromUi();
    }

    private void PreviewRoot_SizeChanged(object sender, SizeChangedEventArgs e) => DrawVisualProfile();

    private Rect GetActiveVideoRect() =>
        ViewportMath.ComputeUniformImageRect(OverlayCanvas.ActualWidth, OverlayCanvas.ActualHeight, _lastPixelWidth, _lastPixelHeight);

    private void DrawVisualProfile()
    {
        if (OverlayCanvas is null) return;
        OverlayCanvas.Children.Clear();

        double width = OverlayCanvas.ActualWidth;
        double height = OverlayCanvas.ActualHeight;
        if (width < 10 || height < 10) return;

        Rect videoRect = GetActiveVideoRect();
        if (videoRect.IsEmpty || videoRect.Width < 10 || videoRect.Height < 10) return;

        bool editing = EditLayoutToggle.IsChecked == true;

        for (int i = 0; i < _profile.Controls.Count; i++)
        {
            int index = i;
            ControlPoint point = _profile.Controls[i];
            bool isMovement = string.Equals(point.Kind, "movement", StringComparison.OrdinalIgnoreCase);

            var bg = isMovement
                ? Color.FromArgb(215, 8, 126, 170)
                : Color.FromArgb(215, 168, 92, 18);
            var border = editing
                ? Color.FromArgb(255, 255, 220, 90)
                : (isMovement ? Color.FromArgb(230, 91, 220, 255) : Color.FromArgb(230, 255, 180, 75));

            var badge = new Border
            {
                Background = new SolidColorBrush(bg),
                BorderBrush = new SolidColorBrush(border),
                BorderThickness = new Thickness(editing ? 1.5 : 1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 4, 9, 4),
                Cursor = editing ? Cursors.SizeAll : Cursors.Arrow,
                Child = new TextBlock
                {
                    Text = point.Label,
                    Foreground = Brushes.White,
                    FontWeight = FontWeights.Bold,
                    FontSize = 12
                }
            };

            if (editing)
            {
                badge.MouseLeftButtonDown += (s, e) => Badge_MouseLeftButtonDown(index, badge, e);
                badge.MouseMove += (s, e) => Badge_MouseMove(e);
                badge.MouseLeftButtonUp += (s, e) => Badge_MouseLeftButtonUp(badge, e);
                badge.MouseRightButtonUp += (s, e) =>
                {
                    RemoveKeyAt(index);
                    e.Handled = true;
                };
            }

            badge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double bw = badge.DesiredSize.Width;
            double bh = badge.DesiredSize.Height;

            double left = videoRect.X + point.X * videoRect.Width - bw / 2.0;
            double top = videoRect.Y + point.Y * videoRect.Height - bh / 2.0;

            left = Math.Clamp(left, videoRect.X, Math.Max(videoRect.X, videoRect.Right - bw));
            top = Math.Clamp(top, videoRect.Y, Math.Max(videoRect.Y, videoRect.Bottom - bh));

            Canvas.SetLeft(badge, left);
            Canvas.SetTop(badge, top);
            OverlayCanvas.Children.Add(badge);
        }
    }

    private void Badge_MouseLeftButtonDown(int index, Border badge, MouseButtonEventArgs e)
    {
        _dragIndex = index;
        _dragBadge = badge;
        _dragOffsetInBadge = e.GetPosition(badge);
        badge.CaptureMouse();
        e.Handled = true;
    }

    private void Badge_MouseMove(MouseEventArgs e)
    {
        if (_dragIndex < 0 || _dragBadge is null || e.LeftButton != MouseButtonState.Pressed) return;

        Rect videoRect = GetActiveVideoRect();
        if (videoRect.IsEmpty || videoRect.Width < 10 || videoRect.Height < 10) return;

        Point posInCanvas = e.GetPosition(OverlayCanvas);
        double bw = _dragBadge.ActualWidth;
        double bh = _dragBadge.ActualHeight;

        double left = Math.Clamp(posInCanvas.X - _dragOffsetInBadge.X, videoRect.X, Math.Max(videoRect.X, videoRect.Right - bw));
        double top = Math.Clamp(posInCanvas.Y - _dragOffsetInBadge.Y, videoRect.Y, Math.Max(videoRect.Y, videoRect.Bottom - bh));

        Canvas.SetLeft(_dragBadge, left);
        Canvas.SetTop(_dragBadge, top);

        Point center = new(left + bw / 2.0, top + bh / 2.0);
        Point norm = ViewportMath.ToNormalized(center, videoRect);
        ControlPoint current = _profile.Controls[_dragIndex];
        _profile.Controls[_dragIndex] = current with { X = norm.X, Y = norm.Y };
    }

    private void Badge_MouseLeftButtonUp(Border badge, MouseButtonEventArgs e)
    {
        if (_dragIndex < 0) return;
        badge.ReleaseMouseCapture();
        _dragIndex = -1;
        _dragBadge = null;
        e.Handled = true;
    }

    private void AddKey_Click(object sender, RoutedEventArgs e)
    {
        string label = NewKeyText.Text.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(label) || label.Length > 16)
        {
            MessageBox.Show("Enter a key label (1–16 characters).", "Invalid key label", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _profile.Controls.Add(new ControlPoint(label, 0.5, 0.5, "action"));
        if (EditLayoutToggle.IsChecked != true)
            EditLayoutToggle.IsChecked = true;
        else
            DrawVisualProfile();

        AddLog($"Added key '{label}' at center. Drag to position and click SAVE.");
    }

    private void RemoveKeyAt(int index)
    {
        if (index < 0 || index >= _profile.Controls.Count) return;
        string removed = _profile.Controls[index].Label;
        _profile.Controls.RemoveAt(index);
        DrawVisualProfile();
        AddLog($"Removed key '{removed}'. Click SAVE to persist.");
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _profile.Save(_profilePath);
            FooterStatus.Text = "Visual profile saved";
            AddLog("Saved visual layout profile to " + _profilePath);
        }
        catch (Exception ex)
        {
            AddLog("Could not save profile: " + ex.Message);
        }
    }

    private void ResetProfile_Click(object sender, RoutedEventArgs e)
    {
        _profile = new ControlProfile();
        DrawVisualProfile();
        AddLog("Reset visual layout to Free Fire defaults (click SAVE to overwrite JSON).");
    }

    private void ReloadProfile_Click(object sender, RoutedEventArgs e)
    {
        LoadProfile();
        DrawVisualProfile();
        AddLog("Visual layout profile reloaded.");
    }

    private void OpenProfile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!File.Exists(_profilePath)) _profile.Save(_profilePath);
            Process.Start(new ProcessStartInfo(_profilePath) { UseShellExecute = true });
        }
        catch (Exception ex) { AddLog("Could not open profile: " + ex.Message); }
    }

    private void LoadProfile() => _profile = ControlProfile.Load(_profilePath, AddLog);

    private void Screenshot_Click(object sender, RoutedEventArgs e) => CaptureScreenshot();

    private void CaptureScreenshot()
    {
        if (PreviewImage.Source is not BitmapSource bitmap)
        {
            FooterStatus.Text = "No frame to capture";
            return;
        }

        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "KirDesktop");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, $"KirDesktop-{DateTime.Now:yyyyMMdd-HHmmss}.png");

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var fs = File.Create(file))
                encoder.Save(fs);

            FooterStatus.Text = "Screenshot saved";
            AddLog("Screenshot saved: " + file);
        }
        catch (Exception ex)
        {
            AddLog("Screenshot failed: " + ex.Message);
        }
    }

    private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void ToggleFullscreen()
    {
        _isFullscreen = !_isFullscreen;
        if (_isFullscreen)
        {
            _savedWindowState = WindowState;
            _savedWindowStyle = WindowStyle;

            HeaderRow.Height = new GridLength(0);
            FooterRow.Height = new GridLength(0);
            SidePanelCol.Width = new GridLength(0);
            LogRow.Height = new GridLength(0);
            RootGrid.Margin = new Thickness(0);
            PreviewBorder.Margin = new Thickness(0);
            PreviewBorder.BorderThickness = new Thickness(0);
            PreviewBorder.CornerRadius = new CornerRadius(0);
            FullscreenButton.Content = "EXIT FULLSCREEN (ESC)";

            WindowStyle = WindowStyle.None;
            WindowState = WindowState.Maximized;
        }
        else
        {
            WindowStyle = _savedWindowStyle;
            WindowState = _savedWindowState;

            HeaderRow.Height = GridLength.Auto;
            FooterRow.Height = GridLength.Auto;
            SidePanelCol.Width = new GridLength(345);
            LogRow.Height = new GridLength(116);
            RootGrid.Margin = new Thickness(20);
            PreviewBorder.Margin = new Thickness(0, 0, 16, 14);
            PreviewBorder.BorderThickness = new Thickness(1);
            PreviewBorder.CornerRadius = new CornerRadius(12);
            FullscreenButton.Content = "FULLSCREEN (F11)";
        }
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F11)
        {
            ToggleFullscreen();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            if (_isFullscreen)
            {
                ToggleFullscreen();
                e.Handled = true;
            }
            else if (EditLayoutToggle.IsChecked == true)
            {
                EditLayoutToggle.IsChecked = false;
                e.Handled = true;
            }
        }
        else if (e.Key == Key.F12)
        {
            CaptureScreenshot();
            e.Handled = true;
        }
    }

    private void ExportLog_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export Kir Desktop log",
            Filter = "Text log (*.txt)|*.txt",
            FileName = $"KirDesktop-{DateTime.Now:yyyyMMdd-HHmmss}.txt"
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, LogText.Text);
            FooterStatus.Text = "Log exported";
            AddLog("Log exported to " + dialog.FileName);
        }
        catch (Exception ex) { AddLog("Log export failed: " + ex.Message); }
    }

    private void ClearLog_Click(object sender, RoutedEventArgs e) => LogText.Clear();

    private void AddLog(string message)
    {
        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.InvokeAsync(() => AddLog(message));
            return;
        }
        if (LogText is null) return;
        LogText.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        if (LogText.LineCount > 1200)
            LogText.Text = string.Join(Environment.NewLine, LogText.Text.Split(Environment.NewLine).TakeLast(1000));
        LogText.ScrollToEnd();
    }

    private sealed record AdapterEntry(string Name, string Description, string Address, bool HasGateway)
    {
        public override string ToString() => $"{Name} · {Address}";
    }
}
