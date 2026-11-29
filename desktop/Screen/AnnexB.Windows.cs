namespace Xenon;

static partial class Video
{
    // AnnexB looks into H.264 byte streams, where each NAL unit follows a 00 00 01 start code.
    static class AnnexB
    {
        public const int Idr = 5;
        public const int Sps = 7;

        // Has says whether the stream holds a NAL unit of the type; start codes
        // can't occur inside one, so a plain scan finds them.
        public static bool Has(byte[] stream, int type)
        {
            for (var i = 2; i + 1 < stream.Length; i++)
            {
                if (stream[i] == 1 && stream[i - 1] == 0 && stream[i - 2] == 0 && (stream[i + 1] & 0x1F) == type)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
