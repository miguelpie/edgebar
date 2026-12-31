using Edgebar.Core;
using Xunit;

public class OldSettingsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;
    private string Old => Directory.CreateDirectory(Path.Combine(_root, "old")).FullName;
    private string New => Directory.CreateDirectory(Path.Combine(_root, "new")).FullName;
    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void CopiesSettingsAndBackupsAndLeavesTheOldOnes()
    {
        File.WriteAllText(Path.Combine(Old, "settings.json"), "mine");
        Directory.CreateDirectory(Path.Combine(Old, "backups"));
        File.WriteAllText(Path.Combine(Old, "backups", "a.json"), "older");
        Assert.True(OldSettings.Bring(Old, New));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(New, "settings.json")));
        Assert.Equal("older", File.ReadAllText(Path.Combine(New, "backups", "a.json")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(Old, "settings.json")));
    }

    [Fact]
    public void NeverReplacesNewSettings()
    {
        File.WriteAllText(Path.Combine(Old, "settings.json"), "old");
        File.WriteAllText(Path.Combine(New, "settings.json"), "new");
        Assert.False(OldSettings.Bring(Old, New));
        Assert.Equal("new", File.ReadAllText(Path.Combine(New, "settings.json")));
    }

    [Fact]
    public void DoesNothingOnAFirstInstall() => Assert.False(OldSettings.Bring(Old, New));
}
