using Avalonia.Controls;
using Tallgrass.Core;

namespace Tallgrass.App;

/// <summary>Task V133-4: Play and record, Replay recording and Delete recording in the Game page's Options menu. One recording per game,
/// next to the game file (<see cref="InputReplayFile"/>); the Player records or replays it. Comfort players only (hidden in Classic).</summary>
public partial class MainWindow
{
    internal const string NoRecordingReason = "No recording yet: use Play and record first.";

    internal void AddInputReplayOptions(MenuFlyout menu, LibraryEntry entry, TextBlock status)
    {
        if (!FeatureCatalogue.GamePageHas("input-recording", entry) || !Offered("input-recording"))
        {
            return;
        }

        var hasRecording = File.Exists(InputReplayFile.PathFor(Path.Combine(_libraryRoot, entry.LibraryFileName)));

        void Add(string label, bool enabled, Func<string?> run)
        {
            var item = new MenuItem { Header = label, Name = "GameOption" + label.Replace(" ", "", StringComparison.Ordinal), IsEnabled = enabled };
            if (!enabled)
            {
                ToolTip.SetTip(item, NoRecordingReason);
            }

            item.Click += (_, _) =>
            {
                if (run() is { } text)
                {
                    status.Text = text;
                    status.IsVisible = true;
                }
            };
            menu.Items.Add(item);
            GameHub._gameOptionLabels.Add(label);
        }

        Add("Play and record", true, () => PlayAndRecord(entry));
        Add("Replay recording", hasRecording, () => ReplayRecording(entry));
        Add("Delete recording", hasRecording, () => DeleteRecording(entry));
    }

    /// <summary>Starts the game recording every button press; the Player writes the file when the game closes. Null when the launch
    /// reported its own result (the page is rebuilt, so the line goes to the toast).</summary>
    internal string? PlayAndRecord(LibraryEntry entry)
    {
        LaunchGame(entry, null, InputReplayFile.RecordArgs(Path.Combine(_libraryRoot, entry.LibraryFileName)));
        if (_launcher.IsRunning(entry))
        {
            ShowStatus($"Recording {entry.Title}: close the game to keep it. It replaces the last recording.");
        }

        return null;
    }

    /// <summary>Starts the game playing the recording back; refuses here with a plain line when the recording cannot match (the Player
    /// still checks the game copy and emulator version and says so in the game).</summary>
    internal string? ReplayRecording(LibraryEntry entry)
    {
        var romPath = Path.Combine(_libraryRoot, entry.LibraryFileName);
        var (refusal, length) = InputReplayFile.CheckBeforeReplay(romPath);
        if (refusal is not null)
        {
            return refusal;
        }

        LaunchGame(entry, null, InputReplayFile.ReplayArgs(romPath));
        if (_launcher.IsRunning(entry))
        {
            ShowStatus($"Replaying {entry.Title} ({Math.Max(1, (int)Math.Round(length.TotalSeconds))} s): your buttons take over at the end.");
        }

        return null;
    }

    internal string? DeleteRecording(LibraryEntry entry)
    {
        var path = InputReplayFile.PathFor(Path.Combine(_libraryRoot, entry.LibraryFileName));
        if (_launcher.IsRunning(entry))
        {
            return "Close the game first: it may be using the recording.";
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Could not delete the recording: {ex.Message}";
        }

        ShowGameDetails(entry); // Replay and Delete grey out
        ShowStatus($"{entry.Title}: recording deleted.");
        return null;
    }
}
