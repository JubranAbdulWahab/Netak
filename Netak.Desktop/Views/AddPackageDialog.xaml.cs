using System.Globalization;
using System.Windows;
using Netak.Core.Services;

namespace Netak.Desktop.Views;

public partial class AddPackageDialog : Window
{
    public string PackageName { get; private set; } = "باقة 15 غيغا";
    public double PackageSizeGb { get; private set; } = 15;

    public AddPackageDialog(string networkSsid)
    {
        InitializeComponent();
        TxtNetworkHint.Text = $"للشبكة: {networkSsid} (سيتم أرشفة الباقة السابقة تلقائياً)";
    }

    private void Preset15_Click(object sender, RoutedEventArgs e) { TxtPackageName.Text = "باقة 15 غيغا"; TxtSizeGb.Text = "15"; }
    private void Preset25_Click(object sender, RoutedEventArgs e) { TxtPackageName.Text = "باقة 25 غيغا"; TxtSizeGb.Text = "25"; }
    private void Preset60_Click(object sender, RoutedEventArgs e) { TxtPackageName.Text = "باقة 60 غيغا"; TxtSizeGb.Text = "60"; }
    private void Preset130_Click(object sender, RoutedEventArgs e) { TxtPackageName.Text = "باقة 130 غيغا"; TxtSizeGb.Text = "130"; }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        string normalized = ByteFormatter.NormalizeToEnglishDigits(TxtSizeGb.Text.Replace(",", "."));
        if (!double.TryParse(TxtSizeGb.Text.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out double gb))
        {
            if (!double.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out gb))
            {
                MessageBox.Show("يرجى إدخال حجم باقة صحيح بالأرقام (مثال: 15).", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        if (gb <= 0 || gb > 5000)
        {
            MessageBox.Show("حجم الباقة يجب أن يكون أكبر من 0.", "تنبيه", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        PackageName = string.IsNullOrWhiteSpace(TxtPackageName.Text) ? $"باقة {gb} غيغا" : TxtPackageName.Text.Trim();
        PackageSizeGb = gb;
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
