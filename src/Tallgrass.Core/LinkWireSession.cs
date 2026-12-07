using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Tallgrass.Core;

/// <summary>Where one PC's side of a home Wi-Fi link is (task V122-6).</summary>
public enum LinkWireState
{
    Starting,
    Waiting,
    Connected,
    Lost,
    Ended,
    Refused,
}

/// <summary>What the Link Room page shows for a Wi-Fi session: the state, one plain line, and (while hosting) the address
/// and port the other PC types.</summary>
public sealed record LinkWireStatus(LinkWireState State, string Text, string? Address = null, int Port = 0);

/// <summary>Task V122-6: the one-line status the Player writes to stdout for the App during a Wi-Fi link. Both processes
/// use these, so the format lives in one place.</summary>
public static class LinkWireLines
{
    public const string Prefix = "wire: ";

    public static string Waiting(IPEndPoint endPoint)
    {
        ArgumentNullException.ThrowIfNull(endPoint);
        return $"{Prefix}waiting {endPoint.Address} {endPoint.Port}";
    }

    public static string Connected(string peer) => $"{Prefix}connected {OneLine(peer)}";

    public static string Lost(string text) => $"{Prefix}lost {OneLine(text)}";

    public static string Refused(LinkWireProblem problem, string text) => $"{Prefix}refused {problem} {OneLine(text)}";

    /// <summary>The status a Player line means, or null for any other output.</summary>
    public static LinkWireStatus? Parse(string? line)
    {
        if (line is null || !line.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = line[Prefix.Length..];
        var space = rest.IndexOf(' ', StringComparison.Ordinal);
        var verb = space < 0 ? rest : rest[..space];
        var tail = space < 0 ? "" : rest[(space + 1)..];
        switch (verb)
        {
            case "waiting":
                var parts = tail.Split(' ');
                return parts.Length == 2 && IPAddress.TryParse(parts[0], out _) && int.TryParse(parts[1], out var port)
                    ? new LinkWireStatus(LinkWireState.Waiting, "Waiting for the other PC. Only one PC may join, then Tallgrass stops listening.", parts[0], port)
                    : null;
            case "connected":
                return new LinkWireStatus(LinkWireState.Connected, $"Linked with {tail}. Play in the game window; close it when you are done.");
            case "lost":
                return new LinkWireStatus(LinkWireState.Lost, tail.Length > 0 ? tail : "The other PC went away.");
            case "refused":
                var problemEnd = tail.IndexOf(' ', StringComparison.Ordinal);
                return new LinkWireStatus(LinkWireState.Refused, problemEnd < 0 ? tail : tail[(problemEnd + 1)..]);
            default:
                return null;
        }
    }

    private static string OneLine(string text) => text.ReplaceLineEndings(" ").Trim();
}

/// <summary>Which games may link over Wi-Fi (plans/V122-1.md): Game Boy Advance pairs only. A Game Boy / Color pair runs
/// on one SameBoy core that cannot be split across two PCs, and DS pairs stay on one PC.</summary>
public static class LinkWireGame
{
    public const string NotYet = "Not over Wi-Fi yet: only Game Boy Advance games link between two PCs. Game Boy, Game Boy Color and DS games link on this PC.";

    public static string? Refusal(GameSystem system) => system == GameSystem.GameBoyAdvance ? null : NotYet;

    /// <summary>The name both PCs compare in the handshake: the same system and generation trade with each other
    /// (Ruby with FireRed), anything else is refused before a save is touched.</summary>
    public static string Family(GameSystem system, int generation) => $"{system} gen {generation}";
}

/// <summary>This PC's home-network address, the one the host listens on.</summary>
public static class LanHost
{
    /// <summary>The first private IPv4 address of a working network adapter, preferring one with a gateway (the home
    /// router), or null when the PC is on no home network.</summary>
    public static IPAddress? ThisPc()
    {
        var found = new List<(IPAddress, bool)>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                var props = nic.GetIPProperties();
                var gateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                found.AddRange(props.UnicastAddresses.Select(u => (u.Address, gateway)));
            }
        }
        catch (NetworkInformationException)
        {
            return null;
        }

        return Pick(found);
    }

    /// <summary>The pick rule on its own, for tests.</summary>
    public static IPAddress? Pick(IEnumerable<(IPAddress Address, bool HasGateway)> candidates)
    {
        var usable = candidates.Where(c => LanAddress.IsPrivate(c.Address)).ToList();
        return usable.FirstOrDefault(c => c.HasGateway).Address ?? usable.FirstOrDefault().Address;
    }
}

/// <summary>The Player process one Wi-Fi session runs: lines it prints, the code written to its stdin, and closing it.</summary>
public interface ILinkWireProcess : IDisposable
{
    /// <summary>Raised on a background thread for each line the Player prints.</summary>
    event Action<string>? Line;

    /// <summary>Raised on a background thread when the Player has ended.</summary>
    event Action? Exited;

    bool HasExited { get; }

    int ExitCode { get; }

    void SendCode(string code);

    bool RequestClose();

    void Kill();
}

/// <summary>Task V122-6: one PC's side of a Link Room session over home Wi-Fi. Checks the game, backs up its save into
/// its save history, starts the Player (which runs the handshake and the game, plans/V122-6.md), hands it the pairing code
/// on stdin (never on the command line), and turns the Player's status lines into <see cref="LinkWireStatus"/>.</summary>
public sealed class LinkWireSession : IDisposable
{
    private readonly LinkGame _game;
    private readonly Func<IReadOnlyList<string>, ILinkWireProcess> _start;
    private readonly Func<string, bool> _isRunning;
    private readonly object _gate = new();
    private ILinkWireProcess? _process;

    public LinkWireSession(LinkGame game, Func<IReadOnlyList<string>, ILinkWireProcess> start, Func<string, bool>? isRunning = null)
    {
        _game = game ?? throw new ArgumentNullException(nameof(game));
        _start = start ?? throw new ArgumentNullException(nameof(start));
        _isRunning = isRunning ?? PlayerInstance.IsRunning;
    }

    /// <summary>Raised on a background thread each time the status changes.</summary>
    public event Action<LinkWireStatus>? Changed;

    public LinkWireStatus Status { get; private set; } = new(LinkWireState.Starting, "Starting the game window.");

    /// <summary>The save snapshot taken before the session, or null when the game had no save yet.</summary>
    public SaveVersion? Backup { get; private set; }

    public bool Active => Status.State is LinkWireState.Starting or LinkWireState.Waiting or LinkWireState.Connected or LinkWireState.Lost;

    /// <summary>The Player's arguments; the generation names the game family both PCs compare in the handshake.</summary>
    public static IReadOnlyList<string> HostArguments(LinkGame game, IPAddress bind) =>
        ["--wire-host", game.RomPath, "--bind", bind.ToString(), "--gen", Number(game.Generation)];

    public static IReadOnlyList<string> JoinArguments(LinkGame game, IPAddress host, int port) =>
        ["--wire-join", game.RomPath, "--host", host.ToString(), "--port", Number(port), "--gen", Number(game.Generation)];

    private static string Number(int n) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Hosts: listens on <paramref name="bind"/> with <paramref name="code"/>. Returns the refusal line, or null when started.</summary>
    public string? Host(IPAddress bind, string code) => Begin(HostArguments(_game, bind), code);

    /// <summary>Joins the host at <paramref name="host"/>:<paramref name="port"/> with the typed code. Returns the refusal line, or null when started.</summary>
    public string? Join(IPAddress host, int port, string code)
    {
        if (!LanAddress.IsPrivate(host))
        {
            return "Only a home-network address works here (10.x, 172.16-31.x or 192.168.x).";
        }

        return PairingCode.Normalize(code) is { } canonical
            ? Begin(JoinArguments(_game, host, port), canonical)
            : "A pairing code is 8 letters and digits.";
    }

    /// <summary>Ends the session: asks the game window to close (it saves), and kills it if it will not.</summary>
    public void End(TimeSpan grace)
    {
        var process = _process;
        if (process is null || process.HasExited)
        {
            return;
        }

        if (!process.RequestClose())
        {
            process.Kill();
        }
        else if (!SpinWait.SpinUntil(() => process.HasExited, grace))
        {
            process.Kill();
        }
    }

    /// <summary>Stops a host that is still waiting: nothing ran yet, so the window is simply closed.</summary>
    public void Cancel()
    {
        Set(new LinkWireStatus(LinkWireState.Ended, "Stopped hosting.")); // first, so the kill's exit cannot word it as a crash
        _process?.Kill();
    }

    public void Dispose() => _process?.Dispose();

    private string? Begin(IReadOnlyList<string> args, string code)
    {
        if (_process is not null)
        {
            throw new InvalidOperationException("a Wi-Fi session runs once");
        }

        if (LinkWireGame.Refusal(_game.System) is { } notYet)
        {
            return notYet;
        }

        if (_isRunning(_game.RomPath))
        {
            return $"{Path.GetFileNameWithoutExtension(_game.RomPath)} is already open in a game window. Close it first.";
        }

        try
        {
            Backup = new SaveHistory(LibrarySavePaths.HistoryFolder(_game.RomPath)).SnapshotSaveEnd(_game.SavePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"The save could not be backed up ({ex.Message}), so the link did not start.";
        }

        try
        {
            var process = _start(args);
            process.Line += OnLine;
            process.Exited += OnExited;
            _process = process;
            process.SendCode(code);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return "The game window could not start: " + ex.Message;
        }

        return null;
    }

    private void OnLine(string line)
    {
        if (LinkWireLines.Parse(line) is { } status)
        {
            Set(status);
        }
    }

    private void OnExited()
    {
        lock (_gate)
        {
            if (Status.State is LinkWireState.Refused or LinkWireState.Ended)
            {
                return;
            }
        }

        var code = _process?.ExitCode ?? 0;
        Set(new LinkWireStatus(LinkWireState.Ended, code == 0
            ? "The session ended and the game saved."
            : $"The game window stopped (exit {code}). The save from before the session is in its save history."));
    }

    private void Set(LinkWireStatus status)
    {
        lock (_gate)
        {
            if (Status.State is LinkWireState.Refused or LinkWireState.Ended)
            {
                return;
            }

            Status = status;
        }

        Changed?.Invoke(status);
    }

    /// <summary>Starts the real Player with its stdin and stdout joined to the session.</summary>
    public static ILinkWireProcess StartPlayer(string playerPath, IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo(playerPath)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        };
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        var process = new Process { StartInfo = psi, EnableRaisingEvents = true };
        var wrapped = new PlayerProcess(process);
        if (!process.Start())
        {
            throw new InvalidOperationException("the game window did not start");
        }

        process.BeginOutputReadLine();
        return wrapped;
    }

    private sealed class PlayerProcess : ILinkWireProcess
    {
        private readonly Process _process;
        private int _endSignals; // the process exit and the end of its output: Exited waits for both, so a last line is never lost

        public PlayerProcess(Process process)
        {
            _process = process;
            _process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is { } line)
                {
                    Line?.Invoke(line);
                }
                else
                {
                    Ended();
                }
            };
            _process.Exited += (_, _) => Ended();
        }

        private void Ended()
        {
            if (Interlocked.Increment(ref _endSignals) == 2)
            {
                Exited?.Invoke();
            }
        }

        public event Action<string>? Line;

        public event Action? Exited;

        public bool HasExited => _process.HasExited;

        public int ExitCode => _process.ExitCode;

        public void SendCode(string code)
        {
            _process.StandardInput.WriteLine(code);
            _process.StandardInput.Close();
        }

        public bool RequestClose()
        {
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
            while (!_process.HasExited)
            {
                _process.Refresh();
                if (_process.MainWindowHandle != 0 && _process.CloseMainWindow())
                {
                    return true;
                }

                if (DateTime.UtcNow >= deadline)
                {
                    return false;
                }

                Thread.Sleep(100);
            }

            return true;
        }

        public void Kill()
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
            }
        }

        public void Dispose() => _process.Dispose();
    }
}
