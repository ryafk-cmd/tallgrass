namespace Tallgrass.Core;

/// <summary>Task V17-1b: where a feature lives. Every feature has exactly one home (knowledge/ui-map.md lists them).</summary>
public enum FeatureHome
{
    /// <summary>The home screen: the Continue card and the library (V200-14 2.1: was Play).</summary>
    Home,

    /// <summary>The Pokémon area (V200-14 2.1: was Collection).</summary>
    Pokemon,

    /// <summary>V200-14 step 2.7: the Tools page is gone; its 17 features live on Home, a game's page or Settings (plans/V200-12.md section 1).</summary>
    Settings,

    /// <summary>The selected game's own page under the library.</summary>
    GamePage,

    /// <summary>The Player's pause menu, while a game runs.</summary>
    PauseMenu,
}

public enum FeatureKind
{
    /// <summary>Part of playing and keeping the games; always on.</summary>
    Core,

    /// <summary>An overlay or tool that tells the player things the game does not (party panel, Nuzlocke, shiny hunt). Off for Classic.</summary>
    Helper,

    /// <summary>Changes how the game feels without changing what it is (faster text, skip intros). Off for Classic.</summary>
    Comfort,
}

/// <summary>One feature of the app. <see cref="AppliesTo"/> says which games it works for (null = every game), so a game page and a pause
/// menu only offer what works for that game.</summary>
public sealed record Feature(string Id, string Title, FeatureHome Home, FeatureKind Kind, Func<LibraryEntry, bool>? AppliesTo = null, bool Experimental = false)
{
    public bool WorksFor(LibraryEntry entry) => AppliesTo is null || AppliesTo(entry);

    /// <summary>Helpers and comfort features are switches that start off for a Classic player; core features are simply on.</summary>
    public bool OnForClassic => Kind == FeatureKind.Core;

    /// <summary>Task V200-6: always on, merged, an Extra or retired (plans/V200-5.md).</summary>
    public FeatureVerdict Verdict => FeatureVerdicts.Of(Id);

    /// <summary>Task V200-6: for a merged entry, the entry (or the Extras list) it follows; else null.</summary>
    public string? MergedInto => FeatureVerdicts.MergeTarget(Id);
}

/// <summary>
/// Task V17-1b: the app's feature map. Rule for every later feature (the Builder declares it here before building, the reviewer checks
/// it): give it one home and a kind; a helper or comfort feature is a switch that is off for Classic players.
/// A test checks the ids are unique, every Helper and Comfort feature is off for Classic, no home holds more than it should, and every id
/// is written in knowledge/ui-map.md.
/// </summary>
public static class FeatureCatalogue
{
    private static bool NotThreeDs(LibraryEntry e) => e.System is not GameSystem.Nintendo3DS;

    /// <summary>Task V137-2: the games with a berry-garden save (Gen 2 to 4); the card says plainly which ones it can and cannot read.</summary>
    private static bool BerryGames(LibraryEntry e) => e.System is GameSystem.GameBoyColor or GameSystem.GameBoyAdvance or GameSystem.NintendoDS;

    /// <summary>Task V139-2: the systems with a weekday table (Gen 2 on Game Boy Color, Gen 4 on DS); the card hides itself for any other game or a hack.</summary>
    private static bool WeekdayGames(LibraryEntry e) => e.System is GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.NintendoDS;

    /// <summary>Task V139-4: the systems whose games have a checklist table (Gen 1 to 4); the card hides itself for a hack, a 3DS game or a game outside the table.</summary>
    private static bool LegendaryGames(LibraryEntry e) => LegendaryChecklist.AppliesTo(e);

    /// <summary>Task V140-3: the games with an authored boss table (Gen 1 to 3); the block hides itself for a hack, a 3DS game or any other game.</summary>
    private static bool BossGames(LibraryEntry e) => BossGoal.AppliesTo(e);

    /// <summary>Task V140-5: the eleven Gen 1-3 games with a TM, HM and key item table; the card hides itself for a hack, a 3DS game or any other game.</summary>
    private static bool MissingItemsGames(LibraryEntry e) => MissingItems.AppliesTo(e);

    /// <summary>LF3-7: the games the Vault lists (it also needs a save beside the game; the Game page checks that).</summary>
    public static bool VaultSupports(LibraryEntry e) => e.System is not (GameSystem.Nintendo3DS or GameSystem.Unknown);

    /// <summary>Gen 1 to 3 handheld games: the ones the live reader has a map for (a hack on an unknown map shows no rows in the Player).</summary>
    private static bool HandheldWithLiveMap(LibraryEntry e) =>
        e.System is GameSystem.GameBoy or GameSystem.GameBoyColor or GameSystem.GameBoyAdvance;

    public static readonly IReadOnlyList<Feature> All =
    [
        new("continue-card", "Continue card", FeatureHome.Home, FeatureKind.Core),
        new("library", "Game library", FeatureHome.Home, FeatureKind.Core),
        new("shelves", "Your own shelves", FeatureHome.Home, FeatureKind.Comfort),
        new("group-revisions", "Group versions of one game", FeatureHome.Home, FeatureKind.Comfort),
        new("removed-games", "Removed games", FeatureHome.Home, FeatureKind.Core),
        new("today-card", "Today card (what is due today across your games)", FeatureHome.Home, FeatureKind.Comfort),
        new("add-games", "Add games", FeatureHome.Home, FeatureKind.Core),
        new("add-folder", "Add folder (a whole folder and its sub-folders, with a reason for every skipped file)", FeatureHome.Home, FeatureKind.Core),

        new("journal", "Journal", FeatureHome.Pokemon, FeatureKind.Core),
        new("local-badges", "Local badges (on the Journal page)", FeatureHome.Pokemon, FeatureKind.Core),
        new("vault", "Vault", FeatureHome.Pokemon, FeatureKind.Core),
        new("living-dex", "Living Dex", FeatureHome.Pokemon, FeatureKind.Core),
        new("trainer-card", "Trainer card and Hall of Fame", FeatureHome.Pokemon, FeatureKind.Core),
        new("team-builder", "Team builder", FeatureHome.Pokemon, FeatureKind.Core),
        new("event-gallery", "Event gallery", FeatureHome.Pokemon, FeatureKind.Core, Experimental: true),
        new("event-received", "Events received (marks the gallery events your DS save already received, from the save's own Mystery Gift record)", FeatureHome.Pokemon, FeatureKind.Comfort), // V148-2: marks on the Event gallery, off in Classic
        new("transfer", "Transfer (Pal Park, Poke Transfer)", FeatureHome.Pokemon, FeatureKind.Core),
        new("screenshot-gallery", "Screenshots (your pictures by game)", FeatureHome.Pokemon, FeatureKind.Core),
        new("year-in-review", "Year in review (a shareable picture of your play)", FeatureHome.Pokemon, FeatureKind.Comfort),
        new("save-compare", "Save compare (what changed between two copies of a save)", FeatureHome.Pokemon, FeatureKind.Comfort),
        new("item-finder", "Item finder (which game, save and pocket holds an item)", FeatureHome.Pokemon, FeatureKind.Comfort),
        new("dex-planner", "Dex planner (which of your games can supply each missing Pokémon)", FeatureHome.Pokemon, FeatureKind.Comfort),
        new("team-report-card", "Team report card (shared weaknesses and types nobody hits hard)", FeatureHome.Pokemon, FeatureKind.Comfort), // V141-4: Team builder > Report card, off in Classic
        new("team-who-can-learn", "Who can learn a move (which of your Pokémon take a TM, HM or tutor move)", FeatureHome.Pokemon, FeatureKind.Comfort), // V143-2c: Team builder section, off in Classic
        new("team-showdown-import", "Showdown import (paste a team, check each set, find the ones you own)", FeatureHome.Pokemon, FeatureKind.Comfort), // V146-3: Team builder section, off in Classic
        new("species-finder", "Where do I find it (every place a Pokémon is wild in your games)", FeatureHome.Pokemon, FeatureKind.Comfort), // V141-3: Living Dex > Find chip, off in Classic
        new("vault-editor", "Vault editor (change the nickname, item, moves or ribbons of a Pokémon on a copy)", FeatureHome.Pokemon, FeatureKind.Comfort),
        new("vault-csv", "Vault list export (a CSV file for a spreadsheet)", FeatureHome.Pokemon, FeatureKind.Comfort), // V138-5: one button on the Vault page, off in Classic
        new("vault-filters", "Vault filters (Pokerus, Hidden Power type, ribbon count)", FeatureHome.Pokemon, FeatureKind.Comfort), // V142-2: a filter block on the Vault page, off in Classic
        new("want-list", "Have and want list (mark Pokémon you want, export a list for a trade partner)", FeatureHome.Pokemon, FeatureKind.Comfort), // V142-3: a section on the Living Dex page, off in Classic
        new("dex-sheet", "Printable Living Dex sheet (tick boxes by generation, have and want marked)", FeatureHome.Pokemon, FeatureKind.Comfort), // V143-3: a button in the Want list section, off in Classic
        new("daycare-card", "Daycare (who is in each Gen 2 to 4 save's daycare, levels gained, a waiting egg and the likely egg)", FeatureHome.Pokemon, FeatureKind.Comfort), // V145-4: a section on the Breeding page, off for Classic
        new("dex-forms", "Forms collection (Unown letters, Burmy cloaks, Deerling seasons, Alolan forms: which you hold and where to find the rest)", FeatureHome.Pokemon, FeatureKind.Comfort), // V146-5: a "Forms" choice on the Living Dex page, off in Classic
        new("breeding-pairs", "Breeding pair finder (for the breeding goal, the best pairs of your Pokémon in a Gen 3 to 7 game, with the items to hold)", FeatureHome.Pokemon, FeatureKind.Comfort), // V146-4: a card on the Breeding page, off in Classic
        new("breeding-tracker","Breeding project tracker (set a nature and IVs, see which of your Pokémon are closest)", FeatureHome.Pokemon, FeatureKind.Comfort), // V143-4: its own Collection page, off in Classic
        new("vault-duplicates", "Duplicate finder (Pokémon you hold more than once across saves and the Vault)", FeatureHome.Pokemon, FeatureKind.Comfort), // V144-2: a page opened from the Vault page, off in Classic
        new("pokemon-compare", "Compare two Pokémon (any two from saves or the Vault side by side, differences marked)", FeatureHome.Pokemon, FeatureKind.Comfort), // V145-3: opened from the Vault page and the duplicate finder, off in Classic
        new("box-tidy", "Box tidy (sort a Gen 3 to 5 save's boxes by Dex number, name or level, preview first, backup and Undo)", FeatureHome.Pokemon, FeatureKind.Comfort), // V148-4: a page opened from the Vault page, off in Classic
        new("ribbon-checklist", "Ribbon checklist (ribbons a Vault Pokémon holds and can still earn, with how to earn each)", FeatureHome.Pokemon, FeatureKind.Comfort), // V145-5: a card on the Vault page, off in Classic
        new("stat-card", "Stat and IV card (a Vault Pokémon's stats at its level, the range its IVs allow and a max, good or low word per stat)", FeatureHome.Pokemon, FeatureKind.Comfort), // V147-3: a card on the Vault page above the ribbons, off in Classic
        new("hyper-training", "Hyper Training and Bottle Caps (a Gen 7 Pokémon's hyper-trained IVs, the stat they give and the stats a Bottle Cap could still lift)", FeatureHome.Pokemon, FeatureKind.Comfort), // V149-2: rows and a line on the Stats card, off in Classic
        new("vault-stars", "Starred Pokémon (star the Vault Pokémon you want to keep and show only those; stars live in the Vault index, never in a save)", FeatureHome.Pokemon, FeatureKind.Comfort), // V149-3: a star on each Vault card and a Starred filter, off in Classic
        new("move-reminder", "Move reminder (moves a Vault Pokémon could still relearn, learn by level up, TM or HM, tutor or egg, and does not know)", FeatureHome.Pokemon, FeatureKind.Comfort), // V149-4: a card on the Vault page between Stats and Ribbons, off in Classic
        new("ability-card", "Ability card (a Vault Pokémon's ability, whether it is hidden, the species' other abilities and what an Ability Capsule would give)", FeatureHome.Pokemon, FeatureKind.Comfort), // V150-2: a card on the Vault page between Stats and Moves to learn, off in Classic
        new("origin-card", "Where it came from card (a Vault Pokémon's met place and level, ball, origin game and the Pal Park, Poké Transfer, Pokéwalker or event steps that brought it here)", FeatureHome.Pokemon, FeatureKind.Comfort), // V150-3: a card on the Vault page between Ability and Moves to learn, off in Classic
        new("team-picture", "Team picture (save the Team builder's team or a game's party as a picture on this PC: sprites, names, levels, types and moves; nothing uploaded)", FeatureHome.Pokemon, FeatureKind.Comfort), // V150-4
        new("stat-characteristic", "Characteristic line (the in-game Characteristic, such as \"Likes to thrash about\", under the header of a Vault Pokémon's stat card, Gen 4 and later)", FeatureHome.Pokemon, FeatureKind.Comfort), // V151-2: Vault > Stats card, off in Classic
        new("team-move-coverage", "Team move coverage (which types the team's chosen damaging moves hit super-effectively, and which none do)", FeatureHome.Pokemon, FeatureKind.Comfort), // V151-1: Team builder > Report card, off in Classic
        new("team-speed-order", "Team speed order (the team fastest to slowest by Speed, ties marked, and who outspeeds whom)", FeatureHome.Pokemon, FeatureKind.Comfort), // V152-2: Team builder > Report card, off in Classic
        new("damage-try-move", "Try a move in the damage calculator (pick any Gen 1-7 move by name; its power comes from the game's own move table and a typed power overrides it)", FeatureHome.Pokemon, FeatureKind.Comfort), // V165-1: Team builder > Damage calculator, off in Classic
        new("damage-abilities-items", "Count abilities and items in the damage calculator (Gen 4-7: the attacker's ability and held item (type items and plates, Choice Band and Specs, Life Orb, Muscle Band, Wise Glasses, Sniper, Tinted Lens, gems, the orbs, Soul Dew, Light Ball, Thick Club, Deep Sea Tooth, Metronome's first use, Mold Breaker and its kin), the defender's sure ability (Filter, Solid Rock, Multiscale, Prism Armor, Shadow Shield) and picked item (Eviolite, Assault Vest, Soul Dew, Deep Sea Scale, Metal Powder, a resist berry), and a critical hit; off by default)", FeatureHome.Pokemon, FeatureKind.Comfort), // V167-2: Team builder > Damage calculator, off in Classic
        new("damage-varying-power", "Count moves whose power varies in the damage calculator (Gen 4-7: Low Kick and Grass Knot by the foe's weight, Heavy Slam and Heat Crash by both weights, Gyro Ball by both Speeds (the Speed moves count stages, paralysis, Tailwind, items and Speed abilities, Slush Rush in hail in Gen 7), Stored Power and Power Trip by the attacker's stage, Return and Frustration by friendship, Eruption and Water Spout by current HP, Electro Ball by both Speeds, Punishment by the foe's Def boosts, Flail and Reversal by the user's HP; the card names what each reads and what it leaves out; off by default)", FeatureHome.Pokemon, FeatureKind.Comfort), // V173-2: Team builder > Damage calculator, off in Classic
        new("damage-battle-conditions", "Battle conditions in the damage calculator (Gen 4-7: weather (sun, rain, sandstorm or hail), the attacker burned, Reflect, Light Screen, both sides' stat stages and a foe with a status problem; with abilities counted, the abilities they change; Weather Ball, Solar Beam/Blade and Chip Away kin follow the weather and the foe; all clear by default)", FeatureHome.Pokemon, FeatureKind.Comfort), // V168-2: Team builder > Damage calculator, off in Classic
        new("evolve-ready","Ready to evolve (Pokémon in saves and the Vault at their evolution level, or waiting on an item, trade or friendship)", FeatureHome.Pokemon, FeatureKind.Comfort), // V144-3: a Collection sub-page, off in Classic
        new("friendship-tracker", "Friendship tracker (friendship of every Pokémon in saves and the Vault, at maximum, ready to evolve by friendship)", FeatureHome.Pokemon, FeatureKind.Comfort), // V145-2: a Collection sub-page, off in Classic
        new("ev-planner", "EV planner (EVs per stat out of 252 and 510 for a Gen 3-7 Pokémon in saves or the Vault, what is left, where to earn a stat)", FeatureHome.Pokemon, FeatureKind.Comfort), // V147-2: a Collection sub-page, off in Classic
        new("ball-tracker", "Ball collection (species owned in each kind of Poke Ball, Gen 3 and later, across saves and the Vault)", FeatureHome.Pokemon, FeatureKind.Comfort), // V144-4: a Collection sub-page, off in Classic

        new("add-hack", "Add a ROM hack", FeatureHome.Home, FeatureKind.Core),
        new("patch-apply-anyway", "Apply a patch anyway when its checksum does not match (asks first; the patch's own check still runs)", FeatureHome.Home, FeatureKind.Comfort), // V183-2: a confirm dialog while adding a patch, off in Classic
        new("studio-hacks", "Add Hack Studio hacks (shown only beside a Studio folder)", FeatureHome.Home, FeatureKind.Core),
        new("randomize", "Randomize a game", FeatureHome.GamePage, FeatureKind.Core, Experimental: true),
        new("link-room", "Link Room", FeatureHome.GamePage, FeatureKind.Core),
        new("link-last-pair", "Link Room remembers the last pair (cleared by Reset to classic)", FeatureHome.GamePage, FeatureKind.Core),
        new("couch-mode", "Couch mode (Link Room)", FeatureHome.GamePage, FeatureKind.Comfort, Experimental: true),
        new("ds-trade", "DS trade (Link Room, Gen 4 and 5)", FeatureHome.GamePage, FeatureKind.Comfort, Experimental: true),
        new("link-table", "Link Table (an animated strip of two cartridges and the trade crossing the cable)", FeatureHome.GamePage, FeatureKind.Comfort),
        new("link-wifi", "Link Room over home Wi-Fi (two PCs on one LAN, GBA)", FeatureHome.GamePage, FeatureKind.Comfort, Experimental: true),
        new("prints", "Printed pictures", FeatureHome.GamePage, FeatureKind.Core),
        new("soul-link", "Soul Link (two Nuzlocke runs)", FeatureHome.GamePage, FeatureKind.Comfort, Experimental: true),
        new("run-recipes", "Run recipes (share the rules of a challenge run as a file)", FeatureHome.GamePage, FeatureKind.Comfort),
        new("couch-tournament", "Couch tournament (a bracket and wins table for 3-8 people on one PC, played in the Link Room)", FeatureHome.GamePage, FeatureKind.Comfort),
        new("library-folder", "Library folder (where the library is; move it to another folder or drive)", FeatureHome.Settings, FeatureKind.Core),
        new("library-care", "Library care (save check, repair, backups, whole-library backup and restore)", FeatureHome.Settings, FeatureKind.Core),
        new("profiles", "Profiles (one library per person; the Home picker shows only once a second profile exists)", FeatureHome.Settings, FeatureKind.Core),
        new("pokewalker", "Pokewalker", FeatureHome.GamePage, FeatureKind.Core, PokewalkerService.AppliesTo, Experimental: true),

        new("appearance", "Appearance", FeatureHome.Settings, FeatureKind.Core),
        new("text-size", "Text size", FeatureHome.Settings, FeatureKind.Core),
        new("tv-mode", "Big Picture", FeatureHome.Settings, FeatureKind.Comfort),
        new("reduce-motion", "Reduce motion", FeatureHome.Settings, FeatureKind.Comfort),
        new("mica-backdrop", "Windows 11 backdrop", FeatureHome.Settings, FeatureKind.Comfort),
        new("colour-safe-marks", "Colour-blind-safe marks", FeatureHome.Settings, FeatureKind.Comfort),
        new("ui-sounds", "Menu sounds", FeatureHome.Settings, FeatureKind.Comfort),
        new("ui-rumble", "Controller pulse", FeatureHome.Settings, FeatureKind.Comfort),
        new("on-screen-keyboard", "On-screen keyboard", FeatureHome.Settings, FeatureKind.Comfort),
        new("screensaver", "Screensaver", FeatureHome.Settings, FeatureKind.Comfort),
        new("living-covers", "Covers from your screenshots", FeatureHome.Settings, FeatureKind.Comfort),
        new("theme-packs", "Theme packs", FeatureHome.Settings, FeatureKind.Comfort),
        new("quick-jump", "Quick jump (Ctrl+K search)", FeatureHome.Settings, FeatureKind.Comfort),
        new("play-style", "How you like to play", FeatureHome.Settings, FeatureKind.Core),
        new("helper-tools", "Helper tools in the pause menu", FeatureHome.Settings, FeatureKind.Core),
        new("display-filter", "Screen filter (Game Boy, Color, Advance)", FeatureHome.Settings, FeatureKind.Core),
        new("handheld-look", "Handheld look (Game Boy, Color, Advance)", FeatureHome.Settings, FeatureKind.Core), // V200-25a: shown since 25b
        new("display-smoothing", "Screen scaling (DS, 3DS)", FeatureHome.Settings, FeatureKind.Core),
        new("quality-3ds", "3DS quality", FeatureHome.Settings, FeatureKind.Core),
        new("display-palette", "Screen colours (Game Boy, Color)", FeatureHome.Settings, FeatureKind.Comfort),
        new("display-border", "Screen border", FeatureHome.Settings, FeatureKind.Comfort),
        new("reset-classic", "Reset to classic", FeatureHome.Settings, FeatureKind.Core),
        new("controller-setup", "Controller setup", FeatureHome.Settings, FeatureKind.Core),
        new("controller-setup-ds", "Controller setup (Nintendo DS)", FeatureHome.Settings, FeatureKind.Core),
        new("player-shortcuts", "Player shortcuts", FeatureHome.Settings, FeatureKind.Core), // V200-23a; shown since 23b
        new("save-sync", "Save sync", FeatureHome.Settings, FeatureKind.Core),
        new("auto-backup", "Automatic backup", FeatureHome.Settings, FeatureKind.Comfort),
        new("play-limit", "Play-time limit", FeatureHome.Settings, FeatureKind.Comfort),
        new("battle-recap", "Battle recap", FeatureHome.Settings, FeatureKind.Comfort), // V136-5: Journal line per finished battle, off in Classic
        new("session-summary", "Session summary", FeatureHome.Settings, FeatureKind.Comfort), // V138-2: a card when a game closes, off in Classic
        // Task V138-4: a read-only card on every game page after a few days away; the toggle is in Settings > Play, off in Classic.
        new("welcome-back", "Welcome-back recap", FeatureHome.GamePage, FeatureKind.Comfort),
        // Task V139-2: a read-only card for Gold, Silver, Crystal, HeartGold and SoulSilver; the toggle is in Settings > Play, off in Classic.
        new("weekday-events", "Weekday events", FeatureHome.GamePage, FeatureKind.Comfort, WeekdayGames),
        // Task V139-4: a read-only card for the sixteen games with a one-time-encounter table; the toggle is in Settings > Play, off in Classic.
        new("legendary-checklist", "Legendary checklist", FeatureHome.GamePage, FeatureKind.Comfort, LegendaryGames),
        // Task V140-3: a read-only block under the Next goal card for the eleven Gen 1-3 games with a boss table; the toggle is in Settings > Play, off in Classic.
        new("boss-preview", "Know your opponent", FeatureHome.GamePage, FeatureKind.Comfort, BossGames),
        // Task V140-5: a read-only card for the eleven Gen 1-3 games with an item table; the toggle is in Settings > Play, off in Classic.
        new("missing-items", "Missing TMs and key items", FeatureHome.GamePage, FeatureKind.Comfort, MissingItemsGames),
        new("pkhex-path", "PKHeX", FeatureHome.Settings, FeatureKind.Core),
        new("check-updates", "Check for updates", FeatureHome.Settings, FeatureKind.Core),
        new("intro-cards", "Tour and what's new", FeatureHome.Settings, FeatureKind.Core),
        new("copy-diagnostics", "Copy diagnostics", FeatureHome.Settings, FeatureKind.Core),

        new("milestones", "Milestones", FeatureHome.GamePage, FeatureKind.Core),
        new("copy-team", "Copy team", FeatureHome.GamePage, FeatureKind.Core, NotThreeDs),
        new("journey-card", "Journey card", FeatureHome.GamePage, FeatureKind.Core, NotThreeDs),
        new("link-with-another", "Link with another game", FeatureHome.GamePage, FeatureKind.Core, LinkRoom.CanLink),
        new("open-in-vault", "Open in Vault", FeatureHome.GamePage, FeatureKind.Core, VaultSupports),
        new("save-export-import", "Export and import a save", FeatureHome.GamePage, FeatureKind.Core, NotThreeDs),
        new("open-save-folder", "Open save folder", FeatureHome.GamePage, FeatureKind.Core),
        new("change-cover", "Change cover", FeatureHome.GamePage, FeatureKind.Core),
        new("game-storage", "Storage (the game's disk use)", FeatureHome.GamePage, FeatureKind.Core),
        new("remove-game", "Remove from library", FeatureHome.GamePage, FeatureKind.Core),
        new("pins", "Pin a game", FeatureHome.GamePage, FeatureKind.Comfort),
        new("ready-badge", "Ready to play badge", FeatureHome.GamePage, FeatureKind.Comfort),
        new("game-clock", "Game clock offset", FeatureHome.GamePage, FeatureKind.Core, e => GameSettingsStore.SupportFor(e) == ClockSupport.Shiftable),

        new("game-overrides", "This game's controls and screen", FeatureHome.GamePage, FeatureKind.Core),
        new("game-input-options", "One-handed play and hold to toggle", FeatureHome.GamePage, FeatureKind.Core),
        new("turbo-input", "Auto-fire and hold to run", FeatureHome.GamePage, FeatureKind.Comfort),
        new("macro-input", "Macro (repeat a button sequence)", FeatureHome.GamePage, FeatureKind.Comfort),
        new("input-recording", "Record and replay your button presses", FeatureHome.GamePage, FeatureKind.Comfort, NotThreeDs), // V133-4: replay checked on mGBA and melonDS only
        new("game-performance", "Game performance", FeatureHome.GamePage, FeatureKind.Comfort),
        // Task V136-3: the list is edited on the game page; its live values are the WATCH tab of the Player's HUD rail (needs the Party panel on).
        new("memory-watch", "Memory watch", FeatureHome.GamePage, FeatureKind.Comfort, HandheldWithLiveMap),
        // Task V136-7: a read-only card from the newest save (badges, next gym, field moves); the toggle is in Settings > Play, off in Classic.
        new("next-goal", "Next goal", FeatureHome.GamePage, FeatureKind.Comfort, NotThreeDs),
        // Task V137-2: a read-only card from the newest save; Game Boy Color, Game Boy Advance and DS pages (it says plainly when a game is not covered).
        new("berry-timers", "Berry timers", FeatureHome.GamePage, FeatureKind.Comfort, BerryGames),
        new("game-notes", "Notes and bookmarks", FeatureHome.GamePage, FeatureKind.Comfort),
        new("pokemon-reference", "Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V143-2b: a section inside the reference card, shown with its spoilers switch on; Comfort only like the card.
        new("reference-teachable", "TMs and tutors on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V151-3: a section inside the reference card; the catch rate shows for every generation, the odds table only where the formula is verified.
        new("reference-catch-odds", "Catch odds on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V152-1: a section inside the reference card (weak to, resists, immune to), from the type chart of the game's generation; Comfort only like the card.
        new("reference-matchups", "Weak to and resists on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V152-3: a section inside the reference card (lowest and highest stat at Lv 50 and 100); every generation's formula is checked against PKHeX.
        new("reference-level-stats", "Stats at Level 50 and 100 on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V153-1: a section inside the reference card (growth rate, experience to Lv 50 and 100, EVs given); Comfort only like the card.
        new("reference-training", "Training facts on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V153-2: a section inside the reference card (Ability 1, Ability 2, hidden ability); Comfort only like the card. Gen 1 and 2 show nothing.
        new("reference-abilities", "Abilities on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V153-3: a section inside the reference card (gender ratio, egg groups, egg cycles and steps); Comfort only like the card. Gen 1 shows nothing.
        new("reference-breeding", "Breeding facts on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V158-3: a section inside the reference card (items a wild one may hold, with 50% / 5% where the generation passed the V158-2 check); Comfort only like the card. Gen 1 has no held items.
        new("reference-wild-items", "Wild held items on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, e => PokemonReference.Supports(e) && e.Generation >= 2),
        // Task V154-2: a section inside the reference card (suggested natures and the 25-nature chart); Comfort only like the card. Gen 1 and 2 have no natures.
        new("reference-natures", "Natures on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, e => PokemonReference.Supports(e) && e.Generation >= 3),
        // Task V154-3: a "Find by" row on the reference card search (type, ability or egg group lists every species of the game with it); Comfort only like the card.
        new("reference-finder", "Find by type, ability, egg group, growth rate, gender or egg cycles on the Pokémon reference (each match shows its box icon from your own Gen 3 game)", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V155-1: a "Sort by" box beside the finder (base stat total or one stat, highest first); Comfort only like the finder.
        // V157-3: catch rate and base experience join the stats in the sort and the "At least / At most" stat choices, under the same switches.
        new("reference-finder-sort", "Sort the Pokémon finder by a base stat, catch rate or base experience", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V156-4: an "At least" row under the finder (pick a stat and a minimum, "Speed at least 100"); the list keeps the chosen sort; Comfort only like the finder.
        // V157-2: an "At most" box beside it (empty = no limit; both together keep a range), under the same switch.
        new("reference-finder-threshold", "Keep only finder hits whose base stat, catch rate or base experience is at least or at most a number", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V155-2: a fourth "Find by" choice, Move (every species that learns it, tagged level-up, TM, tutor or egg); Comfort only like the finder. V156-1: hidden while the card says Spoilers hidden.
        new("reference-finder-moves", "Find who learns a move on the Pokémon reference (shown with Spoilers on)", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V159-2: an "EVs given" choice in the "Find by" row (who gives 2 Sp. Atk, Gens 3-7); Comfort only like the finder.
        new("reference-finder-evyield", "Find who gives a number of EVs in a stat on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, e => PokemonReference.Supports(e) && e.Generation >= 3),
        // Task V159-3: a "Type matchup" choice in the "Find by" row (weak to, resists or immune to a type, every generation; abilities not counted); Comfort only like the finder.
        new("reference-finder-matchups", "Find who is weak to, resists or is immune to a type on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V160-1: a second Type box beside the Type finder keeps only species with both types ("Fire and Flying"); Comfort only like the finder.
        new("reference-finder-bothtypes", "Keep only finder hits that have two chosen types on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V161-1: a Copy list button beside the finder's summary line puts every name of the list (with the sorted number) on the clipboard; Comfort only like the finder.
        new("reference-finder-copy", "Copy a finder list as text, one Pokémon per line, from the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V162-3: a Save as CSV button beside Copy list writes the finder list (number, name, note, sorted value) to a file the player picks; Comfort only like the finder.
        new("reference-finder-csv", "Save a finder list as a spreadsheet (.csv) file from the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V161-2: chips under the finder with the last five searches (kind, choice, second type, sort), kept per game, one click runs one again; Comfort only like the finder.
        new("reference-finder-recent", "Recent finder searches as chips under the Pokémon reference finder; a star on a chip pins it (three at most)", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V156-5: a fifth "Find by" choice, Evolution (Level, Stone or item, Trade, Friendship, Other: every species that evolves that way, with into what); Comfort only like the finder; hidden while Spoilers are hidden.
        new("reference-finder-evolution", "Find who evolves by level, item, trade or friendship on the Pokémon reference (shown with Spoilers on)", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V159-1: a "Held item" choice in the "Find by" row (every species that may hold the picked item in the wild, Gens 2-7); Comfort only like the finder.
        new("reference-finder-items", "Find who may hold a wild item on the Pokémon reference", FeatureHome.GamePage, FeatureKind.Comfort, e => PokemonReference.Supports(e) && e.Generation >= 2),
        // Task V155-3: type, power and PP beside each level-up move on the reference card (V164-2: power for Gens 1-7); Comfort only like the card.
        new("reference-move-facts", "Move type, power and PP on the Pokémon reference (level-up, TM, HM and tutor moves)", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        // Task V164-2: accuracy added to that move line ("Acc 95", "Acc —" for a move that never misses); shown only with reference-move-facts on.
        new("reference-move-accuracy", "Move accuracy on the Pokémon reference, beside power and PP (needs move type, power and PP on)", FeatureHome.GamePage, FeatureKind.Comfort, PokemonReference.Supports),
        new("game-cheats", "Cheat codes", FeatureHome.GamePage, FeatureKind.Comfort, CheatParser.Supports),
        new("state-timeline", "Save state timeline (newest first, with names)", FeatureHome.GamePage, FeatureKind.Comfort),
        new("hack-health", "Hack health check (is this ROM hack set up to work?)", FeatureHome.GamePage, FeatureKind.Comfort, e => e.IsHack && HandheldWithLiveMap(e)),
        // V148-3: a read-only card from the newest save; Emerald and Platinum (the games with a Battle Frontier whose record offsets verify; HGSS UNVERIFIED), off in Classic.
        new("battle-records", "Battle records (Battle Frontier streaks and symbols from an Emerald or Platinum save)", FeatureHome.GamePage, FeatureKind.Comfort, BattleRecords.AppliesTo),

        new("comfort-instant-text", "Instant text", FeatureHome.GamePage, FeatureKind.Comfort, ComfortRuntime.Supports),
        new("comfort-run-anywhere", "Run indoors", FeatureHome.GamePage, FeatureKind.Comfort, ComfortRuntime.Supports),
        new("comfort-skip-intro", "Skip the intro", FeatureHome.GamePage, FeatureKind.Comfort, ComfortRuntime.Supports),
        new("comfort-fast-bars", "Fast HP and EXP bars", FeatureHome.GamePage, FeatureKind.Comfort, ComfortRuntime.Supports),
        new("comfort-battle-animations", "Battle animations off", FeatureHome.GamePage, FeatureKind.Comfort, ComfortRuntime.Supports),

        new("save-state", "Save and load state", FeatureHome.PauseMenu, FeatureKind.Core),
        new("fast-forward", "Fast-forward", FeatureHome.PauseMenu, FeatureKind.Core),
        new("ds-screens", "Screens and swap screens", FeatureHome.PauseMenu, FeatureKind.Core, e => e.System is GameSystem.NintendoDS or GameSystem.Nintendo3DS),
        new("stereo-3d", "3D", FeatureHome.PauseMenu, FeatureKind.Core, e => e.System is GameSystem.Nintendo3DS),
        // Task LF3-6: the Party panel row hosts the whole HUD rail (Party / Run / Soul Link tabs; P collapses it); no second row.
        new("party-panel", "Party panel", FeatureHome.PauseMenu, FeatureKind.Helper, HandheldWithLiveMap),
        new("stream-overlay", "Stream overlay", FeatureHome.PauseMenu, FeatureKind.Helper, HandheldWithLiveMap),
        new("game-boy-printer", "Game Boy Printer", FeatureHome.PauseMenu, FeatureKind.Helper, e => e.System is GameSystem.GameBoy or GameSystem.GameBoyColor),
        new("nuzlocke", "Nuzlocke", FeatureHome.PauseMenu, FeatureKind.Helper, HandheldWithLiveMap),
        new("soul-link-panel", "Soul Link panel", FeatureHome.PauseMenu, FeatureKind.Helper, HandheldWithLiveMap),
        new("shiny-hunt", "Shiny hunt", FeatureHome.PauseMenu, FeatureKind.Helper, HandheldWithLiveMap),
        new("battle-helper", "Battle helper", FeatureHome.PauseMenu, FeatureKind.Helper, HandheldWithLiveMap),
        new("switch-advice", "Switch advice in the battle helper", FeatureHome.PauseMenu, FeatureKind.Helper, e => HandheldWithLiveMap(e) && BattleHelper.SwitchAdviceGeneration(e.Generation)),
        new("route-helper", "Route helper", FeatureHome.PauseMenu, FeatureKind.Helper, HandheldWithLiveMap),
        new("training-helper", "Training helper", FeatureHome.PauseMenu, FeatureKind.Helper, HandheldWithLiveMap),
        new("splits", "Speedrun splits", FeatureHome.PauseMenu, FeatureKind.Helper, HandheldWithLiveMap),
        new("challenges", "Challenges", FeatureHome.PauseMenu, FeatureKind.Helper, HandheldWithLiveMap),
        new("rewind", "Rewind", FeatureHome.PauseMenu, FeatureKind.Comfort, e => RewindSupport.Supports(e.System)),
        new("sound-controls", "Sound controls (volume, this game's volume, mute in the background)", FeatureHome.PauseMenu, FeatureKind.Comfort),
        new("pause-in-background", "Pause in background", FeatureHome.PauseMenu, FeatureKind.Comfort),
        new("break-reminder", "Break reminder", FeatureHome.PauseMenu, FeatureKind.Comfort),
        new("type-chart", "Type chart", FeatureHome.PauseMenu, FeatureKind.Comfort),
        new("egg-steps", "Egg steps", FeatureHome.PauseMenu, FeatureKind.Comfort),
    ];

    public static Feature? Find(string id) => All.FirstOrDefault(f => f.Id == id);

    /// <summary>The features of one home that work for this game, in catalogue order.</summary>
    public static IReadOnlyList<Feature> For(FeatureHome home, LibraryEntry entry) =>
        [.. All.Where(f => f.Home == home && f.WorksFor(entry))];

    /// <summary>True when the game's page offers this feature.</summary>
    public static bool GamePageHas(string id, LibraryEntry entry) =>
        Find(id) is { Home: FeatureHome.GamePage } f && f.WorksFor(entry);
}

/// <summary>Where a setting applies. Global settings live on the Settings page; per-game ones on the game's own page.</summary>
public enum SettingScope
{
    Global,
    PerGame,
}

/// <summary>One searchable setting (task V17-1b). <see cref="Where"/> is the plain-English place for a per-game setting.</summary>
public sealed record SettingInfo(string Id, string Title, string Description, SettingScope Scope, string Keywords, string Where = "");

/// <summary>One sidebar section of the Settings page: a short id (the nav button's Tag), a title and the setting ids it holds.</summary>
public sealed record SettingsSection(string Id, string Title, IReadOnlyList<string> SettingIds);

/// <summary>The Settings page's list and its search box. Search matches title, description and keywords, case-insensitively; every word
/// typed must match somewhere.</summary>
public static class SettingsIndex
{
    public static readonly IReadOnlyList<SettingInfo> All =
    [
        new("appearance", "Appearance", "Follow Windows, or always use the light, the dark or the high-contrast look (black ground, white text, yellow highlights).", SettingScope.Global, "theme light dark mode colours colors windows system look high contrast accessibility vision"),
        new("text-size", "Text size", "Make every word in the app bigger: 100, 115 or 130 %.", SettingScope.Global, "text size font bigger larger large zoom accessibility read"),
        new("tv-mode", "Big Picture", "A big-screen home for a TV and a controller: one row of game cards, console tabs on the shoulder buttons, A to play, B to leave. Opens full screen. Off by default.", SettingScope.Global, "big picture tv mode television big screen couch pad fullscreen full screen living room"),
        new("reduce-motion", "Reduce motion", "Turns off the fades and easing between pages and on buttons, so the app changes instantly. Off by default.", SettingScope.Global, "reduce motion animation animations fade transition easing accessibility vestibular"),
        new("mica-backdrop", "Windows 11 backdrop", "Lets the window ground take the colour of your Windows 11 wallpaper (the Mica look) instead of the solid Tallgrass ground. Needs Windows 11; Reduce motion and high contrast keep the solid ground. Off by default.", SettingScope.Global, "mica backdrop windows 11 translucent transparent glass wallpaper window background"),
        new("colour-safe-marks", "Colour-blind-safe marks", "Adds a shape and a two-letter code to every Pokémon type and a word to every HP bar, so nothing is told apart by colour alone. Off by default.", SettingScope.Global, "colour color blind blindness deuteranopia protanopia tritanopia accessibility type chip shape hp status"),
        new("ui-sounds", "Menu sounds", "Soft clicks when you move around the app with a controller or the keyboard, press, go back or reach the end of a list. Off by default.", SettingScope.Global, "sound sounds audio click menu ui noise beep"),
        new("ui-rumble", "Controller pulse", "A light buzz in your controller when you move around the app with it. Needs a controller that rumbles. Off by default. Rumble in games, on by default, lets a game shake it when the game asks.", SettingScope.Global, "rumble vibration vibrate haptic controller pad pulse buzz games"),
        new("on-screen-keyboard", "On-screen keyboard", "Press A on a text box to type with the controller: the D-pad picks a key, A types it, Y deletes, B closes. Switches itself on in Big Picture; off otherwise.", SettingScope.Global, "keyboard on-screen onscreen virtual type typing text couch"),
        new("screensaver", "Screensaver", "After you have been idle for a while, shows your own screenshots one by one, slowly. Any key, click or button press brings the app back. Not while a game runs. Off by default.", SettingScope.Global, "screensaver idle screen saver slideshow screenshots captures sleep"),
        new("living-covers", "Covers from your screenshots", "Each game's cover becomes the newest screenshot you took of it, so your shelf changes as you play. A cover you picked yourself always wins. Your own pictures only, nothing is downloaded. Off by default.", SettingScope.Global, "cover covers living cartridge shelf screenshot screenshots captures picture newest"),
        new("theme-packs", "Theme packs", "Re-skin the app with a folder of colours and a font you or a friend wrote. A pack is only a theme.json file in the themes folder: no code runs, and a pack that is wrong is listed with the reason and never applied. Off by default.", SettingScope.Global, "theme themes pack packs skin colours colors font palette look custom"),
        new("extras", "Extras", "Everything else is always on. Turn on the extras you want one by one, or all at once.", SettingScope.Global, "extras turn all on hide helpers party panel nuzlocke shiny hunt cheats sounds screensaver theme packs"), // V200-6
        new("play-style", "How you like to play", "Classic leaves every helper and comfort switch off. Comfort turns the comfort features on. The helper tools are a separate switch.", SettingScope.Global, "classic comfortable helper style first run mode"),
        new("helper-tools", "Helper tools in the pause menu", "Shows the party panel, Nuzlocke and shiny hunt rows while a game runs.", SettingScope.Global, "party panel nuzlocke shiny hunt helper overlay"),
        new("display-filter", "Screen filter (Game Boy, Color, Advance)", "Draws fine dark lines over the picture while you play: an LCD grid or CRT scanlines. None is the game as it is. Applies the next time you start a game.", SettingScope.Global, "lcd crt scanlines filter grid screen look gb gbc gba"),
        new("handheld-look", "Handheld look (Game Boy, Color, Advance)", "Colour correction, frame blending and how the picture fills the window. Link play keeps the core's own look. Applies the next time you start a game.", SettingScope.Global, "colour color correction blending ghosting mix smart scale scaling fill sharp whole pixels integer bilinear gb gbc gba"), // V200-25a: shown since 25b
        new("display-palette", "Screen colours (Game Boy, Color)", "Paints Game Boy and Game Boy Color games in one of six four-colour palettes, like an original Game Boy screen. As the game draws it is the default and changes nothing. A palette starts the game in its original Game Boy mode, so Super Game Boy colours and borders are off, a Color-only game stays as drawn, and save states made in the other mode will not load. Takes effect the next time a game starts; each game page can choose its own.", SettingScope.Global, "palette colours colors green grey gray monochrome original game boy gb gbc screen look tint"),
        new("display-border", "Screen border", "Fills the empty space around the game picture with a drawn border: Frame, Meadow, Dusk or Checks. None is the default and changes nothing. The picture is never moved or covered, and the border never shows in a screenshot. Pick one per system; a game can have its own on its Game page. Applies the next time you start a game.", SettingScope.Global, "border frame bezel wallpaper background letterbox screen surround meadow dusk checks"),
        new("display-smoothing", "Screen scaling (DS, 3DS)", "Sharp pixels keeps hard edges; Smooth blends neighbouring pixels when the screens are enlarged. Applies the next time you start a game.", SettingScope.Global, "smooth sharp upscale scaling blur ds 3ds"),
        new("quality-3ds", "3DS quality", "How hard 3DS games are drawn. Balanced is the default and changes nothing. Performance turns accurate shader maths off and frame skip on for a slower PC; Quality draws the 3D screens at 2x for a stronger one. A game's own Game performance choices win. Applies the next time you start a game.", SettingScope.Global, "3ds quality preset performance balanced resolution sharper faster frame skip shader"),
        new("reset-classic", "Reset to classic", "Turns every helper and comfort switch off in one step. Theme, text size and screen filter choices stay.", SettingScope.Global, "reset defaults off classic"),
        new("controller-setup", "Controller setup", "Press a button for each action on your game controller.", SettingScope.Global, "controller gamepad pad buttons mapping"),
        new("controller-setup-ds", "Controller setup (Nintendo DS)", "The DS layout adds X, Y, L and R. Shown when your library has a DS game.", SettingScope.Global, "controller gamepad ds buttons mapping"),
        new("player-shortcuts", "Player shortcuts", "Change the keys for fast-forward, rewind, quick save, full screen and the other keys you use while a game runs. Keys a game uses are never offered. Changes apply the next time a game starts.", SettingScope.Global, "shortcuts hotkeys keys keyboard fast forward rewind quick save load fullscreen"),
        new("save-sync", "Save sync", "Keep your saves in step between two PCs through a folder you choose.", SettingScope.Global, "sync saves folder onedrive two pcs backup"),
        new("play-limit", "Play-time limit", "A limit you set yourself, for each play session or for the whole day. Five minutes before it ends a note on the game picture says so, then the game saves and closes the usual way, so no progress is lost. Nobody else can set it and there is no PIN. Off by default.", SettingScope.Global, "play time limit bedtime timer parental curfew session daily day minutes hours close stop screen time"),
        new("auto-backup", "Automatic backup", "Backs up your saves, save states, history and settings by itself every day, 3 days or week into a folder on this PC, and keeps only the newest few. Never uploaded; cloud-sync folders are refused. Off by default.", SettingScope.Global, "automatic auto backup schedule scheduled daily weekly copy library saves folder keep disaster usb"),
        new("pkhex-path", "PKHeX", "Where PKHeX.exe is on this PC. The Pokémon page's Open in PKHeX button uses it.", SettingScope.Global, "pkhex editor path exe open collection export"),
        new("library-folder", "Library folder", "Where your games, saves and save states are kept. Move library copies everything to an empty folder you pick (another drive too), checks every file, then removes the old copy and restarts Tallgrass. A failed or stopped move leaves the old library as it was.", SettingScope.Global, "library folder location move drive disk space storage path where"),
        new("library-care", "Library care", "Check a save for damage and repair it (on a copy first), back up the whole library to a folder or USB stick, and restore from that backup. Opens from this row in Library and saves.", SettingScope.Global, "library care save health check repair damaged checksum backup restore whole library usb stick folder"),
        new("profiles", "Profiles", "One library per person on this PC: add a profile, switch between them or delete one. The picker on Home shows once a second profile exists. Opens from this row in Library and saves.", SettingScope.Global, "profiles profile people person users family switch add delete separate library portable"),
        new("couch-mode", "Couch mode (Link Room)", "Lets up to four people play a link-cable trade or battle on one PC, each on their own pad; the first button press claims Player 1. Turn it on in the Link Room (a game's Connect tab). Off until you turn it on.", SettingScope.Global, "couch mode link room local multiplayer players pads trade battle share same pc"),
        new("check-updates", "Check for updates", "Look for a newer Tallgrass and download it.", SettingScope.Global, "update version upgrade download"),
        new("intro-cards", "Tour and what's new", "The first-run tour and the card that says what changed show on Home once. Turn them off here, or show them again.", SettingScope.Global, "tour welcome intro first run whats new changes release notes changelog"),
        new("copy-diagnostics", "Copy diagnostics", "Copies a report of versions, recent log lines and any crash, to paste into a message when something goes wrong.", SettingScope.Global, "diagnostics report support log crash help"),
        new("game-boy-printer", "Game Boy Printer", "Saves what a Game Boy or Game Boy Color game prints (Pokédex entries, party summaries) as pictures. Turn it on in the pause menu while a game runs; it applies the next time the game starts, and the pictures are in Printed pictures on that game's page.", SettingScope.Global, "game boy printer print pictures pokedex gambatte png"),
        new("stream-overlay", "Stream overlay", "Shows your party on a transparent page for OBS or another streaming program. Turn it on in the pause menu while a game runs; the address is shown here.", SettingScope.Global, "stream overlay obs twitch streaming broadcast browser source party panel address"),
        new("battle-helper", "Battle helper", "In a wild or trainer battle, shows the types of the foe that is out now and how hard each move of the Pokémon you have out would hit it (effectiveness and a damage estimate). Turn it on in the pause menu while a game runs. Gen 1 to 3 games; link battles are not read. Off until you turn it on.", SettingScope.Global, "battle helper type matchup effectiveness damage estimate wild trainer foe moves weakness"),
        new("switch-advice", "Switch advice", "With the battle helper on, also names the healthy party member whose best move hits the foe now out hardest, or says no one beats your lead. Matchup numbers only: critical hits, stat changes, status and fixed-damage moves are not counted. Turn it on in the pause menu while a game runs. Gen 1 to 3 games; not in double battles. Off until you turn it on.", SettingScope.Global, "switch advice switch-in best switch party member swap who to send battle helper matchup"),
        new("route-helper", "Route helper", "Lists the wild Pokémon you can meet on the map you are standing on (levels, chances, grass or water or fishing) and marks the ones you do not have yet, using your Living Dex. Turn it on in the pause menu while a game runs. Gen 1 to 3 games; a ROM hack shows its base game's list, which may differ. Off until you turn it on.", SettingScope.Global, "route helper wild pokemon encounters catch list where to find new living dex area grass water fishing"),
        new("soul-link-panel", "Soul Link panel", "While a Nuzlocke run is playing and Soul Link is on, shows this route's pair, the partner game's Pokémon and any linked death under the Nuzlocke lines in the party panel. Turn it on in the pause menu. It only reads the two runs' files, never the ROM or a save. Off until you turn it on.", SettingScope.Global, "soul link panel nuzlocke pair partner linked death route two runs"),
        new("training-helper", "Training helper", "Shows the IVs (or DVs in Gen 1 and 2), EVs (stat exp in Gen 1 and 2) and nature of your lead Pokémon, or of the party slot you pick, with a hint on what to train next. Read from the running game, never written. Turn it on in the pause menu while a game runs; each press steps Off, Lead, Slot 2 and so on. Gen 1 to 3 games with a live map (Gen 2 not yet seen in a real run). It shares the second panel column with the Route helper, Nuzlocke and Battle helper panels: the Route helper and Nuzlocke take it first. Off until you turn it on.", SettingScope.Global, "training helper iv ev dv stat exp nature breeding training effort values individual hint lead party slot"),
        new("splits", "Speedrun splits", "Times your run automatically: a small overlay on the game picture shows the run time and the time of your first Pokémon, each badge and the Hall of Fame, and the times are kept in your library for later runs. Once you have an earlier run, you race it: each finished split shows how far ahead (-) or behind (+) your fastest run (or your last one) you were, and the next split shows its time in brackets. The time counts the game's own running time, so fast-forward counts too. Turn it on in the pause menu while a game runs. Gen 1 to 3 games; ROM hacks are not timed. Off until you turn it on.", SettingScope.Global, "speedrun splits timer run time badges hall of fame personal best time attack ghost race past self delta"),
        new("challenges", "Challenges", "Play a game under an extra rule and get a warning the moment you break it: Monotype (every Pokémon must share the type of your first one), Small team (the party may hold only three Pokémon) or No evolutions (a Pokémon that evolves counts as a break). Pick one in the pause menu while a game runs; a short line on the game picture shows OK or BREAK and the progress is kept in your library. Gen 1 to 3 games. Items cannot be read from the game, so a no-items rule is not offered. Off until you turn it on.", SettingScope.Global, "challenge challenges monotype small team no evolutions rule restriction run self imposed"),
        new("rewind", "Rewind", "Hold R (unless changed) while a Game Boy, Game Boy Color or Game Boy Advance game runs to step it back a few seconds, like a tape. Turn it on in the pause menu (needs the comfort features on); the game remembers the last half minute or more and nothing is written to your save. Press C (unless changed) to keep the last 15 seconds as a GIF in your Screenshots folder. Off until you turn it on.", SettingScope.Global, "rewind undo step back time mistake comfort tape clip gif record"),
        new("sound-controls", "Sound controls", "Make a game quieter or louder without touching Windows. In the pause menu, Volume sets all games, This game's volume sets one game on its own (or leaves it on the all-games level), and Mute in background silences the game while another window is in front. Volume only ever lowers the sound, so it cannot distort. Needs the comfort features on; at 100 percent and Off the game sounds exactly as before.", SettingScope.Global, "sound volume loud quiet mute audio background alt-tab video call comfort"),
        new("pause-in-background", "Pause in background", "Pauses the game while its window is behind another one (you alt-tab away, or the screen locks) and carries on when you come back; a small PAUSED badge shows meanwhile. Turn it on in the pause menu (needs the comfort features on). It never changes the game or your save, and a game you paused yourself in the menu stays paused. Off until you turn it on.", SettingScope.Global, "pause background focus alt-tab window behind lock screen minimise away stop comfort"),
        new("break-reminder", "Break reminder", "After a set time of play (30, 45, 60 or 90 minutes) a short note on the game picture asks if it is time for a break; press N (unless changed) once to be asked again in 10 minutes, or ignore it and it goes away by itself. Pick the length in the pause menu (needs the comfort features on). It never stops the game or touches your save, and the Journal page shows the last seven days of play. Off until you turn it on.", SettingScope.Global, "break reminder rest play time hours eyes health timer snooze comfort"),
        new("type-chart", "Type chart", "A pause-menu card with the type chart for the game you are playing (Gen 1, Gen 2-5 or Gen 6 on, so only the types and matchups that game has) and, during a wild battle, what the foe and your lead Pokémon are weak to or resist. It only shows what the game itself has shown on screen, so nothing is given away early. Open it from the pause menu (needs the comfort features on). It never touches the game or your save. Off for Classic players.", SettingScope.Global, "type chart weakness weaknesses resist immune effective super effective fire water battle helper comfort"),
        new("egg-steps", "Egg steps", "A pause-menu card for the eggs in your party: how many steps each one still needs before it hatches, as a range (the game does not show how far into a step cycle you are). Works in Game Boy Color and Game Boy Advance Pokémon games (Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed, LeafGreen); DS and 3DS games are not read live. The species of an egg is never shown. Open it from the pause menu (needs the comfort features on). It never touches the game or your save. Off for Classic players.", SettingScope.Global, "egg eggs hatch hatching steps cycles breeding daycare comfort"),
        new("comfort-instant-text", "Instant text", "Messages in the game print as fast as the game can draw them. Runtime only: the game file and your save are never changed. Needs the comfort features on (Comfortable or Helper style).", SettingScope.PerGame, "comfort text speed fast message dialogue skip", "Play, pick the game, then its page (Comfort)"),
        new("comfort-run-anywhere", "Run indoors", "Lets the player run in places where the game normally only allows walking. Runtime only: the game file and your save are never changed. Needs the comfort features on (Comfortable or Helper style).", SettingScope.PerGame, "comfort run running shoes indoors walk speed", "Play, pick the game, then its page (Comfort)"),
        new("comfort-skip-intro", "Skip the intro", "Starts the game at its title screen instead of playing the opening movie. Runtime only: the game file and your save are never changed. Needs the comfort features on (Comfortable or Helper style).", SettingScope.PerGame, "comfort skip intro opening title screen cutscene movie", "Play, pick the game, then its page (Comfort)"),
        new("comfort-fast-bars", "Fast HP and EXP bars", "HP and EXP bars in battle jump straight to their new value instead of draining slowly. Runtime only: the game file and your save are never changed. Link battles are left alone. Needs the comfort features on (Comfortable or Helper style).", SettingScope.PerGame, "comfort hp exp bar health fast battle speed drain", "Play, pick the game, then its page (Comfort)"),
        new("comfort-battle-animations", "Battle animations off", "Turns off the move animations in battle, like the game's own Battle Scene: Off option, without changing your save. Runtime only. Link battles are left alone. Needs the comfort features on (Comfortable or Helper style).", SettingScope.PerGame, "comfort battle animation scene moves effects off fast", "Play, pick the game, then its page (Comfort)"),
        new("game-performance", "Game performance", "A card on the game's page: how sharp the 3D screens are drawn (3DS) and frame skip, with one plain suggestion from the last time you played if frames were dropped. Apply it for this game, and Undo puts it back. Nothing changes until you press Apply. Needs the comfort features on (Comfortable or Helper style).", SettingScope.PerGame, "performance slow lag stutter frames dropped fps frame skip resolution sharp 3d speed", "Play, pick the game, then its page"),
        new("berry-timers", "Berry timers", "Adds a Berry timers card to a game's own page: which berries your newest save has planted and when each is ripe. Ruby, Sapphire and Emerald are read; Gold, Silver, Crystal, FireRed, LeafGreen and the DS games say plainly why they are not. Times are counted from when you last saved, and anything Tallgrass cannot be sure of is left out, never guessed. Off by default and off for Classic players. Read-only: it never changes the game or your save.", SettingScope.Global, "berry berries timer plant garden ripe grow tree soil"),
        new("next-goal", "Next goal", "Adds a Next goal card to a game's own page: how many badges your newest save holds, which gym town comes next and which field moves (Cut, Surf, Fly and so on) your team knows. Everything is read from your save and nothing is guessed; games Tallgrass has no gym list for show the badge count only. Off by default and off for Classic players. Read-only: it never changes the game or your save.", SettingScope.Global, "next goal badges gym town hm field moves cut surf fly strength where next"),
        new("battle-recap", "Battle recap", "Adds one line to the Journal each time a battle ends in a Game Boy, Game Boy Color or Game Boy Advance Pokémon game: who it was against, whether you won, caught or lost, how many of your team are still standing and any level-ups, with a faint note of how many fainted. Off by default and off for Classic players. Read-only: it never changes the game or your save, and the lines stay on this PC.", SettingScope.Global, "battle recap journal fainted nuzlocke won lost caught line"),
        new("session-summary", "Session summary", "When you close a game, a small card says how long you played and, where Tallgrass can see it, how many battles you fought and won, how many Pokémon you caught and any milestone you unlocked. Battle and catch counts need the Battle recap switch and a Game Boy, Game Boy Color or Game Boy Advance game; anything else shows the time only, and a count Tallgrass cannot be sure of is left out. Press Enter or Esc to close it. Off by default and off for Classic players. Read-only and kept on this PC.", SettingScope.Global, "session summary played time closing exit card battles caught milestones"),
        new("welcome-back", "Welcome-back recap", "When you open a game's page after 3 or more days away, a card recaps where you last saved, your latest battles and milestones, your next goal and any challenge or Nuzlocke run. Anything Tallgrass cannot read is left out, never guessed. Off by default and off for Classic players. Read-only: it never changes the game or your save.", SettingScope.Global, "welcome back recap away days last played catch up where was i"),
        new("boss-preview", "Know your opponent", "Adds a Know your opponent card to a game's own page for Red, Blue, Yellow, Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed and LeafGreen: the next gym leader or the champion, worked out from the badges in your newest save, with their Pokémon, levels and types, and which of your party hits each one hardest or is at risk, by type only (moves are not looked at). The Pokémon stay hidden until you press Show their team, so nothing is spoiled. Badges cannot say how far through the Elite Four you are, so once the gyms are done it shows the champion. Other games and ROM hacks show nothing. Off by default and off for Classic players. Read-only: it never changes the game or your save.", SettingScope.Global, "boss opponent gym leader elite four champion rival team preview matchup type weakness spoiler"),
        new("legendary-checklist", "Legendary checklist", "Adds a Legendary checklist card to a game's own page: the legendaries, gifts, eggs, fossils and one-of-a-kind Pokémon of Red, Blue, Yellow, Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed, LeafGreen, Diamond, Pearl, Platinum, HeartGold and SoulSilver, each with its town, and a count such as 7 of 12 caught. A line is ticked when your newest save has caught that Pokémon (or holds it); a trade or transfer ticks it too, because the save cannot tell. Other games and ROM hacks show nothing. Off by default and off for Classic players. Read-only: it never changes the game or your save.", SettingScope.Global, "legendary legendaries checklist gift fossil egg static one-time encounter caught articuno mewtwo lugia rayquaza"),
        new("missing-items", "Missing TMs and key items", "Adds a Missing TMs and key items card to a game's own page for Red, Blue, Yellow, Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed and LeafGreen: the TMs, HMs and key items of the game, each marked as in your bag or PC or not, with a count such as 31 of 50 in your bag, and a note on the ones that can be missed for good. A TM in these games is used up, so a TM that is not in the bag says \"not in bag\", never \"missing\": you may simply have used it. Other games and ROM hacks show nothing. Off by default and off for Classic players. Read-only: it never changes the game or your save.", SettingScope.Global, "missing tms hms key items checklist bag missable machine hidden machine surf cut strength bicycle"),
        new("weekday-events", "Weekday events", "Adds a Weekday events card to a game's own page: today's weekday in the game and what that day brings in Gold, Silver, Crystal, HeartGold and SoulSilver (the Bug-Catching Contest, the weekly callers, shops and ships). The weekday is your PC's day plus the game's own time offset, so it matches the game only if you set the game's day to the real day. Other games and ROM hacks show nothing. Off by default and off for Classic players. Read-only: it never changes the game or your save.", SettingScope.Global, "weekday day week events bug catching contest monday tuesday wednesday thursday friday saturday sunday caller calendar"),
        new("today-card", "Today card", "Adds a Today card to Home, under the big picture of your last game: what is due today across your games, read from your saves and today's date. It lists eggs in the party (steps to hatch, Gold to SoulSilver), berries ripe now or within a day (Ruby, Sapphire, Emerald), today's weekday events (Gold, Silver, Crystal, HeartGold, SoulSilver) and how long since you last played. When nothing is due there is no card at all. ROM hacks and 3DS games are left out. Off by default and off for Classic players. Read-only: it never changes a game or a save.", SettingScope.Global, "today due home card eggs hatch berries ripe weekday events welcome back daily"),
        new("memory-watch", "Memory watch", "Watch up to 8 numbers in a game's memory while you play, and see which ones just changed. Switch it on here, add the addresses on the game's own page, then open the WATCH tab of the Party panel in the pause menu. It only reads: it never changes the game or your save. Game Boy, Game Boy Color and Game Boy Advance games with a Party panel. Needs the Comfortable or Helper style.", SettingScope.Global, "memory watch ram address debug value changed hack"),
        new("game-clock", "Game clock offset", "Moves the in-game clock of a Game Boy Color game (Gold, Silver, Crystal) without touching your PC clock.", SettingScope.PerGame, "clock time rtc day night offset hours", "Play, pick the game, then its page"),
    ];

    /// <summary>The sidebar's sections (task V17-4f): every setting id above sits in exactly one.</summary>
    public static readonly IReadOnlyList<SettingsSection> Sections =
    [
        new("play", "Play style", ["extras", "play-style", "helper-tools", "reset-classic", "game-boy-printer", "battle-helper", "switch-advice", "route-helper", "soul-link-panel", "training-helper", "splits", "challenges", "rewind", "sound-controls", "pause-in-background", "break-reminder", "play-limit", "battle-recap", "next-goal", "berry-timers", "session-summary", "welcome-back", "weekday-events", "today-card", "legendary-checklist", "boss-preview", "missing-items", "type-chart", "egg-steps",
            "comfort-instant-text", "comfort-run-anywhere", "comfort-skip-intro", "comfort-fast-bars", "comfort-battle-animations", "game-clock", "game-performance", "couch-mode"]),
        new("controls", "Controls", ["controller-setup", "controller-setup-ds", "ui-rumble", "on-screen-keyboard", "player-shortcuts"]),
        new("display", "Display", ["appearance", "text-size", "tv-mode", "reduce-motion", "mica-backdrop", "colour-safe-marks", "ui-sounds", "screensaver", "living-covers", "theme-packs", "display-filter", "handheld-look", "display-palette", "display-border", "display-smoothing", "quality-3ds"]),
        new("library", "Library", ["library-folder", "library-care", "profiles", "save-sync", "auto-backup"]),
        new("advanced", "Advanced", ["pkhex-path", "stream-overlay", "memory-watch"]),
        new("about", "About and updates", ["check-updates", "intro-cards", "copy-diagnostics"]),
    ];

    /// <summary>The section a setting belongs to (Play when unknown).</summary>
    public static SettingsSection SectionOf(string settingId) =>
        Sections.FirstOrDefault(s => s.SettingIds.Contains(settingId)) ?? Sections[0];

    public static IReadOnlyList<SettingInfo> Search(string? query)
    {
        var words = (query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
        {
            return All;
        }

        return [.. All.Where(s => words.All(w =>
            s.Title.Contains(w, StringComparison.OrdinalIgnoreCase)
            || s.Description.Contains(w, StringComparison.OrdinalIgnoreCase)
            || s.Keywords.Contains(w, StringComparison.OrdinalIgnoreCase)))];
    }
}
