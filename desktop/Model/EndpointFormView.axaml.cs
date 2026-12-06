using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Xenon;

sealed partial class EndpointFormView : UserControl
{
    readonly Node node;
    readonly Action picked;
    EndpointPreset[] presets = [];

    public EndpointFormView(Node node, Action picked)
    {
        InitializeComponent();
        protocolBox.SelectedIndex = 0;
        this.node = node;
        this.picked = picked;
        entry.Placeholder = Words.Model.EndpointKeyOptional;
        entry.Saved += OnSave;
        entry.Edited += () => entry.CanSave = urlBox.Text?.Trim() is { Length: > 0 };
        _ = List();
    }

    async Task List()
    {
        presets = await node.EndpointPresets();
        presetBox.ItemsSource = presets.Select(preset => preset.Name).Prepend(Words.Model.EndpointCustom).ToArray();
        presetBox.SelectedIndex = 0;
    }

    EndpointPreset? Preset => presetBox.SelectedIndex > 0 ? presets[presetBox.SelectedIndex - 1] : null;

    string Protocol => protocolBox.SelectedIndex == 1 ? "anthropic" : "openai";

    string Model => (listedBox.IsVisible ? listedBox.SelectedItem as string : modelBox.Text)?.Trim() ?? "";

    // Go keeps the key of each server listed, so an empty field keeps it.
    bool KeySaved => nameBox.Text?.Trim() is { Length: > 0 } name && node.Sources.Any(source => source.Kind == "endpoint" && source.Name == name);

    EndpointForm Form() => new(nameBox.Text?.Trim() ?? "", urlBox.Text?.Trim() ?? "", Protocol, Model, entry.Typed);

    void OnPresetChanged(object? sender, SelectionChangedEventArgs e)
    {
        nameBox.Text = Preset?.Name ?? "";
        if (Preset is { } preset)
        {
            urlBox.Text = preset.Url;
            protocolBox.SelectedIndex = preset.Protocol == "anthropic" ? 1 : 0;
        }
    }

    void OnNameChanged(object? sender, TextChangedEventArgs e) =>
        entry.Placeholder = KeySaved ? Words.Model.KeyEmptyKeeps : Words.Model.EndpointKeyOptional;

    // A different server lists different models.
    void OnServerChanged(object? sender, RoutedEventArgs e)
    {
        listedBox.IsVisible = false;
        modelBox.IsVisible = true;
        find.IsEnabled = entry.CanSave = urlBox.Text?.Trim() is { Length: > 0 };
    }

    async void OnFind(object? sender, RoutedEventArgs e)
    {
        refused.IsVisible = false;
        try
        {
            var listed = await node.EndpointModels(Form());
            if (listed.Length == 0)
            {
                Refuse(Words.Model.EndpointNoList);
                return;
            }
            listedBox.ItemsSource = listed;
            listedBox.SelectedIndex = Math.Max(0, Array.IndexOf(listed, modelBox.Text?.Trim()));
            listedBox.IsVisible = true;
            modelBox.IsVisible = false;
        }
        catch (InvalidOperationException failure)
        {
            Refuse(failure.Message);
        }
    }

    async void OnSave()
    {
        entry.CanSave = false;
        refused.IsVisible = false;
        try
        {
            await node.AddEndpoint(Form());
        }
        catch (InvalidOperationException failure)
        {
            Refuse(failure.Message);
            entry.CanSave = true;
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
