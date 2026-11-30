using Avalonia.Controls;

namespace Xenon;

// One click answers with a model, which downloads and starts it; its row
// shows how far along it is, then it moves to Your models.
sealed partial class DownloadList : UserControl
{
    readonly Node node;
    string shown = ""; // the rows shown and how each is, so a percent only updates its bar
    ChoiceRow? downloading;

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
        var now = string.Join(",", models.Select(model => model.Id + (model.Id == pending?.Model ? pending.State : "")));
        if (now == shown && downloading != null && pending != null)
        {
            downloading.ShowProgress(pending.Downloaded ?? 0, Words.Model.DownloadingShort((pending.Downloaded ?? 0).ToString()));
            return;
        }
        shown = now;
        downloading = null;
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
            downloading.ShowProgress(percent, Words.Model.DownloadingShort(percent.ToString()));
            var cancel = ChoiceRow.IconButton("IconClose", Words.Common.Cancel);
            cancel.Click += (_, _) => Cancel();
            return downloading.Trailing(cancel);
        }
        var row = source?.Failed == true
            ? new ChoiceRow(model.Name, source.Why == null ? null : GoJson.Say(source.Why), ChoiceMark.None, failed: true)
            : new ChoiceRow(model.Name, WithSize(node, model.Id, model.About), ChoiceMark.None);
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
        failed.Text = GoJson.Say(why);
        failed.IsVisible = true;
    }

    // The models xenon offers to run on this computer.
    static Provider.Model[] Offered(Node node) => node.Providers.FirstOrDefault(provider => provider.Id == "local")?.Models ?? [];

    // WithSize follows text with the size of the model id offered here, if it has one.
    public static string WithSize(Node node, string id, string text)
    {
        var size = Offered(node).FirstOrDefault(model => model.Id == id)?.Size ?? 0;
        // A no-break space keeps "6.2 GB" on one line.
        return size == 0 ? text : Words.Model.WithSize(text, size >= 1_000_000_000 ? $"{size / 1e9:0.0}\u00A0GB" : $"{size / 1e6:0}\u00A0MB");
    }
}
