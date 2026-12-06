using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Xenon;

// The field for an API key, which an empty field keeps while Go has one saved, and Save.
sealed partial class KeyEntry : UserControl
{
    public event Action? Edited;
    public event Action? Saved;

    public KeyEntry() => InitializeComponent();

    // Typed is the key as typed, or null for none.
    public string? Typed => string.IsNullOrWhiteSpace(keyBox.Text) ? null : keyBox.Text.Trim();

    public string Placeholder
    {
        set => keyBox.PlaceholderText = value;
    }

    public bool CanSave
    {
        get => save.IsEnabled;
        set => save.IsEnabled = value;
    }

    public void Clear() => keyBox.Text = "";

    void OnTextChanged(object? sender, TextChangedEventArgs e) => Edited?.Invoke();

    void OnSave(object? sender, RoutedEventArgs e) => Saved?.Invoke();
}
