namespace Tallgrass.Core;

/// <summary>What the player remembers between games (task V13-6): today only the 3DS 3D mode.</summary>
public sealed record PlayerSettings
{
    /// <summary>A <see cref="StereoMode"/> name (<see cref="StereoSetting.Name"/>).</summary>
    public string Stereo3D { get; init; } = StereoSetting.Name(StereoMode.Off);

    /// <summary>Task V14-2: the live party panel beside the game; off until the player turns it on.</summary>
    public bool LivePanel { get; init; }

    /// <summary>Task V14-4b: the shiny hunt's Quick reset hotkey; off until the player turns it on.</summary>
    public bool QuickReset { get; init; }

    /// <summary>Task V18-1: the stream overlay (a local page for OBS); off until the player turns it on.</summary>
    public bool StreamOverlay { get; init; }

    /// <summary>Task V18-2: the Game Boy Printer (Game Boy and Game Boy Color games run on gambatte so prints are saved as pictures); off until the player turns it on.</summary>
    public bool GameBoyPrinter { get; init; }

    /// <summary>Task V19-4: the battle helper (type matchups and a damage estimate in the party panel's second column); off until the player turns it on.</summary>
    public bool BattleHelper { get; init; }

    /// <summary>Task V178-2: switch advice (the battle helper also names the party member that hits the foe hardest; Gen 1-3, not in doubles); off until the player turns it on.</summary>
    public bool SwitchAdvice { get; init; }

    /// <summary>Task V110-2: the route helper (what can be caught on this map, in the party panel's second column); off until the player turns it on.</summary>
    public bool RouteHelper { get; init; }

    /// <summary>Task V111-6: the training helper's party slot (0 = off, 1 = lead, 2-6 = that slot); shows IVs, EVs and nature in the party panel's second column; off until the player turns it on.</summary>
    public int TrainingHelper { get; init; }

    /// <summary>Task V110-3: automatic speedrun splits (an overlay on the game picture with badge and Hall of Fame times); off until the player turns it on.</summary>
    public bool Splits { get; init; }

    /// <summary>Task V17-4d4: rewind (hold a key to step the game back a few seconds; Game Boy, Color and Advance); off until the player turns it on.</summary>
    public bool Rewind { get; init; }

    /// <summary>Task V116-2: the Soul Link panel (this route's pair and the partner's state, under the Nuzlocke column); off until the player turns it on.</summary>
    public bool SoulLinkPanel { get; init; }

    /// <summary>Task V130-4: the volume for all games, 0-100 in steps of 10 (100 = the game's own level). Not a helper, so "reset to classic" leaves it.</summary>
    public int Volume { get; init; } = SoundSetting.DefaultPercent;

    /// <summary>Task V130-4: silence the game while its window is in the background; off until the player turns it on.</summary>
    public bool MuteInBackground { get; init; }

    /// <summary>Task V131-1: pause the game while its window is behind another (alt-tab, screen lock); off until the player turns it on.</summary>
    public bool PauseInBackground { get; init; }

    /// <summary>Task V131-2: minutes of play before the Player suggests a break (0 = off, else 30, 45, 60 or 90).</summary>
    public int BreakReminderMinutes { get; init; }

    /// <summary>Task V200-23a: moved hotkeys, action name to key code ({"FastForward": "Y"}); only the moved ones.
    /// Kept as a raw element so a hand-edited section of any shape never quarantines the whole file.</summary>
    public System.Text.Json.JsonElement? Hotkeys { get; init; }

    /// <summary>Task V200-23a (D4): rumble where a game asks for it (the Player sends it from 23b).</summary>
    public bool GameRumble { get; init; } = true;
}

/// <summary>
/// Persists <see cref="PlayerSettings"/> to player-settings.json in the library root (task V13-6), the same
/// one-JSON-file pattern as controllers.json: schema-versioned, and a damaged file is quarantined and read as defaults.
/// </summary>
public sealed class PlayerSettingsStore(string libraryRoot)
{
    public const string FileName = "player-settings.json";

    public string Path { get; } = System.IO.Path.Combine(libraryRoot, FileName);

    public PlayerSettings Read() =>
        File.Exists(Path) ? ManifestRecovery.ReadOrQuarantine(Path, new PlayerSettings()) ?? new PlayerSettings() : new PlayerSettings();

    /// <summary>Task V17-7c3 (M4): switches every helper off (live panel, quick reset, stream overlay, printer, battle, route, splits) and
    /// keeps the rest (the 3D mode). "Reset to classic" and choosing Classic call this, so no helper stays running behind a Classic menu.</summary>
    public void ClearHelpers()
    {
        if (!File.Exists(Path))
        {
            return;
        }

        Update(current => current with
        {
            LivePanel = false,
            QuickReset = false,
            StreamOverlay = false,
            GameBoyPrinter = false,
            BattleHelper = false,
            SwitchAdvice = false,
            RouteHelper = false,
            TrainingHelper = 0,
            Splits = false,
            Rewind = false,
            PauseInBackground = false,
            BreakReminderMinutes = 0,
            SoulLinkPanel = false,
        });
    }

    /// <summary>Task V200-3: read, change and write player-settings.json under <see cref="StateLock"/>, so the App and the Player (two processes)
    /// never lose each other's change.</summary>
    private void Update(Func<PlayerSettings, PlayerSettings> change)
    {
        Directory.CreateDirectory(libraryRoot);
        StateLock.Run(Path, () => VersionedJson.Write(Path, change(Read())));
    }

    public StereoMode ReadStereo() => StereoSetting.Parse(Read().Stereo3D);

    public void SaveStereo(StereoMode mode)
    {
        Update(s => s with { Stereo3D = StereoSetting.Name(mode) });
    }

    public bool ReadLivePanel() => Read().LivePanel;

    public bool ReadQuickReset() => Read().QuickReset;

    public void SaveQuickReset(bool on)
    {
        Update(s => s with { QuickReset = on });
    }

    public bool ReadGameBoyPrinter() => Read().GameBoyPrinter;

    public void SaveGameBoyPrinter(bool on)
    {
        Update(s => s with { GameBoyPrinter = on });
    }

    public bool ReadBattleHelper() => Read().BattleHelper;

    public void SaveBattleHelper(bool on)
    {
        Update(s => s with { BattleHelper = on });
    }

    public bool ReadSwitchAdvice() => Read().SwitchAdvice;

    public void SaveSwitchAdvice(bool on)
    {
        Update(s => s with { SwitchAdvice = on });
    }

    public bool ReadRouteHelper() => Read().RouteHelper;

    public void SaveRouteHelper(bool on)
    {
        Update(s => s with { RouteHelper = on });
    }

    public int ReadTrainingHelper() => Math.Clamp(Read().TrainingHelper, 0, TrainingHelperSetting.MaxSlot);

    public void SaveTrainingHelper(int slot)
    {
        Update(s => s with { TrainingHelper = Math.Clamp(slot, 0, TrainingHelperSetting.MaxSlot) });
    }

    public bool ReadSplits() => Read().Splits;

    public void SaveSplits(bool on)
    {
        Update(s => s with { Splits = on });
    }

    public bool ReadRewind() => Read().Rewind;

    public void SaveRewind(bool on)
    {
        Update(s => s with { Rewind = on });
    }

    public bool ReadPauseInBackground() => Read().PauseInBackground;

    public int ReadBreakReminderMinutes() => BreakReminderSetting.Snap(Read().BreakReminderMinutes);

    public void SaveBreakReminderMinutes(int minutes)
    {
        Update(s => s with { BreakReminderMinutes = BreakReminderSetting.Snap(minutes) });
    }

    public void SavePauseInBackground(bool on)
    {
        Update(s => s with { PauseInBackground = on });
    }

    public int ReadVolume() => SoundSetting.Snap(Read().Volume);

    public bool ReadMuteInBackground() => Read().MuteInBackground;

    public void SaveSound(int volume, bool muteInBackground)
    {
        Update(s => s with { Volume = SoundSetting.Snap(volume), MuteInBackground = muteInBackground });
    }

    public bool ReadSoulLinkPanel() => Read().SoulLinkPanel;

    public void SaveSoulLinkPanel(bool on)
    {
        Update(s => s with { SoulLinkPanel = on });
    }

    public bool ReadStreamOverlay() => Read().StreamOverlay;

    public void SaveStreamOverlay(bool on)
    {
        Update(s => s with { StreamOverlay = on });
    }

    public void SaveLivePanel(bool on)
    {
        Update(s => s with { LivePanel = on });
    }

    /// <summary>Task V200-23a: the saved hotkeys over the defaults. Reads only string values of known actions; a reserved
    /// key, a game key or a clash leaves that action on its default (<see cref="HotkeyMap.Restore"/>).</summary>
    public HotkeyMap ReadHotkeys(IReadOnlySet<int> gameKeys)
    {
        var saved = new Dictionary<HotkeyAction, int>();
        if (Read().Hotkeys is { ValueKind: System.Text.Json.JsonValueKind.Object } section)
        {
            var names = Enum.GetNames<HotkeyAction>();
            foreach (var property in section.EnumerateObject())
            {
                if (names.Contains(property.Name, StringComparer.Ordinal)
                    && property.Value.ValueKind == System.Text.Json.JsonValueKind.String
                    && HotkeyKeys.FromCode(property.Value.GetString()!) is { } scancode)
                {
                    saved[Enum.Parse<HotkeyAction>(property.Name)] = scancode;
                }
            }
        }

        return HotkeyMap.Restore(saved, gameKeys);
    }

    /// <summary>Task V200-23a: saves the moved hotkeys (actions on their defaults are left out).</summary>
    public void SaveHotkeys(HotkeyMap map)
    {
        var moved = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var action in HotkeyMap.Actions)
        {
            if (!map.IsDefault(action) && map.KeysFor(action).FirstOrDefault(-1) is var sc and >= 0 && HotkeyKeys.CodeOf(sc) is { } code)
            {
                moved[action.ToString()] = code;
            }
        }

        System.Text.Json.JsonElement? section = moved.Count == 0 ? null : System.Text.Json.JsonSerializer.SerializeToElement(moved);
        Update(s => s with { Hotkeys = section });
    }

    public bool ReadGameRumble() => Read().GameRumble;

    public void SaveGameRumble(bool on)
    {
        Update(s => s with { GameRumble = on });
    }
}
