using System.Globalization;
using System.Windows;
using Netak.Core.Data;
using Netak.Core.Services;

namespace Netak.Desktop.Views;

public partial class Yemen4GPortalWindow : Window
{
    private const string PortalUrl = "https://ptc.gov.ye/4g";
    private readonly NetakDatabase _db;
    private readonly string _ssid;
    public bool BalanceSynced { get; private set; }

    public Yemen4GPortalWindow(NetakDatabase db, string ssid)
    {
        InitializeComponent();
        _db = db;
        _ssid = ssid;
        TxtSubscriberNumber.Text = _db.GetYemen4GNumber(ssid) ?? string.Empty;
        Loaded += Yemen4GPortalWindow_Loaded;
    }

    private async void Yemen4GPortalWindow_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await PortalWebView.EnsureCoreWebView2Async();
            PortalWebView.NavigationCompleted += PortalWebView_NavigationCompleted;
            PortalWebView.CoreWebView2.Navigate(PortalUrl);
        }
        catch (Exception ex)
        {
            TxtPortalStatus.Text = $"تعذر تشغيل المتصفح المدمج: {ex.Message}";
        }
    }

    private async void PortalWebView_NavigationCompleted(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!e.IsSuccess)
        {
            TxtPortalStatus.Text = "تعذر الاتصال ببوابة يمن فورجي. تأكد من اتصالك بالإنترنت وإيقاف أي VPN.";
            return;
        }

        TxtPortalStatus.Text = "البوابة جاهزة — أدخل رمز التحقق واضغط استعلام.";
        await TryAutoFillSubscriberNumberAsync();
    }

    private async Task TryAutoFillSubscriberNumberAsync()
    {
        string num = ByteFormatter.NormalizeToEnglishDigits(TxtSubscriberNumber.Text);
        if (string.IsNullOrEmpty(num) || PortalWebView.CoreWebView2 == null) return;

        // Auto-fill the first phone/text input on ptc.gov.ye/4g
        string script = $@"
            (function() {{
                var inputs = document.querySelectorAll('input[type=""text""], input[type=""tel""], input[type=""number""]');
                for (var i = 0; i < inputs.length; i++) {{
                    var inp = inputs[i];
                    if (inp.offsetParent !== null && !inp.disabled && !inp.readOnly) {{
                        inp.value = '{num}';
                        inp.dispatchEvent(new Event('input', {{ bubbles: true }}));
                        inp.dispatchEvent(new Event('change', {{ bubbles: true }}));
                        break;
                    }}
                }}
            }})();
        ";
        try
        {
            await PortalWebView.CoreWebView2.ExecuteScriptAsync(script);
        }
        catch
        {
            // Ignore script errors if portal DOM changes
        }
    }

    private async void SaveAndFill_Click(object sender, RoutedEventArgs e)
    {
        string num = ByteFormatter.NormalizeToEnglishDigits(TxtSubscriberNumber.Text);
        if (num.Length < 8)
        {
            MessageBox.Show("يرجى إدخال رقم يمن فورجي صحيح (9 أرقام تبدأ بـ 10).", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        TxtSubscriberNumber.Text = num;
        _db.SaveYemen4GNumber(_ssid, num);
        await TryAutoFillSubscriberNumberAsync();
        TxtPortalStatus.Text = "تم حفظ الرقم وتعبئته تلقائياً.";
    }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        PortalWebView.CoreWebView2?.Navigate(PortalUrl);
    }

    private void SyncBalance_Click(object sender, RoutedEventArgs e)
    {
        string raw = TxtSyncGb.Text.Trim().Replace(",", ".");
        if (!double.TryParse(raw, NumberStyles.Any, CultureInfo.InvariantCulture, out double remGb) || remGb < 0)
        {
            MessageBox.Show("أدخل الرصيد المتبقي بالجيجابايت بشكل صحيح (مثال: 9.4).", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _db.SyncActivePackageRemaining(_ssid, ByteFormatter.GigabytesToBytes(remGb));
        BalanceSynced = true;
        MessageBox.Show("تمت مزامنة عداد نتك مع الرصيد الرسمي بنجاح!", "تم التحديث", MessageBoxButton.OK, MessageBoxImage.Information);
        Close();
    }
}
