using System.Net;
using System.Net.Sockets;

namespace Tallgrass.Core;

/// <summary>Task V18-2: the Game Boy Printer switch in the pause menu (off until the player turns it on; applies the next time the game starts).</summary>
public sealed class GbPrinterSetting(bool on = false)
{
    public bool On { get; private set; } = on;

    public void Toggle() => On = !On;

    public string Label => On ? "On" : "Off";
}

/// <summary>
/// Task V18-2: a printer on a loopback TCP port. gambatte's "Network Client" link mode connects to it; the game is the clock master and sends
/// two bytes per exchange [data, fast-CGB flag], this answers [printer byte, 0x80] (route found in the V18-2 spike). Finished pictures are
/// written as PNGs in <see cref="PrintsFolder"/> (print-yyyyMMdd-HHmmss.png, never overwriting an older one).
/// </summary>
public sealed class GbPrinterServer : IDisposable
{
    /// <summary>The only ports gambatte's gambatte_gb_link_network_port option accepts for our use.</summary>
    public const int FirstPort = 56410;
    public const int LastPort = 56420;
    public const int MaxUnsavedPictures = 32;
    private const int DefaultIoTimeoutMs = 5000;

    private static readonly byte[][] HttpVerbPrefixes =
    [
        "GET "u8.ToArray(),
        "POST"u8.ToArray(),
        "HEAD"u8.ToArray(),
        "PUT "u8.ToArray(),
        "OPTI"u8.ToArray(),
        "DELE"u8.ToArray(),
        "PATC"u8.ToArray(),
        "CONN"u8.ToArray(),
    ];

    private readonly object gate = new();
    private readonly object clientGate = new();
    private readonly GbPrinter printer = new();
    private readonly GbPrintJoiner joiner = new();
    private readonly TcpListener listener;
    private readonly Thread thread;
    private readonly int ioTimeoutMs;
    private TcpClient? activeClient;
    private volatile bool stopping;

    public GbPrinterServer(string printsFolder)
        : this(printsFolder, DefaultIoTimeoutMs)
    {
    }

    internal GbPrinterServer(string printsFolder, int ioTimeoutMs)
    {
        this.ioTimeoutMs = ioTimeoutMs;
        PrintsFolder = printsFolder;
        TcpListener? started = null;
        for (var port = FirstPort; port <= LastPort && started is null; port++)
        {
            var candidate = new TcpListener(IPAddress.Loopback, port);
            try
            {
                candidate.Start();
                started = candidate;
                Port = port;
            }
            catch (SocketException)
            {
                candidate.Stop();
            }
        }

        listener = started ?? throw new IOException($"No free printer port between {FirstPort} and {LastPort}.");
        printer.PagePrinted += OnPage;
        thread = new Thread(Serve) { IsBackground = true, Name = "GbPrinterServer" };
        thread.Start();
    }

    /// <summary>Starts a printer on the first free port; throws IOException when none is free.</summary>
    public static GbPrinterServer Start(string printsFolder) => new(printsFolder);

    /// <summary>Task V116-7: the one-line message the player sees when no printer port can be bound.</summary>
    public const string UnavailableMessage = "Printer unavailable: another program is using its ports";

    /// <summary>
    /// Task V116-7: starts a printer, or returns null with <see cref="UnavailableMessage"/> in <paramref name="notice"/> when the whole
    /// port range refuses to bind (gambatte accepts only these ports, so there is nowhere else to go). Never throws for a busy range.
    /// </summary>
    public static GbPrinterServer? TryStart(string printsFolder, out string? notice)
    {
        try
        {
            notice = null;
            return new GbPrinterServer(printsFolder);
        }
        catch (Exception ex) when (ex is IOException or SocketException)
        {
            notice = UnavailableMessage;
            return null;
        }
    }

    /// <summary>Task V116-7: true when at least one printer port can be bound right now (a plain probe; nothing stays listening).</summary>
    public static bool PortsAvailable()
    {
        for (var port = FirstPort; port <= LastPort; port++)
        {
            var probe = new TcpListener(IPAddress.Loopback, port);
            try
            {
                probe.Start();
                return true;
            }
            catch (SocketException)
            {
            }
            finally
            {
                probe.Stop();
            }
        }

        return false;
    }

    public string PrintsFolder { get; }

    public int Port { get; private set; }

    /// <summary>How many pictures have been saved so far.</summary>
    public int Pictures { get; private set; }

    /// <summary>The newest picture's path, or null when none has been saved yet.</summary>
    public string? LastPicture { get; private set; }

    /// <summary>The gambatte core options that point it at this printer (link mode, port, server address 127.0.0.1).</summary>
    public IReadOnlyDictionary<string, string> CoreOptions()
    {
        var options = new Dictionary<string, string>
        {
            ["gambatte_gb_link_mode"] = "Network Client",
            ["gambatte_gb_link_network_port"] = Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        const string address = "127000000001";
        for (var i = 0; i < address.Length; i++)
        {
            options[$"gambatte_gb_link_network_server_ip_{i + 1}"] = address[i].ToString();
        }

        return options;
    }

    private void OnPage(GbPrintPage page)
    {
        lock (gate)
        {
            Save(joiner.Add(page));
        }
    }

    private void Save(GbPrintPicture? picture)
    {
        if (picture is not null)
        {
            if (unsaved.Count >= MaxUnsavedPictures)
            {
                unsaved.RemoveAt(0);
            }

            unsaved.Add(picture);
        }

        // Review M3 (V17-7): a read-only or blocked Prints folder (Controlled Folder Access, antivirus) must never end the Player from this
        // background thread or from Dispose; the picture stays in memory and is tried again on the next page or at close.
        while (unsaved.Count > 0)
        {
            try
            {
                Directory.CreateDirectory(PrintsFolder);
                var stem = $"print-{DateTime.Now:yyyyMMdd-HHmmss}";
                var path = Path.Combine(PrintsFolder, stem + ".png");
                for (var n = 2; File.Exists(path); n++)
                {
                    path = Path.Combine(PrintsFolder, $"{stem}-{n}.png");
                }

                AtomicFile.WriteAllBytes(path, unsaved[0].ToPng());
                LastPicture = path;
                Pictures++;
                unsaved.RemoveAt(0);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SaveFailures++;
                LastSaveError = ex.Message;
                return;
            }
        }
    }

    private readonly List<GbPrintPicture> unsaved = [];

    /// <summary>How many times writing a picture failed (the picture is kept and retried).</summary>
    public int SaveFailures { get; private set; }

    /// <summary>The newest write error text, or null.</summary>
    public string? LastSaveError { get; private set; }

    /// <summary>Pictures finished but not yet written because the Prints folder could not be written.</summary>
    public int UnsavedPictures
    {
        get
        {
            lock (gate)
            {
                return unsaved.Count;
            }
        }
    }

    private static bool IsHttpPrefix(ReadOnlySpan<byte> firstFour)
    {
        foreach (var prefix in HttpVerbPrefixes)
        {
            if (firstFour.SequenceEqual(prefix))
            {
                return true;
            }
        }

        return false;
    }

    private void Serve()
    {
        while (!stopping)
        {
            try
            {
                var client = listener.AcceptTcpClient();
                lock (clientGate)
                {
                    if (stopping)
                    {
                        client.Dispose();
                        return;
                    }

                    activeClient = client;
                }

                try
                {
                    using (client)
                    {
                        client.NoDelay = true;
                        client.ReceiveTimeout = ioTimeoutMs;
                        client.SendTimeout = ioTimeoutMs;
                        var stream = client.GetStream();
                        var buffer = new byte[2];
                        var header = new byte[4];
                        var headerBytes = 0;
                        var rejectedHttp = false;
                        while (!stopping)
                        {
                            var got = 0;
                            while (got < 2)
                            {
                                var n = stream.Read(buffer, got, 2 - got);
                                if (n <= 0)
                                {
                                    got = -1;
                                    break;
                                }

                                got += n;
                            }

                            if (got < 0)
                            {
                                break;
                            }

                            if (headerBytes < 4)
                            {
                                header[headerBytes++] = buffer[0];
                                header[headerBytes++] = buffer[1];
                                if (headerBytes == 4 && IsHttpPrefix(header))
                                {
                                    rejectedHttp = true;
                                    break;
                                }
                            }

                            byte reply;
                            lock (gate)
                            {
                                reply = printer.Exchange(buffer[0]);
                            }

                            stream.Write([reply, 0x80], 0, 2);
                        }

                        if (!rejectedHttp)
                        {
                            lock (gate)
                            {
                                Save(joiner.Flush());
                            }
                        }
                    }
                }
                finally
                {
                    lock (clientGate)
                    {
                        if (ReferenceEquals(activeClient, client))
                        {
                            activeClient = null;
                        }
                    }
                }
            }
            catch (Exception) when (stopping)
            {
                return;
            }
            catch (IOException)
            {
                // the game dropped the connection mid-exchange or timed out; wait for the next one
            }
            catch (SocketException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    public void Dispose()
    {
        stopping = true;
        listener.Stop();
        lock (clientGate)
        {
            activeClient?.Dispose();
            activeClient = null;
        }

        thread.Join(1000);
        lock (gate)
        {
            Save(joiner.Flush());
        }
    }
}
