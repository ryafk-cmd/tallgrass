# Changelog

Tallgrass follows semantic versions. Every release ships through the updater; saves are backed up before each update.

## 2.0.0 (Gallery 2.0, Big Picture fullscreen, Gen 5 ROM sprites, melonDS DS, safer saves and controls)

**Before you update: save in-game in each DS game you are playing** (use the game's own Save in its menu). DS games now run on melonDS DS 1.4.0, which cannot load save states made by the old DS core. Old DS save states are kept safely in the old-ds-core folder and never deleted; your in-game saves load as always and are backed up automatically before the new core writes to them.

- Gallery 2.0 look: Home, Game pages, and Big Picture feature edge-to-edge art, sharp whole-number sprites, and original Tallgrass 3-blade crests and type motifs instead of Poké Ball silhouettes.
- Fast virtualized library and onboarding: large libraries open in under a second with background cover loading, recursive folder import with clear skip reasons, and a 3-screen first run.
- Simpler navigation: three top-level destinations (Home, Pokémon, Settings) with game tools placed directly on each game's page, and a single Play style Extras list replacing the old Classic/Comfort split.
- Big Picture fullscreen handoff: browse your library with a controller and launch games directly into fullscreen Player mode, returning cleanly when you exit.
- Offline ROM sprites through Gen 5: party cards, Dex, and Vault now decode real pixel-art sprites directly from your own Black, White, Black 2, and White 2 ROMs (#1 to #649), completely offline.
- melonDS DS 1.4.0 core: DS games run at their true 59.83 fps and native audio rate on pinned offline core builds, with the legacy core kept alongside for two-window local wireless.
- Safer saves and save states: atomic writes with rollback protection across saves, states, hacks, and backups, 10 thumbnail save-state slots, auto-backup before updates, and Undo load / Undo save with immediate paused-backdrop refresh.
- Display presets and fast-forward readout: per-system display presets (colour, sharpness, 3DS quality) and a live measured fast-forward speed readout while playing.
- Controller and keyboard polish: remappable keyboard shortcuts, Start+Select controller pause menu, optional controller pulse rumble, and LB/RB ±10 jumps in Nuzlocke lists.
- Nuzlocke and Soul Link upgrades: 1-click Nuzlocke/Soul Link strip directly on each Game page Overview (when Extra is enabled), Custom clauses (Shiny clause, Gift/Static clause, evolution-family Dupes), live battle killer and cause tracking in the Graveyard, opt-in Move to Graveyard box (refuses while running, verifies a SHA-256 backup first, and rolls back atomically on failure), fix-by-hand encounter editing, "May I catch this?" helper, plus egg, tutorial, and Soul Link pairing fixes.
- Cross-gen Pokémon lineage in the Vault: follow a Pokémon's journey across Gen 3, 4, and 5 transfers (Pal Park, Poké Transfer, and Vault moves) with evolution-preserving matching, Champion titles, and a Lineage card in Vault details.
- Stability and security: CrashNet keeps the window open and saves a crash note if something goes wrong, local-server and patcher inputs are hardened, and per-frame memory churn in the Player is eliminated for smoother DS and 3DS play.
- Not yet proven on real hardware: physical controller and rumble feel, live OBS overlay capture, 150–200% Windows DPI scaling (verified at 100% and 125%), a real encrypted 3DS dump, and a real cross-folder library move.

## 1.95.1 (Checkpoint rebuild: art edge to edge, nothing cut off, larger sharp party sprites, a calmer Big Picture)

The 1.95.0 checkpoint rebuilt with five rounds of look fixes, on the local feed only.

- Home and the Game page show the game's art edge to edge, with a dark shade only under the title and Play, so every line on the art reads clearly. The page behind takes the art's own colour on a dark ground.
- Nothing on Home is cut off. The Today line names only the game, and the line under each cover shows each part whole or not at all, joined with " · ", such as "DS · not played yet".
- Party pictures on the Game page, Team and the Vault are larger and stay sharp at a whole-number size, trimmed to the Pokémon itself. Team centres each row's text on its sprite.
- Big Picture keeps the one theme accent for Play and the focus ring, shows five whole covers and a faded peek of the next, has a larger Play button and gives the window its own dark or high-contrast look. Its Add games screen uses the whole width: folders on the left, what Tallgrass finds on the right.
- Home's hero shows your party with each Pokémon's own sprite and level, and Recent counts a save made before Tallgrass as played.
- Pokémon read as their species names (Turtwig, not TURTWIG). The Vault names each save by the game's real title and opens on the game you played last whose save it can read.
- Pokémon > Team says "Not legal", with a tip that explains it, instead of the raw word "flagged". Nothing about the Pokémon is changed.
- No card sits inside another card on Team and the Vault, and an empty library's message sits in the middle of the page.
- When your library's drive is missing, the message names it plainly ("drive C") and stays on one line where it fits.

## 1.95.0 (Checkpoint: your own covers, a new Home with three places, Add folder, a new first run, Big Picture, sharper sprites)

A checkpoint on the way to 2.0, on the local feed only.

- Your own cover art: drop a picture on a game's tile, drop picture files on the window, or pick "Match art from a folder" and Tallgrass matches each file to a game by its name. PNG, JPG and WebP; wide pictures, or names ending in "hero" or "banner", are kept as hero art. Nothing is ever downloaded.
- "Change cover", "Match art from a folder" and "Reset cover" are on each tile's right-click menu as well as the Game page.
- Games without your own art get a designed Tallgrass cover: the title screen in a frame of the game's type colour, a generation badge and the game's name. The old letter tiles and small DS icons are gone, and a black title screen is never used as a cover.
- Library tiles are full 2:3 covers with the name and one line under them; art is never cropped and no text is printed over your art.
- The Game page and Library hero show the game's own art: your hero art edge to edge, else your cover, else the best title screen. Small title screens stay sharp at a whole-number size on a blurred copy of themselves, never stretched or cropped.
- Behind the page sits a dark, blurred copy of the open game's art that fades over a quarter second (no fade with Reduce motion). Light and High contrast keep a plain background. The striped pattern and the green wash are gone.
- Game titles and the Play button sit bottom-left on a darker shade so they read on bright art.
- "New in this update" is now a one-line strip with "See all" and "Got it" instead of a card.
- Home is your last game in a large hero, with today's event on one line inside it, then rows of Recent, Pinned and ROM hacks
  (each with "See all") above All games. Six covers to a row at 1100 px wide.
- A game's title screen sits on the right of its hero with even space around it, at the largest sharp size that fits, and
  never under the title or the Today line. The app keeps one accent colour on every game, and the play time and save facts
  sit on the art without a box around them.
- All games keeps its controls on one row: the heading, the owned count and the system chips on the left, the sort,
  "Add games" and a "More" menu (filters, New shelf) on the right. On a narrow window the chips step into the filters.
- Home leads with the game you played or saved last (it showed the first game by name when a game had a save but no
  session), and its save facts step aside rather than run over the title screen.
- The Vault, Quick jump and Transfer always name games by their real title, never the cartridge's internal name.
- The bar at the top has three items: Home, Pokémon and Settings. Play is now called Home and Collection is now called Pokémon.
  Ctrl+1 is Home, Ctrl+2 is Pokémon and Ctrl+3 is now Settings (Ctrl+4 still opens Settings too).
- The Tools page is gone. Everything on it moved to where you use it: Link Room, Soul Link, Pokéwalker, Game Boy prints, Run
  recipes and Randomize are buttons on a game's page and open with that game chosen (the couch tournament is inside the Link
  Room); Add a ROM hack and Studio hacks are on Home's ROM hacks row; Library care and Profiles are in Settings > Library and
  saves.
- A game's page has five tabs: Overview, Saves, Pokémon, Connect and Game settings. Its own tools (Journal, Transfer, Save
  compare and more) sit on the tab they belong to; Back returns to the same game.
- The Pokémon page has four tabs: Dex, Vault, Team and Trainer card, with sprites first and each tab's own buttons under it.
- Opening a game's tool from Quick jump with no game open goes to Home and asks you to pick a game.
- Add games: "Add folder", or dropping a folder on the window, searches every folder inside it, shows progress and can be
  stopped. At the end you see each file that was left out with one plain reason. Tallgrass refuses to search a whole drive.
- A 3DS game that is still encrypted is refused when you add it, with the reason, instead of failing when you press Play.
  Not yet proven with a real encrypted dump (tested with a test file).
- Settings > Library shows where your games are kept and can move them: Tallgrass copies every file, checks each copy, and
  only then removes the old ones. New installs keep the library outside the hidden Roaming folder. A game's page shows how
  much disk space it uses. Not yet proven on a real library move (tested on test folders).
- If the drive or folder that holds your library is missing when Tallgrass starts, it offers Retry or Choose folder instead
  of starting with an empty library.
- Adding many cover pictures no longer holds up the window, and a picture too large to open is skipped.
- First run is three screens: a welcome, "Where are your games?" with a live count of what was found, and a controller
  check. Every screen can be skipped and there is no settings form.
- TV mode is now Big Picture: a full-screen home for a controller, with large covers in one row, a ring on the chosen cover,
  names under the covers, a large Play button, button prompts, focus and select sounds, and a folder browser for adding
  games with the controller. Tallgrass offers it once when it finds a controller. Not yet proven with a real controller.
- Sprites on party cards, Dex cells and Vault slots are drawn at a whole-number size, so they stay sharp. Gen 4 party cards
  show each Pokémon's own picture, read from your own DS game. Where no picture exists (Gen 5 and later) the card shows a
  ball emblem instead of a letter.
- Opening a game from its cover moves the cover up into the game's page, and shelves slide as you move along them. Reduce
  motion turns these moves off.

## 1.90.0 (Checkpoint: no more Classic or Comfort question, a faster library, an error notice instead of a closed window, safer files)

A checkpoint on the way to 2.0, on the local feed only.

- First run: Tallgrass no longer asks you to pick Classic or Comfort. Everything is on, except a short list of extras.
- Settings > Play style has one Extras list, with "Turn all on" and "Hide all extras". The extras start off for a new player, and nothing in the list changes how a game plays.
- If you are upgrading: your choices are kept. A few settings that Classic never applied, such as palette, border, turbo and hold-to-run, are cleared once, so your games play as before. Your old settings file is copied to app-prefs.v1-backup.json first. Tallgrass does not tell you about that copy yet, and there is no button to bring it back.
- Library: a big library opens much faster. On a test library of 300 games the first picture came up in about 2 seconds instead of about 9, and the game grid in about 0.5 seconds instead of about 4. Covers load in the background as you scroll, so scrolling stays smooth while they load. The big hero picture at the top of Home and of a game page still loads the old way.
- Errors: if something goes wrong in the window, Tallgrass now shows "Something went wrong. Your save is safe." and stays open, instead of closing. It saves a note about the error in the log folder and shows where. Not yet proven: that every kind of save is written safely. The four places changed in this release are proven by tests (ROM hack builds, hack updates, whole-library backups, cover moments).
- Safer files: ROM hack builds, hack updates, whole-library backups and cover moments are now written to a temporary file first and then swapped in, so a crash or power cut leaves the old file whole. The app and the game window no longer overwrite each other's settings or game list when both save at once. Adding the same game twice at the same moment now lists it once.
- ROM hacks: very large patches are refused with a message instead of filling memory: a built game over 1 GB, a patch file over 256 MB, or a zip that unpacks to over 1 GB (8 GB for a 3DS game unpacked to disk).
- Behind the scenes: the test suite was split up and made steadier, real-window pictures are back for design checks, and the project notes were trimmed. Nothing you see changes from these.

## 1.84.0 (ROM hack patch fixes, look and feel round 62)

- ROM hacks: when a BSP patch does not fit any of your games, Add a ROM hack now says no game fits it, instead of calling the patch broken. A patch that cannot run on any game is still called broken.
- ROM hacks: Add a ROM hack leaves games too large for a BSP patch out of the game list without reading the whole file first.
- ROM hacks: an xdelta patch that repeats a short pattern over a long stretch is now copied in bigger pieces. The built game was checked to match byte for byte.
- Look and feel: the Library, the Collection and Tools hubs and every Settings section were checked again in Dark and Light, and nothing needed changing.

## 1.83.0 (BSP and xdelta ROM hack patches, "Apply anyway" for a patch made for another version, a 3DS quality setting, look and feel round 61)

- ROM hacks: Tools > Add a ROM hack now takes .bsp patches, such as Pokémon Prism. When a patch asks a question, such as "Release ROM" or "Debug ROM", Tallgrass shows it with one button per answer, and Cancel adds nothing. The game list offers only games the patch accepts. Patches are read by Tallgrass itself; no program from the patch is ever run. Prism was checked by building it from Crystal and Crystal Rev 1.
- ROM hacks: Add a ROM hack also takes xdelta patches (.xdelta, .vcdiff). Blaze Black 2 Redux and Inclement Emerald were checked: each built game matches the one made by the xdelta3 tool. A patch that is compressed inside is refused with a message saying how to remake it.
- ROM hacks: when a patch was made for a different version of a game, Comfort players can choose "Apply anyway". The hack is added with a warning that it may not run right. Classic players keep the plain refusal.
- Settings > Display has a "3DS quality" choice: Balanced (the default, which changes nothing), Performance (frame skip and lighter shader maths for a slower PC) or Quality (the 3D screens drawn at 2x). A game's own Game settings still win. Each choice was checked in Pokémon Sun.
- Look and feel: the Team builder, Trainer card, Save compare, Transfer, Item finder, Journal and game pages were checked again in Dark and Light, and nothing needed changing.

## 1.82.0 (One tile for a game's versions, a Removed games screen, look and feel round 60)

- Library: two versions of one game, such as Crystal and Crystal Rev 1, or the same game from two regions, now share one tile marked "2 versions". The game page has a Version picker; picking a version reopens the page for it. Each version keeps its own save, save states and play time. This is a comfort feature, on by default for Comfortable players; Classic keeps one tile per file. It was checked with a real Crystal and Crystal Rev 1 import.
- Library: a "Removed games (n)" link under the library, shown while you have removed games, opens a list of them with the date each was removed; Classic shows it too. Restore puts a game back with its saves. If the game file is gone from the library folder, the row names the missing file and says to add the game again.
- Look and feel: the Collection, Vault, Breeding, Evolve, Friendship, EV planner, Balls, Event gallery, Screenshots and Pokémon reference screens were checked again in Dark and Light. Pokémon in the Friendship and Ready to evolve lists now show their menu icon at a sharp double size, like the Vault cards.
- Battle helper: the pause-menu type chart card says "Your Pokémon" instead of "Your lead", since it follows the Pokémon you really have out.

## 1.81.0 (Battle helper follows the Pokémon you really have out, look and feel round 59)

- Battle helper: the helper lines and switch advice now follow the Pokémon you really have out. After you switch in battle they judge the one you sent in, and the Pokémon you switched out can be named as the best switch-in. Before, they always took your first healthy party member. This was checked after a real switch in Red, Crystal and FireRed. Yellow, Gold, Silver, Ruby, Sapphire, Emerald and LeafGreen read the same place in the game, but were not checked in a real battle. If the game's answer cannot be read, or that Pokémon has fainted, the helper falls back to your first healthy party member as before.
- Look and feel: the Tools hub, the eight Tools pages and the Pokémon reference card were checked again in Dark and Light, and nothing needed changing.

## 1.80.0 (Battle helper switch advice for Gold, Silver, Crystal and the Game Boy Advance games, look and feel round 58)

- Battle helper: the "Switch advice" pause row now works in Gold, Silver and Crystal and in Ruby, Sapphire, Emerald, FireRed and LeafGreen, as well as Red, Blue and Yellow. It is still off by default and Classic never shows it. It was checked in a real rival battle in Crystal and in FireRed. In Gold, Silver and Crystal the damage numbers leave out gym badge boosts, so a hit can do a little more than shown.
- Battle helper: in a double battle (Ruby, Sapphire, Emerald, FireRed and LeafGreen) switch advice gives no pick, because two of your Pokémon are out; the helper shows only your lead's lines. This was not yet checked in a real double battle.
- Battle helper: move lines keep the whole move name, so "Quick Attack" no longer shows as "Quick Attac".
- Look and feel: the Library, the Collection and Tools hubs and the six Settings sections were checked again in Dark and Light, and nothing needed changing.

## 1.79.0 (Remove a game from the library, sharper Team builder icons, look and feel round 57)

- Library: remove a game from the list with Options > "Remove from library..." on its game page or the game card's menu. A dialog shows the folder and says the game file and its saves stay on this PC; the game file, saves, save states and covers are never deleted, and a toast offers Undo. Adding the same file later finds its saves and play history again. Remove is off while the game is running.
- Team builder: Pokémon in the pool and the team now show their menu icon at a sharp double size, like the Vault cards, and the pool list is a little taller to fit them.
- Look and feel: the Team builder, Trainer card, Save compare, Transfer, Item finder, Journal and game pages were checked again in Dark and Light. The Team builder icon fix above came from this round.

## 1.78.0 (Battle helper switch advice for Red, Blue and Yellow, sharper Vault cards, look and feel round 56)

- Battle helper: a new "Switch advice" row in the pause menu (off by default; Classic never shows it; Red, Blue and Yellow only) names the healthy party member whose best move hits the foe now out hardest, such as "Best switch-in: Pikachu" with "Thunder Shock x2 KO", or says "No better switch-in" when your lead hits hardest. Checked in real wild battles on Route 1 in Pokémon Red, one of them with the lead fainted; Blue and Yellow are not yet checked this way.
- Battle helper: switch advice uses matchup numbers only. Critical hits, stat changes, status and what the foe does next are not counted. Like the lead lines, it takes your first healthy party member as the one out, so after you switch in battle it may name the Pokémon already out.
- Vault: each Pokémon card in the list now shows its menu icon at a sharp double size, and type chips wrap onto a second line instead of running past the card edge.
- Look and feel: the Collection, Vault, Breeding, Evolve, Friendship, EV planner, Balls, Event gallery, Screenshots and Pokémon reference screens were checked again in Dark and Light. The Vault card fixes above came from this round.

## 1.77.0 (Battle helper checked in a real trainer battle, look and feel round 55)

- Battle helper: checked in a real trainer battle in Pokémon Red. Against the rival's Squirtle it read the right level, HP and stats, and its move advice matched the damage the game dealt. Gold, Silver, Crystal and the Game Boy Advance games are not yet checked this way.
- Look and feel: the Tools hub, the eight Tools pages and the Pokémon reference card were checked again in Dark and Light, and nothing needed changing.
- Nothing else changed in the app in this release.

## 1.76.0 (Damage calculator hail weather and Slush Rush, look and feel round 54)

- Damage calculator: the Battle conditions weather pick now offers hail. It works in Gen 4 to 7 games and Classic never shows it. In hail, Weather Ball turns Ice at power 100 and Solar Beam and Solar Blade do half damage.
- Damage calculator: with "Count moves whose power varies" on, Slush Rush doubles its holder's Speed in hail for Gyro Ball and Electro Ball (Gen 7, the only games that have it), so the card no longer lists it as left out.
- Damage calculator: hail's damage at the end of each turn, Forecast and Aurora Veil are not counted.
- Look and feel: the Library, the Collection and Tools hubs and the six Settings sections were checked again in Dark and Light, and nothing needed changing.

## 1.75.0 (Damage calculator counts Speed for Gyro Ball and Electro Ball, sharper Vault icons, look and feel round 53)

- Damage calculator: Gyro Ball and Electro Ball now count Speed changes. With "Count moves whose power varies" on (off by default; Classic never shows it; Gen 5 to 7 games) new rows set each side's Speed stage, paralysis and Tailwind. With "Count abilities and items" also on, a foe holding a Choice Scarf or an Iron Ball is counted too.
- Vault and Box tidy: each Pokémon's menu icon is now drawn at a sharp double size in taller slots, so the Pokémon in your party and boxes are easy to tell apart.
- Damage calculator: the card names what it still leaves out, such as a foe's Iron Ball letting Ground moves hit it.
- Look and feel: the Team builder, Trainer card, Save compare, Transfer, Item finder, Journal and Game page were checked again in Dark and Light; all scored 4 of 5 or better, so nothing needed changing.

## 1.74.0 (Damage calculator counts Flail, Reversal, Electro Ball and Punishment, look and feel round 52)

- Damage calculator: the "Count moves whose power varies (Gen 4-7)" box now also counts Flail and Reversal from your Pokémon's HP, Electro Ball from both Speeds (Gen 5 to 7) and Punishment from the foe's stat stage you pick (off by default; Classic never shows it).
- Damage calculator: the card says what these moves leave out, such as Speed stages and paralysis for Electro Ball, or a foe at a Speed of 0.
- Vault and Box tidy: a free box slot is now a quiet outline instead of the word "Empty" repeated in every slot, so the Pokémon you have stand out. Screen readers still hear "Empty slot".
- Look and feel: the Collection, Vault, Breeding, Evolve, Friendship, EV planner, Balls, Event gallery, Screenshots and Pokémon reference screens were checked again in Dark and Light. The Vault outlines above came from this round.

## 1.73.0 (Damage calculator counts moves whose power varies, look and feel round 51)

- Game page: on a wide window the Pokémon reference card now spans the page. Before, it filled one column and left the other half empty, and the "Weak to" and "Resists" labels now line up with their first row of types.
- Damage calculator: a new box works out the power of moves whose power varies. With "Count moves whose power varies (Gen 4-7)" on (Comfort feature, off by default; Classic never shows it) it counts Low Kick, Grass Knot, Heavy Slam, Heat Crash, Gyro Ball, Stored Power, Power Trip, Return, Frustration, Eruption and Water Spout from the weights, Speeds, friendship, boosts and HP of the pair you pick. The card says what each move read and what it leaves out, such as Speed stages for Gyro Ball; Gen 4 Gyro Ball still gives no estimate because sources differ.
- Damage calculator: "Try a move" follows the same box. A varying-power move gets its worked-out power, and a different power you type in stays as typed.
- Look and feel: round 51 checked the Tools pages and the Pokémon reference card in Dark and Light at 1100 px and Dark at 1280 px. The wide reference card above came from it.

## 1.72.0 (Damage calculator counts the last items and abilities, look and feel round 50)

- Collection: the species card draws its front picture at a sharp, whole double size.
- Damage calculator: the last power items and abilities are now counted. With "Count abilities and items" on (Comfort feature, off by default; Classic never shows it; Gen 4 to 7 games) it counts gems (first hit), the Adamant, Lustrous and Griseous Orbs, Soul Dew, Light Ball, Thick Club, Deep Sea Tooth, Metronome (first use), Prism Armor and Shadow Shield, and Mold Breaker, Teravolt and Turboblaze ignore the foe's Filter, Solid Rock, Multiscale, Thick Fat and Levitate.
- Damage calculator: "Foe holds" adds Soul Dew, Deep Sea Scale, Metal Powder and a resist berry. The berry counts for the first hit, and the card names the few cases it still leaves out, such as Metronome after the first use or a Griseous Orb on Altered Giratina.
- Damage calculator: Weather Ball and Acrobatics no longer double a power you typed yourself in "Try a move". The move hint gives Weather Ball's power in sun, and Gen 4 Thick Fat now lowers the damage by the same amount as the games.
- Look and feel: round 50 of the real-window pictures of the Library, Collection, Tools and Settings screens in Dark and Light at 1100 px and Dark at 1280 px.

## 1.71.0 (Damage calculator counts special moves, look and feel round 49)

- Game page: the "Last save" place now keeps its apostrophes, so it reads "Littleroot Town - Brendan's House - 1F" instead of "Brendans House".
- Damage calculator (Gen 5 to 7 games): Foul Play now uses the foe's Attack, and Psyshock, Psystrike and Secret Sword hit the foe's Defence, as in the games. The card says when your own Attack stage is not counted for Foul Play.
- Battle conditions (Comfort feature, every control starts clear; Classic never shows it; Gen 4 to 7 games): with a weather set, Weather Ball changes type and doubles its power, and Solar Beam (and Solar Blade in Gen 7) does half damage in rain or sandstorm. Chip Away and Sacred Sword (from Gen 5) and Darkest Lariat (Gen 7) ignore the foe's stat stage.
- Count abilities and items (Comfort feature, off by default; Classic never shows it): Acrobatics doubles its power when your Pokémon holds no item (Gen 5 to 7), and Knock Off does 1.5 times the damage when "Foe holds" names an item (Gen 6 and 7). The card says when it cannot know, such as a foe whose item is not set.
- Look and feel: round 49 of the real-window pictures of the Team and Save screens in Dark and Light at 1100 px and Dark at 1280 px.

## 1.70.0 (Damage calculator foe's held item and more abilities, look and feel round 48)

- Collection and Vault: the box arrows are now round buttons with a clear chevron, matching the rest of the app, and the Vault's next-box arrow keeps its edge in Dark.
- Count abilities and items (Comfort feature, off by default; Classic never shows it; Gen 4 to 7 games): the Damage calculator now counts type-boosting items and plates, Muscle Band, Wise Glasses, Sniper and Tinted Lens on your side, and Filter, Solid Rock and Multiscale on the foe's side. A new "Foe holds" pick sets Eviolite or Assault Vest for the foe (Gen 5 to 7; Assault Vest from Gen 6), and a "Foe at full HP" box appears for a foe with Multiscale.
- Damage calculator: the card says when Eviolite does nothing because the foe cannot evolve, and names the few Gen 4 cases it still leaves out (Sniper, and Technician with a power item).
- Look and feel: round 48 of the real-window pictures of the Collection and Vault screens in Dark and Light at 1100 px and Dark at 1280 px.

## 1.69.0 (Damage calculator defender stat stages and weather abilities, look and feel round 47)

- Battle conditions (Comfort feature, every control starts clear; Classic never shows it; Gen 4 to 7 games): the row now sets the foe's stat stage from -6 to +6 beside the attacker's (Defence for physical moves, Special Defence for special ones; a critical hit ignores a raised stage and keeps a lowered one). It also counts Unaware, Simple (Gen 4), Solar Power, Flower Gift, Sand Force (from Gen 5), Cloud Nine and Air Lock, and Marvel Scale through a new "Foe has a status problem" box that shows only when the foe has Marvel Scale. The card now names these when they apply and no longer says the foe's stat changes are not counted.
- Damage calculator: the Battle conditions label names the stage range and how to step it (wheel or arrows), the card says "no weather or stat changes set" when abilities and items are counted and no condition is set, and the conditions note names only the conditions that apply to the move.
- Look and feel: round 47 of the real-window pictures of the Tools and Reference screens in Dark and Light at 1100 px and Dark at 1280 px.

## 1.68.0 (Damage calculator battle conditions, bigger 3DS cover icons, look and feel round 46)

- Battle conditions (Comfort feature, every control starts clear; Classic never shows it; Gen 4 to 7 games): a new row in the Damage calculator sets the weather (sun, rain or sandstorm), an attacker that is burned, Reflect or Light Screen on the defender's side, and the attacker's stat stage from -6 to +6. Sandstorm raises a Rock defender's Special Defence, Guts and Facade (from Gen 6) are not halved by a burn, and the row hides for Gen 1 to 3 games, where it changes nothing.
- Damage calculator: a counted Levitate no longer stops Thousand Arrows, the card names Mold Breaker-type abilities and Gravity as not counted, and the defender line shows only its ability, since defender items are not counted.
- Library: a 3DS game with no cover picture now shows its console icon twice as large on covers 120 px wide or more, the usual size in an 1100 px window (smaller covers keep the old size), so the cover no longer looks empty.
- Look and feel: round 46 of the real-window pictures of the Library and Hub screens in Dark and Light at 1100 px and Dark at 1280 px.

## 1.67.0 (Damage calculator counts abilities, items and critical hits, look and feel round 45)

- Count abilities and items (Comfort feature, off by default; Classic never shows it; Gen 4 to 7 games): a new switch in the Damage calculator counts the attacker's Adaptability, Huge Power, Pure Power and Technician, its Choice Band, Choice Specs, Life Orb and Expert Belt (Gen 5 to 7), and the defender's Levitate and Thick Fat. Each move also shows its critical-hit damage, and the card names what it counted. Everything else (other abilities and items, weather, stat changes) is still named as not counted.
- Damage calculator: Pokémon with forms (Alolan Raichu, Giratina Origin and others) now use their own types and stats, a multi-hit move says it counts one hit again, and a Gen 5 Pokémon picked from your saves now loads as the attacker (it silently did nothing before).
- Settings: the section menu on the left stays in view while you scroll a long page.
- Library care: the backup list and Restore button stay hidden until the folder holds a backup, instead of showing an empty box.
- Look and feel: round 45 of the real-window pictures of the Tools and Settings screens in Dark and Light at 1100 px and Dark at 1280 px. Breeding and Compare list rows now keep the icon space like the other lists.

## 1.66.0 (Damage calculator for Gen 4 to 7, tidier lists and buttons, look and feel round 44)

- Damage calculator for Gens 4 to 7 (Comfort feature; Classic never shows it): the calculator and its "Try a move" box now work for Gen 4, 5, 6 and 7 games, not just Gen 1 to 3. It uses each generation's own damage rules and says plainly what it does not count: critical hits, abilities, held items, weather and stat changes, and in Gen 7 Z-moves and Mega forms. A status move, or one whose power varies, says so instead of giving a number.
- Lists: rows with no picture now keep the same icon space as rows with one, so names line up in Friendship, Evolve, Breeding, Duplicates and the other lists.
- Buttons: the small buttons across the app are one rounded 32 px style, and the Screenshots bar no longer sits against its subtitle.
- Look and feel: round 44 of the real-window pictures of the Collection and Reference screens in Dark and Light at 1100 px and Dark at 1280 px.

## 1.65.0 (Damage calculator picks a move for you, move lists line up, look and feel round 43)

- Try a move (Comfort feature; Classic never shows it; Gen 1 to 3 games): at the end of the Damage calculator, type a move's name and the power comes from that game's own move table. A move that came after Gen 3 says so instead of guessing; a move with no fixed power (status or variable moves) says that and leaves the power for you to type. A power you type over the filled one stays until you change the move.
- Move lists: each row is now only as tall as its own three moves, so a short row no longer takes the height of the tallest one.
- Damage calculator: before anything is picked, the result card says what it will show instead of sitting empty.
- Look and feel: round 43 of the real-window pictures of the Team and Save screens in Dark and Light at 1100 px and Dark at 1280 px.

## 1.64.0 (Move power and accuracy in every generation, search results scroll into view, look and feel round 42)

- Move power and accuracy (Comfort features on the Reference card; Classic never shows them; Gens 1 to 7): the move lists (what a Pokémon learns, TMs and tutors) now show each move's power and accuracy beside its type and PP, such as "Pow 35 · Acc 95 · 35 PP". Accuracy has its own switch and only shows while "move type, power and PP" is on. The numbers come from the games themselves, so a move that changed between games shows the value of the game you picked.
- Search and console buttons: after you search the Library or pick a console button, the page scrolls so the first results are on screen instead of sitting below the banner. Library, Collection and Tools were also re-checked in Dark and Light at 1100 px and 1280 px.
- Move lists: a long line of move facts no longer runs into the next column, and the move's name and details line up at the top of each cell.
- Battle helper (Gen 1): four moves now use the power Red itself has, so damage ranges are corrected: Wing Attack 35, Double-Edge 100, Bite 60 (a Normal move) and Dig 100.

## 1.63.0 (Battle helper in trainer battles, look and feel round 41)

- Battle helper in trainer battles (Helper feature, off by default, never shown to Classic players; Gen 1 to 3 games): the helper now reads the Pokémon the other trainer has out right now, not only wild ones, and shows each of your lead's moves with its type multiplier and damage range against it. Link battles are not read. Checked live on Red in a wild battle; a real trainer battle has not been watched yet.
- Look and feel: round 41 of the real-window pictures of the Team and Save screens in Dark and Light at 1100 px. Words that stand in for a number ("Not stored", "not recorded", "no play") now use a word-sized style instead of the big number style, the Item finder's notes sit in their own titled card, and the Trainer card's rows end flush with the card.

## 1.62.0 (Pin a finder search, Save the finder list as a CSV file, switches line up on the Reference card)

- Pin a search (Comfort feature; Classic never shows it): a small star beside each Recent search chip keeps that search. Up to three pinned searches stay on the row even when newer searches push the oldest of the other five out. Click the star again to let it go.
- Save as CSV (Comfort feature; Classic never shows it): a button beside Copy list on the finder saves the whole list as a spreadsheet file you choose, with the sorted number as a column.
- Reference card and Run recipes: the "Show where it evolves" and "Show the nature chart" switches, and the rule switch in Run recipes, now end exactly on the card's right edge.
- Steady polish: every Reference page and Settings section was checked again in Dark and Light at 1100 px.

## 1.61.0 (Copy list and recent searches on the finder, Vault buttons line up, look and feel round 39; includes 1.60.0)

- Copy list (Comfort feature; Classic never shows it): a button at the right end of the finder's summary line copies the whole list to the clipboard, one name per line in the order shown, with the sorted number after a dot. Filters (second type, sort, at least, at most) are applied; the button then reads "Copied" until the list changes.
- Recent searches (Comfort feature; Classic never shows it): the last five finder searches (kind, choice and sort) show as chips under the finder; click one to run it again. They are remembered between sessions.
- Vault: the action buttons share one icon column, so the icons no longer sit at ragged positions.
- Look and feel: round 39 of the real-window pictures of the Vault and the Link Table and Room screens in Dark and Light at 1100 px.
- This release also carries everything of 1.60.0, which was built but never published (see the next entry).

## 1.60.0 (never published, shipped inside 1.61.0: Find by both types, Save compare fits long titles, look and feel round 38)

- Find by both types (Comfort features; Classic never shows it; every generation): the Type finder has a second Type box on its own row. Pick two types, such as Water and Flying, and the list keeps only the Pokémon that have both, and the summary names the pair. Pick the same type twice and you get the single-type list.
- Save compare: the Game box has its own full-width row, so a long title such as "Pokémon HeartGold Version" is no longer cut off, and an older-copy box with nothing in it now says "No older copy yet".
- Pages remember where you were: going Back to a hub, or returning from Play, puts the page at the spot you left; any other page opens at its top.
- Look and feel: round 38 of the real-window pictures of the Team builder, Trainer card, Transfer, Item finder, Journal, Save compare and Game pages in Dark and Light at 1100 px.

## 1.59.0 (Find by held item, EVs given and type matchup, pages open at the top, look and feel round 37)

- Find by held item (Comfort features; Classic never shows it; Generations 2 to 7): "Find by" has a new choice, Held item. Pick an item such as Leftovers and the list shows every Pokémon that may hold it in the wild. Generations 3 to 7 show the chance (50%, 5% or 100%) on each button; Generation 2 shows names only.
- Find by EVs given (Comfort features; Classic never shows it; Generations 3 to 7): pick a choice such as "2 Sp. Atk" and the list shows every Pokémon that gives it. A Pokémon that gives two stats shows its whole yield beside its name. Generations 1 and 2 give stat experience instead, so they have no such choice.
- Find by type matchup (Comfort features; Classic never shows it; every generation): pick a choice such as Weak to Ice, Resists Fire or Immune to Ground, and the list shows every Pokémon with that matchup, with the damage multiplier beside its name (none for Immune). Abilities are not counted, and the summary line says so.
- Pages open at their top: moving from a scrolled page to Settings, or between Settings sections, no longer leaves you half-way down, so the section title always shows.
- Look and feel: round 37 of the real-window pictures of the Library, the Collection and Tools hubs and every Settings section in Dark and Light at 1100 px.

## 1.58.0 (Wild held items, Find by growth rate, gender and egg cycles, look and feel round 36)

- Wild held items (Comfort features; Classic never shows it; Generations 2 to 7): the Pokémon card has a "Held items" section: "Wild ones may hold" with the item names from the game's generation. Generations 3 to 7 also show the usual chances (50% and 5%); Generation 2 shows names only because its chances differ.
- Find by growth rate, gender or egg cycles (Comfort features; Classic never shows it): "Find by" has three new choices. Pick Slow growth, Always female or 6 to 10 egg cycles and the list shows every Pokémon of the game's generation in that group, with its icon. Gender and egg cycles start at Generation 2, which is where the games first have them.
- Evolution has its own titled section on the card, one line per evolution, so a long family reads at a glance.
- Look and feel: round 36 of the real-window pictures of the card sections (stats, moves, evolution, breeding) in Dark and Light at 1100 px.

## 1.57.0 (Species icons on the finder, "At most", catch rate and base experience as stat choices, look and feel round 35)

- Species icons (Comfort features; Classic never shows it): every Find by list button and the Name search results show the Pokémon's icon from your own game, with the name beside it. Games without a readable icon set keep the text-only buttons.
- "At most" (Comfort features; Classic never shows it): the stat row under the finder has an "At most" box beside "At least", so "Speed at most 50" and "Speed at least 30" work together. The list keeps the order you chose to sort by.
- Catch rate and Base exp: both are now choices for the finder's sort list and for the At least and At most rows, using the values already on the card. When the sorted stat is not the one you limited by, the summary says which number the buttons show.
- Look and feel: round 35 of the real-window pictures; the finder rows keep their grid in Dark and Light at 1100 px.

## 1.56.0 (Find by evolution, a stat minimum, type chips on move facts, look and feel round 34)

- Find by evolution (Comfort features; Classic never shows it): "Find by" has a new choice, Evolution. Pick Level, Stone or item, Trade, Friendship or Other (only the ways the game has: Generation 1 has no Friendship) and the list shows every Pokémon of the game's generation that evolves that way, with what it becomes ("Kadabra (Alakazam by trade)"). A Pokémon with several branches of one way says "3 ways". It follows the Spoilers switch like the Move choice.
- A stat minimum (Comfort features; Classic never shows it): under the finder, pick a stat and a minimum ("Speed at least 100") to keep only the Pokémon at or above it, in the order you chose to sort by. "Any stat" turns it off. Generation 1 uses Special.
- Move facts on the TM, HM and tutor lists: each move shows its type, power (Generations 1 to 3) and PP under its name, like the level-up moves already did.
- Type chips: the type in a move's facts line is the same coloured pill as Weak to and resists, with power and PP beside it in small text.
- Spoilers: the Move choice of "Find by" is hidden while the card says Spoilers hidden, because who learns what is a spoiler.
- Look and feel: the finder's sort choice has a "Sort by" label and the finder rows line up on one grid.

## 1.55.0 (Sort the finder, who learns a move, and move facts on the Pokémon reference card, look and feel round 33)

- Who learns this move (Comfort features; Classic never shows it): "Find by" has a new choice, Move. Pick a move and the list shows every Pokémon of the game's generation that learns it, tagged level-up, TM or tutor, or egg (Generation 1 has no egg moves). A long list shows 48 and a "Show all" button.
- Sort the list (Comfort features; Classic never shows it): once a Find by list has two or more Pokémon, a "Sort the list by" choice orders it by base stat total, HP, Attack, Defense, Sp. Atk, Sp. Def or Speed, highest first, and each button shows its value ("Rayquaza · 680"). Generation 1 has one Special stat.
- Move facts (Comfort features; Classic never shows it): each level-up move on the card shows its type, power (Generations 1 to 3) and PP under its name ("Normal · Pow 35 · 35 PP"). Moves a generation does not have show nothing, and accuracy is not shown yet.

## 1.54.0 (Find by type, ability or egg group, natures, base experience and friendship on the Pokémon reference card, look and feel round 32)

- Find by (Comfort features; Classic never shows it): under the reference search box, pick Type, Ability or Egg group and a value to list every Pokémon of the game's own generation that has it ("28 Pokémon with the Fire type"). Kinds a generation lacks are not offered. A long list shows 48 and a "Show all" button.
- Natures (Comfort features; Classic never shows it; Generations 3 to 7): the card has a "Suggested natures" line and a chart of the 25 natures with what each raises, lowers, likes and dislikes. The chart is closed until you open it.
- Training: two more rows, the base experience the species gives and the friendship it starts with (Generation 1 has no friendship, so only the first).
- Look and feel: the nature chart's header is bold and its columns are wider apart.

## 1.53.0 (Training, abilities and breeding facts on the Pokémon reference card, look and feel round 31)

- Training (Comfort features; Classic never shows it): the Pokémon reference card shows the species' growth rate, the experience needed to reach Level 50 and Level 100, and the EVs it gives when defeated. Each game uses its own generation's table (for example Blissey gives 2 HP EVs in Generation 3 and 3 HP from Generation 4); Generations 1 and 2 show the stat experience it gives instead.
- Abilities (Comfort features; Classic never shows it): the card lists Ability 1, Ability 2 and the Hidden ability (Generation 5 and later) for the game's own generation. Generations 1 and 2 have no abilities, so they show no section.
- Breeding (Comfort features; Classic never shows it): the card shows the gender ratio (or genderless), the egg groups, and the egg cycles with the steps range. An Undiscovered species reads "Undiscovered (cannot breed)".
- Look and feel: the Abilities, Training and Breeding tables share one label column, so every value starts at the same left edge.

## 1.52.0 (Weak to and resists, team speed order, stats at Lv 50 and 100, look and feel round 30)

- Weak to and resists (Comfort features; Classic never shows it): under the stats grid, the Pokémon reference card shows the types that hit the species super-effectively (x2, x4) and the types it resists or is immune to, as the shared type pills. It uses the type chart of the species' own generation, so there is no Fairy before Generation 6.
- Team speed order (Comfort features; Classic never shows it): the Team builder report lists your team from fastest to slowest and says in one line who outspeeds whom, marking ties. It uses each Pokémon's real Speed stat when every member has one, and base Speed otherwise, never a mix of the two.
- Stats at Level 50 and 100 (Comfort features; Classic never shows it): the Pokémon reference card shows each stat's lowest and highest value at Level 50 and Level 100 (no EVs, 0 IVs and a hindering nature lowest; 252 EVs, 31 IVs and a helping nature highest). Generations 1 and 2 use their own formula with DVs and stat experience.
- Look and feel: the Level-stats hint now fits one line, and the new sections reuse the card's type, spacing and bar styles.

## 1.51.0 (Team move coverage, Characteristic, catch odds, look and feel round 29)

- Team move coverage (Comfort features; Classic never shows it): the Team builder report shows which types your six Pokémon's chosen moves hit super-effectively and which types nothing on the team hits well, in one section. Gen 1 to 3 moves are counted; a newer move is not, and the card says so.
- Characteristic (Comfort features; Classic never shows it): on Gen 4 and newer, a Vault Pokémon's Stats card shows its Characteristic line (for example "Sturdy body"), worked out from its highest IV the way the game does.
- Catch odds (Comfort features; Classic never shows it): the Pokémon reference card shows the chance per throw of a Poké Ball, Great Ball and Ultra Ball at full health, at 1 HP and at 1 HP asleep, with a bar for each chance. Generations 1 to 4 use the games' own catch rule; for Generations 5 to 7 the card shows only the species' catch rate.
- Where it came from now says "Event or gift" instead of "Event" for Generation 3 to 5 Pokémon, because the game's flag also marks some in-game gifts and static legendaries. A chip too wide for its row in a wrapped list now shrinks to fit instead of spilling out.
- Look and feel: the two team-coverage lists became one section, and every catch chance has a thin bar so balls and states compare at a glance.

## 1.50.0 (Ability card, where it came from, team picture, look and feel round 28)

- Ability card (Comfort features; Classic never shows it): a Vault Pokémon's page shows its ability, whether it is the hidden one, the species' other abilities and what an Ability Capsule would change.
- Where it came from (Comfort features; Classic never shows it): a Vault Pokémon's page shows where and at what level it was met, its ball, the game it came from, and whether it arrived through Pal Park, Poké Transfer, the Pokéwalker or an event.
- Team picture (Comfort features; Classic never shows it): save a picture of a team from the Team builder, or of a game's party from its page's Options menu, as a PNG to share. Tallgrass asks where to save it and never overwrites a picture.
- Hyper Training is now shown only for Gen 7 Pokémon, and the Game page's cover art stays clear of a status line that appears later.
- Look and feel: team pictures use darker tiles with easier-to-read text and a 2 x 2 layout for four Pokémon, the Collection grid and Vault boxes line up with the card edges, empty Vault slots are easier to see in the light theme, and the Event gallery's filter fills its row with a slimmer list scrollbar.

## 1.49.0 (Hyper Training, starred Pokémon, Move reminder, Platinum Battle Frontier, look and feel round 27)

- Hyper Training (Comfort features; Classic never shows it): a Gen 7 Pokémon's Stats card marks the IVs that are hyper trained, shows the stat they give, and names which stats a Bottle Cap could still lift.
- Starred Pokémon (Comfort features; Classic never shows it): star the Pokémon you want to keep in the Vault, see the star in the grid and list, and filter on "Starred only". Stars live in Tallgrass's own Vault file, never in a save.
- Move reminder (Comfort features; Classic never shows it): a Vault Pokémon's page lists moves it could still learn or relearn by level-up, TM, tutor or egg that it does not know. Machines and tutors use the generation's stand-in game, and the page says so.
- Battle records now read the Platinum Battle Frontier streaks (Tower, Factory, Castle and Arcade). HeartGold and SoulSilver are not read yet because their layout could not be confirmed.
- Look and feel: the Game page's cover art sits clear of the title with a faded lower edge, icons in Vault and Team builder rows line up at larger text sizes, the Battle records card is higher on the page, Box tidy shows one main button at a time, and type chips sit on the spacing grid.

## 1.48.0 (Box tidy, events received, Battle Frontier records, look and feel round 26)

- Box tidy (Comfort features; Classic never shows it): the Vault has a "Tidy boxes" button that sorts a Gen 3 to 5 save's boxes by Pokédex number, name or level. You see the new order beside the old one first, nothing is written until you confirm, a backup is made before the change and Undo puts the save back exactly.
- Events received (Comfort features; Classic never shows it): the Event gallery marks each event your DS save has already received, or that is still waiting in a gift slot, with a count at the top.
- Battle records (Comfort features; Classic never shows it): an Emerald game page shows your best and current Battle Frontier streaks for each facility and the silver and gold symbols you have earned.
- Look and feel: the Vault's boxes fit inside their card, the Event gallery pickers sit in one row so the list starts higher, EV bars are thicker, a picked chip shows in the accent colour, Find and Chain egg move chips look different, and the Vault's side buttons carry icons.

## 1.47.0 (EV planner, Stats card, egg move planner, Gen 6 and 7 pair finder, ribbon art, look and feel round 25)

- EV planner (Comfort features; Classic never shows it): Collection > EV planner shows a Pokémon's effort values per stat out of 252 and in total out of 510, what is left to earn, and which wild Pokémon give the missing stat (Emerald, Ruby, Sapphire, FireRed and LeafGreen routes; example species for Gen 4 to 7).
- Stats card (Comfort features; Classic never shows it): picking a Pokémon in the Vault shows each stat at its level, its IV, the range its IVs allow and a Max, Good or Low verdict.
- Egg move planner (Comfort features; Classic never shows it): for the breeding goal's species, the Breeding page lists its egg moves and which of your Pokémon could pass each one on, marked Ready, Level up, Find or Chain.
- Breeding pair finder now covers X and Y, Omega Ruby and Alpha Sapphire, Sun and Moon, and Ultra Sun and Ultra Moon, with Destiny Knot passing 5 IVs and the egg's ball and hidden ability rules of each generation.
- Ribbon art: in Pokémon Platinum, the Vault ribbon checklist shows each ribbon's own picture from your game; other games keep the coloured rosette.
- Fixes from the 1.46 review: Showdown import marks a held item the chosen game does not have as not legal, and the Breeding pair finder ranks pairs without holding up the page.
- Look and feel: Stats bars read as an IV out of 31, the Vault names the game a Pokémon came from by its title, and the Experimental tag on Tools cards sits top right so titles line up.

## 1.46.0 (Showdown import, breeding pair finder, forms collection, ribbon marks, look and feel round 24)

- Showdown import (Comfort features; Classic never shows it): Collection > Team builder has an "Import Showdown text" card. Paste a team in Pokémon Showdown format and get each set back (species, moves, EVs, nature, item) with a legality note for the chosen game; a set that cannot be read says why.
- Breeding pair finder (Comfort features; Classic never shows it): on the Breeding page, a goal ranks pairs of Pokémon you own (saves and the Vault) by the chance an egg inherits the IVs you want, with the power item and Everstone to hold. Gen 3 to 5 games; Gen 6 and later say "not covered yet".
- Forms collection (Comfort features; Classic never shows it): Living Dex has a Forms list. Each species with alternate forms (Unown letters, Burmy cloaks, Deerling seasons, Gen 7 regional forms) shows a chip per form, marked when you own it.
- Ribbon marks: every ribbon on the Vault ribbon checklist carries a rosette tinted by kind (contest colours, league, battle, memento, event).
- Ball art: the Dream Ball shows its icon from your own Gen 5 game; ball names keep one icon column so rows line up.
- Fixes from the 1.45 review: the Link Room cable icon sits on the cartridges' centre line, Light theme Battle and Wi-Fi pills have an edge, Settings > Library rows read as titles, ball art loads without holding up other icons, Find duplicates says which two copies it compares, and spacing follows the 4 px grid everywhere (a new check keeps it there).
- Look and feel: back links sit on the title edge, High contrast drops the coloured wash (also in TV mode), empty pages share one full-width card with their own mark, tool card titles fit on one line, Library covers fill their slot without cropping, and Breeding pair rows keep one height.

## 1.45.0 (Friendship, compare two Pokemon, daycare card, ribbon checklist, ball art, look and feel round 23)

- Friendship tracker (Comfort features; Classic never shows it): Collection > Friendship lists the Pokemon in your saves and the Vault that are ready to evolve by friendship, still growing, at the maximum of 255, and everyone else, each with a bar. Gen 2 friendship evolutions are now found by Ready to evolve too.
- Compare two Pokemon (Comfort features; Classic never shows it): Vault > Compare two puts any two Pokemon from your saves or the Vault side by side, species, nature, IVs, EVs, moves and ribbons, with the differences marked. Each group in Find duplicates links straight into it.
- Daycare card (Comfort features; Classic never shows it): the Breeding page shows who is in the daycare in each Gen 2 to 4 save, the levels they have gained, whether an egg is waiting and the likely egg species.
- Ribbon checklist (Comfort features; Classic never shows it): pick a Gen 3 or later Pokemon in the Vault to see the ribbons it holds and the ones it can still earn, each with a short line on how.
- Ball art: Ball collection shows the real ball icons from your own game files (Gen 3 and the Gen 4 DS games, including Apricorn balls); a ball with no matching game stays as text. Nothing is downloaded.
- Look and feel: the Vault buttons and preview panel line up with the cards, Collection box names shrink to fit instead of being cut off, Home news ends at a whole sentence part, and the Daycare card shows one plate per game with level chips.

## 1.44.0 (Duplicate finder, ready to evolve, ball collection, look and feel round 22)

- Find duplicates (Comfort features; Classic never shows it): Collection > Vault has a "Find duplicates" button. It lists Pokemon that appear more than once across your saves and the Vault (same species, original trainer, trainer ID and IVs) and where each copy lives. It only reads; nothing is deleted or merged.
- Ready to evolve (Comfort features; Classic never shows it): a Collection page lists Pokemon that have reached their evolution level, with forms and branching species handled per game. Stone, trade and friendship evolutions show what they still need instead of "ready", and Gen 1 stones now carry their right names.
- Ball collection (Comfort features; Classic never shows it): a Collection page groups your Gen 3 and later Pokemon by the ball each one was caught in, Poke, Great, Ultra and Master Ball first, with each species' box icon. Game Boy Pokemon count as "no ball". All three pages are in Quick jump.
- Fixes from the 1.43 review: Pokemon icons that are not decoded yet load off the screen thread, the breeding goal is saved once you stop typing instead of on every key, Comfort-only pages can never be reached from Classic, the reference card shows one "Move tutors" heading with the source game in a chip, and Team builder no longer leaves a gap under Saved teams.
- Look and feel: hub card titles wrap instead of being cut off, Team builder rows show box icons, the Vault keeps one bright action and hides its tools while it is empty, the chosen style card and theme pack stand out in the Light theme, and notices (toasts) have a clear edge over game covers.

## 1.43.0 (TMs and tutors, printable Living Dex, breeding tracker, look and feel round 21)

- TMs, HMs and tutors (Comfort features; Classic never shows them): the Pokemon reference card has a "TMs and tutors" section listing the TM, HM and tutor moves the species can learn in the chosen game, and Collection > Team builder has "Who can learn a move": pick a TM, HM or tutor move and see which of your Pokemon can take it.
- Printable Living Dex (Comfort features, in the Want list section): a button writes one HTML page to a local file and opens it in your browser. It prints on two A4 sheets with tick boxes, grouped by generation, with what you have and want marked.
- Breeding project tracker (Comfort features; Classic never shows it): Collection > Breeding. Set a goal (nature and the IVs you want) and see which Pokemon in your saves and the Vault are closest, and what each one is missing. It only reads; nothing is bred or edited for you.
- Vault filters: in a Vault of Game Boy Pokemon only, the greyed filters fold into one line, and a Pokerus filter now says why Gen 1 Pokemon are hidden. The Today card reads your saves in the background so Home opens at once, and the have and want list exports are written safely, so a failed second file no longer leaves a half pair.
- Look and feel: Vault empty states and the game page's sections share one plain look, the reference card lines up its learn lists in three columns, the Breeding and Who-can-learn rows show Pokemon icons (also for zipped Gen 3 games), a switched-off switch's label is readable in the Light theme, and in the Light theme secondary buttons (such as Reset to classic) and the Filter toggle now have an edge, so they no longer look like bare text.

## 1.42.0 (Vault filters, have and want list, Today card, look and feel round 20)

- Vault filters (Comfort features; Classic never shows them): when the Vault holds Pokemon, a Filter block above the list narrows it by Pokerus (none, carrying, cured), Hidden Power type and ribbon count (n or more). A filter that none of the listed Pokemon's games record is greyed with the reason, never guessed; a set filter hides Pokemon from games that do not record it. Clear filters resets all three.
- Have and want list (Comfort features, same as the Dex planner; Classic never shows it): Collection > Living Dex > Counts has a Want list. Type a name or number to mark a species wanted, press the cross on its lit pill to take it off; the list is saved in your library folder at once. "Export have and want list" writes a spreadsheet (CSV) and a text file to your library's Exports folder; nothing is uploaded.
- Today card (Settings > Play, off by default, greyed in Classic): Home shows a "Today" card under the top banner with what is due now: the welcome-back line for your last game (after 3 or more days away), eggs in your party (Gen 2-4), ripe berries (Ruby, Sapphire, Emerald) and today's weekday events. With nothing due there is no card.
- The taskbar and Alt-Tab now show the window's title (it was blank).
- Look and feel: the Dark type pill is readable on the Dark theme, folded sections use the small pill title and no longer leave a tall gap when closed, and a chosen chip in the Light theme now carries the accent edge so you can tell it is chosen.

## 1.41.0 (Where do I find it, team report card, look and feel round 19)

- Where do I find it (Comfort features; Classic never shows it): Collection > Living Dex has a Find chip beside Counts; type a species to see where it is caught in your games and which of your saves already have it.
- Team report card (Comfort features; Classic never shows it): Collection > Team builder shows a Report card under the team. One line names the type most of your team is weak to and who resists it, then the shared weaknesses and the types nothing on your team hits hard, using the type chart of your team's newest game.
- Look and feel: the chosen row in every list is a soft rounded highlight instead of a solid bar, the species finder's matches are round pills with the shown one lit, and the report card's weakness lines all start at the same place.

## 1.40.0 (Know your opponent, missing TMs and key items, look and feel round 18)

- Know your opponent (Settings > Play, off in Classic): on the Game page of Red, Blue, Yellow, Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed and LeafGreen, a block under the Next goal card names your next gym leader or champion. Their team stays hidden until you press "Show their team": then you see each Pokemon's level and types, which of your team hits it hardest by type, and who should stay out. Types only, moves are not looked at.
- Missing TMs and key items (Settings > Play, off in Classic): on the Game page of the same eleven games, a card counts the TMs, HMs and key items in your bag and PC and lists the rest. A used TM is shown as "not in bag", never as missing, and items you can lose for good are marked "can be missed" with the reason.
- Look and feel: the Missing TMs and key items card folds the long TM list behind a "Show the TMs" button, and the Know your opponent note and the Macro hint no longer leave a single word or a split example on their own line.

## 1.39.0 (Weekday events, legendary checklist, look and feel round 17)

- Weekday events (Settings > Play, off in Classic): on the Game page of Gold, Silver, Crystal, HeartGold and SoulSilver, a card says "Today is <weekday>" and lists that day's events (for example the Bug-Catching Contest). Gold, Silver and Crystal follow the game's own clock; DS games follow your PC's day. Hacks and other games get no card.
- Legendary checklist (Settings > Play, off in Classic): on the Game page of Red, Blue, Yellow, Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed, LeafGreen, Diamond, Pearl, Platinum, HeartGold and SoulSilver, a card shows "<n> of <total> caught" for the legendaries and one-time encounters, with the town only. It reads your newest save, and a trade also ticks an entry. With no readable save it says so instead of guessing.
- Look and feel: the empty Vault notice is centred, and three Game-page hints no longer leave a single word on its own line.

## 1.38.0 (Session summary, welcome-back card, Vault export, look and feel round 16)

- Session summary (Settings > Play, off in Classic): when you close a game, a small card shows how long you played and, for Game Boy to Game Boy Advance games, the milestones you reached and the battles you won or lost. If a figure cannot be read it is left out, never guessed; with nothing else it shows the time alone. Enter or Esc closes it.
- Welcome back (Settings > Play, off in Classic): open a game you have not played for a few days (3 days) and its page shows a card with the last three recap lines, your next goal and any challenge in progress. It hides itself when there is nothing true to show.
- Vault > Export list (CSV) (off in Classic): writes every Pokemon in the Vault to a spreadsheet file in your library's Exports folder (species, level, nature, ability, IVs, ball, shiny, OT, game). Excel-safe accents; nothing is uploaded. The file was checked by bytes and tests, not opened in Excel.
- Look and feel: the Vault export answer sits under its button, the Welcome back card sits on the same plate as its neighbours, and Hack health no longer leaves a blank line.

## 1.37.0 (Berry timers, look and feel round 15)

- Berry timers (Settings > Play, off by default and off in Classic): on the own page of Ruby, Sapphire and Emerald, a card under the game clock lists the berries you have planted and when each is ripe, soonest first. Times count from the moment the save file was written, and the card says so. A tree it cannot time (an unknown berry, growth paused, or a clock that was never set) is never guessed: it is left out and counted. Not yet covered: FireRed, LeafGreen, Gold, Silver, Crystal (their trees are fixed or not traced) and Generation 4. The layout was checked against the game's source and hand-built saves, not against a real planted tree.
- Settings text lines are shorter and easier to read, the Collection shortcut buttons wrap into even rows, and the empty Collection card no longer leaves one word on its own line.

## 1.36.0 (Memory watch, battle recap, next-goal card)

- Backups you make by hand in Library care are never deleted by the automatic backup's "keep the last few" rule. Classic players see a short hint on how to turn automatic backup on. The item finder no longer trips on a damaged save, and two Players on one PC share the daily play-time limit correctly.
- Memory watch (Settings > Advanced, off in Classic): on each game's own page add up to 8 memory addresses with a name, and see them live on a new WATCH tab of the Party panel while you play; rows that just changed light up. Read-only: it never writes to the game or your save. Not for DS or 3DS games.
- Battle recap (Settings > Play, off by default and off in Classic): after each Game Boy to Game Boy Advance battle the Journal gets a line, who it was against, won, caught, got away or lost, how many of your team are still standing, and a faint "N fainted" note when someone fainted. It works from the party alone and gives no line rather than a wrong one (for example after you load a save state). Read-only; it never touches the game or your save.
- HeartGold and SoulSilver saves now count Johto and Kanto badges together (the Journey timeline and home badge row move on to Kanto once Johto is won), and the Memory watch lists are included in the library backup.
- Next goal (Settings > Play, off by default and off in Classic): a short card on each Game Boy to DS game's own page with the badges you hold, the town of the next gym, and which of your team know Cut, Surf and the other field moves. Everything is read from your newest save and nothing is guessed; games without a gym list show the badge count only, and a game with no save says so.

## 1.35.0 (Automatic backups, item finder, play-time limit)

- Settings > Library: an optional automatic library backup. Pick how often (in days), how many to keep and a folder; it runs when the app starts and when it closes. It is off until you switch it on, only ever deletes old "Tallgrass backup" folders in its own backup folder (so keep manual backups elsewhere), and refuses folders inside the library or in a cloud-synced folder. Library care shows the date of the last automatic backup.
- Collection > Item finder: type an item name and see which game, save, pocket and count holds it (bag and held items for Game Boy to 3DS games; PC item boxes for Generation 1 to 3). Read-only. The page says which saves it could not read and why. Off for Classic players.
- Settings > Play: an optional play-time limit ("bedtime") of 30 minutes to 3 hours, each time you play or each day. A pill warns 5 minutes ahead, then the game saves and closes cleanly. Off by default and for Classic players.
- The first-run helper opt-in is now a switch with a short hint, like the rest of Settings. Rumble and the on-screen keyboard moved from Display to Controls, and Controller setup and Save sync show a short status line.

## 1.34.0 (Input replay checks, look and feel round 14)

- Replaying a recording only shows the "this game reads the clock" note for games that really read it (Ruby, Sapphire, Emerald, Boktai, Game Boy Color games with a clock cart, DS and 3DS); Game Boy, other Game Boy Color and other Game Boy Advance games no longer get it.
- When a state load, rewind or reset cuts a recording short, a message now says so on screen ("Recording stopped: the game jumped in time"); what was recorded so far is kept and still replays.
- Replay was checked on real Game Boy Color (Crystal, 14 of 14 checkpoints) and Game Boy (Red, 15 of 15) games, and the cut-then-replay case on Crystal. Still not tried: Azahar (3DS) replay, and the rewind hold on a real game.
- Soul Link's on/off is now a switch like the rest of Tools and Settings, with a short line under it, instead of a checkbox with a long label.
- Settings > About: the "Tour and what's new" row now lines up with the rows beside it.
- The first-run "How do you like to play?" cards (and Settings > Play style) are shorter, so there is no blank band under the text.

## 1.33.0 (On-screen keyboard, input recording and replay, look and feel round 13)

- New On-screen keyboard (Settings > Display, "On-screen keyboard"; on by default only in TV mode, off in Classic): press A on a text box in the main window with a controller and a keyboard plate opens at the bottom. D-pad picks a key, A types, Y deletes, L/R flip Shift, B closes and puts you back in the box. Typing, caret, selection and the length limit work as with a real keyboard.
- A controller now works the Note and Cheat windows too: D-pad moves between the boxes and buttons, A on a box opens the on-screen keyboard (when it is on), A presses a button, B closes the keyboard and then cancels the window.
- Still not tried by hand: a real window with a real controller, an input method editor, and touch (the pictures and tests use the headless renderer).
- New input recording and replay (Comfort features only; recording and replay both refuse in Classic, a Nuzlocke and a challenge game, with a plain sentence): the Game page's Options menu has Play and record, Replay recording and Delete recording. One recording per game, saved next to the game file. A replay plays your button presses back and checks along the way that the game reached the same picture; it refuses with a plain sentence if the save or the game changed since you recorded. Recording stops at a state load or rewind.
- Greyed items in the Options menu now show why when you point at them (for example "No recording yet: use Play and record first.").
- Not offered for 3DS games yet (replay was checked on Game Boy Advance and DS cores only).
- Games that read the clock (every Pokemon game after Red, Blue and Yellow: berries, tides, day and night) can drift on replay because of the time of day rather than the buttons; the play report says so when a replay drifts.
- The Note and Cheat windows take controller input whenever a controller is connected, in Classic too (the on-screen keyboard itself stays off in Classic unless TV mode is on).
- Look and feel round 13: wrapped help sentences (Game page Notes, Cheat codes, Hack health, Pokemon reference, and the Transfer and Event gallery empty lines) now use the same 14/20 line height as every other hint, and the Collection "Nothing to count yet" card lines up with the card's left edge instead of floating in the middle.

## 1.32.0 (Type chart, Egg steps, Journal badges, look and feel round 12)

- In the game's pause menu, a new row "Type chart" (Comfort features; Classic never shows it): a card with the type chart for the game's generation (Gen 1 without Fairy, Steel and Dark; Gen 2-5 with Steel and Dark; Gen 6 and later with Fairy) and, when you open it during a battle, what the foe and your lead Pokemon are weak to and resist. It shows only what the live reader already knows, so out of battle it shows the chart alone. On a small window the chart drops away and the weakness lines stay.
- Still not tried by hand: a real battle (the check used a built-in demo foe and lead).
- In the game pause menu, a new row "Egg steps" (Comfort features; Classic never shows it; Game Boy Color and Advance Pokemon games): a card listing each egg in your party with the steps it still needs, shown as a range because the game hides how far into a step cycle you are (one cycle is 256 steps; the species is never shown). A party egg is no longer picked as your lead in the battle helpers.
- Still not tried by hand: a real egg in a real game (tests use built party data; DS games are not read live). The cycle length comes from Bulbapedia only, and Flame Body or Magma Armor in your party (which hatch eggs faster) is not counted, so the real wait can be shorter than the range.
- The Journal page has a new "Badges" card (13 badges, no account, nothing new tracked): First badge, Eight badges, Hall of Fame, Three champions, First shiny, Full party, Pokedex 50/100/150, Nuzlocke survived and 10/50/100 hours. Each earned badge shows its date and game; locked ones show how far you are.
- Still not tried by hand: the Pokedex badges with a real save (the pictures used seeded milestones; Pokedex counts come from the save's own Pokedex, so Gen 6-7 games add nothing there).
- Look and feel: on the Home page every Hack card now shows its chips and then its saved line on its own row; Settings Display's Reduce motion switch reads "Change pages instantly"; the Link Room couch mode is a switch like the ones in Settings; the Tools hub cards are shorter and their shadow is no longer cut off at the edge.
- Still not tried by hand: the hover look of the Tools cards, and a Hack card with three chips at the narrowest window.

## 1.31.0 (Clip capture, pause in background, break reminder, look and feel round 11)

- With Rewind on in a Game Boy, Game Boy Color or Game Boy Advance game, press C to save the last 15 seconds as a GIF in your Screenshots folder (about 40-120 KB, a short stall while it saves). Nothing happens with Rewind off (C is not a save-state key); DS and 3DS games have no clip.
- Still not tried by hand: a real keyboard press of C (the check scripted the key).

- In the game's pause menu, a new row "Pause in background" (Comfort features, off until you turn it on): the game and its sound hold while its window is behind another one or the screen is locked, and carry on when you come back; a small PAUSED badge shows meanwhile. A game you paused yourself stays paused, and it never acts in a Link Room session.
- Still not tried by hand: a real alt-tab, screen lock or minimise (only a second window opened by a script).
- In the game's pause menu, a new row "Break reminder" (Comfort features, Off, 30, 45, 60 or 90 minutes; off until you pick one): after that much play a small banner says "Time for a break?", and N snoozes it for 10 minutes. Time spent paused or in the background does not count, and it never acts in a Link Room session.
- The Journal page now shows "Last 7 days" with the time you played this week, in a row of five tiles.
- Still not tried by hand: a real 30 minutes of play (the check used a shortened timer).
- Look and feel: Settings Play style cards balance when there is an odd number of them, the Vault status no longer leaves a gap under its boxes, the Link Room cartridge strip shows each game's console accent, and body text on the Play style cards and empty states has the same line height as the hints around it. Settings switches have a little more air above them, and the Helpers hint sits above its switch like every other row.

## 1.30.0 (Sound controls, Link Room labels, look and feel round 10)

- Link Room: one chain icon for the whole link, cartridge cards show their console and generation instead of repeating the game name, buttons read "Start" and "Set up a tournament" instead of repeating their section heading, and the Controller button is boxed like the combos beside it.
- Speed check at 40 and 120 games: frame time stayed within budget in 6 of 6 runs; the memory climb seen in a long soak is a small cost per core load, not per frame. No code change.
- The macro key is now listed in the Player's key legend.
- In the game's pause menu, three new sound rows after Screenshot: "Volume" (all games, 0 to 100% in steps of 10), "This game's volume" (Same as all games, or its own level) and "Mute in background" (silences the game while its window is not in front). They show when Comfort features are on, or when any of them is not at its default.
- Look and feel: the Link Room's cartridge strip now lines up with the seat cards under it, and on a game's page "Set up for this game" starts its text where the boxes below it do.
- Still not tried by hand: "Mute in background" with a real second window in front, and by-ear loudness of the steps.

## 1.29.0 (Macros, look and feel round 9)

- Game page, "This game's controls and screen": a new "Macro" box where you type a short button sequence, such as A:4 wait:30 Down+A. In the game, press the \ key to run it and press \ again to stop. It is saved per game, runs only while you play, is switched off in Nuzlocke and challenge runs, and is hidden in Classic. There is no pause-menu entry for it yet.
- Game page: the Macro box stays in its own column and each hint has a little room below it.
- Vault: the empty page (no saves yet) has more room above its message.
- Couch tournament: a saved match id with a sign or a space in it can no longer be mistaken for another match.
- Still not tried by hand: the \ key on a non-US keyboard, a macro paused by a real Nuzlocke run, and the new Game page rows in High contrast.

## 1.28.0 (Tournament fixes, look and feel round 8)

- Couch tournament: a win on a walkover now says it was a walkover, a saved tournament that cannot be restored tells you so instead of staying silent, match ids with a sign or a space in a saved file are no longer taken for another match, and Withdraw is offered only to players still in.
- Link Room: the Link Table strip no longer keeps two empty lanes under the cartridges; they show only while a trade is crossing, so the page starts about 108 px higher.
- Tools: the four Connect cards sit two by two, and every Tools and Collection card is only as tall as its text needs.
- Couch tournament setup: a gap above the Add a player, Remove and Start buttons.
- Still not tried by hand: Withdraw on the real page, the new pages in High contrast, and real two-player matches from the tournament page.

## 1.27.0 (Couch tournament)

- Tools: a new "Couch tournament" page (Settings > Play comfort on; Link Room also has a button for it). Pick 3 to 8 players, see the bracket, and start each match in turn. Byes, walkovers, draws (replayed) and a withdrawn player are handled, and a wins table keeps the score. It is saved on this PC, so you can close Tallgrass and carry on later.
- The bracket page names every round (the last round now says Final), joins the rounds with connector lines and centres each match on the two that feed it.
- Game page: the Hack health findings are small outline word pills, so they read the same in every theme.
- Closing the window while "Also test start-up" runs now stops the test copy too, and the Auto-fire hint is shorter.
- Still not tried by hand: real two-player matches started from the tournament page, brackets of 3, 5 and 6 players by eye, and the new pages in High contrast.

## 1.26.0 (Hack health check, save state timeline, auto-fire and hold to run)

- Game page: a new "Hack health" card for ROM hacks (Settings > Play comfort on). "Check this hack" reads the file and tells you in plain words if it looks fine or what it needs; "Also test start-up" plays a scratch copy for a minute, so the hack and its saves are never touched.
- Game page: save states appear as a timeline, newest first, with a picture and a name such as "Route 104 · Treecko Lv 11 · 1 badge" for Gen 3 and Gen 4 games (Settings > Play comfort on). Other games show the time.
- Game page, "This game's controls and screen": new per-game "Auto-fire" (A, B, or both while held) and "Hold to run" (GBA, DS and 3DS games), both off by default and switched off in Nuzlocke and challenge runs.
- Game page and Home: the performance suggestion, the "New in this update" notes and the first-run tour read more clearly, with a filled Apply or Got it button and step bars in the tour.
- Still not tried by hand: names on new save states in a real play session, and the new card in High contrast.

## 1.25.0 (Accessibility, first-run tour and performance advisor)

- Home: new players get a 3-step tour (add your games, play your way, press Play) once after the first-run question; returning players get a "New in this update" card read from this changelog. Both can be dismissed, shown again from Settings, About and updates ("Show the tour", "Show what's new"), and switched off there ("Show the tour and what's new by themselves").

- Settings, Display: new "Windows 11 backdrop" switch (off by default) that lets the window ground take the colour of your Windows 11 wallpaper (Mica). It stays solid when Windows does not offer it, with Reduce motion, or with Windows high contrast.
- Settings, Display: new "Colour-blind-safe marks" switch (off by default). With it on, every Pokemon type chip also shows its own shape, party and Collection rings and discs show a two-letter code (Fire, Fighting, Flying and Fairy no longer all read "F"), and the party HP number gets a word (OK, Low, Critical). Takes effect on the next page you open.
- Collection: the type letters on owned and caught cells are now readable in the Light theme (they were pale yellow or ice on a light card).
- Settings, Display: new "High contrast" choice next to Dark and Light (Follow Windows also uses it when Windows contrast is on): black ground, white text, yellow focus. Every screen was checked for text at 4.5:1 or better; search-box hints and game-cover letters were fixed.

- Game page, "This game's controls and screen": two new per-game choices, both off by default. "One-handed play" moves every button the game needs onto one half of the keyboard or pad (left hand: WASD, Q/E, F/G; right hand: IJKL, U/O, Enter/Backspace) and the controls card shows it. "Hold to toggle" makes a tap on a button hold it down until you tap it again (a new direction replaces the old one; Start and Select stay a normal press). Neither changes the game, so both stay available under challenge rules.

- Game page: a new "Game performance" card (Settings > Play comfort on) reads the game's dropped-frame log and your PC, suggests one fix (DS 3D resolution or frame skip), and applies it for that game only on your click; Undo puts the old setting back. Not tried on a real slow PC.
- Switches that are turned on now dim on hover and press and show the same accent focus ring as other controls.

## 1.24.0 (Close-out and look and feel round 4)

- The search box in the tight top bar is wider (112 px instead of 84), so its text is no longer clipped on narrow windows.
- Settings, Play style: the three cards are the same height and have a visible edge.
- Tab or arrow focus on a very tall control scrolls it into view without jumping; the link session goodbye wait is now a tested setting (still 4 s by default).
- Form pages lay their cards out in columns only where they were meant to; design notes for track bodies, row heads and wire steps were added to the design system guide.
- Still not tried by hand: a real controller, hover states and Team builder with real Pokemon.

## 1.23.0 (Look and feel round 3)

- Every page past Play gets the same soft backdrop wash; Collection generation filters are real chips and empty dex tiles are tinted by type, readable in Light.
- Game page: Notes, Cheat codes and Reference sit on their own cards with one button style; Reference stats and lists use body-size text.
- Settings: three clear heading levels and calmer spacing; form pages and dialogs share one width rule; note dialogs start text at the top.
- Player pause sheet: a denser step on small windows with a "more below" cue; Controls page has readable key chips.
- Keyboard: Tab and arrow focus always shows a ring, even on the last row at the window edge (tested over 15 screens). A real controller has not been tried.
- Dex planner chips are centred and Save compare hides empty groups behind one "No changes" line.

## 1.22.0 (Run recipes, Link Table, Link Room over home Wi-Fi)

- Run recipes (Comfort feature, hidden for Classic players): a challenge setup (Nuzlocke-style options) saved as one small rules file. Import, export, duplicate, rename and delete from one page; a recipe never overwrites another and files over 16 KiB are refused with the line that failed.
- Link Table: a small strip with two cartridges joined by a cable; the Pokemon cross over when a trade happens. It stops moving when Reduce Motion is on.
- Link Room over home Wi-Fi (GBA pairs, Comfort feature): host on one PC, join from another on the same home network with an 8-character pairing code. Local network only, no accounts, no internet; traffic is encrypted and a wrong code is refused. Your save is backed up first. Not yet tried on two separate PCs over a real router.
- Look and feel: form rows fill dialogs, Collection sub-pages get a neutral wash, the Vault primary button is clearer, and secondary buttons on cards keep a visible edge.

## 1.21.0 (Pokemon tools: Dex planner, Save compare, Vault editor)

- Dex planner (Comfort feature, hidden for Classic players): on the Living Dex, the Plan chip shows which of your own games can supply each Pokemon you still miss (version exclusives, trade evolutions, Pal Park, Poke Transfer). Spoilers stay hidden until you ask.
- Save compare (Comfort feature, hidden for Classic players): Collection > Save compare. Pick two backups of one save and see Pokemon added, gone or changed, items, badges, play time and money. Read-only: it never writes a save.
- Vault editor (Comfort feature, hidden for Classic players): in the Vault, Edit a copy changes a Pokemon's nickname, held item, moves and ribbons on a copy, shows the legality result before you save, and keeps the original untouched. Nothing goes toward Home.

## 1.20.1 (Screen borders, Game Boy palettes, cheat codes)

- Screen colours (Comfort feature, hidden for Classic players): paint Game Boy and Game Boy Color games in one of six original four-colour palettes (Meadow, Slate, Sand, Berry, Tide, Ember), like an original Game Boy screen. Choose it in Settings > Display for all games, or per game on the Game page. A palette starts the game in its original Game Boy mode, so Super Game Boy colours and borders are off, a Color-only game stays as the game draws it, and save states made the other way will not load. "As the game draws it" is the default and changes nothing.
- Screen border (Comfort feature, hidden for Classic players): fill the empty space around the game picture with one of four drawn borders (Frame, Meadow, Dusk, Checks). Choose it per system in Settings > Display, or per game on the Game page. The picture never moves, and nothing shows when the window has no empty space.
- Cheat codes (Comfort feature, hidden for Classic players): on the Game page of a Game Boy, Color or Advance game, add your own GameShark, Game Genie or Action Replay codes, each with an On/Off switch. Codes change the game only while you play and never touch your save file. Every start is cheats-off; the pause menu has a Cheats row to switch them on. While any cheat is on, Nuzlocke, challenges, shiny hunt, splits and milestones pause. Stored in your library (game-cheats folder) and saved with the library backup.

## 1.20.0 (Look and feel round 4, then Play helpers)

- Game page: a "Notes and bookmarks" card. Write notes, or bookmark a place with a label and (optionally) one of the game's save states. Stored on this PC in your library (game-notes folder) and saved with the library backup. Off for Classic players.
- Game page: a "Pokemon reference" card (Comfort feature, hidden for Classic players). Search a Pokemon by name for the game's own generation and see its types and base stats. Where it evolves and what it learns stay hidden until you turn on a per-game switch; encounter places are never shown. Works offline from the game data built into Tallgrass.
- Game page: a "This game's controls and screen" card. Give one game its own controller mapping (set up in its own window; your other games and controllers.json are untouched) and, per game, its own screen filter (GB, GBC, GBA) or screen smoothing and layout (DS, 3DS). A row left on "Same as all games" follows Settings.

## 1.19.0 (Library and home)

- Pin favourite games from Home or the Game page; a game shows a "Ready" badge when its ROM, core and save are all present, otherwise one plain reason.
- Your own shelves on Home: named, filled by hand or by a saved filter. Hidden for Classic players.
- Game page: export a save to a file, import one back (a backup is always taken first; a save from the wrong handheld is refused), and open the save folder.
- Quick jump (Ctrl+K): one search box for games, settings, pages and Vault Pokemon, with keyboard and controller paths. Off for Classic players.
- Screenshot gallery grouped by game: open folder, set as cover, delete (to the Recycle Bin, with the standard warning when it would be permanent).
- Living Cartridge Shelf: a game's cover can follow your own screenshots. Off by default; no fetched art.
- Year in review card: hours per game, badges, shinies, Nuzlockes finished and busiest day, saved as a picture. Your saves are read off the UI thread.
- Theme packs: a folder of colours and a font choice re-skins the app; the loader accepts data only and rejects bad packs with a message. One sample pack is included.
- Not seen in a real session: hover and focus on theme pack tiles, controller navigation of those tiles.

## 1.18.0 (DS trades on one PC)

- Link Room can start a DS trade between two DS games on one PC. It sits behind the new "DS trades" comfort switch (Experimental, off for Classic players). Trade only: DS battles are refused with a reason.
- Gen 4 is the proven generation (a Platinum pair traded Shinx for Turtwig and both saves loaded afterwards). Gen 5 pairs are offered but untested. A Gen 4 game cannot be paired with a Gen 5 game.
- Saves are backed up before every DS trade, and a summary with a legality check is shown for both sides.
- The DS core (melonDS) carries a Tallgrass patch for local wireless between two windows; with the option off, DS play and save states are unchanged.
- Light mode: a disabled primary button keeps a thin edge so it still reads as a button.
- Couch mode is not offered for DS pairs (two windows are needed).

## 1.17.0 (Look and feel round 2)

- Wide windows: the page column is 1328 px with 40 px gutters from 1200 px up (24 px below), and Settings flows its rows into two columns on a wide window instead of stretching one row across it.
- Design tokens: buttons get a 10 px corner (12 for large and Play), full pills only for chips, segmented choices, nav and round icon buttons; focus rings follow each control's corner. Explanations and hints read at 14 px; 12 px is kept for metadata. Surfaces follow one ramp (zones, objects, raised), Light mode gets stronger shadows instead of card outlines, and Settings shows groups as divided rows instead of a stack of cards. The rules are written in docs/design-system.md and shown in the Style Gallery.
- Local art: DS and 3DS icons are only drawn at clean whole-number scales, on a generated system card (console label, title, per-game accent) until a real capture exists. One ambient backdrop, tinted by the focused game and crossfaded over 300 ms (off under Reduce motion), runs behind Play, Collection and TV.
- Home: the hero (320 px at 1100x800) and a full row of games fit in the first view; the hero line shows location, badges, Pokemon caught and party icons when the last save has them.
- Game page rebuilt: last save and location, a party of six (names, levels, types, HP), badges and journey, play time, Pokedex count and save-state thumbnails above the fold; a game with no save yet gets a "start your adventure" state. Gen 1-3 saves show a last-save place.
- Collection opens on the Living Dex (filter rail, species grid, selected-Pokemon panel); Journal, Vault, Team, Event gallery and Transfer sit in a sub-navigation row, and Home shows "owned N / total".
- TV mode rebuilt: larger tiles that grow on focus, a 64 px title, a 56 px Play button and a crossfading backdrop.
- Link Room as a two-seat table: a game and save card on each side with the link drawn between, a Trade/Battle choice, a 56 px Start button, steps behind "How linking works", Soul Link shown as two linked runs, and a "Link with another game" action on compatible Game pages.
- First run leads with "Add your games"; the play-style choice (Classic or Comfort) comes after import or the first launch. Features that have not been proven in a real session (couch mode, Soul Link, randomizer setup, event writing, Pokewalker) carry an Experimental badge.
- Still plain in this release (next look-and-feel round): Living Dex list, Journal, Profiles, Vault, Trainer card, Team builder, Event gallery, Transfer, Library care, Printed pictures, Soul Link, Pokewalker.
- Our own re-score of the screens (a self-score, not an outside audit): the restyled screens rose from 4.6 to 5.4 on "would it look natural beside Steam, PS5 or Switch" (scale of 10), but across the whole product the average did not rise (5.1 in the 1.15 audit, 4.7 now), because the plain pages above now sit beside the restyled ones. Fixing those pages is the first task of the next round.

## 1.16.0 (Link Room extras)

- The Link Room remembers the last two games (and the last pair of Soul Link runs) you used and offers "Pick another"; Reset to classic clears it. The form is capped in width so a long note no longer pushes "How it works" off the card.
- Soul Link panel in the Player: with Soul Link on and a Nuzlocke run playing, the pause menu has a "Soul Link panel" row (off by default; the row only appears when Soul Link is on and a Nuzlocke run is set up). When on, it shows under the Nuzlocke column: the partner game, this route's pair and whether the partner is alive or fainted, a "linked death" notice, and the pair count. The panel needs the Nuzlocke column free, so another helper using that column can hide it even while the row reads On. It only reads the two runs' files (a damaged or newer-version file is skipped, never moved); it never touches a ROM or save. Seen in a real Player window with a Red save and a made-up partner run; a real two-game Soul Link session is UNVERIFIED.
- Couch mode polish: the Link Room shows P1 and P2 seat badges with each controller's name, and a "Plug in a controller" card when couch mode lacks inputs; the linked Player draws P1/P2 and the pad name over each half, with a banner while a seat waits. UNVERIFIED: unplugging a pad mid-session, two real pads (no pads on the test PC), and the in-game P1/P2 overlay (never rendered in a picture; only its text logic is unit-tested).
- Link Room page design pass: spacing, type and hover/focus fixes found by a rubric review at 1100 and 1500 wide. The top-bar search placeholder shortens to "Search" under 960 wide, and the Soul Link "Last time" row hides when you change the pair.
- UNVERIFIED: Game Boy Printer tests (5) not run for this release: the build PC refused the printer ports 56410-56420; printer code unchanged since 1.8.

## 1.15.0 (Prove, polish and visual uplift)

- New design tokens: one set of colours, type sizes, spacing, corner radii, shadows and motion timings, with its own Light
  theme. Button labels are now centred, spacing sits on a 4 px grid, and a Text size setting (100, 115 or 130 %) is in
  Settings > Display. Note: Large and Larger are now 115 % and 130 % (they were 120 % and 140 %), so anyone on Larger sees slightly smaller text.
- Buttons, search boxes, drop-downs, check boxes and radio buttons now share one look and one set of hover, pressed, focus and
  disabled states. Keyboard focus shows a single clear ring that follows each control's shape.
- Game cards, cover tiles, menus, tooltips and drop-downs now sit on three clear depth levels (resting, raised on hover, floating),
  cover art is clipped to the card's rounded corners, and scroll bars are thin and quiet.
- New icon set (Phosphor, MIT) built into the app, and a hidden Style gallery page (Ctrl+Shift+F9) that shows every colour, type size, shadow and control state in one place.
- The in-game pause menu is redrawn: a floating glass card over the whole (dimmed) game instead of a panel that cropped it, the
  app's own font in place of the tiny pixel text, the game's name and accent colour, save slots as picture cards with their time,
  and key hints that never clip. The Controls page uses the same card.
- New app shell: the top bar is one row with the Tallgrass mark and the four hubs on the left and a search box, your profile
  and the clock on the right; every page's content now sits in one centred column that lines up with the bar, a sub-page has a
  single "Back to ..." button, and status messages appear as a small dismissable notice at the bottom that fades after a few
  seconds instead of a line pushing the page down.
- New Reduce motion setting (Settings > Display, off by default): turns off the fades and easing between pages and on buttons so
  the app changes instantly.
- Cards now lift and grow slightly when you hover or focus them with the keyboard or a controller, and press down when clicked;
  the background picture on a game page fades into the next one, the Journal shows a soft pulsing placeholder while it loads,
  arrow keys and the d-pad move between cards, and the top tabs show their shortcuts (Ctrl+1 to 4, Esc for Back). A game that is
  running or being checked now looks dimmed. All of it stops when Reduce motion is on.
- Two new options in Settings > Display, both off until you switch them on: Menu sounds (a soft click when you move, press,
  go back or switch hub; sounds by Kenney, public domain) and Controller rumble (a short buzz on press, back, hub or the end of a list).
  A third, Screensaver (Off, 5, 10 or 20 minutes), is also off until you pick a time: after that long with no key, click or pad press
  and no game running, the window shows your own game captures one at a time, fading slowly; any key, click or pad button brings the library back. Choosing the
  Comfortable or Helper play style keeps all three; the Classic style switches them off.
- Library cover tiles are rebuilt: each tile is a picture box (the whole title picture, never cropped, over a soft dark copy of itself;
  a DS or 3DS resume shows the top screen) above a footer with the game's name (two lines at most, version numbers dropped), a platform
  chip and when you last played. All tiles in a row share one width and height and the rows run edge to edge; a game with no picture
  gets a coloured tile with its initial.

- Every game gets its own look: cover tiles show a small label next to the console (Hack, Rev 1, region), hacks take their colour
  from their own picture, and a title picture that looks like another game's is retaken at a different moment. The game page now
  opens with the cover as its backdrop, and a new Change cover button (with Reset) lets you pick any picture from your PC.

- Home and first run are redone: Home leads with one big card for the game to continue (or, if nothing was played yet, the first
  game with a Play button), the filter chips sit behind one Filter button, first run shows three side-by-side style cards
  (Classic, Comfortable, Helper), and an empty library shows one Add games button. The hero reads clearly in the Light theme too.

- The game page is now its own page: picking a game hides the library, shows "Back to Play" (Esc and B also go back and the
  library scroll position returns), opens at the top, and adds a small facts card (time played, sessions, saved states). While the
  game is running the Play button says "Playing now" and the page refreshes when you close the game.

- TV mode is redone: the TV screen now always uses the dark look (it was dark-on-dark in the Light theme), shows your profile and the
  clock in the top-right corner, has a big Play button with a clear white focus ring, bigger cards that name themselves on two lines,
  and an honest button legend ("Esc Desktop" instead of "B Back" while TV mode is on). The setting is now called "Open on the TV screen".
- Collection hub and pages: the seven Collection items are art cards with a live count (Pokemon in the Vault, team sets, journal
  entries and so on); the four pages with nothing on them yet (Collection, Living Dex, Team builder, Trainer card) show one card with
  one plain sentence and a "Go to Play" button; Event gallery and Transfer line their pickers up in one label column; a disabled
  button (Move, Add to my save) now keeps a visible edge so it still reads as a button; list rows sit on the same spacing grid.
- Vault page: two cards, the Vault on the left and the chosen save on the right. Every box slot is a tile with the Pokemon's name,
  level and type chips, an empty slot is a plain outline, and dragging over a slot shows whether it can go there. An empty Vault
  says how to put a Pokemon in. The box arrows no longer show a stray circle when one is disabled.
- Tools hub and pages: the Tools hub groups its items under Play together, Your data and Extras as art cards with an icon and a
  one-line hint. Link Room and Library care use cards with a fixed label column, and Repair and Restore say why they are
  switched off (for example "Run Check my saves first").
- Settings: every setting is a card with a bold title, a short hint and its control; the settings search box moved to the top of
  the sidebar; the Helpers card reads cleanly with the hint under its checkbox; Classic and Comfort cards share one height.
- Controller setup window now shows instructions (and the controller name, the button to press and your progress once a pad is found).
  The four dialogs (Save sync, Bring your save across, Randomize a game, Choose the game to patch) share one look: an icon and
  title, the question, and one highlighted button beside a quiet Cancel.

- Proven on real saves: a Gen 1 link battle (Red against Yellow, two Players in the Colosseum) ran to its end; both sides
  returned to the Colosseum with three Pokemon each, and the save files were not modified. A Gen 2 link battle is still not proven (no way to
  drive it yet).
- Also proven in a real window with a real mouse and keyboard: dragging a Pokemon from a save into the Vault, from the Vault into a
  box slot, and out again, three drags in one session with the save re-read each time (a Vault card tooltip used to swallow the
  next press; the tooltip is gone). A keyboard-only walk (Tab, Enter, Esc) reached every stop on Home, Collection, Settings and a game
  page with no trap and a visible focus ring. Not tried: dragging between boxes or across two different games' saves.
- Fixes from the review passes: Restart now waits for the old window to really exit before the new one starts, the memory check no
  longer leaks a process handle, Change cover refreshes the game page (and shows Reset cover) straight away, and a very large
  picture chosen as a cover is shrunk instead of refused.
- Still not proven: the shiny-hunt counter in a Gen 2 or Gen 3 wild battle (Emerald now reaches the first scene by script but not the
  battle), live windows that load in the background in a real window, restarting straight onto another profile in a real session,
  menu sounds and rumble on real hardware, and the screensaver's real idle timing.
- TV mode now paints its own dark background in the Light theme (no white bars), the focused card shows the game's name when it
  has no cover art, and the A/B/LB/RB key caps, the "All" pill and the Play label are centred.
- Transfer and Event gallery now sit in two cards on the same width as Library care, with no empty list bar and the event list's
  scrollbar inside the list. The Vault with no saved game shows a "Go to Play" button instead of a blank Game box, and its save
  card fills the page. Paragraphs under page titles stop at about 80 characters.
- The Play and Continue button on a game page is now a larger button with a Play icon, a heavier label and clear hover and pressed
  looks, with the Options button at the same height. Milestones, Cover picture, Game clock and Comfort settings sit in matching
  cards with matching headings, and milestones use a star icon (filled once unlocked).
- Settings pages and the Link Room, Library care, Transfer and Event gallery pages now fill one shared column width, with
  16 px between the page title and the cards. "Back up everything" in Library care sits in its own card, and the Link Room
  shows its how-it-works steps beside the form. The helper and comfort check boxes are now switches. The controller setup
  window is drawn in the app font, and a long pad name ends in an ellipsis instead of being cut off.
- Hub cards on Collection and Tools now use a 14 px description line, the Light theme's Home and Game page headers show the
  game art on a dark plate so the title stays readable, and the empty Vault slot hints are easier to read.
- The Play button on the home page is now the same big button with a play icon as on a game's own page, and the main
  action buttons (Play, Check my saves and similar) use a bolder label so they stand out from the quiet ones.

## 1.14.1 (Leftovers pass)

Fixes only; nothing new.

- Deleting a profile no longer freezes the window: it runs in the background with a busy line, and a library page that is busy still
  blocks starting a game or closing Tallgrass. A damaged profiles.json is now noticed: the default profile is used and Home shows a card.
- Pal Park and Poke Transfer: a Pokemon holding Mail is refused with a reason (it used to lose its Mail silently); "cannot move" Pokemon
  are marked in the Pokemon list before you pick them, and if a move fails after the Pokemon was taken out, the message says to open the
  Vault page to put it into a game.
- Soul Link route names now come from the run's own game id instead of a bare map number. A Soul Link run on a real ROM hack was not
  tried.
- Couch mode seats follow each controller's device id, so a controller that is unplugged and replugged keeps its seat. This is checked in
  unit tests only; it has not been tried with real controllers.
- Tests added for Gen 3 and Gen 4 save repair, the default loader and the stability checks. Settings search finds Library care, Profiles
  and Couch mode. A flaky test in the backup page was fixed, and failing test names now show in the release log.
- Not done (new features, not fixes): showing a linked death on the in-game Nuzlocke panel, and remembering the last Soul Link pair.

## 1.14.0 (Library care)

- Save health check (Library care): reads each save and reports a bad checksum, with a repair that asks first and keeps a backup. Proven
  on real saves for Game Boy, Game Boy Advance, DS Gen 4 and DS Gen 5; the Gen 2 check was only tried on a synthetic save. For Gen 3, 4
  and 5 the report notes that the game keeps two copies of the save.
- Whole-library backup: one click copies your saves and settings to a folder or USB stick, reads every file back and compares hashes, and
  refuses (with the reason) when the target is not usable. Restore checks the backup first, and keeps a safety copy of what it replaces in
  your library's "backups" folder ("before restore ..."): it holds saves and settings, not ROMs, and you restore from it by hand. While a
  backup or restore is running you cannot start a game, close Tallgrass or leave the page.
- Portable folder: Tallgrass can run from a folder or USB stick with its own library.
- Profiles: separate libraries per person, with a page to add, switch and delete them (the one running now cannot be deleted).
- Startup and memory checks: two new checks measure startup time and memory against a stored baseline and give a plain pass or fail.
  Runs of 4 and 8.7 minutes passed. An overnight (1 h or 8 h) stability run is available as a script but has not been run, so overnight
  stability is not claimed.
- Reset to classic now also switches Couch mode and Soul Link off.
- Not proven yet: restarting straight onto another profile, hand-off of a finished Studio hack from a real hack, a backup proved on real
  removable media, and a recoverable previous library.

## 1.13.0 (Link Room part 2)

- Gen 2 trades in the Link Room: two Crystal games trade through the Cable Club (Pokemon Center 2nd floor, Trade Center), and the trade
  evolution happens (Kadabra became Alakazam in a scripted run); both saves were read back with the swapped Pokemon. Proven with two
  Crystal saves; Gold and Silver use the same route but were not run.
- Gen 1 Colosseum battles: Red against Yellow reach the Colosseum and a real battle starts and runs on both screens. A battle played to
  the end is not proven: in the test runs it stalled when a Pokemon fainted ("Bring out which POKEMON?"), so treat battles as
  experimental for now.
- Couch mode (Tools > Link Room, off by default): each player uses their own controller, or one controller plus the keyboard, on the one
  shared window, for Game Boy pairs and Game Boy Advance pairs. With one controller plus the keyboard, the first button press claims
  Player 1. With no controller at all the window title says why couch mode is off and the old Tab switch plays instead. The assignment
  and claim rules are checked in unit tests only; couch mode has not been tried with real controllers in a running game.
- Soul Link (Tools > Soul Link, off by default): pair two of your Nuzlocke runs. Link catches from the suggested same-route matches or by
  hand, see which partner to box for good when one faints, unlink a pair or stop linking (asks first). It only reads the two runs' notes
  and keeps its own pairing file (in your library, carried by backups and save sync); your games and saves are never touched. It lives on
  this page only: the in-game Nuzlocke panel does not show linked deaths yet.

## 1.12.0 (Pal Park and Poke Transfer)

- Transfer page (Collection > Transfer): move one Pokemon at a time from one of your own saves into another, the way the games do it.
  "Pal Park" moves a Pokemon from a Game Boy Advance game into a Nintendo DS Gen 4 game; "Poke Transfer" moves one from a Gen 4 game
  into a Gen 5 game. Pick the source game, the Pokemon and the target game, read what will happen (rules, where it goes), confirm, and
  both saves are backed up first, written, then read back to check the Pokemon arrived. Eggs, Pokemon that know hidden machine moves
  (HMs), and a Spiky-eared Pichu are refused; Poke Transfer leaves the held item behind. Close the game first. The move was proven in
  tests on a real Emerald save into a real Platinum save, and on to a Black save, reading the saves back; no game has loaded a moved
  Pokemon in a real run yet. The Pal Park hidden-machine rule is not confirmed against a source, so Tallgrass may refuse a Pokemon the
  real Pal Park would take.
- Not in this release: DS trades between two Tallgrass windows. A spike showed two DS emulators on one PC cannot find each other
  here, so DS trading waits for a deeper fix.

## 1.11.0 (Collection and team tools)

- Trainer card and Hall of Fame wall (Collection > Trainer card): name, ID, play time and badges, plus the Hall of Fame teams where the
  save stores them. Where the game stores no date it says "first seen by Tallgrass"; where the team is not stored it says "cleared, team
  not stored"; games with no Hall of Fame reader yet say so (a Platinum save shows its card only). A Gen 1 wall was checked with a
  synthetic save made by PKHeX's own writer; Gen 3, 6 and 7 filled walls and Gen 6/7 cards are built but not yet seen on a real save.
- Team builder (Collection): pick a pool, build sets, see legality, copy Showdown text; sets are saved in your library (in backups and
  save sync) and never touch a save.
- Damage calculator in the team builder: Gen 1-3 only for now (other generations say so).
- Training helper (pause menu, off by default, off for Classic): live IVs (DVs in Gen 1-2), EVs and nature of the lead or a chosen slot on
  Gen 1 to 3 games with a live map. Proven in a real run on Red (DVs) and Emerald (nature, IVs, EVs); Game Boy Color (Gen 2) is built but
  not yet seen in a real run. It shares the second panel column: the Route helper and an active Nuzlocke take it first.
- Official event gallery (Collection > Event gallery): list the official event cards for a generation and add one to a Nintendo DS save,
  with a backup and a read-back check first. The add was checked in tests (PKHeX write and read-back) on a Gen 4 Platinum save and a blank
  Gen 5 Black save; no game has received a card in a real run yet. Gen 6 and 7 cards are listed only (3DS saves are not offered), Gen 8-9
  cards are listed but cannot be added, and Gen 1-3 ship no cards.

## 1.10.0 (Race your past self and challenges)

- Splits ghost race: with Splits on, the overlay compares each split with your fastest finished run (or the newest timed one) and shows
  the time difference, for example "Cascade Badge 1:40.0 -0:05.0", plus the time to beat on the next split. It is part of the existing
  Splits switch (off by default, off for Classic). Proven in a real run on Red for the header and next-split time; the +/- on a finished
  split is built but not yet seen in a real run.
- Challenges: a pause-menu row for Monotype, Small team and No evolutions on Game Boy, GBC and GBA games with a live map. Rule breaks show
  in a banner at the bottom left ("BREAK: 4 Pokemon" when there are many) and a toast above it; the challenge is saved per game in your
  library. Proven in a real run on Red (the three modes); a break caused by a real catch or evolution is built but not yet seen.
  A rewind, state load or reset starts the party watch over, so going back in time never counts as an evolution.

## 1.7.0 (Look and feel; also carries the 1.8, 1.9 and 1.10 work)

Look and feel
- A new look, the "Hub" style: dark by default (Light is still in Settings), Plus Jakarta Sans text (SIL Open Font License), glass panels
  and one accent colour per game. Home is the last-played game's art with one Continue button and a shelf of covers; everything else sits in
  four hubs: Play, Collection, Tools and Settings.
- The library is a grid of cover cards: each game shows its own title screen (captured once after a first boot and kept in your library),
  with console filter pills (All, GB, GBC, GBA, DS, 3DS, Hacks), a sort box and a "saved 2 h ago" line.
- The game page has a hero picture, a badge timeline, your party of six (pick one to see nature, ability and moves) and your save slots
  with thumbnails. Collection is the whole National Dex across every save, with filters, a detail panel, Move to, Export and Open in PKHeX.
- Settings has a sidebar, search, and Classic and Comfort cards. On first run you choose Classic, Comfortable or Helper; helpers and comfort
  features are switches, all off under Classic. "Reset to classic" puts them back.
- The pause menu in the Player is a glass panel on the right with Save and Load slot pictures, Screenshot (saved in your library's
  Screenshots folder), fast-forward, and a note that Back to library keeps an auto-save.
- Keyboard and game controller work across the whole app (Tab and arrows, Esc or B goes back, A opens), text size Normal, Large or Larger,
  hover and focus feedback, short page fades that follow the Windows animation setting, and TV mode (a big-screen Home driven by the pad).
- Error messages say what happened and what to do. The Discord status was removed.
- Resume: Continue picks up exactly where you quit. A resume state that no longer matches the save is set aside and the game boots
  normally from the save.

Play comfort (each one is a switch, off for Classic players)
- Run indoors and instant text, skip intro, fast HP and EXP bars and battle animations off (Gen 3).
- Battle helper: type matchups and a damage estimate in the party panel (Gen 1-3).
- Route helper: a live "what can I catch here" list for the current route (species, levels, rate, owned or new). Proven in a real run on
  Red, Blue, Yellow and Emerald; built but not yet proven in a real run on Gold, Silver, Crystal, Ruby, Sapphire, FireRed and LeafGreen.
- Speedrun splits: automatic splits for badges and key events, saved in your library. Proven in a real carried-save run on Red; other games
  are built but not yet proven.
- Display: LCD grid or CRT scanlines for Game Boy, Game Boy Color and GBA; Sharp or Smooth scaling for DS and 3DS.
- Not yet proven in a real battle or run: fast bars and battle animations off, the Gen 2 and Gen 3 battle helper, Gen 2 and Ruby, Sapphire,
  FireRed and LeafGreen route lists, and a timed split firing in a real run.

Stream, printer and Pokewalker
- Stream overlay: a "Stream overlay" row in the Game Boy and GBA pause menu (off by default, remembered) shows your live party as a
  transparent page at http://127.0.0.1:47831/overlay (column or strip layout, shiny gold star) for an OBS Browser source. It listens on
  this PC only, refuses other hosts, and also writes a fallback picture (stream-overlay.png) to your library. Settings shows the address
  with a Copy button; if this PC blocks that port the pause-menu toast shows the real one.
- Game Boy Printer: a "Game Boy Printer" row in the Game Boy and Game Boy Color pause menu (off by default; applies the next time the
  game starts) lets Pokémon Yellow's Pokédex print finish in game and saves each print as a 160 px picture in four greys in your
  library's Prints folder. A new "Printed pictures" page under Tools shows thumbnails, opens the folder and deletes a picture after
  you confirm. While the printer is on, the game runs on the gambatte core, so the live party panel and clock offset are unavailable.
  Not yet proven: printing from Gold, Silver and Crystal (Yellow is verified).
- Pokewalker: a "Pokewalker" page under Tools (shown only when a HeartGold or SoulSilver game is in your library) sends one Pokémon
  from the save for a walk on any course the save has open. While it is out, the time you play counts as steps; "Bring it home" gives
  it EXP (one level at most), adds watts, and may add a Pokémon or items from the real walker's course tables. Close the game first;
  the save is backed up before anything changes, and "Call it off" leaves the save untouched. Not yet proven: seeing the result in
  game after CONTINUE (tested on generated saves only).

## 1.6.0 (Link Room)

- Link Room: a "Link Room" button in the library window lets you pick two of your own Game Boy, Game Boy Color or GBA Pokémon games
  (Red, Blue, Yellow, Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed, LeafGreen) and link them over an emulated cable on this
  PC, in one window with both games side by side. Choose Trade or Battle, press Start, walk both characters to the cable counter, and
  close the window when you are done. Pairs that cannot link (the same game twice, two entries that share one save, a Game Boy game with a
  GBA game, a game already open, a save sync or Vault move running) say why before you start. A Generation 1 game and a Generation 2
  game can trade through the Time Capsule; they cannot battle.
- When the session ends, the page lists what each save sent and received, names a trade evolution ("Kadabra became Alakazam in the
  trade") and shows a legality verdict for each Pokémon that arrived. Both saves are backed up into save history before the link
  starts; if the link player crashes or is stopped, both saves are checked (valid checksums) and a damaged one is put back from its
  backup, with the damaged file kept in save history. The keyboard plays the side Tab picks; pad 1 plays the left game and pad 2
  the right. On the GBA the sound is the left game's only.
- Checked for real on this PC: Red + Yellow and Emerald + Emerald trades (Kadabra to Alakazam included), an Emerald + Emerald
  Colosseum battle to the command menu, and every save reaching CONTINUE afterwards. Not yet checked by hand: Gen 1 and Gen 2 battles,
  Gen 2 trades and the Time Capsule (the link starts, but no save has been traded through it yet). Link Room is Gen 1 to 3 only and
  needs two games from your own library.

## 1.5.0 (Journal and Vault)

- Journal: a "Journal" button in the library window shows your total hours, sessions, play-day streaks, hours per game (hacks listed
  under their base game), the last 14 days and a timeline of firsts, milestones and Hall of Fame dates. Every play session on every
  system is recorded (a crash loses at most 30 seconds). Games played before 1.5.0 show the hours their save already holds.
- Journey card: a "Journey card" button on a game's page (and on each Journal line) saves a picture of your trainer card: hours,
  party, milestones and a frame from the game. It never overwrites an earlier card.
- Vault: a "Vault" button opens a place outside any game to keep Pokémon. Drag a Pokémon (or click it, then click the target) from a
  game's box into the Vault, out of the Vault into a box, or straight from one game's box into another's. Moves follow the games' own
  routes (Time Capsule between Gen 1 and Gen 2, Pal Park, Poké Transfer); a move that the games do not allow shows its reason before
  anything is written. Every save is backed up first and a failed write leaves it unchanged. Nothing moves while the game is open.
  This never touches Nintendo's Pokémon Home.
- Living Dex: a "Living Dex" button shows, for Gen 1 to 5 or all of them, which Pokémon you own, which you caught once and no longer
  hold, and which are missing, with Shiny only, Legal only and Hide owned filters.
- Save sync: a "Save sync" button mirrors your saves, save history, milestones, Nuzlocke runs, shiny hunts, journal and Vault to a
  folder you pick (OneDrive, a USB stick, Syncthing) and brings newer files in when Tallgrass starts and after each game. If both PCs
  changed the same file, both are kept (the other as "<name>.conflict-<date>") and you choose. Overwritten files are copied to
  sync-backups first. ROMs and save states are never synced.
- Library backups now include the journal and the Vault.

## 1.4.0 (Trainer tools: Game Boy and GBA Pokémon games)

- Live party panel: the pause menu's "Party panel" shows your party (species, level, HP, moves), badges, money and place beside the
  game while you play Red, Blue, Yellow, Gold, Silver, Crystal, Ruby, Sapphire, Emerald, FireRed and LeafGreen. Tallgrass only reads
  the game's memory; it never writes to it. Places read as "Route 101" or "Pallet Town".
- Nuzlocke: the pause menu's "Nuzlocke" row (Classic, Hardcore, Custom) tracks first encounters per route, the graveyard, whiteouts and
  the level cap, and warns before a boss. The run is saved per game and survives restarts.
- Shiny hunt: the pause menu's "Shiny hunt" row (Any species or Lock on the last wild Pokémon seen) counts wild encounters and says when
  a shiny turns up. Switching between targets keeps each target's count. F12 is an optional quick soft reset (off by default).
  Wild-battle counting is verified on Red; Crystal and Emerald encounters are not yet verified in real wild battles.
- Milestones: six game milestones (first badge, all badges, Elite Four, first shiny, full party, Nuzlocke survived) are noted on the game's tile once reached.
  Only official game dumps earn milestones; ROM hacks do not.
- Copy team: the game page has a "Copy team" button that puts your party on the clipboard as Pokémon Showdown text.
- Per-game clock offset (Gold, Silver, Crystal only): shift a game's clock by hours and minutes without touching your PC clock.
  Ruby, Sapphire, Emerald and DS games read your PC clock directly, so the setting is not available there.
- Library backups now include your Nuzlocke runs, shiny-hunt counts, milestones and clock settings.
- Hacks keep working as before; they show map numbers instead of place names and do not earn milestones.

## 1.3.1 (DS fix)

- DS games can now continue an in-game save. Before, choosing a DS Pokémon game with a save showed "A communication error has
  occurred" and then a white screen. The melonDS core now carries the Wi-Fi settings a DS console has (generated, as upstream
  melonDS does; still no Nintendo firmware or BIOS), so the game's menu starts normally. Your saves are unchanged.

## 1.3.0 (Nintendo 3DS: Pokémon X, Y, Omega Ruby, Alpha Sapphire, Sun, Moon, Ultra Sun, Ultra Moon)

- 3DS games play from the library: import a .3ds, .cci or .cxi (or a .zip of one) with the picker, drag-and-drop or "Add games".
  They shelve under "Nintendo 3DS" with their real title and icon, and the filters gain Gen 6-7. A zipped game is unpacked once,
  at import, into your library, so the first play is quick and no big copy is left in %TEMP%. A bare .cia is not supported.
- Runs on the Azahar core, built from source and shipped with Tallgrass (its GPLv2 licence is in the package). No keys, system files or
  firmware are needed for decrypted dumps. Needs a graphics card with OpenGL 4.3. The first minute of a new game can stutter while shaders
  compile; they are kept, so the next visit is smooth.
- Both screens: stacked, side by side or one at a time (F12 cycles, ` swaps, also in the pause menu). The mouse is the stylus on the
  bottom screen in every layout. Left stick or arrow keys are the circle pad, T/F/G/H the d-pad, I/J/K/L the C-stick, 1 and 2 are ZL and
  ZR, and pad triggers work too. Real gamepad sticks and triggers were only unit-tested: please try a pad.
- 3D depth: the pause menu has "3D: Off / Anaglyph (red/cyan) / Side by side". Off is the default; the choice is applied live, touch
  still lands in the right place in each mode, and it is remembered.
- 3DS saves live in your library as one <game>.3dsave file beside the game (restored before play, saved while you play and at quit),
  are copied by the update backup and by save history, and drive CONTINUE and the "Has a save" filter.
- Fix: your saved controller remaps (controllers.json) were not being read during play since the per-system folders arrived in 1.0.
  If you set up a controller before, check it still does what you expect.
- Tallgrass refuses to run a game straight from test-games/ (so your dumps never gain save files) unless --allow-test-games is given.

## 1.2.0 (Workshop: ROM hacks)

- Add a ROM hack: "Add a ROM hack" (or drop a .ips, .ups or .bps patch on the window, or pick it in "Add games") patches the original game
  from your library and shelves the result as its own hack tile, linked to the game it was built on. UPS and BPS patches find
  their base game by checksum; an IPS patch asks which game it is for when more than one fits. Wrong or missing base games get a
  plain message ("needs Pokémon Crystal (Rev 1); you have Pokémon Crystal (original release)") and nothing is added.
- Known hacks are recognised: Tallgrass ships a list of popular hacks, so their tiles read "Pokémon Ambrosia 2.9.0", say what they
  are "Based on" and who made them, and show a cover card in their base game's colour until you play them.
- Hack filters beside the search bar: base game, difficulty, new region or remake, Pokémon generation, quality-of-life, complete or
  beta, fan translation. Anything not known shows as "unknown". A hacks.json next to library.json overrides the built-in list.
- Update a hack: right-click a hack tile, "Update this hack...", pick the newer patch. It is applied to the same original game, the
  old version stays beside it (hidden from the shelves), and its save is backed up first into hack-backups\. The save comes across
  only when the hack's author says it is compatible; otherwise you are asked. "Roll back" on the tile puts the old version back.
  Save states never carry across.
- Randomize a game: runs your own Universal Pokémon Randomizer ZX (put PokeRandoZX.jar and your saved .rnqs presets in
  %AppData%\Tallgrass\Randomizer; Java is needed) on an original Game Boy, GBA or DS game and shelves the result as a hack of it, with the
  randomizer's log beside it. Tallgrass never downloads the randomizer. Not yet run against a real randomizer jar: please try one preset.
- Official Pokémon games imported from a .zip are recognised as official again: they show their clean name ("Pokémon Red
  Version", region underneath) and count as Official, instead of a raw file name marked as a ROM hack. Existing libraries are
  fixed automatically on the first launch after updating (backed up first, like every update).
- Update backups now include your saves. Before 1.2.0 the backup taken before each update only covered the library list, not the
  saves kept in the per-system folders; from this version on it copies them too (and save states and history).
- Fixes from the review: an IPS patch that makes the game bigger is accepted; failed patch reads, a randomizer that cannot start and
  failed copies show a plain line instead of closing the app; save-history files in the per-system folders are now upgraded with
  the rest of the library.

## 1.1.0 (Nintendo DS: Pokemon Diamond, Pearl, Platinum, HeartGold, SoulSilver)

- Nintendo DS games play from the library (import .nds or a .zip): both screens stacked, side by side or one at a time
  (F12 cycles, ` swaps, also in the pause menu); the mouse is the stylus; X, Y, L and R on keys and pads, with a
  separate "Controller Setup (Nintendo DS)" button that never touches your Game Boy mappings.
- Runs on the melonDS core with its built-in FreeBIOS: no BIOS or firmware files needed. Verified on a real Platinum dump.
- DS saves are kept in your library like every other game (checked with PKHeX), including a save made just before quitting;
  history snapshots and CONTINUE work for DS too. A DS game you have not played yet shows its own icon on the shelf.
- Library search box and filter chips: system, generation, region, Official / ROM hacks, Has a save.
- Game Boy Advance controller setups keep L and R on the shoulder buttons.
- Copy diagnostics now reports the melonDS core too.

## 1.0.2

- Update option is now visible: a "Check for updates" button, a status banner (Checking / Up to date / Downloading /
  ready to restart / failed), and a "Restart to update" button that applies and relaunches immediately instead of
  waiting for the next quit.
- ROM hacks are named from their own file, not their base game's header: a file whose content doesn't match a known
  official dump is titled from its file name (version tags like "(2.9.0)" kept) and marked as a hack, instead of
  showing the base game's title.
- Official dumps are recognised by exact content, fixing three specific mix-ups: the official Yellow release, Pocket
  Monsters Green (Japan), and Crystal's two revisions (which used to show the same title).
- Shelf headings read as real names ("Game Boy", "Game Boy Color", "Game Boy Advance") instead of "GameBoy" etc.
- Only one Tallgrass window at a time: launching it again brings the existing window to the front.
- Existing libraries are re-titled automatically on the first launch after updating (schema migration, backed up
  like every other update).

## 1.0.1 (v1: Game Boy, Game Boy Color and Game Boy Advance)

Supersedes 1.0.0, which was published to the feed before the import UI, console-window and corrupt-manifest fixes
below existed (reviews/v1.md first pass was NO-GO); 1.0.0 was never signed off or handed to a user.

Pokemon Gen 1-3 fully playable from your own library.

- Library: import your own games (Red/Blue/Yellow, Gold/Silver/Crystal, Ruby/Sapphire/Emerald, FireRed/LeafGreen),
  identified by content, shown as shelves with a CONTINUE tile and last-frame thumbnail.
- Player: real window with sound, integer-scaled resize, keyboard and gamepad input, controller setup screen,
  battery saves, real-time-clock saves, numbered save-states (F1-F4 save, F6-F8/F10 load), quick save/load (F5/F9),
  save history with a backup before every overwrite.
- Play comfort: fast-forward (hold Tab or click the right stick; Space or the left stick toggles; 2x, 4x or unlimited, sound
  muted while fast), fullscreen (F11 or Alt+Enter), and a pause menu (Esc, or the controller's Guide button) with Resume,
  Save state, Load state, Fast-forward speed and Back to library.
- Installer and updater: one Setup.exe (Velopack), background update checks on launch, updates apply on exit and never
  during a game, delta packages.
- Save safety: versioned manifests with forward migrations; a full backup of saves, states and manifests (last 3 kept)
  before each update; a failed migration restores the backup; a library from a newer Tallgrass is refused, not damaged.
- Diagnostics: rotating logs in %AppData%\Tallgrass\logs, crash files, and a Copy diagnostics button.
- Bundled mGBA core (see THIRD-PARTY-NOTICES.txt).

Known limits: packages are unsigned, so Windows SmartScreen warns on first run. Gamepad support is built but was verified
only with a virtual pad, not a physical controller; keyboard is the tested path. DS and 3DS are not in v1 (planned v1.1, v1.3).
