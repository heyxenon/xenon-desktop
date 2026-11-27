using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Xenon;

// Source is one way this computer can answer, as Go's "sources" lists it:
// Kind is "local", "account" or "cloud", and State "ready", "loading" or
// "failed", with Why when it failed.
record Source(string Id, string Kind, string Provider, string Name, string? Email, string Model, string State, string? Why, bool InUse)
{
    public bool Checked => InUse && State == "ready";
    public bool Loading => InUse && State == "loading";
    public bool Failed => State == "failed";
}

sealed partial class ModelPage : UserControl
{
    readonly Node node;
    readonly Action onAdd;
    ModelPicker.Provider[]? providers; // Go's "models", for a source with no model in use

    public ModelPage(Node node, Action onAdd)
    {
        InitializeComponent();
        this.node = node;
        this.onAdd = onAdd;
        Show();
        node.Changed += Show;
        DetachedFromVisualTree += (_, _) => node.Changed -= Show;
        _ = node.ListSources();
    }

    // Show shows the device that answers for this one, if one does, and
    // nothing else; else the sources.
    void Show()
    {
        var on = node.Model?.ThinkOn;
        runsOn.IsVisible = on != null;
        own.IsVisible = on == null;
        if (on != null)
        {
            answers.Text = Words.Model.Answers(node.Peers.FirstOrDefault(peer => peer.Name == on)?.Shown ?? on);
            return;
        }
        list.ItemsSource = node.Sources;
        listCard.IsVisible = node.Sources.Length > 0;
    }

    void OnAdd(object? sender, RoutedEventArgs e) => onAdd();

    // Clicking a source answers with it: its model in use, or else its first.
    async void OnUse(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not Source source || source.InUse || node.Xenon is not { } xenon)
        {
            return;
        }
        failed.IsVisible = false;
        try
        {
            var (id, name) = source.Kind == "local" ? (source.Model, source.Name) : await FirstModel(xenon, source);
            var choice = new ModelPicker.Choice(source.Provider, id);
            await node.UseModel(choice);
            ModelPicker.Save(choice, name, source.Kind == "local" ? null : source.Name, source.Email);
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
        }
    }

    async Task<(string Id, string Name)> FirstModel(Bind xenon, Source source)
    {
        providers ??= await Task.Run(() => xenon.Call<ModelPicker.Provider[]>("models", new { }));
        var models = providers.First(provider => provider.Id == source.Provider).Models;
        var model = models.FirstOrDefault(model => model.Id == source.Model) ?? models[0];
        return (model.Id, model.Name);
    }

    async void OnRemove(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is not Source source || node.Xenon is not { } xenon)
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
}
