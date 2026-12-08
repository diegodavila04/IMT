using System.Security;
using Microsoft.Win32;

namespace Imt;

/// "Start with Windows": a value in the current user's Run key, like other tray apps (no admin rights needed).
static class AutoStart
{
    public const string TrayArg = "--tray"; // started at sign-in: stay quietly in the tray
    const string Name = "Instant Multilingual Translator";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; // Task Manager's on/off switch
    static string Command => $"\"{Environment.ProcessPath}\" {TrayArg}";

    /// On only when the entry starts this copy of the app and Task Manager has not disabled it.
    public static bool IsOn
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            var disabled = approved?.GetValue(Name) is byte[] { Length: > 0 } flags && (flags[0] & 1) == 1; // odd first byte = disabled
            return run?.GetValue(Name) as string == Command && !disabled;
        }
    }

    public static bool TrySet(bool on)
    {
        try
        {
            using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (on) run.SetValue(Name, Command);
                else run.DeleteValue(Name, throwOnMissingValue: false);
            }
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            approved?.DeleteValue(Name, throwOnMissingValue: false); // clears an old "disabled" from Task Manager
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or SecurityException) { return false; }
    }
}
