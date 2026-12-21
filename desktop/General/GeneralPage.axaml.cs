using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Xenon;

sealed partial class GeneralPage : UserControl
{
    readonly Update update;
    readonly Action? onBack;

    // onBack is for the page opened over the sign-in.
    public GeneralPage(Update update, Action? onBack = null)
    {
        InitializeComponent();
        this.update = update;
        this.onBack = onBack;
        back.IsVisible = onBack != null;
        var licences = new ChoiceRow(Words.General.Licences, null, ChoiceMark.None).Lead("IconDocument").Trailing(ChoiceRow.Chevron());
        licences.Click += (_, _) => ShowLicences();
        ChoiceRow.AddTo(aboutRows, licences);
        Show();
        AttachedToVisualTree += (_, _) => update.Changed += Show;
        DetachedFromVisualTree += (_, _) => update.Changed -= Show;
    }

    void OnBack(object? sender, RoutedEventArgs e) => onBack?.Invoke();

    void ShowLicences()
    {
        var page = Content;
        Content = new LicencesPage(() => Content = page);
    }

    void Show()
    {
        updateRows.Children.Clear();
        var version = new StackPanel { Margin = new Thickness(10, 12), Spacing = 4 };
        version.Children.Add(new TextBlock { Text = Words.General.Version(Update.Running) });
        ChoiceRow.AddTo(updateRows, version);
        if (!Update.Can)
        {
            return;
        }
        version.Children.Add(new TextBlock { Text = Words.General.Build(Update.Build.ToString(CultureInfo.InvariantCulture)), Classes = { "caption" } });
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
