namespace Xenon;

// Box is a place on screen, in pixels.
sealed record Box(int X, int Y, int Width, int Height)
{
    // The tools give places across and down a window as 0 to scale, whatever its pixels.
    const int scale = 1_000;

    public (int X, int Y) Centre => (X + Width / 2, Y + Height / 2);

    // At maps a place given as 0 to 1000 across and down the box to a screen point.
    public (int X, int Y) At(int across, int down) => (X + Width * across / scale, Y + Height * down / scale);
}
