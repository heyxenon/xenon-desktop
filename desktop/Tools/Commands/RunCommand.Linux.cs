using System.Diagnostics;

namespace Xenon;

static partial class RunCommand
{
    static partial void SetShell(ProcessStartInfo start, string command)
    {
        start.FileName = "/bin/bash";
        start.ArgumentList.Add("-lc");
        // Errors go into the same pipe as the rest, so the output keeps the
        // order things were printed in, as a terminal shows it.
        start.ArgumentList.Add("exec 2>&1; " + command);
    }
}
