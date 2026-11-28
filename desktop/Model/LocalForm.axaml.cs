using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Xenon;

// LocalForm is a model to download and run on this computer: one field that
// searches Hugging Face, or takes a model written out as a link or
// org/repo:QUANT; then a file of the chosen repo.
sealed partial class LocalForm : UserControl
{
    // The provider of models that run on this computer.
    public const string Local = "local";

    readonly Node node;
    readonly Action picked;
    string[] found = []; // the repos found
    string? repo; // the one chosen
    string[] files = []; // its models, one per quantization, e.g. "unsloth/Qwen3-8B-GGUF:Q4_K_M"

    public LocalForm(Node node, Action picked)
    {
        InitializeComponent();
        this.node = node;
        this.picked = picked;
    }

    // A link or org/repo:QUANT, rather than words to search for.
    bool Written => query.Text is { } text && (text.Contains("://") || text.Contains(':') && text.Contains('/'));

    // The model to use: the file chosen, or what was written.
    string? Source => quants.SelectedIndex >= 0 ? files[quants.SelectedIndex] : Written ? query.Text!.Trim() : null;

    void OnQueryChanged(object? sender, TextChangedEventArgs e) => useRow.IsVisible = Source != null;

    void OnQuant(object? sender, SelectionChangedEventArgs e) => useRow.IsVisible = Source != null;

    // Search finds models on Hugging Face as the person presses Enter.
    async void OnSearch(object? sender, KeyEventArgs e)
    {
        if (e.Key != Avalonia.Input.Key.Enter || Written || string.IsNullOrWhiteSpace(query.Text))
        {
            return;
        }
        ShowFiles([]);
        repo = null;
        ShowRepos((await Find("search_models", new { query = query.Text.Trim() }, Words.Model.SearchFailed)).Take(6).ToArray());
    }

    void ShowRepos(string[] names)
    {
        found = names;
        repos.Children.Clear();
        foreach (var name in names)
        {
            var row = new ChoiceRow(name, null, name == repo ? ChoiceMark.Chosen : ChoiceMark.None);
            row.Click += (_, _) => ListFiles(name);
            repos.Children.Add(row);
        }
    }

    async void ListFiles(string chosen)
    {
        repo = chosen;
        ShowRepos(found);
        ShowFiles(await Find("quants", new { repo = chosen }, Words.Model.QuantsFailed));
    }

    // "Q4_K_M" of "unsloth/Qwen3-8B-GGUF:Q4_K_M".
    void ShowFiles(string[] listed)
    {
        files = listed;
        quants.ItemsSource = files.Select(file => file[(file.LastIndexOf(':') + 1)..]).ToArray();
        quants.SelectedIndex = files.Length > 0 ? 0 : -1;
        quants.IsVisible = files.Length > 0;
        useRow.IsVisible = Source != null;
    }

    async Task<string[]> Find(string call, object args, Func<string, string> failure)
    {
        failed.IsVisible = false;
        try
        {
            return await Task.Run(() => node.Xenon!.Call<string[]>(call, args));
        }
        catch (InvalidOperationException e)
        {
            Fail(failure(e.Message));
            return [];
        }
    }

    // Go loads the model before it answers, which can take minutes to download.
    async void OnUse(object? sender, RoutedEventArgs e)
    {
        var source = Source!;
        use.IsEnabled = false;
        failed.IsVisible = false;
        loading.IsVisible = true;
        node.Changed += ShowStatus;
        try
        {
            await node.UseModel(new Choice(Local, source));
        }
        catch (InvalidOperationException failure)
        {
            Fail(failure.Message);
            return;
        }
        finally
        {
            node.Changed -= ShowStatus;
            loading.IsVisible = false;
            use.IsEnabled = true;
        }
        query.Text = "";
        repo = null;
        ShowRepos([]);
        ShowFiles([]);
        picked();
    }

    void ShowStatus() => status.Text = node.Status;

    void Fail(string why)
    {
        failed.Text = why;
        failed.IsVisible = true;
    }
}
