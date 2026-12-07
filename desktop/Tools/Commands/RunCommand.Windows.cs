using System.Diagnostics;

namespace Xenon;

static partial class RunCommand
{
    static partial void SetShell(ProcessStartInfo start, string command)
    {
        start.FileName = "powershell.exe";
        start.ArgumentList.Add("-NoProfile");
        start.ArgumentList.Add("-NonInteractive");
        start.ArgumentList.Add("-Command");
        start.ArgumentList.Add("[Console]::OutputEncoding = [Text.Encoding]::UTF8; " + command);
    }
}
