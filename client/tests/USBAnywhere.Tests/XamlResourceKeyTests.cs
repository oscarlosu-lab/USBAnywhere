using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace USBAnywhere.Tests;

public class XamlResourceKeyTests
{
    /// <summary>
    /// A missing StaticResource compiles but throws when the window is created, so the app never opens.
    /// </summary>
    [Fact]
    public void EveryReferencedXamlResourceIsDefined()
    {
        var root = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (root != null && root.GetFiles("*.sln").Length == 0) root = root.Parent;
        Assert.NotNull(root);

        var separator = Path.DirectorySeparatorChar;
        var files = Directory.GetFiles(Path.Combine(root!.FullName, "client", "src", "USBAnywhere"), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separator}obj{separator}") && !f.Contains($"{separator}bin{separator}"))
            .ToDictionary(f => f, File.ReadAllText);
        Assert.NotEmpty(files);

        var defined = files.Values
            .SelectMany(text => Regex.Matches(text, "x:Key=\"([^\"{]+)\"").Select(m => m.Groups[1].Value))
            .ToHashSet();
        var missing = files
            .SelectMany(file => Regex.Matches(file.Value, @"\{(?:Static|Dynamic)Resource ([\w.]+)\}")
                .Select(m => m.Groups[1].Value)
                .Where(key => !defined.Contains(key))
                .Select(key => $"{Path.GetFileName(file.Key)}: {key}"))
            .Distinct()
            .ToList();

        Assert.True(missing.Count == 0, "Undefined XAML resources: " + string.Join(", ", missing));
    }

    /// <summary>
    /// WPF draws newer emoji (U+1FA70 and up) as an empty box because its fallback font lacks them.
    /// </summary>
    [Fact]
    public void InterfaceTextUsesOnlyIconsThatWindowsCanDraw()
    {
        var root = new DirectoryInfo(System.AppContext.BaseDirectory);
        while (root != null && root.GetFiles("*.sln").Length == 0) root = root.Parent;
        Assert.NotNull(root);

        var separator = Path.DirectorySeparatorChar;
        var files = Directory.GetFiles(Path.Combine(root!.FullName, "client", "src", "USBAnywhere"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs") || f.EndsWith(".xaml"))
            .Where(f => !f.Contains($"{separator}obj{separator}") && !f.Contains($"{separator}bin{separator}"))
            .ToList();
        Assert.NotEmpty(files);

        var unsupported = files
            .SelectMany(file => File.ReadAllText(file).EnumerateRunes()
                .Where(rune => rune.Value is >= 0x1FA70 and <= 0x1FAFF)
                .Select(rune => $"{Path.GetFileName(file)}: U+{rune.Value:X}"))
            .Distinct()
            .ToList();

        Assert.True(unsupported.Count == 0, "Icons shown as an empty box: " + string.Join(", ", unsupported));
    }
}
