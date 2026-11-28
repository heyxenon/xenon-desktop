using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkdigInline = Markdig.Syntax.Inlines.Inline;

namespace Xenon;

// Laid out here from Markdig, as Markdown.Avalonia's own styles outrank xenon's look.
sealed class MarkdownView : ContentControl
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<MarkdownView, string?>(nameof(Text));

    static readonly FontFamily mono = new("Cascadia Mono, Consolas, Menlo, DejaVu Sans Mono, monospace");

    public string? Text
    {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    // The text without Markdown, for screen readers.
    public static string Plain(string text) => Markdig.Markdown.ToPlainText(text).Trim();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty)
        {
            Content = Blocks(Markdig.Markdown.Parse(Text ?? ""));
        }
    }

    static StackPanel Blocks(ContainerBlock blocks)
    {
        var column = new StackPanel { Spacing = 8 };
        foreach (var block in blocks)
        {
            column.Children.Add(Block(block));
        }
        return column;
    }

    static Control Block(Block block) => block switch
    {
        HeadingBlock heading => Heading(heading),
        ParagraphBlock paragraph => Paragraph(paragraph.Inline),
        ListBlock list => List(list),
        QuoteBlock quote => Quote(quote),
        CodeBlock code => Code(code),
        ThematicBreakBlock => new Separator(),
        ContainerBlock container => Blocks(container),
        LeafBlock leaf => Plain(leaf),
        _ => new Panel(),
    };

    static SelectableTextBlock Paragraph(ContainerInline? inlines)
    {
        var text = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, Classes = { "chat" }, Inlines = [] };
        if (inlines != null)
        {
            AddInlines(text.Inlines, inlines, new Look());
        }
        return text;
    }

    static SelectableTextBlock Heading(HeadingBlock heading)
    {
        var text = Paragraph(heading.Inline);
        text.FontWeight = FontWeight.SemiBold;
        if (heading.Level <= 2)
        {
            text.FontSize = 20;
            text.LineHeight = 28;
        }
        return text;
    }

    static StackPanel List(ListBlock list)
    {
        var items = new StackPanel { Spacing = 4 };
        var number = int.TryParse(list.OrderedStart, out var start) ? start : 1;
        foreach (var item in list.OfType<ListItemBlock>())
        {
            var marker = new TextBlock { Classes = { "chat" }, Text = list.IsOrdered ? $"{number++}." : "•", MinWidth = 20 };
            var content = Blocks(item);
            Grid.SetColumn(content, 1);
            items.Children.Add(new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 6, Children = { marker, content } });
        }
        return items;
    }

    static Border Quote(QuoteBlock quote) => Themed(new Border
    {
        BorderThickness = new Thickness(3, 0, 0, 0),
        Padding = new Thickness(12, 0, 0, 0),
        Child = Blocks(quote),
    }, Border.BorderBrushProperty, "Rule");

    static Border Code(CodeBlock code) => Themed(new Border
    {
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(12, 8),
        Child = new SelectableTextBlock
        {
            Text = code.Lines.ToString().TrimEnd(),
            FontFamily = mono,
            FontSize = 14,
            TextWrapping = TextWrapping.Wrap,
        },
    }, Border.BackgroundProperty, "Raised");

    static SelectableTextBlock Plain(LeafBlock leaf) =>
        new() { Text = leaf.Lines.ToString(), TextWrapping = TextWrapping.Wrap, Classes = { "chat" } };

    // Carries emphasis down from the enclosing inlines.
    readonly record struct Look(bool Bold = false, bool Italic = false, bool Code = false);

    static void AddInlines(InlineCollection to, ContainerInline inlines, Look look)
    {
        foreach (var inline in inlines)
        {
            AddInline(to, inline, look);
        }
    }

    static void AddInline(InlineCollection to, MarkdigInline inline, Look look)
    {
        switch (inline)
        {
            case LiteralInline literal:
                to.Add(Run(literal.Content.ToString(), look));
                break;
            case CodeInline code:
                to.Add(Run(code.Content, look with { Code = true }));
                break;
            case EmphasisInline emphasis:
                var strong = emphasis.DelimiterCount >= 2;
                AddInlines(to, emphasis, look with { Bold = look.Bold || strong, Italic = look.Italic || !strong });
                break;
            case LinkInline { IsImage: false } link when Uri.TryCreate(link.Url, UriKind.Absolute, out var target):
                to.Add(new InlineUIContainer(Link(link, target)));
                break;
            case AutolinkInline autolink when Uri.TryCreate(autolink.Url, UriKind.Absolute, out var target):
                to.Add(new InlineUIContainer(new HyperlinkButton { Content = autolink.Url, NavigateUri = target, Padding = new Thickness(0) }));
                break;
            case LineBreakInline lineBreak:
                to.Add(lineBreak.IsHard ? new LineBreak() : new Run(" "));
                break;
            case ContainerInline container:
                AddInlines(to, container, look);
                break;
            case HtmlInline html:
                to.Add(Run(html.Tag, look));
                break;
        }
    }

    static Run Run(string text, Look look)
    {
        var run = new Run(text);
        if (look.Bold)
        {
            run.FontWeight = FontWeight.SemiBold;
        }
        if (look.Italic)
        {
            run.FontStyle = FontStyle.Italic;
        }
        if (look.Code)
        {
            run.FontFamily = mono;
        }
        return run;
    }

    static HyperlinkButton Link(LinkInline link, Uri target)
    {
        var label = string.Concat(link.Descendants<LiteralInline>().Select(literal => literal.Content.ToString()));
        return new HyperlinkButton { Content = label.Length > 0 ? label : link.Url, NavigateUri = target, Padding = new Thickness(0) };
    }

    // Binds to the theme resource so it follows light and dark mode.
    static T Themed<T>(T control, AvaloniaProperty property, string key) where T : Control
    {
        control.Bind(property, control.GetResourceObservable(key));
        return control;
    }
}
