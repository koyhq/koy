using System.Xml.Linq;
using Koy.Core.Settings;

namespace Koy.Core.Tests.Settings;

public sealed class SettingsNavigationTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XElement Load(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Koy.slnx")))
            dir = dir.Parent;
        return XElement.Load(Path.Combine(dir!.FullName, "src", "App", file));
    }

    [Theory]
    [InlineData("Genel")]
    [InlineData("Centik")]
    [InlineData("Dock")]
    [InlineData("Gorunum")]
    public void TopicAnchorsRemainAddressableAndLocalized(string page)
    {
        var root = Load($"Features/Settings/Pages/{page}Page.xaml");
        var topics = root.Descendants().Where(x => x.Name.LocalName.EndsWith("SubPage", StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(topics);
        var titles = new HashSet<string>();
        var en = Load("Resources/Strings.resx");
        var tr = Load("Resources/Strings.tr.resx");
        for (var i = 0; i < topics.Length; i++)
        {
            Assert.Equal($"SubTab{i}", (string?)topics[i].Attribute(Xaml + "Name"));
            var key = (string)topics[i].Attribute("Tag")!;
            Assert.True(titles.Add(key));
            Assert.Contains(en.Elements("data"), d => (string?)d.Attribute("name") == key);
            Assert.Contains(tr.Elements("data"), d => (string?)d.Attribute("name") == key);
        }
    }

    [Fact]
    public void NotchPanelSectionsHaveOrderedBoundariesAndHomeLinks()
    {
        var page = Load("Features/Settings/Pages/SubPages/CentikPanelsSubPage.xaml");
        var panel = page.Elements().Single(e => e.Name.LocalName == "StackPanel");
        string[] anchors = ["WeatherHeader", "CalAccountsHeader", "PomodoroHeader", "NotchTabBarHeader", "HomeCardSectionTitle"];
        var actual = panel.Elements().Select(e => (string?)e.Attribute(Xaml + "Name")).Where(n => anchors.Contains(n));
        Assert.Equal(anchors, actual);
    }

    [Theory]
    [InlineData("NotchStyle", "Notch.Style")]
    [InlineData("IdleDisplayMode", "Notch.IdleDisplay")]
    [InlineData("NotchCollapsedBackground", "Notch.CollapsedBackground")]
    [InlineData("DockStyle", "Dock.Style")]
    [InlineData("DockProximity", "Dock.Proximity")]
    [InlineData("Theme", "Appearance.Theme")]
    [InlineData("Material", "Appearance.Material")]
    public void PreviewSelectionsResolveToSavedSettings(string property, string expected)
    {
        Assert.True(SettingsKeyMap.TryGetSettingKey(property, out var key));
        Assert.Equal(expected, $"{key.Section}.{key.Name}");
    }
}
