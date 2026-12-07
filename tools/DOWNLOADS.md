# Downloads (pinned, with SHA-256)

Every non-source dependency pulled from the internet is pinned to an exact version here, so a rebuild is
reproducible even if a newer version later breaks something. Verify: `sha256sum <file>` and compare.

## NuGet packages

| Package | Version | Used by | Source URL | SHA-256 |
|---|---|---|---|---|
| xunit | 2.9.3 | tests/Tallgrass.Core.Tests | https://api.nuget.org/v3-flatcontainer/xunit/2.9.3/xunit.2.9.3.nupkg | 04fae949b8e5201ecfa07fa8702baca8c0eb3198114194b3793789cc72bf23d7 |
| xunit.runner.visualstudio | 2.8.2 | tests/Tallgrass.Core.Tests | https://api.nuget.org/v3-flatcontainer/xunit.runner.visualstudio/2.8.2/xunit.runner.visualstudio.2.8.2.nupkg | 5257cadf8f2bf2426eadacb07dd0ada492711e4bf4e303cdce951acf850cffad |
| Microsoft.NET.Test.Sdk | 17.12.0 | tests/Tallgrass.Core.Tests | https://api.nuget.org/v3-flatcontainer/microsoft.net.test.sdk/17.12.0/microsoft.net.test.sdk.17.12.0.nupkg | 0ca1446e1876c0fcda84d787744a058a0f2d661fcb115ac5739fb3a53e3706d8 |
| Avalonia | 12.1.3 | src/Tallgrass.App | https://api.nuget.org/v3-flatcontainer/avalonia/12.1.3/avalonia.12.1.3.nupkg | dffb6605b02e144866cb23765eb5af7255379ebb7ede75cf11066f3248d83734 |
| Avalonia.Desktop | 12.1.3 | src/Tallgrass.App | https://api.nuget.org/v3-flatcontainer/avalonia.desktop/12.1.3/avalonia.desktop.12.1.3.nupkg | cb766a358825707944d19f220bd0ca922c92119ddad701b8d8cd9a2578cc9c3b |
| PKHeX.Core | 26.8.26 | src/Tallgrass.Player (Spike B), src/Tallgrass.Core (task 1.10) | https://api.nuget.org/v3-flatcontainer/pkhex.core/26.8.26/pkhex.core.26.8.26.nupkg | 73c679e5c1305c4498235bb3443da592550b5ef28dddf885a4b5e2900c20fa8a |
| Avalonia.Themes.Fluent | 12.1.3 | src/Tallgrass.App | https://api.nuget.org/v3-flatcontainer/avalonia.themes.fluent/12.1.3/avalonia.themes.fluent.12.1.3.nupkg | 66e31d7d76168bd0cd050d3324a549791de46ae083d133d0cee55f3f651bc1b1 |
| Avalonia.Headless | 12.1.3 | tests/Tallgrass.App.Tests (task 1.8) | https://api.nuget.org/v3-flatcontainer/avalonia.headless/12.1.3/avalonia.headless.12.1.3.nupkg | 0bdc5e46d89d1687f64252799f5026708dd563dca0fb1f4e12e7ec7483979a6c |

## libretro cores

All six cores are BUILT locally from pinned source into cores/ (gitignored; rebuild, don't commit the binary).
V200-22 (14 Nov 2026): mGBA, gpSP, SameBoy and Gambatte are no longer downloaded. tools/win/build-core.ps1 -Core <name>
(or tools/win/get-cores.ps1 for all four) clones the commit pinned in tools/core-pins.json from GitHub on the host into
.tools/src/<core> (network step: github.com over HTTPS, source only) and builds it in Docker (tools/docker/libretro-make,
base debian:bookworm-slim pinned by digest sha256:3783cc01769c7b2b1b83a5c5ad96c815348e28ed7da68e2e3687004faa906251; apt
packages from Debian bookworm unpinned, as for melonDS). Each commit is the one the replaced buildbot dll reported in its
own version text, so each core reports the same version as before. mingw builds are not bit-reproducible: the SHA-256 below
certifies the build in cores/ now; a rebuild gives a new hash for the same commit (update the pin after golden/link proof).

Retired: buildbot.libretro.com only publishes cores under a floating `latest/` path (two downloads ~10 minutes apart
returned different bytes, 24 Sep 2026), so it was never a real pin. The buildbot rows below are kept as history.

| Core | Used by | Source URL | Downloaded | SHA-256 |
|---|---|---|---|---|
| mgba_libretro.dll | src/Tallgrass.Player (GB/GBC/GBA) | BUILT locally: tools/win/build-core.ps1 -Core mgba from https://github.com/libretro/mgba commit 7a12d6d4b9acb14c0ae62c9166b6a2f3d08007f6 (reports 0.11-212-7a12d6d) | 2026-11-14 (V200-22) | 447c119bee8637701ecfb08afbdee26ddf3c0fac252b5c62ce2e6dbd9f4fb756 |
| gpsp_libretro.dll (GPLv2) | Link Room GBA link (V16-2) | BUILT locally: build-core.ps1 -Core gpsp from https://github.com/libretro/gpsp commit 5819380c2ffb0900219d700a382ee68c464ebb99 (reports v1.1.0-5819380) | 2026-11-14 (V200-22) | 2ceeae7df9fd04c92becf554b71237e1fba6a6d06b5dac51e8ed0a844675b30e |
| sameboy_libretro.dll (MIT) | Link Room two-Game-Boy link (V16-2) | BUILT locally: build-core.ps1 -Core sameboy from https://github.com/LIJI32/SameBoy commit 8230189896a8bb6598574d302ba0ad3658f98ab4 (old libretro-branch tip, fetched by full SHA; reports 1.0.3 8230189; boot ROMs from the repo's BootROMs/prebuilt) | 2026-11-14 (V200-22) | f9e140936bf9bdcd2dd2cb405524688da18745bd3fb762f56b24e58e4daddb0d |
| gambatte_libretro.dll (GPLv2) | Game Boy Printer (V18-2) | BUILT locally: build-core.ps1 -Core gambatte from https://github.com/libretro/gambatte-libretro commit d9d6cd06382d1ced30de34d56d3609452323dab1 (reports v0.5.0-netlink d9d6cd0) | 2026-11-14 (V200-22) | aaeb63fd8b58a06084dbcb9ce38d3f0d3d724152c1a8bad782eae55544b2e80a |
| (retired) mgba_libretro.dll | buildbot download until V200-22 | https://buildbot.libretro.com/nightly/windows/x86_64/latest/mgba_libretro.dll.zip | 2026-09-25 00:20 AEST | 674089194b419b02f0c2eeedb263170e116e2bab85e901323f3dc53bb660c3e7 |
| melonds_libretro.dll | src/Tallgrass.Player (v1.1 DS, task D1-2) | BUILT locally, not downloaded: tools/win/build-melonds.ps1 (Docker, mingw-w64 posix, static) from https://github.com/libretro/melonDS commit 66b5d2634cd0a79030562811e6e05f5532f800ba + tools/docker/melonds/tallgrass-firmware-wifi.patch (DS-FW) + tallgrass-rtc-pin.patch (DS-CLK: TALLGRASS_DS_RTC pins the RTC, golden only) | 2026-10-01 23:50 AEST (DS-FW build of 00:40 was a60bb3ae...; the unpatched D1-2 build of 2026-09-30 was bf354a8680b32fd8be57452f6fed0793e754f77eb8172893c77bbd5fc55169db; V118-2 2026-10-09 added tallgrass-mp-loopback.patch, DS-CLK build was b8228d32670c4dc66d3b9f9c6c3618db9defff8fd471086f7ddc740b4b2e869b; V118-2 build was a2d197cf356be3ecd02afef81b43cc24792d87950e364c0c295340c3c54b805a; V118-3b 2026-10-09 added tallgrass-mp-sync.patch, made from upstream melonDS tag 0.9.5 source https://github.com/melonDS-emu/melonDS commit 430de6b2702bb93faa8c2004aff3fbd084db4a1e cloned to .tools/src/melonDS-095, source only, no binary; that build was 026699d4fb45986376ddbaf917c20c756057c19832482c3a010ab8b253f2946b; ESC-11 step 2b added a 10 s MP wait/timeout log line, slot >= 0 only) | f1a630127dac83c35f2a7e5d67882ac6c1c620614deba53a7319e92abfc75fb5 |
| melondsds_libretro.dll (GPLv3) | src/Tallgrass.Player (V200-27: DS link sessions; the default DS core once V200-27 B9 flips it) | BUILT locally, not downloaded: tools/docker/melondsds/build.ps1 (Docker MXE static mingw image pinned by digest, --network none) from https://github.com/JesseTG/melonds-ds commit f394adbacb5722ee97c1b37c8064da9a25818310 (v1.4.0) and the 11 dependencies at the full commits in tools/docker/melondsds/deps.txt (also the "deps" list of its tools/core-pins.json row), with one Tallgrass patch applied before the compile: tools/docker/melondsds/melondsds-rom-one-copy.patch (one full ROM copy instead of two; the row's "patches" list; the release ships it in licenses\). Licence and bundled notices: licenses/melonDS-DS-GPL-3.0.txt | 2026-11-15 (track S, V200-27d D3/D5; replaced the unpatched 2026-11-14 B1 build c64e24275df9e953c0f5372183f42653ef3adab21c9f4761d4650e6e5358d23a) | f0101b34a27d8aa74da773732108e8c92bd096d9db44341d8002f1159c5b6da3 |
| azahar_libretro.dll | src/Tallgrass.Player (v1.3 3DS, task V13-2) | BUILT locally, not downloaded: tools/win/build-azahar.ps1 (Docker, Azahar's own CI recipe: MXE static mingw12 image, -DENABLE_LIBRETRO=ON) from https://github.com/azahar-emu/azahar tag 2126.1.2 = commit 9e6f523a57fac9564ac0bf8286db3c3702d301ec, submodules as pinned by that commit | 2026-09-30 19:15 AEST | ccd18d767604f5b139f3cc15ff2d25c1736cb09c4e3a13ae7bdc7b8d6af4a76f |
| (retired) azahar_libretro.dll | Spike C (0.6) only, replaced by the local build above | https://buildbot.libretro.com/nightly/windows/x86_64/latest/azahar_libretro.dll.zip | 2026-09-25 00:37 AEST (buildbot build 2026-09-24 10:05) | 2fe6adc3cd20aea32419548c03994cc4c0feea8322d033a09612193971d518c8 |
| (retired) gpsp_libretro.dll (GPLv2) | buildbot download until V200-22. Link Room GBA link (shipped from V16-2: cores/, pinned in tools/win/get-cores.ps1, packaged by build-release.ps1); first fetched by the V16-1 spike (artifacts/v16-1/cores) | https://buildbot.libretro.com/nightly/windows/x86_64/latest/gpsp_libretro.dll.zip | 2026-10-01 18:55 AEST (buildbot build 2026-09-30 16:27) | bd280df770099799a8dbae6c90aeaacb9dd843e91bfe97383ff528220e213255 |
| (retired) sameboy_libretro.dll (MIT) | buildbot download until V200-22. Link Room two-Game-Boy link (shipped from V16-2, same as gpSP); licence text from https://raw.githubusercontent.com/LIJI32/SameBoy/master/LICENSE in licenses/SameBoy-MIT.txt | https://buildbot.libretro.com/nightly/windows/x86_64/latest/sameboy_libretro.dll.zip | 2026-10-01 18:55 AEST (buildbot build 2026-09-30 14:28) | a938fe05287dac40016228fcf818d74fd30179774088904e1d774369681732ec |
| (retired) gambatte_libretro.dll (GPLv2) | buildbot download until V200-22. Game Boy Printer (shipped from V18-2: cores/, pinned in tools/win/get-cores.ps1, packaged by build-release.ps1; Network Client link talks to the Tallgrass printer); first fetched by the V16-1 spike (artifacts/v16-1/cores); licence text in licenses/gambatte-GPL-2.0.txt | https://buildbot.libretro.com/nightly/windows/x86_64/latest/gambatte_libretro.dll.zip | 2026-10-01 18:55 AEST (buildbot build 2026-09-30 16:47) | 413cc72aafc9a997bfa5aff56f635c11fb630e19389570ac3b8658d538bb0bef |
| tgbdual_libretro.dll | V16-1 research only (has gb_link_2p like SameBoy; not run) | https://buildbot.libretro.com/nightly/windows/x86_64/latest/tgbdual_libretro.dll.zip | 2026-10-01 18:55 AEST (buildbot build 2026-09-30 17:05) | 73a9ef5760892b22278efd3e92f68db65579d9c0e9a163a6ddd7760869e18055 |

Build toolchain image for azahar (Docker Hub, pulled by the Docker daemon, a compiler image, no game or system content):
reallibretroretroarch/libretro-build-mxe-win-cross-cores:mingw12, pinned in tools/docker/azahar/Dockerfile by digest
sha256:eadf31dfb43535fc5c045b4eb92b131d0fc5b67bbb8ed9d0ff5d46507bded9c4 (pulled 2026-09-30 19:02 AEST, 1.23 GB).

## Native runtime libraries

Downloaded and verified by tools/win/get-sdl3.ps1 into native/win-x64/ (gitignored). Tallgrass.Player copies
SDL3.dll next to its exe on build and publish. A real versioned release: the zip hash matches the `digest`
GitHub publishes for the release asset (checked 27 Sep 2026). License: zlib (LICENSE.txt ships in the zip).

| Library | Version | Used by | Source URL | SHA-256 (zip) | SHA-256 (SDL3.dll) |
|---|---|---|---|---|---|
| SDL3 (win-x64) | 3.4.16 | src/Tallgrass.Player `--play` (task 1.1 / V1-2): window, renderer, audio, keyboard, gamepad | https://github.com/libsdl-org/SDL/releases/download/release-3.4.16/SDL3-3.4.16-win32-x64.zip | 4217944b4e51457af4a59c82d883f8443b3e65964b2acd8943484c492756c4b6 | 1f98969319302a100931f4385e5918a0bd53ab07773040682d22e7edb54858c0 |
| SDL3_ttf (win-x64; FreeType + HarfBuzz built in; zlib licence) | 3.2.2 | src/Tallgrass.Player pause menu TTF text (V115-13f); fetched by tools/win/get-sdl3-ttf.ps1 | https://github.com/libsdl-org/SDL_ttf/releases/download/release-3.2.2/SDL3_ttf-3.2.2-win32-x64.zip | 13455007029cf487c5aacaa6ff84406be78ffdbed08f933aba3668680ff245f8 | 95a20af07f194f057b6e778bee0ce608d3c90c3dbd64a4b5120dc4879f43a6be (SDL3_ttf.dll) |

## Build tools (installed on the Windows machine, not downloaded by a script)

| Tool | Version pin | Used by | Source |
|---|---|---|---|
| Inno Setup | 6.x (any 6.x; script uses no version-specific features) | tools/win/build-installer.cmd, tools/win/installer/Tallgrass.iss (task 1.14) | https://jrsoftware.org/isdl.php |

## Velopack (installer and updater, task V1-6)

| Package | Version | Used by | Source URL | SHA-256 |
|---|---|---|---|---|
| Velopack | 1.2.158 | src/Tallgrass.App | https://api.nuget.org/v3-flatcontainer/velopack/1.2.158/velopack.1.2.158.nupkg | eb25b2e137da1eeaab74053ed9bdc7ef261cae5b151582e8d6878ee004fb2a14 |
| vpk (packer, .tools\vpk via tools\win\get-vpk.ps1) | 1.2.158 | tools/win/build-release.ps1 | https://api.nuget.org/v3-flatcontainer/vpk/1.2.158/vpk.1.2.158.nupkg | acbd53884f96d1b0c08f68117620cd9d5bf1e8b9cb6b6bd253a7fd36dfe01ee7 |
| pret map lists (source text, tools/win/make-mapnames.ps1) | master, fetched 2026-10-01 | src/Tallgrass.Core/Data/maps | https://raw.githubusercontent.com/pret/{pokered,pokeyellow,pokegold,pokecrystal}/master/constants/map_constants.asm and .../{pokeemerald,pokeruby,pokefirered}/master/data/maps/map_groups.json | SHA-256 of each file is in the "source" field of its Data/maps/<id>.json |
| pret wild lists (source text, tools/win/make-routes.ps1; V110-2) | master, fetched 2026-10-03 | src/Tallgrass.Core/Data/routes | https://raw.githubusercontent.com/pret/{pokered,pokeyellow,pokegold,pokecrystal,pokeruby,pokeemerald,pokefirered}/master/{data/wild/...,src/data/wild_encounters.json,constants/map_constants.asm,data/maps/map_groups.json} | one SHA-256 per file in tools/routes-sources.txt (137 files) |

## Plus Jakarta Sans (UI font, task V17-4a)

| File | Version pin | Used by | Source URL | SHA-256 |
|---|---|---|---|---|
| Plus Jakarta Sans (SIL OFL 1.1; Regular, Medium, SemiBold, Bold .ttf plus OFL.txt from fonts/ttf, bundled under src/Tallgrass.App/Assets/Fonts) | tokotype/PlusJakartaSans commit 18d1cd2f7ea10481919d2f05c1f7064b7307fc26, fetched 2026-10-03 | Theme/Tallgrass.axaml (TgFont, Segoe UI Variable fallback) | https://github.com/tokotype/PlusJakartaSans/archive/18d1cd2f7ea10481919d2f05c1f7064b7307fc26.zip | f58ca49473b71ae95eeba76e463090b474d9e92d130d01494c6b855f0d35d41f (the zip) |

## Phosphor Icons (glyphs, task V115-10d)

| File | Version pin | Used by | Source URL | SHA-256 |
|---|---|---|---|---|
| Phosphor core v2.0.8 (MIT; 70 SVGs (V170-3 added caret-right, each with fill, same tag, fetched 2026-10-31, SHA-256 caret-right.svg e6dec01e074807965b7f3146b976a9b5e82c31d9c2c88aeb52e77cc2ab16c1d7, caret-right-fill.svg c62278a701f1e4c08f424ce4b5cac69c8adb23b496dae489d5545ea7e6c019ef; V147-2 added barbell, each with fill, same tag, fetched 2026-10-16, SHA-256 barbell.svg ac26822fad254eec2de1aaccbaccb24ee31368f5116192439bba41f4f3a306f5, barbell-fill.svg 827d3d188557e37c9653e3ecd0da014eb676e3990519f11f1a8dc89f9d844cbf; V145-2 added heart, each with fill, same tag, fetched 2026-10-16, SHA-256 heart.svg 24a3d60603d2f55abb83754f6f71d9a020cb726c1592aa3b8bb6183caeefafb5, heart-fill.svg 0a1b71bca91c8165a4b05956e4e0c0edae7513b423b8b83db8356600afe1bf01; V144-4 added circles-four, each with fill, same tag, fetched 2026-10-15, SHA-256 circles-four.svg f090eb563b7cd379c4d92b8e9332d6614800f3c549d8fc2689a58a3c646fdc0c, circles-four-fill.svg e5ca95f8aba2d0cf521a7c489b15e425b5b70fc707e47cb4de01dae33a8ef03f; V144-3 added arrow-fat-lines-up, each with fill, same tag, fetched 2026-10-15, SHA-256 arrow-fat-lines-up.svg d4704881e7dc3acb7a2800f48e97f342e07e0fd03ed85f653837b60042015532, arrow-fat-lines-up-fill.svg ab4f31bf5b5aa32ec78cb73151ec336e93461fbf50d5786f2b0d58dbe6f5217d; V119-6 added image, each with fill, same commit, SHA-256 image.svg 642a0575f7b5a7ea2f5fefa6f27a5dc57683911845b85213a7e33652c2a3179d, image-fill.svg 8cbeb0cac6e7f683e08d8a71a5db21c10435c39d0487c3277b75b146a86abf42; V115-G3 added star, each with fill; V115-13c added link-simple, printer, first-aid-kit, users, footprints, puzzle-piece, hammer, shuffle, each with fill; V115-13a added notebook, vault, squares-four, identification-card, users-three, gift, arrows-left-right, each with fill): play, books, plus-fill variants for all, wrench, gear-six, magnifying-glass, check, caret-down, caret-left (added V115-11a), x, warning, game-controller, floppy-disk; vendored as StreamGeometry in src/Tallgrass.App/Theme/Icons.axaml by tools/win/make-icons.ps1; licence copied to src/Tallgrass.App/Assets/PHOSPHOR-LICENSE.txt) | phosphor-icons/core commit d42782b2abe747d904b971ccab48b182a1455f86, fetched 2026-10-05 | Ui.Icon, StyleGalleryWindow | https://raw.githubusercontent.com/phosphor-icons/core/v2.0.8/assets/<regular\|fill>/<name>.svg | SVGs concatenated in name order (cat .tools/phosphor/*.svg): aeaad8b6ba8055ced1fda847aac00e2fcded7c401216f8c14b85e9b3a209e44d; LICENSE b5b1f1da112d18ea2147decfd48ddc1bf2b5aeb6c265381579340e95b15a2bb2; Icons.axaml 3388e813b1c7f30f687d01a9c33ca372c4267f15d28e081b98685eff1066c0b4 |

## Kenney Interface Sounds (UI sounds, task V115-S3)

| File | Version pin | Used by | Source URL | SHA-256 |
|---|---|---|---|---|
| kenney_interface-sounds.zip (CC0 1.0, no attribution needed; Interface Sounds 1.0, 100 OGGs). Five sounds converted to 16-bit WAV (peak 0.5) with a throwaway NVorbis 0.10.5 console tool and bundled under src/Tallgrass.App/Assets/Sounds: move = tick_001, accept = select_002, back = back_001, end = error_004, hub = toggle_001 | Interface Sounds 1.0 (11 Feb 2020) | src/Tallgrass.App/UiFeedback.cs | https://kenney.nl/media/pages/assets/interface-sounds/fa43c1dd4d-1677589452/kenney_interface-sounds.zip | f2193d072726d6758a5f7871b2dcc54dcce0d5c35c6f0a62f92549b327c81232 |
| smogon-calc-0.12.0.tgz (npm @smogon/calc, MIT; dev-time only, never shipped: V166-1 reference damage rolls, installed under artifacts/V166-1/npm) | 0.12.0 | artifacts/V166-1/npm/rolls.js, data-check.js | https://registry.npmjs.org/@smogon/calc/-/calc-0.12.0.tgz | 01aede0f0d8f45807fd0cad05dd88d2a1471b2949c7c20eaa7fcd8aa93029a3c |
| pokemon-showdown-0.11.11.tgz (npm pokemon-showdown, MIT; dev-time only, never shipped: V166-1 second reference, simulator getDamage with the roll pinned) | 0.11.11 | artifacts/V166-1/npm/rolls.js, ref.js, data-check.js | https://registry.npmjs.org/pokemon-showdown/-/pokemon-showdown-0.11.11.tgz | 49af14aaed1084887f756372c7386c9987905930cc848ed31e9202c10c592d66 |
| bsp specification.md (aaaaaa123456789/bsp, doc only, dev-time, never shipped: V183-3 operand table; version 0.6.0 rev. 38; copy at artifacts/V183-3/specification.md) | master, fetched 1 Nov 2026 | plans/V183-3.md | https://raw.githubusercontent.com/aaaaaa123456789/bsp/master/specification.md | 6111886f2b1738479e4e5e16f6db6ae5342d8cdf55302b9c9ebab048e92129e7 |
| xdelta3-3.1.0-x86_64.exe.zip (jmacd/xdelta-gpl, GPL, dev-time only, never shipped: V183-4 reference decoder for the three real xdelta patches; unpacked in .tools/xdelta3) | v3.1.0 | tools/win/v183-4-oracle.ps1 | https://github.com/jmacd/xdelta-gpl/releases/download/v3.1.0/xdelta3-3.1.0-x86_64.exe.zip | B10E0D1DF3E212E5A2D37D5C088D2F72ECEC760BC3C26CAECA51499C3118B93A |
