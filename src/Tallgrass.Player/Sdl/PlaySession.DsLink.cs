using Tallgrass.Core;
using Tallgrass.Player.Libretro;

namespace Tallgrass.Player.Sdl;

/// <summary>Task V200-27 (B8, plans/V200-27.md section 6): one window of a DS link pair on melonDS DS (--ds-link a|b
/// --ds-link-pipe name). Side A opens the pipe, side B joins it; once joined the core's netpacket session starts and
/// <see cref="DsLinkRelay"/> carries its packets. The window keeps playing while it waits, fast-forward is off while linked, and a
/// linked run neither loads nor writes the resume state (a resumed link cannot meet its partner where it left off).</summary>
internal sealed unsafe partial class PlaySession
{
    private Task<DsLinkRelay>? dsLinkConnecting;
    private DsLinkRelay? dsLinkRelay;
    private bool dsLinkOver;

    /// <summary>False for a window of a DS link pair: it never loads nor writes auto.state.</summary>
    internal static bool KeepsResumeState(PlayOptions options) => options.DsLink is null;

    private bool DsLinkLive => dsLinkRelay is not null && !dsLinkOver;

    private void DsLinkBegin(LibretroCore core)
    {
        if (options.DsLink is null)
        {
            return;
        }

        var clientId = DsLinkRelay.ClientIdFor(options.DsLink);
        if (clientId is null || string.IsNullOrEmpty(options.DsLinkPipe) || !core.HasNetpacket)
        {
            dsLinkOver = true;
            report.Add($"ds link: not started (side '{options.DsLink}', pipe {(string.IsNullOrEmpty(options.DsLinkPipe) ? "missing" : "set")}, core netpacket {core.HasNetpacket})");
            return;
        }

        dsLinkConnecting = clientId == 0
            ? DsLinkRelay.HostAsync(options.DsLinkPipe, DsLinkRelay.HostTimeout)
            : DsLinkRelay.JoinAsync(options.DsLinkPipe, DsLinkRelay.JoinTimeout);
        report.Add($"ds link: side {options.DsLink} (client {clientId}) on pipe {options.DsLinkPipe}");
    }

    /// <summary>Once a frame, before the core runs: finish joining, hand over packets that arrived, end the link if the partner left.</summary>
    private void DsLinkStep(LibretroCore core)
    {
        if (dsLinkOver || dsLinkConnecting is null)
        {
            return;
        }

        if (dsLinkRelay is null)
        {
            if (!dsLinkConnecting.IsCompleted)
            {
                return;
            }

            if (!dsLinkConnecting.IsCompletedSuccessfully)
            {
                dsLinkOver = true;
                report.Add("ds link: the other window did not connect: " + (dsLinkConnecting.Exception?.GetBaseException().Message ?? "cancelled"));
                Toast("The other DS window did not connect, so this game plays on its own.", 5000);
                return;
            }

            var relay = dsLinkRelay = dsLinkConnecting.Result;
            core.NetSend = (_, bytes, to) => relay.Send(to, bytes);
            core.NetPoll = () =>
            {
                while (relay.TryReceive(out var from, out var data))
                {
                    core.NetDeliver(data, from);
                }
            };
            core.NetStartSession(relay.ClientId);
            if (relay.ClientId == 0)
            {
                core.NetClientConnected(relay.PartnerId);
            }

            report.Add($"ds link: connected at {clock.Elapsed.TotalSeconds:F1} s");
            Toast("Linked with the other DS window.", 3000);
            return;
        }

        core.NetPoll?.Invoke();
        if (dsLinkRelay.PartnerGone)
        {
            DsLinkEnd(core, "the other window closed");
            Toast("The other DS window closed, so the link has ended.", 5000);
        }
    }

    private void DsLinkEnd(LibretroCore core, string why)
    {
        if (dsLinkRelay is null || dsLinkOver)
        {
            return;
        }

        dsLinkOver = true;
        core.NetStopSession();
        core.NetSend = null;
        core.NetPoll = null;
        report.Add($"ds link: ended ({why}); packets sent {dsLinkRelay.PacketsSent}, received {dsLinkRelay.PacketsReceived}");
    }

    private void DsLinkDispose()
    {
        dsLinkRelay?.Dispose();
        if (dsLinkRelay is null && dsLinkConnecting is { IsCompletedSuccessfully: true } late)
        {
            late.Result.Dispose();
        }
    }
}
