namespace LauncherBar.Core;

/// <summary>What Windows knows about an open Chrome or Edge window. App windows carry an id and the command that reopens them.</summary>
public sealed record BrowserWindow(string Title, string AppId, string Command, string AppName);

public static class HarvestWindowRules
{
    /// <summary>How sure we are that this is Harvest: 3 by its web address or app name, 2 an app window with
    /// Harvest's title, 1 an ordinary browser window showing Harvest, 0 not Harvest.</summary>
    public static int Score(BrowserWindow w)
    {
        var app = IsAppCommand(w.Command) || w.AppId.Contains("_crx_", StringComparison.OrdinalIgnoreCase);
        if (HasAddress(w.AppId) || HasAddress(w.Command) || app && w.AppName.Trim().Equals("Harvest", StringComparison.OrdinalIgnoreCase)) return 3;

        var parts = w.Title.Split([" - ", " – ", " — ", " | "], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
        if (app) return parts.Count > 0 && (IsName(parts[0]) || IsName(parts[^1])) ? 2 : 0;
        if (parts.Count > 1 && parts[^1].TrimStart('\u200B') is "Google Chrome" or "Microsoft Edge" or "Microsoft\u200B Edge") parts.RemoveAt(parts.Count - 1);
        return parts.Count > 0 && IsName(parts[^1]) ? 1 : 0;
    }

    public static bool IsAppCommand(string command) =>
        command.Contains("--app-id=", StringComparison.OrdinalIgnoreCase) || command.Contains("--app=", StringComparison.OrdinalIgnoreCase);

    /// <summary>Splits a command such as "C:\...\chrome.exe" --app-id=x into program and arguments.</summary>
    public static (string Program, string Arguments)? SplitCommand(string? command)
    {
        command = command?.Trim() ?? "";
        if (!IsAppCommand(command)) return null;
        int end;
        if (command.StartsWith('"'))
        {
            end = command.IndexOf('"', 1);
            return end < 0 ? null : (command[1..end], command[(end + 1)..].Trim());
        }
        end = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return end < 0 ? null : (command[..(end + 4)], command[(end + 4)..].Trim());
    }

    private static bool IsName(string part) => part.Equals("Harvest", StringComparison.OrdinalIgnoreCase);
    private static bool HasAddress(string s) =>
        s.Contains("harvestapp.com", StringComparison.OrdinalIgnoreCase) || s.Contains("getharvest.com", StringComparison.OrdinalIgnoreCase);
}
