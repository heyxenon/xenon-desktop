using System.Globalization;
using Avalonia.Controls;

namespace Xenon;

// One click answers with a model, which downloads and starts it; its row
// shows how far along it is, then it moves to Your models.
sealed partial class DownloadList : UserControl
{
    readonly Node node;
    ChoiceRow? downloading; // the row of the model downloading, which each percent updates in place
    string? downloadingId;

    public DownloadList(Node node)
    {
        InitializeComponent();
        this.node = node;
        Show();
        node.Changed += Show;
        DetachedFromVisualTree += (_, _) => node.Changed -= Show;
        _ = node.ListProviders();
    }

    void Show()
    {
        var here = node.Sources.Where(source => source.Kind == "local" && !source.NotDownloaded).Select(source => source.Model).ToHashSet();
        var pending = node.Local is { NotDownloaded: true } local ? local : null;
        var models = Offered(node).Where(model => !here.Contains(model.Id)).ToArray();
        // A new percent only moves the bar, so a click on its cancel lands.
        if (downloading != null && pending is { State: "starting" } && pending.Model == downloadingId)
        {
            downloading.ShowProgress(pending.Downloaded ?? 0, Words.Model.DownloadingShort((pending.Downloaded ?? 0).ToString(CultureInfo.CurrentCulture)));
            return;
        }
        downloading = null;
        downloadingId = null;
        rows.Children.Clear();
        foreach (var model in models)
        {
            ChoiceRow.AddTo(rows, Row(model, model.Id == pending?.Model ? pending : null));
        }
    }

    // Row is a model to download, what it's good for and its size; while
    // source downloads it, how far along it is, or why it failed.
    ChoiceRow Row(Provider.Model model, Source? source)
    {
        if (source?.State == "starting")
        {
            var percent = source.Downloaded ?? 0;
            downloading = new ChoiceRow(model.Name, null, ChoiceMark.None).Lead("IconChip");
            downloadingId = model.Id;
            downloading.ShowProgress(percent, Words.Model.DownloadingShort(percent.ToString(CultureInfo.CurrentCulture)));
            var cancel = ChoiceRow.IconButton("IconClose", Words.Common.Cancel);
            cancel.Click += (_, _) => Cancel();
            return downloading.Trailing(cancel);
        }
        var row = source?.Failed == true
            ? new ChoiceRow(model.Name, source.Why == null ? null : GoJson.Say(source.Why), ChoiceMark.None, failed: true)
            : new ChoiceRow(model.Name, node.WithSize(model.Id, model.About is { } about ? GoJson.Say(about) : ""), ChoiceMark.None);
        var download = ChoiceRow.IconButton("IconDownload", Words.Model.DownloadNamed(model.Name));
        download.Bind(ForegroundProperty, download.GetResourceObservable("Link"));
        download.Click += (_, e) =>
        {
            e.Handled = true; // not a click on the row
            Download(model);
        };
        row.Click += (_, _) => Download(model);
        return row.Lead("IconChip").Trailing(download);
    }

    async void Download(Provider.Model model)
    {
        failed.IsVisible = false;
        try
        {
            await node.UseModel(new Choice("local", model.Id));
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
        }
    }

    // Stopping a model while it downloads cancels the download.
    async void Cancel()
    {
        failed.IsVisible = false;
        try
        {
            await node.RunModel(false);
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

    // The models xenon offers to run on this computer.
    static Provider.Model[] Offered(Node node) => node.Providers.FirstOrDefault(provider => provider.Id == "local")?.Models ?? [];
}
