namespace Xenon;

// Motion says whether the person asked their desktop for less motion, so the
// app skips its animations.
static partial class Motion
{
    public static readonly bool Reduced = ReadReduced();

    private static partial bool ReadReduced();
}
