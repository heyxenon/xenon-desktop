using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Xenon;

// WatchWindow shows one device's screen as its pictures come, floating at
// 30% of the screen's width where the person last left it, and while the
// person controls it, sends the pointer and keys there.
sealed partial class WatchWindow : Window
{
    // The bar fades after this long without the pointer moving.
    static readonly TimeSpan barTime = TimeSpan.FromSeconds(3);
    // A screen with no picture this soon is most likely waiting for its
    // person to let it be shared, as Wayland asks; past giveUp, nobody did.
    static readonly TimeSpan askingAfter = TimeSpan.FromSeconds(3);
    static readonly TimeSpan giveUp = TimeSpan.FromMinutes(2);
    // Moves go at most 60 a second.
    static readonly TimeSpan moveGap = TimeSpan.FromMilliseconds(16);

    readonly Watched screen;
    readonly DispatcherTimer barTimer = new() { Interval = barTime };
    readonly DispatcherTimer asking = new() { Interval = askingAfter };
    readonly DispatcherTimer notShared = new() { Interval = giveUp };
    WriteableBitmap? bitmap;
    bool controlling;
    bool over; // the watch ended
    DateTime lastMove;

    // The devices whose screen opens next with control, as the person asked.
    static readonly HashSet<string> controlNext = [];
    // Where the person left each device's window this run, as the ask panel keeps its own.
    static readonly Dictionary<string, PixelPoint> places = [];
    bool placing; // moving it ourselves, which isn't the person's place

    string Device => screen.Device;

    // ControlNext makes the device's screen take control as it opens.
    public static void ControlNext(string device) => controlNext.Add(device);

    public WatchWindow(Watched screen)
    {
        InitializeComponent();
        this.screen = screen;
        Title = Words.Watching.Screen(Device);
        screen.Pictured += picture => Dispatcher.UIThread.Post(() => Show(picture));
        screen.Ended += why => End(why != null ? GoJson.Say(why) : Words.Watching.Ended(Device));
        screen.Released += Released;
        // The bar stays while there's no picture, as it says why.
        barTimer.Tick += (_, _) => bar.Opacity = bitmap == null ? 1 : 0;
        asking.Tick += (_, _) =>
        {
            asking.Stop();
            note.Text = Words.Watching.AskingShare(Device);
        };
        notShared.Tick += async (_, _) =>
        {
            End(Words.Watching.DidntArrive(Device));
            await screen.Close();
        };
        asking.Start();
        notShared.Start();
        ShowBar();
        area.PointerMoved += OnPointerMoved;
        area.PointerPressed += OnPointer;
        area.PointerReleased += OnPointer;
        area.PointerWheelChanged += OnWheel;
        area.DoubleTapped += (_, _) => FullScreen(WindowState != WindowState.FullScreen);
        deviceName.PointerPressed += (_, e) => BeginMoveDrag(e); // the name always moves the window
        Opened += (_, _) => Place(16.0 / 9);
        PositionChanged += (_, _) => Remember();
        AddHandler(KeyDownEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnKey, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnText, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        if (screen.Problem is { } problem)
        {
            End(problem);
        }
        else if (screen.Control || controlNext.Remove(Device))
        {
            _ = TakeControl();
        }
        else
        {
            ShowControl();
        }
    }

    // End dims the picture and says why the watch ended.
    void End(string why)
    {
        over = true;
        asking.Stop();
        notShared.Stop();
        controlling = false;
        picture.Opacity = 0.4;
        bar.IsVisible = false;
        note.Text = "";
        endedText.Text = why;
        ended.IsVisible = true;
    }

    // Released is Go saying control ended, from either side.
    void Released()
    {
        controlling = false;
        ShowControl();
    }

    void Show(Decoded frame)
    {
        var (width, height, pixels) = (frame.Width, frame.Height, frame.Pixels);
        if (over)
        {
            return;
        }
        if (asking.IsEnabled || notShared.IsEnabled)
        {
            asking.Stop();
            notShared.Stop();
            note.Text = "";
            ShowControl();
        }
        if (bitmap == null && WindowState == WindowState.Normal)
        {
            Place((double)width / height); // the first picture gives the window its shape
        }
        if (bitmap?.PixelSize != new PixelSize(width, height))
        {
            bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
            picture.Source = bitmap;
        }
        using (var buffer = bitmap.Lock())
        {
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, buffer.Address, Math.Min(pixels.Length, buffer.RowBytes * height));
        }
        picture.InvalidateVisual();
    }

    void ShowBar()
    {
        bar.Opacity = 1;
        barTimer.Stop();
        barTimer.Start();
    }

    // ShowControl shows the bar's state: the name, control on or off, the
    // keyboard while controlling, and full screen's way in or out.
    void ShowControl()
    {
        deviceName.Text = Device;
        control.Classes.Set("on", controlling);
        SetWord(control, controlling ? Words.Watching.StopControlling : Words.Watching.TakeControl);
        keyboard.IsVisible = controlling;
        var full = WindowState == WindowState.FullScreen;
        fullScreenIcon.Data = (Geometry)this.FindResource(full ? "IconExitFullScreen" : "IconFullScreen")!;
        SetWord(fullScreen, full ? Words.Watching.ExitFullScreen : Words.Watching.FullScreen);
    }

    // An icon button's word is its tooltip and what screen readers say.
    static void SetWord(Button button, string word)
    {
        ToolTip.SetTip(button, word);
        AutomationProperties.SetName(button, word);
    }

    // The keyboard puts the keys back on the device, after the person typed
    // into something else.
    void OnKeyboard(object? sender, RoutedEventArgs e) => area.Focus();

    async void OnControl(object? sender, RoutedEventArgs e)
    {
        if (controlling)
        {
            controlling = false;
            ShowControl();
            await screen.Release();
            return;
        }
        await TakeControl();
    }

    // The other device asks its person first, so taking control can wait on them.
    async Task TakeControl()
    {
        note.Text = Words.Watching.Asking(Device);
        var refused = await screen.TakeControl();
        controlling = refused == null;
        ShowControl();
        note.Text = refused != null ? GoJson.Say(refused) : "";
        area.Focus();
    }

    void OnFullScreen(object? sender, RoutedEventArgs e) => FullScreen(WindowState != WindowState.FullScreen);

    void FullScreen(bool on)
    {
        WindowState = on ? WindowState.FullScreen : WindowState.Normal;
        ShowControl();
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();

    protected override async void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        barTimer.Stop();
        asking.Stop();
        notShared.Stop();
        await screen.Close();
    }

    // Where the pointer is across the picture, 0..1, leaving out the bars
    // that fit it into the window; null outside it.
    Point? OnPicture(PointerEventArgs e)
    {
        if (bitmap == null)
        {
            return null;
        }
        var bounds = picture.Bounds;
        var scale = Math.Min(bounds.Width / bitmap.Size.Width, bounds.Height / bitmap.Size.Height);
        var (width, height) = (bitmap.Size.Width * scale, bitmap.Size.Height * scale);
        var at = e.GetPosition(picture) - new Point((bounds.Width - width) / 2, (bounds.Height - height) / 2);
        return at.X < 0 || at.Y < 0 || at.X > width || at.Y > height ? null : new Point(at.X / width, at.Y / height);
    }

    void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        ShowBar();
        if (controlling && DateTime.Now - lastMove >= moveGap)
        {
            lastMove = DateTime.Now;
            Mouse(e, 0);
        }
    }

    // While only watching, dragging the picture moves the window; while
    // controlling, presses go to the device.
    void OnPointer(object? sender, PointerEventArgs e)
    {
        if (controlling)
        {
            Mouse(e, 0);
        }
        else if (e is PointerPressedEventArgs pressed && pressed.GetCurrentPoint(this).Properties.IsLeftButtonPressed && WindowState == WindowState.Normal)
        {
            BeginMoveDrag(pressed);
        }
    }

    // 30% of the screen's width, no taller than 60% of it, in the picture's
    // shape: where the person last left this device's window, else in the
    // bottom-right corner, and kept on screen.
    void Place(double shape)
    {
        if ((Screens.ScreenFromWindow(this) ?? Screens.Primary) is not { } screen)
        {
            return;
        }
        var area = screen.WorkingArea;
        var width = area.Width * 0.3;
        var height = width / shape;
        if (height > area.Height * 0.6)
        {
            height = area.Height * 0.6;
            width = height * shape;
        }
        var gap = (int)(16 * screen.Scaling);
        var at = places.TryGetValue(Device, out var left)
            ? left
            : new PixelPoint(area.Right - (int)width - gap, area.Bottom - (int)height - gap);
        placing = true;
        Width = width / screen.Scaling;
        Height = height / screen.Scaling;
        Position = new PixelPoint(Math.Clamp(at.X, area.X, area.Right - (int)width), Math.Clamp(at.Y, area.Y, area.Bottom - (int)height));
        placing = false;
    }

    void Remember()
    {
        if (!placing && IsVisible && WindowState == WindowState.Normal)
        {
            places[Device] = Position;
        }
    }

    void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (controlling)
        {
            Mouse(e, (int)(e.Delta.Y * 40));
        }
    }

    void Mouse(PointerEventArgs e, int wheel)
    {
        if (OnPicture(e) is not { } at)
        {
            return;
        }
        var point = e.GetCurrentPoint(picture).Properties;
        var buttons = (point.IsLeftButtonPressed ? 1 : 0) | (point.IsRightButtonPressed ? 2 : 0) | (point.IsMiddleButtonPressed ? 4 : 0);
        screen.Press(new { mouse = new { x = at.X, y = at.Y, buttons, wheel } });
    }

    // Esc leaves full screen, then closes; while controlling, every other
    // key goes to the device, shortcuts included.
    void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Avalonia.Input.Key.Escape && e.RoutedEvent == KeyDownEvent)
        {
            e.Handled = true;
            if (WindowState == WindowState.FullScreen)
            {
                FullScreen(false);
            }
            else
            {
                Close();
            }
            return;
        }
        if (e.Key == Avalonia.Input.Key.F11 && e.RoutedEvent == KeyDownEvent)
        {
            FullScreen(WindowState != WindowState.FullScreen);
            return;
        }
        // Plain letters come as text; a shortcut's letter comes as a key.
        var shortcut = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0;
        if (controlling && KeyName(e.Key, shortcut) is { } name)
        {
            e.Handled = true;
            screen.Press(new { key = new { name, down = e.RoutedEvent == KeyDownEvent } });
        }
    }

    void OnText(object? sender, TextInputEventArgs e)
    {
        if (controlling && !string.IsNullOrEmpty(e.Text))
        {
            e.Handled = true;
            screen.Press(new { text = e.Text });
        }
    }

    // KeyName is a key's name for Go's control.Input, or null for one sent as text.
    static string? KeyName(Avalonia.Input.Key key, bool shortcut) => key switch
    {
        Avalonia.Input.Key.Enter => "enter",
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
