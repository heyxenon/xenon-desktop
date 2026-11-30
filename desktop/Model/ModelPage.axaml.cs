using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Xenon;

// In onboarding it ends with Later, or Continue once something answers.
sealed partial class ModelPage : UserControl
{
    readonly Node node;
    readonly Action? onboarding;

    public ModelPage(Node node, Action? onboarding = null)
    {
        InitializeComponent();
        this.node = node;
        this.onboarding = onboarding;
        footer.IsVisible = onboarding != null;
        another.Content = new AnotherDevice(node);
        add.Content = new AddSections(node, Open, Close);
        // The first tab is where the chats are answered now.
        tabs.SelectedIndex = node.Model?.ThinkOn == null ? 0 : 1;
        tabs.SelectionChanged += (_, _) => ShowTab();
        ShowTab();
        Show();
        node.Changed += Show;
        DetachedFromVisualTree += (_, _) => node.Changed -= Show;
        _ = node.ListProviders(); // for the models' names
        _ = node.ListSources();
    }

    void ShowTab()
    {
        here.IsVisible = tabs.SelectedIndex == 0;
        another.IsVisible = !here.IsVisible;
    }

    void Show()
    {
        sources.Children.Clear();
        // One not downloaded yet shows with the models to download.
        foreach (var source in node.Sources.Where(source => !source.NotDownloaded))
        {
            ChoiceRow.AddTo(sources, Row(source));
        }
        if (sources.Children.Count == 0)
        {
            sources.Children.Add(new TextBlock { Classes = { "quiet" }, Margin = new Thickness(10, 12), Text = Words.Model.NoneYet });
        }
        next.IsEnabled = node.HasModel;
    }

    ChoiceRow Row(Source source)
    {
        var row = new ChoiceRow(Title(source), Detail(source), Mark(source), failed: source.Failed).Lead(source.Kind switch
        {
            "account" => "IconPerson",
            "cloud" => "IconKey",
            _ => "IconChip",
        });
        row.Click += (_, _) => Use(source);
        if (source == node.Local && node.Model?.ThinkOn == null && StartStop(source) is { } button)
        {
            row.Trailing(button);
        }
        // Go refuses to remove the one in use.
        if (!source.InUse)
        {
            var remove = new MenuItem { Header = Words.Common.Remove };
            remove.Click += (_, _) => Remove(source);
            row.ContextMenu = new ContextMenu { Items = { remove } };
        }
        return row;
    }

    // Start or Stop by the rules every page shares, or null for nothing.
    Button? StartStop(Source source)
    {
        if (source.Run(whileRunning: true) is not { } run)
        {
            return null;
        }
        var (name, start) = run;
        var button = new Button { Content = name };
        button.Classes.Set("accent", start);
        button.Click += (_, e) =>
        {
            e.Handled = true; // not a click on the row
            Run(start);
        };
        return button;
    }

    // A check on the one answering, only while this computer answers.
    ChoiceMark Mark(Source source) =>
        source.State == "ready" && source.InUse && node.Model?.ThinkOn == null ? ChoiceMark.Chosen : ChoiceMark.None;

    // The model an account or a provider answers with, else its name.
    string Title(Source source) => source.Kind != "local" && source.Model != "" ? node.ModelName(source.Model) : source.Name;

    // Why it failed, that a model on this computer starts, where it runs and
    // its size, or whose account or key answers.
    string? Detail(Source source)
    {
        if (source.Failed)
        {
            return source.Why == null ? null : GoJson.Say(source.Why);
        }
        if (source.State == "starting")
        {
            return Words.Model.Starting;
        }
        return source.Kind switch
        {
            "local" => node.WithSize(source.Model, Words.Model.OnThisComputer),
            "account" when source.Model != "" => Words.Model.AccountOf(source.Name),
            "account" => source.Email,
            _ when source.Model != "" => Words.Model.KeyOf(source.Name),
            _ => Words.Model.Key,
        };
    }

    // Open shows a way to add a model on its own page, in place of the Model page.
    void Open(string name, Control content)
    {
        pageTitle.Text = name;
        pageContent.Content = content;
        page.IsVisible = true;
        title.IsVisible = tabs.IsVisible = here.IsVisible = footer.IsVisible = false;
    }

    void Close()
    {
        pageContent.Content = null;
        page.IsVisible = false;
        title.IsVisible = tabs.IsVisible = true;
        footer.IsVisible = onboarding != null;
        ShowTab();
    }

    void OnBack(object? sender, RoutedEventArgs e) => Close();

    // The one in use only brings the chats back here. Otherwise an account or
    // a provider answers with the model Go says it used last, else the first
    // its provider lists; with no model listed yet, nothing changes.
    async void Use(Source source)
    {
        if (source.InUse && node.Model?.ThinkOn == null)
        {
            return;
        }
        failed.IsVisible = false;
        await node.ListProviders();
        var model = source.InUse ? node.Model : source.Model != "" ? new Choice(source.Provider, source.Model)
            : node.FirstModelOf(source.Provider) is { } first ? new Choice(source.Provider, first) : null;
        if (model == null)
        {
            return;
        }
        try
        {
            await node.UseModel(source.InUse ? model with { ThinkOn = null } : model);
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
        }
    }

    async void Run(bool start)
    {
        failed.IsVisible = false;
        try
        {
            await node.RunModel(start);
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
        }
    }

    async void Remove(Source source)
    {
        if (node.Xenon is not { } xenon)
        {
            return;
        }
        failed.IsVisible = false;
        try
        {
            await Task.Run(() => xenon.Call<System.Text.Json.JsonElement>("source.remove", new { id = source.Id }));
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
        }
    }

    void Fail(string why)
    {
        failed.Text = GoJson.Say(why);
        failed.IsVisible = true;
    }

    void OnContinue(object? sender, RoutedEventArgs e) => onboarding?.Invoke();
}
