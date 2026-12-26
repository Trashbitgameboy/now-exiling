using System.Management;
using System.Runtime.InteropServices;

namespace NowExiling;

/// <summary>Angaben zum PC für Bug-Berichte, ohne Computer- oder Benutzername.</summary>
public static class SystemInfo
{
    public static string Describe()
    {
        var lines = new List<string>();
        try
        {
            foreach (var os in Query("SELECT Caption, BuildNumber, TotalVisibleMemorySize FROM Win32_OperatingSystem"))
            {
                lines.Add($"OS: {os["Caption"]} (build {os["BuildNumber"]})");
                lines.Add($"RAM: {Math.Round(Convert.ToDouble(os["TotalVisibleMemorySize"]) / (1024 * 1024))} GB");
            }
            foreach (var cpu in Query("SELECT Name FROM Win32_Processor"))
                lines.Add($"CPU: {cpu["Name"]?.ToString()?.Trim()}");
            // Nur echte Grafikkarten, keine virtuellen Anzeigegeräte.
            foreach (var gpu in Query("SELECT Name, DriverVersion FROM Win32_VideoController WHERE PNPDeviceID LIKE 'PCI%'"))
                lines.Add($"GPU: {gpu["Name"]} (driver {gpu["DriverVersion"]})");
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException)
        {
            // Der Bericht geht auch mit unvollständigen Angaben raus.
        }
        if (Screen.PrimaryScreen is { } screen)
            lines.Add($"Resolution: {screen.Bounds.Width}x{screen.Bounds.Height}");
        return string.Join('\n', lines);
    }

    private static IEnumerable<ManagementBaseObject> Query(string wql)
    {
        using var searcher = new ManagementObjectSearcher(wql);
        using var results = searcher.Get();
        foreach (var result in results)
            using (result) yield return result;
    }
}
