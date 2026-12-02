using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Netak.Core.Data;
using Netak.Core.Models;
using Netak.Core.Services;
using Netak.Desktop.Services;
using Netak.Desktop.Views;

namespace Netak.Desktop;

public partial class MainWindow : Window
{
    private readonly NetakDatabase _db;
    private readonly UsageTrackerEngine _tracker;
    private readonly WindowsNetworkService _networkService;
    private readonly WindowsProtectionService _protectionService;
    private readonly DispatcherTimer _timer;

    private string _selectedSsid = "Jub";
    private string? _liveConnectedSsid;
    private List<DailyUsagePoint> _lastChartData = new();

    public MainWindow()
    {
        InitializeComponent();

        string dbFolder = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Netak");
        string dbPath = System.IO.Path.Combine(dbFolder, "netak.db");

        _db = new NetakDatabase(dbPath);
        _tracker = new UsageTrackerEngine(_db);
        _networkService = new WindowsNetworkService();
        _protectionService = new WindowsProtectionService();

        RefreshNetworksSidebar();
        RefreshDashboard();
        RefreshProtectionView();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _timer.Tick += MonitorTimer_Tick;
        _timer.Start();
    }

    private void MonitorTimer_Tick(object? sender, EventArgs e)
    {
        var snap = _networkService.CaptureSnapshot();
        var tick = _tracker.ProcessTick(snap.ActiveSsid, snap.TotalRxBytes, snap.TotalTxBytes, DateTime.Now);

        bool ssidChanged = !string.Equals(_liveConnectedSsid, tick.ActiveSsid, StringComparison.OrdinalIgnoreCase);
        _liveConnectedSsid = tick.ActiveSsid;

        if (string.IsNullOrWhiteSpace(_liveConnectedSsid))
        {
            TxtLiveNetworkStatus.Text = "غير متصل بشبكة";
            TxtLiveNetworkStatus.Foreground = (Brush)FindResource("AccentDanger");
        }
        else
        {
            TxtLiveNetworkStatus.Text = $"متصل الآن: {_liveConnectedSsid}";
            TxtLiveNetworkStatus.Foreground = (Brush)FindResource("AccentGreen");
        }

        TxtLiveDown.Text = $"⬇ {ByteFormatter.FormatSpeed(tick.DownloadBytesPerSec)}";
        TxtLiveUp.Text = $"⬆ {ByteFormatter.FormatSpeed(tick.UploadBytesPerSec)}";

        if (ssidChanged)
            RefreshNetworksSidebar();

        if (ViewDashboard.Visibility == Visibility.Visible)
            RefreshDashboard();
    }

    private void RefreshNetworksSidebar()
    {
        NetworksPanel.Children.Clear();
        var networks = _db.GetAllNetworks();

        foreach (var net in networks)
        {
            bool isSelected = string.Equals(net.Ssid, _selectedSsid, StringComparison.OrdinalIgnoreCase);
            bool isConnected = string.Equals(net.Ssid, _liveConnectedSsid, StringComparison.OrdinalIgnoreCase);

            var border = new Border
            {
                Background = isSelected ? new SolidColorBrush(Color.FromRgb(25, 45, 76)) : new SolidColorBrush(Color.FromRgb(18, 29, 51)),
                BorderBrush = isSelected ? new SolidColorBrush(Color.FromRgb(0, 229, 255)) : new SolidColorBrush(Color.FromRgb(36, 53, 84)),
                BorderThickness = new Thickness(isSelected ? 1.5 : 1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(0, 0, 0, 8),
                Cursor = System.Windows.Input.Cursors.Hand
            };

            var stack = new StackPanel();
            var topRow = new DockPanel();

            var title = new TextBlock
            {
                Text = net.Ssid,
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
                FontSize = 14
            };
            topRow.Children.Add(title);

            if (isConnected)
            {
                var dot = new TextBlock
                {
                    Text = "● متصل",
                    Foreground = new SolidColorBrush(Color.FromRgb(16, 185, 129)),
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    HorizontalAlignment = HorizontalAlignment.Left
                };
                topRow.Children.Add(dot);
            }

            stack.Children.Add(topRow);
            stack.Children.Add(new TextBlock
            {
                Text = net.DisplayName,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                FontSize = 11,
                Margin = new Thickness(0, 3, 0, 0)
            });

            border.Child = stack;
            border.MouseLeftButtonUp += (_, _) =>
            {
                _selectedSsid = net.Ssid;
                RefreshNetworksSidebar();
                RefreshDashboard();
                RefreshArchiveView();
            };

            NetworksPanel.Children.Add(border);
        }
    }

    private void RefreshDashboard()
    {
        TxtSelectedNetworkTitle.Text = $"شبكة: {_selectedSsid}";
        var summary = _db.GetUsageSummary(_selectedSsid);
        var activePkg = _db.GetActivePackage(_selectedSsid);

        TxtStatToday.Text = ByteFormatter.FormatArabic(summary.TodayBytes);
        TxtStatWeek.Text = ByteFormatter.FormatArabic(summary.WeekBytes);
        TxtStatMonth.Text = ByteFormatter.FormatArabic(summary.MonthBytes);
        TxtStatAllTime.Text = $"الإجمالي التراكمي: {ByteFormatter.FormatArabic(summary.AllTimeBytes)}";

        if (activePkg != null)
        {
            TxtPackageLabel.Text = activePkg.Name;
            TxtGaugeRemaining.Text = ByteFormatter.FormatEnglish(activePkg.RemainingBytes);
            TxtGaugeUsed.Text = ByteFormatter.FormatArabic(activePkg.ConsumedBytes);
            TxtGaugeTotal.Text = ByteFormatter.FormatArabic(activePkg.TotalBytes);
            TxtGaugePercent.Text = $"متبقي {activePkg.RemainingPercentage:0.#}%";

            DrawGaugeArc(activePkg.RemainingPercentage);

            var estDays = UsageCalculator.EstimateDaysRemaining(activePkg, summary.WeekBytes);
            TxtSmartForecast.Text = estDays.HasValue
                ? $"التوقع الذكي: باقتك الحالية تكفيك تقريباً {estDays.Value} يوم بناءً على معدل صرفك."
                : "التوقع الذكي: جاري جمع بيانات صرفك اليومي لحساب المدة المتوقعة للباقة.";

            TxtPackageDetails.Text = $"تاريخ تفعيل الباقة: {activePkg.StartDate:yyyy/MM/dd HH:mm} — يتم الخصم تلقائياً من شبكة {_selectedSsid} فقط.";
        }
        else
        {
            TxtPackageLabel.Text = "بدون باقة محددة";
            TxtGaugeRemaining.Text = ByteFormatter.FormatEnglish(summary.MonthBytes);
            TxtGaugeUsed.Text = ByteFormatter.FormatArabic(summary.TodayBytes);
            TxtGaugeTotal.Text = "غير محدد";
            TxtGaugePercent.Text = "استهلاك هذا الشهر";
            DrawGaugeArc(100);

            TxtSmartForecast.Text = "وضع المتابعة الحرة: يحسب استهلاكك اليومي والأسبوعي والشهري تلقائياً بدون الحاجة لإضافة باقة.";
            TxtPackageDetails.Text = "يمكنك الضغط على (إضافة باقة جديدة) في أي وقت عند تعبئة باقة 15 غيغا أو غيرها لمتابعة المتبقي بدقة.";
        }

        _lastChartData = summary.Last7Days;
        DrawUsageChart();
    }

    private void DrawGaugeArc(double percentage)
    {
        double clamped = Math.Clamp(percentage, 0.5, 99.9);
        double angle = clamped / 100.0 * 360.0;
        double radius = 97;
        double centerX = 110;
        double centerY = 110;

        double startAngleRad = -Math.PI / 2;
        double endAngleRad = startAngleRad + (angle * Math.PI / 180.0);

        Point startPoint = new(centerX + radius * Math.Cos(startAngleRad), centerY + radius * Math.Sin(startAngleRad));
        Point endPoint = new(centerX + radius * Math.Cos(endAngleRad), centerY + radius * Math.Sin(endAngleRad));

        bool isLargeArc = angle > 180.0;

        var figure = new PathFigure { StartPoint = startPoint };
        figure.Segments.Add(new ArcSegment
        {
            Point = endPoint,
            Size = new Size(radius, radius),
            IsLargeArc = isLargeArc,
            SweepDirection = SweepDirection.Clockwise
        });

        var geom = new PathGeometry();
        geom.Figures.Add(figure);
        GaugeArcPath.Data = geom;
    }

    private void UsageChartCanvas_SizeChanged(object sender, SizeChangedEventArgs e) => DrawUsageChart();

    private void DrawUsageChart()
    {
        UsageChartCanvas.Children.Clear();
        if (_lastChartData.Count == 0) return;

        double w = UsageChartCanvas.ActualWidth;
        double h = UsageChartCanvas.ActualHeight;
        if (w < 40 || h < 40) return;

        long maxBytes = Math.Max(1, _lastChartData.Max(p => p.TotalBytes));
        double stepX = w / Math.Max(1, _lastChartData.Count - 1);
        double padBottom = 22;
        double usableH = h - padBottom - 10;

        var linePoints = new PointCollection();
        var areaPoints = new PointCollection { new Point(0, h - padBottom) };

        for (int i = 0; i < _lastChartData.Count; i++)
        {
            double x = i * stepX;
            double ratio = (double)_lastChartData[i].TotalBytes / maxBytes;
            double y = (h - padBottom) - (ratio * usableH);

            linePoints.Add(new Point(x, y));
            areaPoints.Add(new Point(x, y));

            var lbl = new TextBlock
            {
                Text = _lastChartData[i].Date.ToString("dd/MM"),
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                FontSize = 10
            };
            Canvas.SetLeft(lbl, Math.Max(0, x - 14));
            Canvas.SetTop(lbl, h - 16);
            UsageChartCanvas.Children.Add(lbl);
        }

        areaPoints.Add(new Point(w, h - padBottom));

        var fillBrush = new LinearGradientBrush(
            Color.FromArgb(110, 0, 229, 255),
            Color.FromArgb(5, 0, 229, 255),
            90);

        UsageChartCanvas.Children.Add(new Polygon { Points = areaPoints, Fill = fillBrush });
        UsageChartCanvas.Children.Add(new Polyline
        {
            Points = linePoints,
            Stroke = new SolidColorBrush(Color.FromRgb(0, 229, 255)),
            StrokeThickness = 2.5
        });
    }

    private void NavDashboard_Click(object sender, RoutedEventArgs e)
    {
        ViewDashboard.Visibility = Visibility.Visible;
        ViewProtection.Visibility = Visibility.Collapsed;
        ViewArchive.Visibility = Visibility.Collapsed;
        RefreshDashboard();
    }

    private void NavProtection_Click(object sender, RoutedEventArgs e)
    {
        ViewDashboard.Visibility = Visibility.Collapsed;
        ViewProtection.Visibility = Visibility.Visible;
        ViewArchive.Visibility = Visibility.Collapsed;
        RefreshProtectionView();
    }

    private void NavArchive_Click(object sender, RoutedEventArgs e)
    {
        ViewDashboard.Visibility = Visibility.Collapsed;
        ViewProtection.Visibility = Visibility.Collapsed;
        ViewArchive.Visibility = Visibility.Visible;
        RefreshArchiveView();
    }

    private void AddPackage_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new AddPackageDialog(_selectedSsid) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            long bytes = ByteFormatter.GigabytesToBytes(dlg.PackageSizeGb);
            _db.AddNewPackage(_selectedSsid, dlg.PackageName, bytes);
            RefreshDashboard();
            RefreshArchiveView();
            MessageBox.Show($"تم تفعيل ({dlg.PackageName}) بنجاح لشبكة {_selectedSsid}!", "نتك", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OpenYemen4GPortal_Click(object sender, RoutedEventArgs e)
    {
        var portal = new Yemen4GPortalWindow(_db, _selectedSsid) { Owner = this };
        portal.ShowDialog();
        if (portal.BalanceSynced)
            RefreshDashboard();
    }

    private void RefreshProtectionView()
    {
        bool blocked = _protectionService.IsWindowsUpdateBlocked();
        TxtProtectionBadge.Text = blocked ? "🛡️ وضع الحماية: مفعّل (التحديثات متوقفة)" : "🛡️ وضع الحماية: عادي";
        ListRunningApps.ItemsSource = _protectionService.GetRunningDesktopApps();
        ListBlockedApps.ItemsSource = _db.GetBlockedApps();
    }

    private void BlockUpdates_Click(object sender, RoutedEventArgs e)
    {
        var res = _protectionService.SetWindowsUpdatesBlocked(true, _selectedSsid);
        MessageBox.Show(res.Message, "حماية الباقة", MessageBoxButton.OK, MessageBoxImage.Information);
        RefreshProtectionView();
    }

    private void RestoreUpdates_Click(object sender, RoutedEventArgs e)
    {
        var res = _protectionService.SetWindowsUpdatesBlocked(false, _selectedSsid);
        MessageBox.Show(res.Message, "حماية الباقة", MessageBoxButton.OK, MessageBoxImage.Information);
        RefreshProtectionView();
    }

    private void RefreshApps_Click(object sender, RoutedEventArgs e) => RefreshProtectionView();

    private void BlockSelectedApp_Click(object sender, RoutedEventArgs e)
    {
        if (ListRunningApps.SelectedItem is not RunningAppInfo app)
        {
            MessageBox.Show("اختر برنامجاً من القائمة أولاً.", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        BlockAppByPath(app.AppName, app.ExecutablePath);
    }

    private void BrowseAndBlockApp_Click(object sender, RoutedEventArgs e)
    {
        var ofd = new OpenFileDialog { Filter = "البرامج (*.exe)|*.exe", Title = "اختر البرنامج المراد قطع الإنترنت عنه" };
        if (ofd.ShowDialog() == true)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(ofd.FileName);
            BlockAppByPath(name, ofd.FileName);
        }
    }

    private void BlockAppByPath(string name, string exePath)
    {
        var res = _protectionService.BlockApplication(exePath);
        if (res.Success)
        {
            _db.SaveBlockedApp(name, exePath, res.RuleName);
            RefreshProtectionView();
        }
        MessageBox.Show(res.Message, "جدار حماية نتك", MessageBoxButton.OK, res.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
    }

    private void UnblockSelectedApp_Click(object sender, RoutedEventArgs e)
    {
        if (ListBlockedApps.SelectedItem is not BlockedAppItem item)
        {
            MessageBox.Show("اختر برنامجاً محظوراً من القائمة أولاً.", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _protectionService.UnblockApplication(item.FirewallRuleName);
        _db.RemoveBlockedApp(item.ExecutablePath);
        RefreshProtectionView();
        MessageBox.Show($"تم السماح للبرنامج {item.AppName} بالاتصال بالإنترنت مجدداً.", "تم", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void RefreshArchiveView()
    {
        var rows = _db.GetPackageHistory().Select(p => new
        {
            p.NetworkSsid,
            p.Name,
            TotalDisplay = ByteFormatter.FormatArabic(p.TotalBytes),
            ConsumedDisplay = ByteFormatter.FormatArabic(p.ConsumedBytes),
            StartDateDisplay = p.StartDate.ToString("yyyy/MM/dd HH:mm"),
            StatusDisplay = p.IsActive ? "🟢 نشطة حالياً" : $"مؤرشفة ({p.EndDate:yyyy/MM/dd})"
        }).ToList();

        GridPackageHistory.ItemsSource = rows;
    }
}
