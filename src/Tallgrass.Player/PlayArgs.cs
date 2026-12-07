using System.Globalization;
using Tallgrass.Core;
using Tallgrass.Player.Sdl;

namespace Tallgrass.Player;

/// <summary>Parses CLI arguments for the <c>--play</c> verb into <see cref="PlayOptions"/>.</summary>
internal static class PlayArgs
{
    public static PlayOptions Parse(string[] args, string? defaultRom = null, Func<string?, string>? coreFor = null, string? defaultOutDir = null)
    {
        var romPath = args.Length > 1 && !args[1].StartsWith("--", StringComparison.Ordinal) ? args[1] : defaultRom;
        string? Opt(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        var playQos = PlaySwitches.ParseQos(args); // V200-21: --qos on|off (default off); --display-sync on refused
        var scaleText = Opt("--scale");
        var scale = 0;
        if (scaleText is not null && !int.TryParse(scaleText, CultureInfo.InvariantCulture, out scale))
        {
            throw new ArgumentException($"invalid --scale value: {scaleText}");
        }

        var secondsText = Opt("--seconds");
        double? seconds = null;
        if (secondsText is not null)
        {
            if (!double.TryParse(secondsText, CultureInfo.InvariantCulture, out var parsedSeconds))
            {
                throw new ArgumentException($"invalid --seconds value: {secondsText}");
            }

            seconds = parsedSeconds;
        }

        int? loadSlot = null;
        if (Opt("--load-slot") is { } slotText)
        {
            if (!int.TryParse(slotText, CultureInfo.InvariantCulture, out var parsedSlot))
            {
                throw new ArgumentException($"invalid --load-slot value: {slotText}");
            }

            loadSlot = parsedSlot;
        }

        double? breakTestSeconds = null;
        if (Opt("--break-test-seconds") is { } breakText)
        {
            if (!double.TryParse(breakText, CultureInfo.InvariantCulture, out var parsedBreak))
            {
                throw new ArgumentException($"invalid --break-test-seconds value: {breakText}");
            }

            breakTestSeconds = parsedBreak;
        }

        double? playLimitTestSeconds = null;
        if (Opt("--play-limit-test-seconds") is { } limitText)
        {
            if (!double.TryParse(limitText, CultureInfo.InvariantCulture, out var parsedLimit))
            {
                throw new ArgumentException($"invalid --play-limit-test-seconds value: {limitText}");
            }

            playLimitTestSeconds = parsedLimit;
        }

        var coreOptions = new List<string>();
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--core-option" && i + 1 < args.Length)
            {
                var opt = args[i + 1];
                if (opt.IndexOf('=', StringComparison.Ordinal) <= 0)
                {
                    throw new ArgumentException($"invalid --core-option (expected key=value): {opt}");
                }

                coreOptions.Add(opt);
            }
        }

        return new PlayOptions(
            CorePath: Opt("--core") ?? coreFor?.Invoke(romPath) ?? "",
            RomPath: romPath ?? "",
            OutDir: Opt("--out") ?? defaultOutDir ?? LogPaths.DefaultFolder,
            Scale: scale,
            Seconds: seconds,
            ScriptPath: Opt("--script"),
            ScriptViaGamepad: args.Contains("--script-gamepad"),
            Stereo: Opt("--stereo"),
            LoadSlot: loadSlot,
            CoreOptions: [.. coreOptions],
            BreakTestSeconds: breakTestSeconds,
            RecordInputPath: Opt("--record-input"),
            ReplayInputPath: Opt("--replay-input"),
            PlayLimitTestSeconds: playLimitTestSeconds,
            Qos: playQos,
            LookFail: Program.LookFail(args),
            DsLink: Opt("--ds-link"),
            DsLinkPipe: Opt("--ds-link-pipe"),
            Fullscreen: args.Contains("--fullscreen"));
    }
}
