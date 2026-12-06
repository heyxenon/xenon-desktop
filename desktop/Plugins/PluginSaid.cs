using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Xenon;

// PluginSaid puts a plugin's triggers, health and times into the person's words.
static class PluginSaid
{
    // Trigger says what one of a plugin's triggers waits for, by its state when it has one.
    public static string Trigger(When trigger) => trigger.At != null ? Words.Plugins.OnTime : (trigger.On, trigger.State) switch
    {
        ("notice", _) => Words.Plugins.OnNotice,
        ("notice_removed", _) => Words.Plugins.OnNoticeRemoved,
        ("reply", _) => Words.Plugins.OnReply,
        ("signal", _) => Words.Plugins.OnSignal,
        ("motion", _) => Words.Plugins.OnMotion,
        ("screen", "locked") => Words.Plugins.OnScreenLocked,
        ("screen", _) => Words.Plugins.OnScreenUnlocked,
        ("power", "plugged") => Words.Plugins.OnPowerPlugged,
        ("power", "unplugged") => Words.Plugins.OnPowerUnplugged,
        ("power", "low") => Words.Plugins.OnPowerLow,
        ("power", _) => Words.Plugins.OnPowerOkay,
        ("place", "enter") => Words.Plugins.OnPlaceEnter,
        ("place", _) => Words.Plugins.OnPlaceExit,
        ("bluetooth", "connected") => Words.Plugins.OnBluetoothConnected,
        ("bluetooth", _) => Words.Plugins.OnBluetoothGone,
        ("focus", "on") => Words.Plugins.OnFocusOn,
        ("focus", _) => Words.Plugins.OnFocusOff,
        ("presence", "came") => Words.Plugins.OnPresenceCame,
        ("presence", _) => Words.Plugins.OnPresenceWent,
        _ => Words.Plugins.OnRun,
    };

    // Glyph is the icon of a plugin's first trigger kind, the plugin's own when that has none.
    public static Geometry? Glyph(Plugin plugin) => Icon(plugin.When.FirstOrDefault() switch
    {
        { At: not null } => "IconClock",
        { On: "notice" or "notice_removed" } => "IconNotifications",
        { On: "screen" } => "IconLock",
        { On: "place" } => "IconPin",
        { On: "power" } => "IconBattery",
        { On: "presence" } => "IconDevices",
        _ => "IconPlugins",
    });

    public static Geometry? Icon(string key) => Application.Current?.FindResource(key) as Geometry;

    // Summary is the one line under a plugin's name: why it isn't running, or what sets it off.
    public static string Summary(Plugin plugin, bool paused) =>
        paused ? Words.Plugins.Paused
        : plugin.Problem != null ? Words.Plugins.SummaryFailed(When(plugin.Ran))
        : string.Join(" · ", plugin.When.Select(Trigger));

    public static string When(DateTimeOffset? at) => at?.ToLocalTime().ToString("g") ?? "";

    public static string ToolNames(string[] tools) => string.Join(", ", tools.Select(Lines.ToolName));

    // RunLine is how a run ended and when, why it didn't run as it should, and the tools it used.
    public static string RunLine(PluginRun run)
    {
        var when = When(run.At);
        List<string> parts = [run.Outcome switch
        {
            "late" => Words.Plugins.RunLate(when),
            "skipped" => Words.Plugins.RunSkipped(when),
            "failed" => Words.Plugins.RunFailed(when),
            "refused" => Words.Plugins.RunRefused(when),
            _ => Words.Plugins.RunRan(when), // "ran", or an outcome newer than this app
        }];
        if (run.Why != null)
        {
            parts.Add(GoJson.Say(run.Why));
        }
        if (run.Tools is { Length: > 0 } tools)
        {
            parts.Add(Words.Plugins.Uses(ToolNames(tools)));
        }
        return string.Join(" · ", parts);
    }
}
