# Tallgrass design system: tokens and rules

The app's look comes from the tokens in `src/Tallgrass.App/Theme/Palette/` and the styles in `Theme/Tallgrass.axaml` and
`Theme/ControlFamily.axaml`. Pages use classes and `DynamicResource` keys, never literal colours, radii or font sizes.
Look direction: Hub, mixed (Ryan, 3 Oct 2026); Hub colours with tinted surfaces (Ryan, 5 Oct). LF2-1 (6 Oct) set the roles below
from the outside audit of 1.15. The hidden Style gallery window (Ctrl+Shift+F9 in the main window) shows every token live.

## Rules
1. **Cards only for real objects**: a game, a Pokemon, a save, a device. A card is an object plate (`TgObjectBrush`) with the Rest
   elevation. Groups of settings, options or text are NOT cards: they use spacing and a hairline divider (`Border.settingcard`
   is a group row: no plate, no radius, no shadow, a 1 px bottom divider).
2. **Pill (999) only for chips, segmented choices, nav and round icon buttons.** Normal buttons use the button radius, call-to-action
   and large buttons the large button radius. A default pill button is an anti-tell.
3. **Metadata is the only 12 px text.** Explanations, hints and content are body 14/20 or larger.
4. **Depth by surface step, then shadow, then edge.** Raise an object one surface step on hover or focus; Light uses stronger
   shadows and no card edge; Dark and High contrast keep the 1 px edge (`TgCardEdge`).
5. Focus rings follow the control's own corner (`FocusRing.FollowControl`): a 10 px button gets a 14 px ring, a pill stays a pill.
6. **Secondary button edge** (V146-6a, TGU-11, Manager's call 16 Oct 2026: edge): a secondary button, a plain ToggleButton off and an
   unchosen chip carry a 1 px `TgControlEdgeBrush` edge in all three looks (`TgSecondaryButtonEdgeBrush`). Their Surface2 plate is only
   1.04:1 (Light), 1.19:1 (Dark) and 1.14:1 (High contrast) on the ground, so without the edge they read as bare text.
7. **Spelling** (V146-6a, TGU-14): UI text says "Pokémon" and "Pokédex" with the accent. Exempt: game titles as the ROM or catalogue
   names them, file names, ids and code. PokemonSpellingTests scans the App's visible strings.

## Radius roles (`Radii.axaml`)
| Role | Key | px |
|---|---|---|
| Input fields | TgRadiusInput | 4 |
| Tiles, small chips in a grid | TgRadiusSmall | 8 |
| Big Picture covers (V200-17, tiles at 2x) | TgRadiusTvCover | 16 |
| Normal buttons | TgRadiusButton | 10 |
| Large / call-to-action buttons | TgRadiusButtonLarge | 12 |
| Cards and object plates | TgRadiusCard (= TgRadius) | 12 |
| Game hero, large panels | TgRadiusHero | 20 |
| Overlays: menus, glass, toasts | TgRadiusOverlay | 24 |
| Chips, segmented choices, nav, round icon buttons | TgRadiusPill | 999 |

Big Picture (setting key `TvMode`, shown as "Big Picture" since V200-17) scales the large button radius by 1.5 (18) for its play button.

## Type ramp (`Type.axaml`, scaled by Settings > Text size)
| Step | Key | Size / line | Use |
|---|---|---|---|
| Caption | TgFontCaption | 13/16 | metadata only (`.caption`, `.tiny`; 12 until V146-9) |
| Body | TgFontBody | 14/20 | body text, explanations (`.hint`, `.small`) |
| Body large | TgFontBodyLarge | 16/24 | key information |
| Subtitle | TgFontSubtitle | 20/28 | section headings |
| Title | TgFontTitle | 28/36 | page titles |
| Display | TgFontDisplay | 40/48 | the game title |
| TV title | TgFontTvTitle | 60/72 | Big Picture titles (x1.5 of display) |

Big Picture steps (board HubTV design pixels inside a Viewbox, so fixed, not scaled by Text size): TgFontTvLine 30 (`.tvline`),
TgFontTvLabel 24 with TgLineTvLabel 32 (`.tvlabel`, `.tvpill`), TgFontTvButton 28 (`.tvplay`), TgFontTvName 32 with TgLineTvName 40 (`.tvcardname`, the name under a Big Picture cover, V200-17). The no-art cover letter
(`.coverinitial`) is TgFontCoverInitial 72. No numeric FontSize in a `.tv*` style (FluentPaletteTests).

Letter spacing: running text (the base TextBlock style) carries `TgTrackBody` (0.2 px), because Plus Jakarta Sans sets words tight;
headings (`.h1 .title .display .h2 .subtitle`) keep 0. Do not set LetterSpacing per control.

Row heading: `TextBlock.rowhead` is Body Large 16/24 SemiBold, the step between a Subtitle section heading and Body rows (Settings rows,
form-page rows). Use it instead of bolding a Body line.

## Wire step tiles (`Border.wirestep`, `Border.wirenum`, `TextBlock.wirenumtext`)
The "how it works" tile on the Link pages: a `wirestep` plate (TgRaisedBrush, TgRadiusSmall, 12 px padding), an accent number disc
(`wirenum`, 28 x 28, TgRadiusPill so it is a circle) holding a `wirenumtext` digit (Body, bold, TgOnAccentBrush), and a lead line on
the Body Large step beside it. `LinkWifiPanel.Step` builds one; reuse it rather than a bare Border.

## Surface ramp (`Colours.axaml`)
| Role | Brush | Dark | Light | Use |
|---|---|---|---|---|
| Ground | TgBackBrush | #07090C | #E9EEEA | the window |
| Zone | TgZoneBrush (Surface1) | #10151C | #FFFFFF | side panels, group plates |
| Object | TgObjectBrush (Surface2; Light uses Surface1) | #171E27 | #FFFFFF | cards: games, Pokemon, saves, devices |
| Raised | TgRaisedBrush (Surface3) | #202936 | #E3E9E5 | hovered or focused objects, dialogs, toasts |

## Elevation (`Elevation.axaml`, one set per look)
Rest = a resting card, Hover = the lifted card, Overlay = menus, dialogs and toasts. Always `BoxShadow="{DynamicResource TgElevation…}"`
(the values differ per look). Light shadows are two-layer and stronger, because Light cards have no edge.
