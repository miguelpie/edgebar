using Edgebar.Core;
using Xunit;

public class SetupFileTests
{
    private const string Ann = @"C:\Users\Ann", Ben = @"D:\Users\Ben";

    private static readonly LauncherItem[] Items =
    [
        new() { Kind = ItemKind.Folder, Path = @"C:\Users\Ann\Documents\Plans", Color = FolderColor.Green },
        new() { Kind = ItemKind.Folder, Path = @"c:\users\ann", Color = FolderColor.Rose },
        new() { Kind = ItemKind.Divider },
        new() { Kind = ItemKind.Folder, Path = "::{20D04FE0-3AEA-1069-A2D8-08002B30309D}", Name = "This PC" },
        new() { Kind = ItemKind.File, Path = @"C:\Users\Annabel\list.xlsx" },
        new() { Kind = ItemKind.File, Path = @"\\server\share\Café & co.txt" }
    ];

    [Fact]
    public void MovesASetupToAnotherUser()
    {
        var file = SetupFile.Read(SetupFile.Write(Items, 130, BarSide.Right, Ann), Ben)!;
        Assert.Equal((130.0, BarSide.Right), (file.Width, file.Side));
        Assert.Equal([@"D:\Users\Ben\Documents\Plans", @"D:\Users\Ben", "", Items[3].Path, Items[4].Path, Items[5].Path], file.Items!.Select(i => i.Path));
        Assert.Equal(Items.Select(i => (i.Kind, i.Color, i.Name)), file.Items!.Select(i => (i.Kind, i.Color, i.Name)));
    }

    [Fact]
    public void LeavesTheUserNameOut() => Assert.DoesNotContain(@"Ann\", SetupFile.Write(Items[..2], 130, BarSide.Left, Ann), StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void ReadsABackupOfTheSettings()
    {
        var file = SetupFile.Read("""{"AppVersion":"1.10.0","Items":[{"Kind":"Folder","Path":"C:\\Jobs","Color":"Teal"}],"Width":150,"Monitor":null,"Side":"Left","HarvestTokenProtected":"x"}""", Ann)!;
        Assert.Equal(@"C:\Jobs", file.Items!.Single().Path);
        Assert.Equal(150, file.Width);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"Items":[null]}""")]
    [InlineData("""{"Items":[{"Kind":"Folder"}]}""")]
    [InlineData("""{"Items":[{"Kind":"Folder","Path":null}]}""")]
    [InlineData("""{"Items":[{"Kind":"Folder","Path":"C:\\a","Color":"Mauve"}]}""")]
    public void RefusesOtherFiles(string text) => Assert.Null(SetupFile.Read(text, Ann));
}
