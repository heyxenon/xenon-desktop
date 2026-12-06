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
    // The window has no frame, so a drag this close to its side resizes it.
    const double grip = 6;

    readonly Watched screen;
    readonly Node node;
    readonly DispatcherTimer barTimer = new() { Interval = barTime };
    readonly DispatcherTimer asking = new() { Interval = askingAfter };
    readonly DispatcherTimer notShared = new() { Interval = giveUp };
    WriteableBitmap? bitmap;
    bool controlling;
    bool over; // the watch ended
    bool askedToShare; // the picture waits for its person to share it
    string? controlWord; // taking control, or why it was refused
    DateTime lastMove;

    // The devices whose screen opens next with control, as the person asked.
    static readonly HashSet<string> controlNext = [];
    static readonly Places places = new(); // per device

    string Device => screen.Device;
    string Shown => node.Shown(Device);

    // ControlNext makes the device's screen take control as it opens.
    public static void ControlNext(string device) => controlNext.Add(device);

    public WatchWindow(Watched screen, Node node)
    {
        InitializeComponent();
        this.screen = screen;
        this.node = node;
        Title = Words.Watching.Screen(Shown);
        screen.Pictured += picture => Dispatcher.UIThread.Post(() => Show(picture));
        screen.Ended += why => End(why != null ? GoJson.Say(why) : Words.Watching.Ended(Shown));
        screen.Released += Released;
        // The bar stays while there's no picture, as it says why.
        barTimer.Tick += (_, _) => bar.Opacity = bitmap == null ? 1 : 0;
        asking.Tick += (_, _) =>
        {
            asking.Stop();
            askedToShare = true;
            ShowNote();
        };
        notShared.Tick += (_, _) =>
        {
            End(Words.Watching.DidntArrive(Shown));
            screen.Close();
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
        Opened += (_, _) =>
        {
            Place(16.0 / 9);
            // Only from now, so where Windows first put it isn't taken for where the person left it.
            PositionChanged += (_, _) => Remember();
        };
        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
        AddHandler(KeyUpEvent, OnKey, RoutingStrategies.Tunnel);
        AddHandler(TextInputEvent, OnText, RoutingStrategies.Tunnel);
        if (screen.Problem is { } problem)
        {
            End(problem);
        }
        else if (screen.Control)
        {
            controlling = true; // Go takes it for the tool, and says "released" if it can't
            ShowControl();
        }
        else if (controlNext.Remove(Device))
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

    // Released is Go saying control ended, from either side, or never started.
    void Released(string? why)
    {
        controlling = false;
        controlWord = why != null ? GoJson.Say(why) : null;
        ShowNote();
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
            askedToShare = false;
            ShowNote();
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
            ShowNote();
        }
        using (var buffer = bitmap.Lock())
        {
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, buffer.Address, Math.Min(pixels.Length, buffer.RowBytes * height));
        }
        picture.InvalidateVisual();
    }

    // ShowNote says what control is doing, or else why there's no picture.
    void ShowNote() => note.Text = controlWord ?? NoPictureNote();

    // NoPictureNote says the picture waits to be shared or, while controlling,
    // that the area stands for the screen; "" until a moment has passed.
    string NoPictureNote()
    {
        if (bitmap != null || !askedToShare)
        {
            return "";
        }
        return controlling ? Words.Control.NoPicture(Shown) : Words.Watching.AskingShare(Shown);
    }

    void ShowBar()
    {
        bar.Opacity = 1;
        barTimer.Stop();
        barTimer.Start();
    }

    // ShowControl shows the bar's state: the name, control on or off when
    // something can press on the device, the keyboard while controlling, and
    // full screen's way in or out.
    void ShowControl()
    {
        deviceName.Text = Shown;
        control.IsVisible = controlling || node.CanPress(Device);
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

    void OnControl(object? sender, RoutedEventArgs e) => Safe.Run(ToggleControl);

    async Task ToggleControl()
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

    async Task TakeControl()
    {
        controlWord = Words.Watching.TakingControl(Shown);
        ShowNote();
        var why = await screen.TakeControl();
        if (!IsVisible)
        {
            return; // the window closed meanwhile
        }
        controlling = why == null;
        if (controlling)
        {
            notShared.Stop(); // a device that doesn't share is still controlled, through the area
        }
        ShowControl();
        controlWord = why != null ? GoJson.Say(why) : null;
        ShowNote();
        area.Focus();
    }

    void OnFullScreen(object? sender, RoutedEventArgs e) => FullScreen(WindowState != WindowState.FullScreen);

    void FullScreen(bool on)
    {
        WindowState = on ? WindowState.FullScreen : WindowState.Normal;
        ShowControl();
    }

    void OnClose(object? sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        barTimer.Stop();
        asking.Stop();
        notShared.Stop();
        screen.Close();
    }

    // Where the pointer is across the picture, 0..1, leaving out the bars
    // that fit it into the window; null outside it. Without a picture, the
    // whole area stands for the screen, edge to edge.
    Point? OnPicture(PointerEventArgs e)
    {
        if (bitmap == null)
        {
            var spot = e.GetPosition(area);
            return new Point(spot.X / area.Bounds.Width, spot.Y / area.Bounds.Height);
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
        area.Cursor = Edge(e) is { } edge ? edgeCursors[edge] : null;
        if (controlling && DateTime.Now - lastMove >= moveGap)
        {
            lastMove = DateTime.Now;
            Mouse(e, 0);
        }
    }

    // Dragging the window's side resizes it. Otherwise, while controlling,
    // presses go to the device; while only watching, dragging moves the window.
    void OnPointer(object? sender, PointerEventArgs e)
    {
        var drag = e is PointerPressedEventArgs pressed && pressed.GetCurrentPoint(this).Properties.IsLeftButtonPressed && WindowState == WindowState.Normal ? pressed : null;
        if (drag != null && Edge(e) is { } edge)
        {
            BeginResizeDrag(edge, drag);
        }
        else if (controlling)
        {
            Mouse(e, 0);
        }
        else if (drag != null)
        {
            BeginMoveDrag(drag);
        }
    }

    // Edge is the side or corner of the window the pointer is at, or null
    // away from them or in full screen.
    WindowEdge? Edge(PointerEventArgs e)
    {
        if (WindowState != WindowState.Normal)
        {
            return null;
        }
        var at = e.GetPosition(this);
        var west = at.X < grip;
        var east = at.X > Bounds.Width - grip;
        var north = at.Y < grip;
        var south = at.Y > Bounds.Height - grip;
        return (north, south, west, east) switch
        {
            (true, _, true, _) => WindowEdge.NorthWest,
            (true, _, _, true) => WindowEdge.NorthEast,
            (_, true, true, _) => WindowEdge.SouthWest,
            (_, true, _, true) => WindowEdge.SouthEast,
            (true, _, _, _) => WindowEdge.North,
            (_, true, _, _) => WindowEdge.South,
            (_, _, true, _) => WindowEdge.West,
            (_, _, _, true) => WindowEdge.East,
            _ => null,
        };
    }

    static readonly Dictionary<WindowEdge, Avalonia.Input.Cursor> edgeCursors = new()
    {
        [WindowEdge.NorthWest] = new(StandardCursorType.TopLeftCorner),
        [WindowEdge.NorthEast] = new(StandardCursorType.TopRightCorner),
        [WindowEdge.SouthWest] = new(StandardCursorType.BottomLeftCorner),
        [WindowEdge.SouthEast] = new(StandardCursorType.BottomRightCorner),
        [WindowEdge.North] = new(StandardCursorType.TopSide),
        [WindowEdge.South] = new(StandardCursorType.BottomSide),
        [WindowEdge.West] = new(StandardCursorType.LeftSide),
        [WindowEdge.East] = new(StandardCursorType.RightSide),
    };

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
        var at = places.Of(Device) ?? new PixelPoint(area.Right - (int)width - gap, area.Bottom - (int)height - gap);
        places.Place(() =>
        {
            Width = width / screen.Scaling;
            Height = height / screen.Scaling;
            Position = new PixelPoint(Math.Clamp(at.X, area.X, area.Right - (int)width), Math.Clamp(at.Y, area.Y, area.Bottom - (int)height));
        });
    }

    void Remember()
    {
        if (IsVisible && WindowState == WindowState.Normal)
        {
            places.Remember(Device, Position);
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
        if (e.Key == Key.Escape && e.RoutedEvent == KeyDownEvent)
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
        if (e.Key == Key.F11 && e.RoutedEvent == KeyDownEvent)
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
    static string? KeyName(Key key, bool shortcut) => key switch
    {
        Key.Enter => "enter",
        Key.Back => "backspace",
        Key.Tab => "tab",
        Key.Up => "up",
        Key.Down => "down",
        Key.Left => "left",
        Key.Right => "right",
        Key.LeftShift or Key.RightShift => "shift",
        Key.LeftCtrl or Key.RightCtrl => "ctrl",
        Key.LeftAlt or Key.RightAlt => "alt",
        Key.LWin or Key.RWin => "cmd",
        >= Key.F1 and <= Key.F12 => $"f{key - Key.F1 + 1}",
        >= Key.A and <= Key.Z when shortcut => ((char)('a' + (key - Key.A))).ToString(),
        >= Key.D0 and <= Key.D9 when shortcut => ((char)('0' + (key - Key.D0))).ToString(),
        _ => null,
    };
}
