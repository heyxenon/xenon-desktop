using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Xenon;

sealed partial class KeyForm : UserControl
{
    readonly Node node;
    readonly Action picked;
    Provider[] keyed = []; // the cloud providers, which take a key

    public KeyForm(Node node, Action picked)
    {
        InitializeComponent();
        this.node = node;
        this.picked = picked;
        entry.Edited += () => entry.CanSave = Ready();
        entry.Saved += OnSave;
        _ = List();
    }

    // Accounts and the models offered here take no key; they have their own rows.
    async Task List()
    {
        await node.ListProviders();
        keyed = node.Providers.Where(provider => !string.IsNullOrEmpty(provider.ApiKey)).ToArray();
        providerBox.ItemsSource = keyed.Select(provider => provider.Name).ToArray();
    }

    Provider? ChosenProvider => providerBox.SelectedIndex < 0 ? null : keyed[providerBox.SelectedIndex];

    // Go keeps a key for each provider listed as a cloud source, so an empty field keeps it.
    bool KeySaved => ChosenProvider is { } provider && node.Sources.Any(source => source.Kind == "cloud" && source.Provider == provider.Id);

    void OnProviderChanged(object? sender, SelectionChangedEventArgs e)
    {
        keyFields.IsVisible = ChosenProvider != null;
        modelBox.ItemsSource = ChosenProvider?.Models.Select(model => model.Name).ToArray();
        modelBox.SelectedIndex = 0;
        entry.Placeholder = KeySaved ? Words.Model.KeyEmptyKeeps : Words.Model.KeyPaste;
        entry.CanSave = Ready();
    }

    void OnModelChanged(object? sender, SelectionChangedEventArgs e) => entry.CanSave = Ready();

    bool Ready() => ChosenProvider != null && modelBox.SelectedIndex >= 0 && (KeySaved || entry.Typed != null);

    async void OnSave()
    {
        var provider = ChosenProvider!;
        entry.CanSave = false;
        refused.IsVisible = false;
        try
        {
            await node.UseModel(new Choice(provider.Id, provider.Models[modelBox.SelectedIndex].Id, entry.Typed));
        }
        catch (InvalidOperationException failure)
        {
            Refuse(failure.Message);
            entry.CanSave = Ready();
            return;
        }
        entry.Clear();
        picked();
    }

    void Refuse(string why)
    {
        refused.Text = why;
        refused.IsVisible = true;
    }
}
