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
        foreach (var source in node.Sources)
        {
            sources.Children.Add(Row(source));
        }
        sourcesCard.IsVisible = node.Sources.Length > 0;
        // The ways to add a model show from the start while there's none.
        if (node.Sources.Length == 0 && adding.Content == null)
        {
            adding.Content = new AddSections(node, cancel: null, picked: CloseAdding);
        }
        addModel.IsVisible = node.Sources.Length > 0 && adding.Content == null;
        next.IsEnabled = node.HasModel;
        wake.IsChecked = node.Voice.Wake;
        onlyMine.IsChecked = node.Voice.OnlyMine;
        teach.IsChecked = node.Voice.Teaching;
        natural.IsChecked = node.Voice.Natural;
        voiceLine.Text = node.Voice.Line ?? node.Voice.Taught;
        voiceLine.IsVisible = voiceLine.Text != null;
    }

    void OnWake(object? sender, RoutedEventArgs e) => node.Voice.SetWake(wake.IsChecked == true);

    void OnOnlyMine(object? sender, RoutedEventArgs e) => node.Voice.SetOnlyMine(onlyMine.IsChecked == true);

    void OnTeach(object? sender, RoutedEventArgs e) => node.Voice.Teach(teach.IsChecked == true);

    void OnNatural(object? sender, RoutedEventArgs e) => node.Voice.SetNatural(natural.IsChecked == true);

    ChoiceRow Row(Source source)
    {
        var row = new ChoiceRow(source.Name, Detail(source), Mark(source), failed: source.Failed);
        row.Click += (_, _) => Use(source);
        // The model on this computer starts or stops with a click on it.
        if (source == node.Local && node.Model?.ThinkOn == null)
        {
            var start = source.State is "stopped" or "failed";
            row.ShowAction(start ? Words.Common.Start : Words.Common.Stop);
            row.Click += (_, _) => Run(start);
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

    // A check on the one answering, only while this computer answers.
    ChoiceMark Mark(Source source) =>
        source.State == "ready" && source.InUse && node.Model?.ThinkOn == null ? ChoiceMark.Chosen : ChoiceMark.None;

    // Why it failed, how a model on this computer starts, the account's
    // email, or the model a provider answers with.
    string? Detail(Source source)
    {
        if (source.State == "starting")
        {
            return source.Downloaded is { } percent ? Words.Model.Downloading(percent.ToString()) : Words.Model.Starting;
        }
        if (source.State == "stopped")
        {
            return Words.Model.Stopped;
        }
        if (source.Failed)
        {
            return source.Why == null ? null : GoJson.Say(source.Why);
        }
        if (source.Email != null)
        {
            return source.Email;
        }
        return source.Kind == "cloud" && source.Model != "" ? node.ModelName(source.Model) : null;
    }

    void OnAddModel(object? sender, RoutedEventArgs e)
    {
        adding.Content = new AddSections(node, cancel: CloseAdding, picked: CloseAdding);
        Show();
    }

    void CloseAdding()
    {
        adding.Content = null;
        Show();
    }

    // The one in use only brings the chats back here.
    async void Use(Source source)
    {
        if (source.InUse && node.Model?.ThinkOn == null)
        {
            return;
        }
        failed.IsVisible = false;
        await node.ListProviders();
        try
        {
            await node.UseModel(source.InUse ? node.Model! with { ThinkOn = null } : new Choice(source.Provider, ModelOf(source)));
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
        }
    }

    // An account or a provider with its model in use, else its first.
    string ModelOf(Source source)
    {
        if (source.Model != "")
        {
            return source.Model;
        }
        return node.Providers.First(provider => provider.Id == source.Provider).Models[0].Id;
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
