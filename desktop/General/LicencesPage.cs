using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Xenon;

// LicencesPage is xenon's copyright and licence, links to the licence and to
// this release's source, and the third-party notices the build put beside xenon.
sealed class LicencesPage : UserControl
{
    const string Agpl = "https://www.gnu.org/licenses/agpl-3.0.html";

    public LicencesPage(Action back)
    {
        var notices = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "NOTICES.txt"));
        var page = new StackPanel { MaxWidth = 640, Margin = new(24), Spacing = 24 };
        var backButton = ChoiceRow.IconButton("IconBack", Words.General.Title);
        backButton.HorizontalAlignment = HorizontalAlignment.Left;
        backButton.Click += (_, _) => back();
        page.Children.Add(backButton);
        page.Children.Add(new TextBlock { Text = Words.General.Licences, Classes = { "title" } });
        var rows = new StackPanel { Spacing = 2 };
        ChoiceRow.AddTo(rows, Line(Words.General.Copyright));
        ChoiceRow.AddTo(rows, Line(Words.General.NoWarranty));
        ChoiceRow.AddTo(rows, Link(Words.General.Agpl, Agpl));
        ChoiceRow.AddTo(rows, Link(Words.General.Source, Source(notices)));
        page.Children.Add(new Border { Classes = { "card" }, Padding = new(6), Child = rows });
        page.Children.Add(new SelectableTextBlock { Text = notices, TextWrapping = TextWrapping.Wrap });
        Content = new ScrollViewer { Content = page };
    }

    static TextBlock Line(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new(10, 12) };

    ChoiceRow Link(string title, string url)
    {
        var row = new ChoiceRow(title, url, ChoiceMark.None).Trailing(ChoiceRow.Chevron());
        row.Click += (_, _) => _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri(url));
        return row;
    }

    // Source is the link core/common/generate writes on NOTICES.txt's Source line.
    static string Source(string notices) =>
        notices.Split('\n').First(line => line.StartsWith("Source: ", StringComparison.Ordinal))["Source: ".Length..];
}
