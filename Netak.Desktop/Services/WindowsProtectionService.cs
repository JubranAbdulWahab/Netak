using System.Diagnostics;
using System.IO;
using System.ServiceProcess;

namespace Netak.Desktop.Services;

public record RunningAppInfo(string AppName, string ExecutablePath, int ProcessId);

public class WindowsProtectionService
{
    private static readonly string[] UpdateServices = { "wuauserv", "DoSvc", "UsoSvc" };

    public (bool Success, string Message) SetWindowsUpdatesBlocked(bool block, string? wifiSsid)
    {
        var messages = new List<string>();
        bool anyError = false;

        foreach (var serviceName in UpdateServices)
        {
            try
            {
                string startMode = block ? "disabled" : "demand";
                RunCommand("sc", $"config {serviceName} start= {startMode}");

                using var sc = new ServiceController(serviceName);
                if (block && sc.Status != ServiceControllerStatus.Stopped && sc.Status != ServiceControllerStatus.StopPending)
                {
                    sc.Stop();
                    sc.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(4));
                }
                else if (!block && sc.Status == ServiceControllerStatus.Stopped)
                {
                    sc.Start();
                }
            }
            catch (Exception ex)
            {
                anyError = true;
                messages.Add($"{serviceName}: {ex.Message}");
            }
        }

        // Toggle Metered Connection on the selected Wi-Fi profile (e.g., Jub)
        if (!string.IsNullOrWhiteSpace(wifiSsid) && !wifiSsid.StartsWith("Ethernet"))
        {
            string cost = block ? "Fixed" : "Unrestricted";
            RunCommand("netsh", $"wlan set profileparameter name=\"{wifiSsid}\" cost={cost}");
        }

        if (block)
            return (!anyError, anyError
                ? "تم تفعيل معظم إجراءات إيقاف التحديثات والاتصال المحدود (بعض الخدمات محمية من النظام)."
                : "تم إيقاف تحديثات ويندوز وتفعيل الاتصال المحدود على الشبكة بنجاح.");

        return (true, "تمت استعادة الوضع الطبيعي لتحديثات ويندوز والاتصال.");
    }

    public bool IsWindowsUpdateBlocked()
    {
        try
        {
            using var sc = new ServiceController("wuauserv");
            return sc.Status == ServiceControllerStatus.Stopped;
        }
        catch
        {
            return false;
        }
    }

    public (bool Success, string RuleName, string Message) BlockApplication(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            return (false, string.Empty, "ملف البرنامج غير موجود.");

        string appName = Path.GetFileNameWithoutExtension(executablePath);
        string safeRuleName = $"Netak_Block_{appName}_{Math.Abs(executablePath.GetHashCode())}";

        int outCode = RunCommand("netsh", $"advfirewall firewall add rule name=\"{safeRuleName}_OUT\" dir=out action=block program=\"{executablePath}\" enable=yes");
        int inCode = RunCommand("netsh", $"advfirewall firewall add rule name=\"{safeRuleName}_IN\" dir=in action=block program=\"{executablePath}\" enable=yes");

        if (outCode == 0 || inCode == 0)
            return (true, safeRuleName, $"تم قطع الإنترنت عن {appName} بنجاح عبر جدار الحماية.");

        return (false, safeRuleName, "تعذر إنشاء قاعدة جدار الحماية. تأكد من تشغيل البرنامج كمسؤول.");
    }

    public bool UnblockApplication(string ruleName)
    {
        if (string.IsNullOrWhiteSpace(ruleName)) return false;
        int c1 = RunCommand("netsh", $"advfirewall firewall delete rule name=\"{ruleName}_OUT\"");
        int c2 = RunCommand("netsh", $"advfirewall firewall delete rule name=\"{ruleName}_IN\"");
        return c1 == 0 || c2 == 0;
    }

    public List<RunningAppInfo> GetRunningDesktopApps()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var apps = new List<RunningAppInfo>();

        foreach (var proc in Process.GetProcesses())
        {
            try
            {
                if (proc.SessionId == 0) continue;
                string? path = proc.MainModule?.FileName;
                if (string.IsNullOrWhiteSpace(path)) continue;
                if (path.EndsWith("Netak.exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (seen.Add(path))
                {
                    apps.Add(new RunningAppInfo(proc.ProcessName, path, proc.Id));
                }
            }
            catch
            {
                // System protected process — skip silently
            }
        }

        return apps.OrderBy(a => a.AppName).ToList();
    }

    private static int RunCommand(string fileName, string arguments)
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return -1;
            proc.WaitForExit(4000);
            return proc.ExitCode;
        }
        catch
        {
            return -1;
        }
    }
}
