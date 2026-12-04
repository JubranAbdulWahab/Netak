using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Netak.Core.Services;
using Netak.Desktop.Services;

namespace Netak.Desktop;

public partial class MainWindow : Window
{
    private readonly WindowsNetworkService _networkService = new();
    private readonly QuotaStorageService _storage = new();
    private readonly WindowsProtectionService _protection = new();
    private readonly TrayNotificationService _tray = new();
    private readonly DispatcherTimer _timer = new();

    private QuotaTrackerEngine _quotaEngine;
    private AlertSettings _alertSettings;
    private readonly Dictionary<string, string> _blockedRules = new(StringComparer.OrdinalIgnoreCase);

    private string _currentWifiSsid = string.Empty;
    private long _pendingPeriodBytes = 0;
    private int _tickCounter = 0;
    private bool _isInitializing = true;
    private bool _isExplicitExit = false;
    private bool _shownBackgroundHint = false;

    public MainWindow()
    {
        InitializeComponent();

        _quotaEngine = _storage.LoadEngine(defaultQuotaGb: 15.0);
        _alertSettings = _storage.LoadAlertSettings();

        ChkBlockUpdates.IsChecked = _protection.IsWindowsUpdateBlocked();
        _isInitializing = false;

        _tray.ToggleWindowRequested += () => Dispatcher.Invoke(ToggleFlyoutWindow);
        _tray.ExitRequested += () => Dispatcher.Invoke(ExitApplication);

        PositionFlyoutAboveTaskbar();
        _currentWifiSsid = _networkService.GetActiveWifiSsid();
        RefreshAllUi(new TrafficSample(0, 0, 0, "جاري الاتصال..."));

        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += Timer_Tick;
        _timer.Start();
    }

    private void PositionFlyoutAboveTaskbar()
    {
        Rect workArea = SystemParameters.WorkArea;
        bool isRtlOs = CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;

        Left = isRtlOs ? workArea.Left + 12 : workArea.Right - Width - 12;
        Top = workArea.Bottom - Height - 12;
    }

    private void ToggleFlyoutWindow()
    {
        if (IsVisible)
        {
            Hide();
            return;
        }

        PositionFlyoutAboveTaskbar();
        Show();
        Activate();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (!_isExplicitExit && IsVisible)
        {
            Hide();
        }
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        var sample = _networkService.GetCurrentSample();
        var snapshot = _quotaEngine.RecordTrafficDelta(sample.DeltaBytes);
        _pendingPeriodBytes += sample.DeltaBytes;

        _tickCounter++;

        if (_tickCounter % 5 == 0)
        {
            string ssid = _networkService.GetActiveWifiSsid();
            if (!string.IsNullOrWhiteSpace(ssid))
                _currentWifiSsid = ssid;
        }

        if (_tickCounter >= 10)
        {
            _tickCounter = 0;
            FlushToDatabase(snapshot);
        }

        RefreshAllUi(sample);
    }

    private void FlushToDatabase(QuotaSnapshot snapshot)
    {
        _storage.SaveSnapshot(snapshot);
        if (_pendingPeriodBytes > 0)
        {
            _storage.AddPeriodDeltaBytes(_pendingPeriodBytes);
            _pendingPeriodBytes = 0;
        }
    }

    private void RefreshAllUi(TrafficSample sample)
    {
        var snapshot = _quotaEngine.GetSnapshot();
        var periods = _storage.GetPeriodUsageSummary();

        long liveDaily = periods.DailyBytes + _pendingPeriodBytes;
        long liveWeekly = periods.WeeklyBytes + _pendingPeriodBytes;
        long liveMonthly = periods.MonthlyBytes + _pendingPeriodBytes;

        string networkDisplay = !string.IsNullOrWhiteSpace(_currentWifiSsid)
            ? $"متصل بـ: {_currentWifiSsid}"
            : $"الشبكة: {sample.AdapterName}";
        TxtWifiName.Text = networkDisplay;

        string remainingText = snapshot.RemainingGb >= 1.0
            ? $"{snapshot.RemainingGb:0.00} GB"
            : $"{QuotaSnapshot.BytesToMb(snapshot.RemainingBytes):0.0} MB";

        TxtRemaining.Text = remainingText;
        TxtTotalQuota.Text = $"من {snapshot.TotalGb:0.00} GB";
        TxtConsumed.Text = $"مستهلك: {snapshot.ConsumedGb:0.00} GB";

        string downText = FormatSpeed(sample.DownloadBytesPerSec);
        TxtDownSpeed.Text = downText;
        TxtUpSpeed.Text = FormatSpeed(sample.UploadBytesPerSec);

        UpdateGaugeArc(snapshot.RemainingPercentage);
        _tray.UpdateTooltip(remainingText, downText);

        UpdatePeriodBar(BarDaily, TxtDailyDetail, QuotaSnapshot.BytesToGb(liveDaily), _alertSettings.DailyLimitGb);
        UpdatePeriodBar(BarWeekly, TxtWeeklyDetail, QuotaSnapshot.BytesToGb(liveWeekly), _alertSettings.WeeklyLimitGb);
        UpdatePeriodBar(BarMonthly, TxtMonthlyDetail, QuotaSnapshot.BytesToGb(liveMonthly), _alertSettings.MonthlyLimitGb);

        CheckAndDispatchAlerts(snapshot,
            QuotaSnapshot.BytesToGb(liveDaily),
            QuotaSnapshot.BytesToGb(liveWeekly),
            QuotaSnapshot.BytesToGb(liveMonthly));
    }

    private void CheckAndDispatchAlerts(QuotaSnapshot snapshot, double dailyGb, double weeklyGb, double monthlyGb)
    {
        bool settingsChanged = false;
        DateTime today = DateTime.Today;
        string dailyKey = today.ToString("yyyy-MM-dd");
        int diffFromSat = ((int)today.DayOfWeek - (int)DayOfWeek.Saturday + 7) % 7;
        string weeklyKey = today.AddDays(-diffFromSat).ToString("yyyy-MM-dd");
        string monthlyKey = today.ToString("yyyy-MM");

        if (_alertSettings.LowRemainingThresholdGb > 0 && snapshot.TotalQuotaBytes > 0)
        {
            if (snapshot.RemainingGb <= _alertSettings.LowRemainingThresholdGb)
            {
                if (_alertSettings.LastLowAlertKey != "FIRED")
                {
                    _tray.ShowNotification("تنبيه انخفاض الباقة — نتك",
                        $"باقي لك من الباقة {snapshot.RemainingGb:0.##} غيغا (الحد المحدد: {_alertSettings.LowRemainingThresholdGb:0.##} GB).");
                    _alertSettings.LastLowAlertKey = "FIRED";
                    settingsChanged = true;
                }
            }
            else if (!string.IsNullOrEmpty(_alertSettings.LastLowAlertKey))
            {
                _alertSettings.LastLowAlertKey = string.Empty;
                settingsChanged = true;
            }
        }

        if (_alertSettings.DailyLimitGb > 0 && dailyGb >= _alertSettings.DailyLimitGb && _alertSettings.LastDailyAlertKey != dailyKey)
        {
            _tray.ShowNotification("تجاوز الحد اليومي — نتك",
                $"استهلكت اليوم {dailyGb:0.00} GB وتجاوزت الحد المحدد ({_alertSettings.DailyLimitGb:0.00} GB).");
            _alertSettings.LastDailyAlertKey = dailyKey;
            settingsChanged = true;
        }

        if (_alertSettings.WeeklyLimitGb > 0 && weeklyGb >= _alertSettings.WeeklyLimitGb && _alertSettings.LastWeeklyAlertKey != weeklyKey)
        {
            _tray.ShowNotification("تجاوز الحد الأسبوعي — نتك",
                $"استهلكت هذا الأسبوع {weeklyGb:0.00} GB وتجاوزت الحد المحدد ({_alertSettings.WeeklyLimitGb:0.00} GB).");
            _alertSettings.LastWeeklyAlertKey = weeklyKey;
            settingsChanged = true;
        }

        if (_alertSettings.MonthlyLimitGb > 0 && monthlyGb >= _alertSettings.MonthlyLimitGb && _alertSettings.LastMonthlyAlertKey != monthlyKey)
        {
            _tray.ShowNotification("تجاوز الحد الشهري — نتك",
                $"استهلكت هذا الشهر {monthlyGb:0.00} GB وتجاوزت الحد المحدد ({_alertSettings.MonthlyLimitGb:0.00} GB).");
            _alertSettings.LastMonthlyAlertKey = monthlyKey;
            settingsChanged = true;
        }

        if (settingsChanged)
        {
            _storage.SaveAlertSettings(_alertSettings);
        }
    }

    private static void UpdatePeriodBar(System.Windows.Controls.ProgressBar bar, System.Windows.Controls.TextBlock label, double usedGb, double limitGb)
    {
        double pct = limitGb <= 0 ? 0 : Math.Min(100.0, (usedGb / limitGb) * 100.0);
        bar.Value = pct;
        label.Text = $"{usedGb:0.00} / {limitGb:0.00} GB ({pct:0}%)";

        bar.Foreground = pct >= 100
            ? new SolidColorBrush(Color.FromRgb(239, 68, 68))
            : pct >= 80
                ? new SolidColorBrush(Color.FromRgb(245, 158, 11))
                : new SolidColorBrush(Color.FromRgb(52, 211, 153));
    }

    private void UpdateGaugeArc(double percentage)
    {
        if (percentage <= 0.1)
        {
            GaugeArcPath.Data = null;
            return;
        }

        double clamped = Math.Min(99.99, percentage);
        double angle = clamped / 100.0 * 360.0;
        double rad = (angle - 90.0) * Math.PI / 180.0;

        const double cx = 78.0, cy = 78.0, radius = 70.0;
        Point start = new(cx, cy - radius);
        Point end = new(cx + radius * Math.Cos(rad), cy + radius * Math.Sin(rad));

        var figure = new PathFigure { StartPoint = start };
        figure.Segments.Add(new ArcSegment
        {
            Point = end,
            Size = new Size(radius, radius),
            IsLargeArc = angle > 180.0,
            SweepDirection = SweepDirection.Clockwise
        });

        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        GaugeArcPath.Data = geometry;
    }

    private static string FormatSpeed(long bytesPerSec) =>
        bytesPerSec >= 1024 * 1024
            ? $"{bytesPerSec / (1024.0 * 1024.0):0.00} MB/s"
            : $"{bytesPerSec / 1024.0:0.0} KB/s";

    private void BtnSettings_Click(object sender, RoutedEventArgs e)
    {
        bool show = SettingsPanel.Visibility != Visibility.Visible;
        SettingsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        CalibratePanel.Visibility = Visibility.Collapsed;
        FirewallPanel.Visibility = Visibility.Collapsed;

        if (show)
        {
            TxtSetTotalQuota.Text = _quotaEngine.GetSnapshot().TotalGb.ToString("0.##", CultureInfo.InvariantCulture);
            TxtSetLowAlert.Text = _alertSettings.LowRemainingThresholdGb.ToString("0.##", CultureInfo.InvariantCulture);
            TxtSetDailyLimit.Text = _alertSettings.DailyLimitGb.ToString("0.##", CultureInfo.InvariantCulture);
            TxtSetWeeklyLimit.Text = _alertSettings.WeeklyLimitGb.ToString("0.##", CultureInfo.InvariantCulture);
            TxtSetMonthlyLimit.Text = _alertSettings.MonthlyLimitGb.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }

    private void BtnSaveSettings_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseGb(TxtSetTotalQuota.Text, out double totalGb) ||
            !TryParseGb(TxtSetLowAlert.Text, out double lowGb) ||
            !TryParseGb(TxtSetDailyLimit.Text, out double dailyGb) ||
            !TryParseGb(TxtSetWeeklyLimit.Text, out double weeklyGb) ||
            !TryParseGb(TxtSetMonthlyLimit.Text, out double monthlyGb))
        {
            TxtStatusBar.Text = "يرجى إدخال أرقام صحيحة في حقول الإعدادات.";
            return;
        }

        if (Math.Abs(totalGb - _quotaEngine.GetSnapshot().TotalGb) > 0.01 && totalGb > 0)
        {
            var current = _quotaEngine.GetSnapshot();
            _quotaEngine = new QuotaTrackerEngine(QuotaSnapshot.GbToBytes(totalGb), current.DeviceConsumedBytes, current.ExternalConsumedBytes);
            _storage.SaveSnapshot(_quotaEngine.GetSnapshot());
        }

        _alertSettings.LowRemainingThresholdGb = lowGb;
        _alertSettings.DailyLimitGb = dailyGb;
        _alertSettings.WeeklyLimitGb = weeklyGb;
        _alertSettings.MonthlyLimitGb = monthlyGb;
        _alertSettings.LastLowAlertKey = string.Empty;
        _storage.SaveAlertSettings(_alertSettings);

        SettingsPanel.Visibility = Visibility.Collapsed;
        TxtStatusBar.Text = "تم حفظ إعدادات الباقة والإشعارات بنجاح ✓";
        RefreshAllUi(new TrafficSample(0, 0, 0, _currentWifiSsid));
    }

    private void BtnToggleCalibrate_Click(object sender, RoutedEventArgs e)
    {
        bool show = CalibratePanel.Visibility != Visibility.Visible;
        CalibratePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = Visibility.Collapsed;
        FirewallPanel.Visibility = Visibility.Collapsed;

        if (show)
        {
            TxtActualRemainingGb.Text = _quotaEngine.GetSnapshot().RemainingGb.ToString("0.00", CultureInfo.InvariantCulture);
            TxtActualRemainingGb.Focus();
            TxtActualRemainingGb.SelectAll();
        }
    }

    private void BtnApplyCalibration_Click(object sender, RoutedEventArgs e)
    {
        if (!TryParseGb(TxtActualRemainingGb.Text, out double actualGb))
        {
            TxtStatusBar.Text = "أدخل رقماً صحيحاً للرصيد المتبقي (مثال: 11.35).";
            return;
        }

        var snapshot = _quotaEngine.CalibrateRemainingGb(actualGb);
        _storage.SaveSnapshot(snapshot);
        CalibratePanel.Visibility = Visibility.Collapsed;
        TxtStatusBar.Text = "تمت معايرة الرصيد الفعلي بنجاح ✓";
        RefreshAllUi(new TrafficSample(0, 0, 0, _currentWifiSsid));
    }

    private void ChkBlockUpdates_Changed(object sender, RoutedEventArgs e)
    {
        if (_isInitializing) return;
        bool block = ChkBlockUpdates.IsChecked == true;
        var (_, msg) = _protection.SetWindowsUpdatesBlocked(block, _currentWifiSsid);
        TxtStatusBar.Text = msg;
    }

    private void BtnToggleFirewall_Click(object sender, RoutedEventArgs e)
    {
        bool show = FirewallPanel.Visibility != Visibility.Visible;
        FirewallPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        SettingsPanel.Visibility = Visibility.Collapsed;
        CalibratePanel.Visibility = Visibility.Collapsed;

        if (show)
            LstRunningApps.ItemsSource = _protection.GetRunningDesktopApps();
    }

    private void BtnRefreshApps_Click(object sender, RoutedEventArgs e)
    {
        LstRunningApps.ItemsSource = _protection.GetRunningDesktopApps();
    }

    private void BtnBlockSelectedApp_Click(object sender, RoutedEventArgs e)
    {
        if (LstRunningApps.SelectedItem is not RunningAppInfo app) return;
        var (ok, rule, msg) = _protection.BlockApplication(app.ExecutablePath);
        if (ok) _blockedRules[app.ExecutablePath] = rule;
        TxtStatusBar.Text = msg;
    }

    private void BtnUnblockSelectedApp_Click(object sender, RoutedEventArgs e)
    {
        if (LstRunningApps.SelectedItem is not RunningAppInfo app) return;
        if (_blockedRules.TryGetValue(app.ExecutablePath, out string? rule) && _protection.UnblockApplication(rule))
        {
            _blockedRules.Remove(app.ExecutablePath);
            TxtStatusBar.Text = $"تم فك الحظر عن {app.AppName} ✓";
        }
        else
        {
            TxtStatusBar.Text = $"لا توجد قاعدة حظر مسجلة لـ {app.AppName}.";
        }
    }

    private void BtnOpenYemen4G_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://yemen4g.yemen.net.ye") { UseShellExecute = true });
        }
        catch
        {
            TxtStatusBar.Text = "تعذر فتح بوابة يمن فورجي.";
        }
    }

    private void BtnHideToTray_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        if (!_shownBackgroundHint)
        {
            _shownBackgroundHint = true;
            _tray.ShowNotification("نتك يعمل في الخلفية",
                "سيستمر التطبيق بحساب الباقة وإرسال التنبيهات من الشريط السفلي.", isWarning: false);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_isExplicitExit)
        {
            e.Cancel = true;
            BtnHideToTray_Click(this, new RoutedEventArgs());
            return;
        }

        _timer.Stop();
        FlushToDatabase(_quotaEngine.GetSnapshot());
        _tray.Dispose();
        base.OnClosing(e);
    }

    private void ExitApplication()
    {
        _isExplicitExit = true;
        Close();
        Application.Current.Shutdown();
    }

    private static bool TryParseGb(string text, out double value) =>
        double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value >= 0;
}