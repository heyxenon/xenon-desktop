using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Xenon;

sealed partial class TeachWindow : Window
{
    static TeachWindow? open; // one at a time

    readonly Node node;
    readonly Border[] takes = new Border[Voice.Phrases + Voice.Sentences];
    readonly DispatcherTimer holding = new() { Interval = TimeSpan.FromSeconds(1.2) }; // a kept take shows its tick
    int kept; // takes shown as kept

    // Open shows teaching, or brings it to the front if it is open.
    public static void Open(Node node, Window? owner)
    {
        if (open != null)
        {
            open.Activate();
            return;
        }
        open = new TeachWindow(node);
        open.Closed += (_, _) => open = null;
        if (owner != null)
        {
            open.Show(owner);
        }
        else
        {
            open.Show();
        }
    }

    TeachWindow(Node node)
    {
        InitializeComponent();
        this.node = node;
        for (var k = 0; k < takes.Length; k++)
        {
            takes[k] = new Border { Classes = { "take" } };
            (k < Voice.Phrases ? phrases : sentences).Children.Add(takes[k]);
        }
        holding.Tick += (_, _) =>
        {
            holding.Stop();
            Follow();
        };
        node.Changed += Follow;
        Opened += (_, _) => start.Focus();
        // Closed before it's done, teaching stops.
        Closed += (_, _) =>
        {
            node.Changed -= Follow;
            holding.Stop();
            node.Voice.Teach(false);
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
    }

    // Start, and Try again, teach from the first take.
    void OnStart(object? sender, RoutedEventArgs e)
    {
        intro.IsVisible = false;
        taking.IsVisible = true;
        kept = 0;
        holding.Stop();
        node.Voice.Teach(true);
        Follow();
    }

    void OnDone(object? sender, RoutedEventArgs e) => Close();

    // Follow shows the take Go listens for, and a tick for a while after
    // each one kept.
    void Follow()
    {
        var voice = node.Voice;
        if (!taking.IsVisible)
        {
            return;
        }
        if (!voice.Teaching && voice.Known)
        {
            Done();
            return;
        }
        if (voice.Takes > kept)
        {
            kept = voice.Takes;
            holding.Stop();
            holding.Start();
        }
        var holds = holding.IsEnabled;
        for (var k = 0; k < takes.Length; k++)
        {
            takes[k].Classes.Set("taken", k < voice.Takes);
            takes[k].Classes.Set("now", k == voice.Takes && !holds);
        }
        if (!holds)
        {
            ShowTake(voice);
        }
        tick.IsVisible = holds;
        orb.IsVisible = !holds;
        orb.Show(voice.Failed ? Glowing.Idle : voice.Ready ? Glowing.Hearing : Glowing.Working);
        status.Text = holds ? Words.Voice.TeachGood : voice.Line ?? (voice.Ready && voice.Teaching ? Words.Voice.Listening : null);
        // Hearing that couldn't get ready, or teaching Go refused, tries again.
        again.IsVisible = voice.Failed || (voice.Line != null && !voice.Teaching);
    }

    // ShowTake shows what to say: "Hey xenon", then each sentence to read.
    void ShowTake(Voice voice)
    {
        var take = Math.Min(voice.Takes, takes.Length - 1);
        var reading = take >= Voice.Phrases;
        count.Text = Words.Voice.TeachStep((take + 1).ToString(CultureInfo.CurrentCulture), takes.Length.ToString(CultureInfo.CurrentCulture));
        label.IsVisible = reading;
        say.Text = reading ? voice.Read : Words.Voice.Phrase;
        say.Classes.Set("reading", reading);
    }

    void Done()
    {
        taking.IsVisible = false;
        done.IsVisible = true;
        tryIt.IsVisible = node.Voice.Wake;
        finish.Focus();
    }
}
