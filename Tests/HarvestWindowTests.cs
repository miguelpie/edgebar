using LauncherBar.Core;
using Xunit;

public class HarvestWindowTests
{
    private const string AppCommand = "\"C:\\Program Files\\Google\\Chrome\\Application\\chrome_proxy.exe\" --profile-directory=Default --app-id=abc";

    [Theory]
    // Installed app, whatever page it shows
    [InlineData("Harvest - Reports", "Chrome._crx_abc", AppCommand, "Harvest", 3)]
    // Window made with --app=address
    [InlineData("Time", "Chrome.example.harvestapp.com__time", "", "", 3)]
    // App with a name of the user's own
    [InlineData("Time – Example – Harvest", "Chrome._crx_abc", AppCommand, "Timesheet", 2)]
    // An ordinary browser window, only while its tab shows Harvest
    [InlineData("Time – Example – Harvest - Google Chrome", "Chrome", "", "", 1)]
    [InlineData("Harvest - Wikipedia - Google Chrome", "Chrome", "", "", 0)]
    // Other apps that mention Harvest
    [InlineData("Gmail - Harvest invoice 12", "Chrome._crx_def", AppCommand, "Gmail", 0)]
    [InlineData("Inbox - Google Chrome", "Chrome", "", "", 0)]
    public void Scores(string title, string id, string command, string name, int score) =>
        Assert.Equal(score, HarvestWindowRules.Score(new BrowserWindow(title, id, command, name)));

    [Fact]
    public void SplitsCommands()
    {
        Assert.Equal((@"C:\Program Files\Google\Chrome\Application\chrome_proxy.exe", "--profile-directory=Default --app-id=abc"), HarvestWindowRules.SplitCommand(AppCommand));
        Assert.Equal((@"C:\x y\chrome.exe", "--app=https://a.harvestapp.com"), HarvestWindowRules.SplitCommand(@"C:\x y\chrome.exe --app=https://a.harvestapp.com"));
        Assert.Null(HarvestWindowRules.SplitCommand(@"C:\x\other.exe --flag"));
        Assert.Null(HarvestWindowRules.SplitCommand(null));
    }
}
