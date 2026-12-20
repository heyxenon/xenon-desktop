using System.Text.Json;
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
        voice.IsVisible = onboarding == null;
        another.Content = new AnotherDevice(node);
        add.Content = new AddSections(node, Open, Close);
        // The first tab is where the chats are answered now.
        tabs.SelectedIndex = node.Model?.ThinkOn == null ? 0 : 1;
        tabs.SelectionChanged += (_, _) => ShowTab();
        ShowTab();
        lend.IsChecked = Lending();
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
        lent.Children.Clear();
        // One not downloaded yet shows with the models to download.
        foreach (var source in node.Sources.Where(source => !source.NotDownloaded))
        {
            ChoiceRow.AddTo(source.Kind == "device" ? lent : sources, Row(source));
        }
        if (sources.Children.Count == 0)
        {
            sources.Children.Add(new TextBlock { Classes = { "quiet" }, Margin = new Thickness(10, 12), Text = Words.Model.NoneYet });
        }
        borrow.IsVisible = lent.Children.Count > 0;
        lending.IsVisible = node.Sources.Any(source => source.Kind == "local" && !source.NotDownloaded);
        next.IsEnabled = node.HasModel;
        ShowVoice(node.Voice);
    }

    void ShowVoice(Voice voice)
    {
        wake.IsChecked = voice.Wake;
        wakeLine.Text = voice.Wake ? Words.Voice.ListeningForWake : voice.OnlyMine && !voice.Known ? Words.Voice.TeachFirst : null;
        wakeLine.IsVisible = wakeLine.Text != null;
        onlyMine.IsChecked = voice.OnlyMine;
        teaching.IsVisible = voice.OnlyMine;
        teach.Content = voice.Known ? Words.Voice.TeachRedo : Words.Voice.Teach;
        natural.IsChecked = voice.Natural;
        naturalAbout.Text = voice.NoNatural ?? Words.Voice.NaturalAbout;
        voiceLine.Text = voice.Line;
        voiceLine.IsVisible = voiceLine.Text != null;
    }

    void OnWake(object? sender, RoutedEventArgs e) => node.Voice.SetWake(wake.IsChecked == true);

    void OnOnlyMine(object? sender, RoutedEventArgs e) => node.Voice.SetOnlyMine(onlyMine.IsChecked == true);

    void OnTeach(object? sender, RoutedEventArgs e) => TeachWindow.Open(node, TopLevel.GetTopLevel(this) as Window);

    void OnNatural(object? sender, RoutedEventArgs e) => node.Voice.SetNatural(natural.IsChecked == true);

    // Lending is on unless the person turned it off; on too while Go can't say.
    bool Lending()
    {
        try
        {
            return node.Xenon?.Call<JsonElement>("lending", new { }).GetProperty("on").GetBoolean() ?? true;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    void OnLend(object? sender, RoutedEventArgs e)
    {
        failed.IsVisible = false;
        try
        {
            node.Xenon?.Call<JsonElement>("lending.set", new { on = lend.IsChecked == true });
        }
        catch (InvalidOperationException failure)
        {
            lend.IsChecked = !lend.IsChecked;
            Fail(failure.Message);
        }
    }

    ChoiceRow Row(Source source)
    {
        var row = new ChoiceRow(Title(source), Detail(source), Mark(source), failed: source.Failed).Lead(source.Kind switch
        {
            "account" => "IconPerson",
            "cloud" or "endpoint" => "IconKey",
            _ => "IconChip",
        });
        row.Click += (_, _) => Use(source);
        // Another device's model: no Start, Stop or Remove here.
        if (source.Kind == "device")
        {
            var offered = UseHere(row, source);
            row.IsEnabled = source.State != "offline" || offered;
            return row;
        }
        if (source == node.Local && StartStop(source) is { } button)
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

    // UseHere offers this computer's model on the borrowed one in use while
    // it can't answer, and says whether it did.
    bool UseHere(ChoiceRow row, Source source)
    {
        if (!source.InUse || node.Fallback == null)
        {
            return false;
        }
        var button = new Button { Content = Words.Model.UseHere, Classes = { "accent" } };
        button.Click += async (_, e) =>
        {
            e.Handled = true; // not a click on the row
            failed.IsVisible = false;
            try
            {
                await node.UseFallback();
            }
            catch (InvalidOperationException failure)
            {
                Fail(failure.Message);
            }
        };
        row.Trailing(button);
        return true;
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
    string Title(Source source) => source.Kind is not ("local" or "device") && source.Model != "" ? node.ModelName(source.Model) : source.Name;

    // Why it failed, that a model on this computer starts, where it runs and
    // its size, or whose account or key answers.
    string? Detail(Source source)
    {
        if (source.Failed)
        {
            return source.Why == null ? null : GoJson.Say(source.Why);
        }
        if (source.Kind == "device")
        {
            return OnDevice(source);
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
            "endpoint" => Words.Model.EndpointOf(source.Name),
            _ when source.Model != "" => Words.Model.KeyOf(source.Name),
            _ => Words.Model.Key,
        };
    }

    // Where another device's model runs, and how it is there.
    static string OnDevice(Source source) => source.State switch
    {
        "busy" => Words.Model.OnDeviceBusy(source.Device),
        "starting" => Words.Model.OnDeviceStarting(source.Device),
        "stopped" => Words.Model.OnDeviceStopped(source.Device),
        "notlent" => Words.Model.OnDeviceNotLent(source.Device),
        "offline" => Words.Model.OnDeviceOffline(source.Device),
        _ => Words.Model.OnDevice(source.Device),
    };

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

    // The one in use only brings the chats back here.
    async void Use(Source source)
    {
        if (!source.InUse)
        {
            await Choose(source);
        }
        else if (node.Model is { ThinkOn: not null } model)
        {
            await Answer(model with { ThinkOn = null });
        }
    }

    // Choose has source answer with the model Go says it used last, else the
    // first its provider lists; with no model listed yet, nothing changes.
    async Task Choose(Source source)
    {
        await node.ListProviders();
        var name = source.Model != "" ? source.Model : node.FirstModelOf(source.Provider);
        if (name != null)
        {
            await Answer(new Choice(source.Provider, name));
        }
    }

    async Task Answer(Choice model)
    {
        failed.IsVisible = false;
        try
        {
            await node.UseModel(model);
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
        failed.IsVisible = false;
        try
        {
            await node.RemoveSource(source);
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
        }
    }

    void Fail(string why)
    {
        failed.Text = why;
        failed.IsVisible = true;
    }

    void OnContinue(object? sender, RoutedEventArgs e) => onboarding?.Invoke();
}
