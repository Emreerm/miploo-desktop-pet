using System.Globalization;
using Miploo.App.Platform;
using Miploo.App.Shell;
using Miploo.Core;

namespace Miploo.App;

/// <summary>Command-line options, for checking the app without a mouse and for keeping manual runs away from the
/// real library. Each option takes the next argument as its value unless that argument starts with <c>--</c>; an
/// option without a usable value is not set. A repeated option keeps its last occurrence. Unknown arguments are
/// ignored. Option names are case-sensitive.</summary>
/// <param name="Root"><c>--root &lt;dir&gt;</c>: the data root instead of the default (see <see cref="AppPaths"/>).</param>
/// <param name="Language"><c>--language system|tr|en</c>: overrides the stored language for this run.</param>
/// <param name="DemoDrop"><c>--demo-drop &lt;pt&gt;</c>: drop the pet from this height after launch (Mac option).</param>
/// <param name="DemoHover"><c>--demo-hover &lt;s&gt;</c>: hover-pet the pet for this many seconds (Mac option).</param>
/// <param name="Size"><c>--size small|medium|large</c>: overrides the stored pet size for this run; also the pet size
/// <c>--dump-bubble</c> draws for (medium when absent).</param>
/// <param name="WindowMode"><c>--window-mode auto|layered|region|plain</c>: how pet windows are made transparent to
/// clicks on Windows (see <see cref="Platform.WindowMode"/>), so a PC can try another way without a new build.</param>
/// <param name="DumpFrame"><c>--dump-frame &lt;png&gt;</c> (development): about two seconds after the first pet shows,
/// write its current frame, drawn by the pet view at its window's pixel size, to this PNG file and quit.</param>
/// <param name="SpeechBubbles"><c>--speech-bubbles on|off</c>: overrides the stored <c>speechBubbles</c> setting for
/// this run (the Mac's <c>-speechBubbles YES|NO</c> argument-domain override).</param>
/// <param name="DemoSpeech"><c>--demo-speech &lt;text&gt;</c> (Mac option): every pet tries to say this line a second
/// after it starts; the floor lets one of them.</param>
/// <param name="DumpBubble"><c>--dump-bubble &lt;text&gt; &lt;png&gt;</c> (development): write the bubble for the
/// text, as a bubble window would show it, to the PNG and exit, without a window or the library.</param>
/// <param name="DemoMeet"><c>--demo-meet</c> (Mac option): the first two shown pets start 300 points apart around the
/// middle of the primary work area, facing each other, so they soon meet and greet.</param>
/// <param name="DumpBubbleRequested"><c>--dump-bubble</c> was given, with or without usable values: the app then
/// never starts (a malformed dump exits with a usage error).</param>
/// <param name="DemoPets"><c>--demo-pets &lt;n&gt;</c> (development, Windows only), n from 2 to 4: an EMPTY library gets
/// the sample pet n times (Boncuk, Pamuk, Zeytin, Fındık) instead of once, so pets can meet without an import; a
/// library with pets is never changed. Combine it with <c>--root</c> and a new folder.</param>
/// <param name="DemoPetsRequested"><c>--demo-pets</c> was given; without a usable n the app does not start
/// (<see cref="UsageError"/>).</param>
/// <param name="DemoAway"><c>--demo-away &lt;s&gt;</c> (Mac option): the user counts as away this many seconds after
/// launch (see <see cref="PresenceDemo"/>).</param>
/// <param name="DemoBack"><c>--demo-back &lt;s&gt;</c> (Mac option): and back this many seconds after launch; only with
/// <c>--demo-away</c>.</param>
/// <param name="DemoHour"><c>--demo-hour &lt;0-23&gt;</c> (Mac option): the local hour is this one.</param>
/// <param name="DemoFullScreen"><c>--demo-fullscreen &lt;s&gt;</c> (Windows only, no Mac option): the pets act as if
/// a full-screen app covered the primary monitor from this many seconds after launch, for
/// <see cref="FullScreenDemo.Duration"/> seconds.</param>
/// <param name="Scale"><c>--scale &lt;n&gt;</c>: the display scale <c>--dump-bubble</c> draws for (1, 1.25, ...);
/// 1 when absent (2 physical pixels per bubble pixel for a medium pet).</param>
/// <param name="DumpMenu"><c>--dump-menu</c> (development): the tray menu, once first built from the real state, is
/// written to the log as indented text (<see cref="TrayMenu.Render"/>), for systems where the tray icon cannot be
/// opened (the macOS development build).</param>
/// <param name="OpenImport"><c>--open-import [path]</c> (Mac option): the import window opens at launch.</param>
/// <param name="OpenImportPath">The path after <c>--open-import</c>, when given: that file is then handled as if chosen
/// in the window.</param>
/// <param name="DemoTour"><c>--demo-tour</c> (Mac option): the first-run tour starts as Show Tour does, whatever
/// <c>tourSeen</c> says, and writes no setting.</param>
public sealed record LaunchOptions(
    string? Root = null,
    AppLanguage? Language = null,
    double? DemoDrop = null,
    double? DemoHover = null,
    PetSize? Size = null,
    WindowMode? WindowMode = null,
    string? DumpFrame = null,
    bool? SpeechBubbles = null,
    string? DemoSpeech = null,
    (string Text, string Path)? DumpBubble = null,
    double? Scale = null,
    bool DemoMeet = false,
    bool DumpBubbleRequested = false,
    int? DemoPets = null,
    bool DemoPetsRequested = false,
    double? DemoAway = null,
    double? DemoBack = null,
    double? DemoHour = null,
    double? DemoFullScreen = null,
    bool DumpMenu = false,
    bool OpenImport = false,
    string? OpenImportPath = null,
    bool DemoTour = false)
{
    /// <summary>The scripted presence of the three demo options (values the Mac drops are dropped there).</summary>
    public PresenceDemo PresenceDemo => new(DemoAway, DemoBack, DemoHour);

    /// <summary>The exit code for a malformed option that must not start the app.</summary>
    public const int UsageExitCode = 3;

    /// <summary>The usage line when an option that must be well formed is not (today <c>--demo-pets</c>); null when
    /// the app may start.</summary>
    public string? UsageError => DemoPetsRequested && DemoPets is null
        ? $"usage: Miploo --demo-pets <n> (n from {SamplePet.MinimumDemoPets} to {SamplePet.MaximumDemoPets}; " +
          "use it with --root <new folder>, it only fills an empty library)"
        : null;

    private const string OptionPrefix = "--";

    public static LaunchOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var options = new LaunchOptions();
        for (var index = 0; index < args.Count; index++)
        {
            var value = ValueAfter(args, index);
            options = args[index] switch
            {
                "--root" => options with { Root = string.IsNullOrEmpty(value) ? null : value },
                "--language" => options with { Language = AppLanguage.TryParse(value, out var language) ? language : null },
                "--demo-drop" => options with { DemoDrop = Number(value) },
                "--demo-hover" => options with { DemoHover = Number(value) },
                "--size" => options with { Size = PetSize.TryParse(value, out var size) ? size : null },
                "--window-mode" => options with { WindowMode = WindowModes.TryParse(value, out var mode) ? mode : null },
                "--dump-frame" => options with { DumpFrame = string.IsNullOrEmpty(value) ? null : value },
                "--speech-bubbles" => options with { SpeechBubbles = OnOff(value) },
                "--demo-speech" => options with { DemoSpeech = value },
                "--dump-bubble" => options with
                {
                    DumpBubble = TextAndPath(value, ValueAfter(args, index + 1)),
                    DumpBubbleRequested = true,
                },
                "--demo-meet" => options with { DemoMeet = true },
                "--demo-tour" => options with { DemoTour = true },
                "--demo-away" => options with { DemoAway = Number(value) },
                "--demo-back" => options with { DemoBack = Number(value) },
                "--demo-hour" => options with { DemoHour = Number(value) },
                "--demo-fullscreen" => options with { DemoFullScreen = Number(value) is >= 0 and var at ? at : null },
                "--demo-pets" => options with { DemoPets = DemoCount(value), DemoPetsRequested = true },
                "--dump-menu" => options with { DumpMenu = true },
                "--open-import" => options with { OpenImport = true, OpenImportPath = string.IsNullOrEmpty(value) ? null : value },
                "--scale" => options with { Scale = Number(value) is > 0 and var scale ? scale : null },
                _ => options,
            };
        }
        return options;
    }

    /// <summary>The argument after <paramref name="index"/>, unless there is none or it is another option. The
    /// value is not skipped: a value that happens to equal an option name cannot reach here because it would
    /// start with <c>--</c>.</summary>
    private static string? ValueAfter(IReadOnlyList<string> args, int index)
    {
        var next = index + 1;
        if (next >= args.Count || args[next] is null || args[next].StartsWith(OptionPrefix, StringComparison.Ordinal))
        {
            return null;
        }
        return args[next];
    }

    /// <summary><c>on</c> or <c>off</c>, exactly (option values are case-sensitive like the names); anything else is
    /// not set.</summary>
    private static bool? OnOff(string? value) => value switch
    {
        "on" => true,
        "off" => false,
        _ => null,
    };

    /// <summary>Both values present and the path not empty (the text may be empty: the dump then reports why it is
    /// not shown).</summary>
    private static (string Text, string Path)? TextAndPath(string? text, string? path) =>
        text is not null && !string.IsNullOrEmpty(path) ? (text, path) : null;

    /// <summary>A whole number from 2 to 4 written plainly (no sign, no spaces); anything else is not set.</summary>
    private static int? DemoCount(string? value) =>
        value is { Length: 1 } && value[0] is >= '0' and <= '9' && value[0] - '0' is var count
            && count >= SamplePet.MinimumDemoPets && count <= SamplePet.MaximumDemoPets
            ? count
            : null;

    private static double? Number(string? value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && double.IsFinite(number)
            ? number
            : null;
}
