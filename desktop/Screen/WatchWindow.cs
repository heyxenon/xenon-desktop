using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Xenon;

// WatchWindow shows another device's screen as its pictures come, and while
// the person controls it, sends the pointer and keys there.
sealed class WatchWindow : Window
{
    // Moves go at most 60 a second.
    static readonly TimeSpan moveGap = TimeSpan.FromMilliseconds(16);
    // A screen with no picture this soon is most likely waiting for its
    // person to let it be shared, as Wayland asks; past giveUp, nobody did.
    static readonly TimeSpan askingAfter = TimeSpan.FromSeconds(3);
    static readonly TimeSpan giveUp = TimeSpan.FromMinutes(2);

    readonly Watched screen;
    readonly Image picture = new() { Stretch = Stretch.Uniform };
    readonly TextBlock status = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly Button control = new();
    readonly DispatcherTimer asking = new() { Interval = askingAfter };
    readonly DispatcherTimer notShared = new() { Interval = giveUp };
    WriteableBitmap? bitmap;
    bool controlling;
    DateTime lastMove;

    public WatchWindow(Watched screen)
    {
        this.screen = screen;
        Title = $"{screen.Device}'s screen";
        Width = 960;
        Height = 600;
        var stop = new Button { Content = "Stop watching" };
        stop.Click += (_, _) => Close();
        control.Click += async (_, _) => await ToggleControl();
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(8), Children = { status, control, stop } };
        DockPanel.SetDock(bar, Dock.Bottom);
        Content = new DockPanel { Children = { bar, picture } };
        status.Text = screen.Problem ?? Title;
        ShowControl();
        screen.Pictured += picture => Dispatcher.UIThread.Post(() => Show(picture));
        screen.Ended += why => End(why ?? $"{screen.Device} stopped showing.");
        asking.Tick += (_, _) =>
        {
            asking.Stop();
            status.Text = $"{screen.Device} is asking the person there to share.";
        };
        notShared.Tick += async (_, _) =>
        {
            End($"{screen.Device}'s screen didn't arrive. Try again.");
            await screen.Close();
        };
        if (screen.Problem == null)
        {
            asking.Start();
            notShared.Start();
        }
        screen.Released += () =>
        {
            controlling = false;
            ShowControl();
        };
        picture.PointerMoved += (_, e) => Mouse(e, 0, moving: true);
        picture.PointerPressed += (_, e) => Mouse(e, 0, moving: false);
        picture.PointerReleased += (_, e) => Mouse(e, 0, moving: false);
        picture.PointerWheelChanged += (_, e) => Mouse(e, (int)(e.Delta.Y * 40), moving: false);
        KeyDown += (_, e) => Key(e, down: true);
        KeyUp += (_, e) => Key(e, down: false);
        TextInput += (_, e) =>
        {
            if (controlling && !string.IsNullOrEmpty(e.Text))
            {
                screen.Press(new { text = e.Text });
            }
        };
        Closed += async (_, _) => await screen.Close();
        if (screen.Control)
        {
            _ = ToggleControl();
        }
    }

    // End says why the watch ended; no picture comes after it.
    void End(string why)
    {
        asking.Stop();
        notShared.Stop();
        status.Text = why;
    }

    void Show(Decoded frame)
    {
        if (asking.IsEnabled || notShared.IsEnabled)
        {
            asking.Stop();
            notShared.Stop();
            status.Text = controlling ? $"Controlling {screen.Device}" : Title;
        }
        if (bitmap?.PixelSize != new PixelSize(frame.Width, frame.Height))
        {
            bitmap = new WriteableBitmap(new PixelSize(frame.Width, frame.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            picture.Source = bitmap;
        }
        using (var buffer = bitmap.Lock())
        {
            System.Runtime.InteropServices.Marshal.Copy(frame.Pixels, 0, buffer.Address, Math.Min(frame.Pixels.Length, buffer.RowBytes * frame.Height));
        }
        picture.InvalidateVisual();
    }

    async Task ToggleControl()
    {
        if (controlling)
        {
            controlling = false;
            ShowControl();
            await screen.Release();
            return;
        }
        status.Text = $"Asking {screen.Device}…";
        var refused = await screen.TakeControl();
        controlling = refused == null;
        ShowControl();
        status.Text = refused ?? (controlling ? $"Controlling {screen.Device}" : Title);
        picture.Focus();
    }

    void ShowControl() => control.Content = controlling ? "Stop controlling" : "Take control";

    // The pointer goes across the picture as 0..1, leaving out the bars that
    // fit it into the window.
    void Mouse(PointerEventArgs e, int wheel, bool moving)
    {
        if (!controlling || bitmap == null || moving && DateTime.Now - lastMove < moveGap)
        {
            return;
        }
        lastMove = DateTime.Now;
        var bounds = picture.Bounds;
        var scale = Math.Min(bounds.Width / bitmap.Size.Width, bounds.Height / bitmap.Size.Height);
        var (width, height) = (bitmap.Size.Width * scale, bitmap.Size.Height * scale);
        var at = e.GetPosition(picture) - new Point((bounds.Width - width) / 2, (bounds.Height - height) / 2);
        if (at.X < 0 || at.Y < 0 || at.X > width || at.Y > height)
        {
            return;
        }
        var point = e.GetCurrentPoint(picture).Properties;
        var buttons = (point.IsLeftButtonPressed ? 1 : 0) | (point.IsRightButtonPressed ? 2 : 0) | (point.IsMiddleButtonPressed ? 4 : 0);
        screen.Press(new { mouse = new { x = at.X / width, y = at.Y / height, buttons, wheel } });
    }

    // Plain letters come as text; keys without text, and a shortcut's
    // letter, come as keys.
    void Key(KeyEventArgs e, bool down)
    {
        var shortcut = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0;
        if (controlling && KeyName(e.Key, shortcut) is { } name)
        {
            e.Handled = true;
            screen.Press(new { key = new { name, down } });
        }
    }

    // KeyName is a key's name for Go's control.Input, or null for one sent as text.
    static string? KeyName(Avalonia.Input.Key key, bool shortcut) => key switch
    {
        Avalonia.Input.Key.Enter => "enter",
        Avalonia.Input.Key.Escape => "escape",
        Avalonia.Input.Key.Back => "backspace",
        Avalonia.Input.Key.Tab => "tab",
        Avalonia.Input.Key.Up => "up",
        Avalonia.Input.Key.Down => "down",
        Avalonia.Input.Key.Left => "left",
        Avalonia.Input.Key.Right => "right",
        Avalonia.Input.Key.LeftShift or Avalonia.Input.Key.RightShift => "shift",
        Avalonia.Input.Key.LeftCtrl or Avalonia.Input.Key.RightCtrl => "ctrl",
        Avalonia.Input.Key.LeftAlt or Avalonia.Input.Key.RightAlt => "alt",
        Avalonia.Input.Key.LWin or Avalonia.Input.Key.RWin => "cmd",
        >= Avalonia.Input.Key.F1 and <= Avalonia.Input.Key.F12 => $"f{key - Avalonia.Input.Key.F1 + 1}",
        >= Avalonia.Input.Key.A and <= Avalonia.Input.Key.Z when shortcut => ((char)('a' + (key - Avalonia.Input.Key.A))).ToString(),
        >= Avalonia.Input.Key.D0 and <= Avalonia.Input.Key.D9 when shortcut => ((char)('0' + (key - Avalonia.Input.Key.D0))).ToString(),
        _ => null,
    };
}
