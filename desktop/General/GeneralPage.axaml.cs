using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Xenon;

sealed partial class GeneralPage : UserControl
{
    readonly Update update;
    readonly Action? onBack;

    // With onBack, the page covers the sign-in screen and Back returns to it.
    public GeneralPage(Update update, Action? onBack = null)
    {
        InitializeComponent();
        this.update = update;
        this.onBack = onBack;
        back.IsVisible = onBack != null;
        Show();
        AttachedToVisualTree += (_, _) => update.Changed += Show;
        DetachedFromVisualTree += (_, _) => update.Changed -= Show;
    }

    void OnBack(object? sender, RoutedEventArgs e) => onBack?.Invoke();

    // A Debug build, or one run from source, shows only its version.
    void Show()
    {
        updateRows.Children.Clear();
        var version = new TextBlock { Text = Words.General.Version(Update.Running), Margin = new Thickness(10, 12) };
        ChoiceRow.AddTo(updateRows, version);
        if (!Update.Can)
        {
            return;
        }
        var check = new ChoiceRow(Words.General.Check, update.Status, ChoiceMark.None, failed: update.Failed).Lead("IconDownload");
        check.IsEnabled = !update.Busy;
        check.Click += async (_, _) => await update.Check();
        ChoiceRow.AddTo(updateRows, check);
        if (update.Ready is { } ready)
        {
            var restart = new ChoiceRow(Words.General.Ready(ready), null, ChoiceMark.None).Lead("IconCheck");
            restart.ShowAction(Words.General.Restart);
            restart.IsEnabled = !update.Busy;
            restart.Click += async (_, _) => await update.Install();
            ChoiceRow.AddTo(updateRows, restart);
        }
    }
}
