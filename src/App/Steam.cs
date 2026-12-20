using Microsoft.Win32;
using System.Diagnostics;

namespace FramePilot;

internal static class Steam
{
    public static bool Running()
    {
        var games = Process.GetProcessesByName("cs2");
        foreach (var p in games) p.Dispose();
        return games.Length > 0;
    }

    public static string? Locate()
    {
        const string steam = @"HKEY_CURRENT_USER\Software\Valve\Steam";
        var root = Registry.GetValue(steam, "SteamPath", null) as string;
        if (string.IsNullOrEmpty(root) || !Path.IsPathFullyQualified(root)) return null;
        var id = Registry.GetValue(steam + @"\ActiveProcess", "ActiveUser", null);
        if (id is not int account || account == 0) return null;
        string path = Path.Combine(root, "userdata", unchecked((uint)account).ToString(), "730", "local", "cfg");
        return Directory.Exists(path) ? Path.GetFullPath(path) : null;
    }

    public static bool IsConfig(string path)
    {
        var dir = new DirectoryInfo(path);
        return dir.Exists && dir.Name.Equals("cfg", StringComparison.OrdinalIgnoreCase)
            && dir.Parent?.Name.Equals("local", StringComparison.OrdinalIgnoreCase) == true
            && dir.Parent.Parent?.Name == "730";
    }
}
