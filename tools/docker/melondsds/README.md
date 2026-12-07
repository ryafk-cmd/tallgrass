# melonDS DS core build (V200-27-B1)

Builds `melondsds_libretro.dll` (melonDS DS v1.4.0, melonds-ds commit f394adba) as a static win-x64 dll inside Docker
with `--network none`. Built-in BIOS and firmware only; nothing is downloaded during the build.

## Files
- `deps.txt` - melonds-ds plus its 11 dependencies, each at a full 40-hex commit ID.
- `clone-deps.ps1` - clones them (network on, on the host) into `.tools\src\melondsds\` (git-ignored) in FetchContent's
  `deps/<name>-src` layout and checks every HEAD against its pin; `-VerifyOnly` only checks.
- `Dockerfile` - MXE static mingw image pinned by digest (GCC 11.4.0, binutils 2.38, cmake 3.29.3). The compile is the
  container's CMD: networking ON as upstream CI builds it (libslirp static; wpcap.dll only loaded by name at run time if
  the user picks Direct mode), LTO off, `FETCHCONTENT_FULLY_DISCONNECTED` plus a `FETCHCONTENT_SOURCE_DIR_<NAME>` per
  dependency, no PE link timestamp, export-directory TimeDateStamp zeroed, stripped.
- `build.ps1` - `-Start <n> [-NoCache]` (machine-lock check, pin check, image build, container
  `tallgrass-melondsds-<n>` started with `--network none --cpus 8`) and `-Collect <n>` (log to
  `logs\V200-27-B1-build<n>.txt`, proof files to `artifacts\track\melondsds\run<n>\`, container removed).

## Run (from the checkout root)
```
powershell -NoProfile -ExecutionPolicy Bypass -File tools\docker\melondsds\clone-deps.ps1
cmd /c "tools\win\track-env.cmd powershell -NoProfile -ExecutionPolicy Bypass -File tools\docker\melondsds\build.ps1 -Start 1"
docker wait tallgrass-melondsds-1
cmd /c "tools\win\track-env.cmd powershell -NoProfile -ExecutionPolicy Bypass -File tools\docker\melondsds\build.ps1 -Collect 1"
```
`track-env.cmd` is needed in a worktree only. Each build takes about 2 minutes.

## Result (14 Nov 2026)
- sha256 `c64e24275df9e953c0f5372183f42653ef3adab21c9f4761d4650e6e5358d23a`, 5,090,304 bytes; the same bytes from a
  cached and a `--no-cache` build (reproducible).
- Imports: KERNEL32.dll, msvcrt.dll, WS2_32.dll, IPHLPAPI.DLL (Windows system DLLs only).
- The player turns the network off with core option `melonds_network_mode` = `disabled`.

## Carried patch (V200-27d)
- `melondsds-rom-one-copy.patch` - keeps one full ROM copy after load instead of two (about 128 MB less for Platinum).
  `build.ps1 -Start` copies every `*.patch` here into the context; the container applies each with `patch -p1 --fuzz=0`
  in `melonds-ds/` before CMake, and the build stops if one does not apply cleanly. GPL-3.0: the patch ships with any
  release that carries a dll built from it, and the pin row names it: the melonDS DS row's `"patches"` (empty for the
  unpatched c64e2427) lists the repo paths, and build-release.ps1 copies exactly those into `licenses\`.
- Built 15 Nov 2026 (V200-27d D5, patch revision 2): builds 8 (cached) and 9 (`--no-cache`) byte-identical, sha256
  `f0101b34a27d8aa74da773732108e8c92bd096d9db44341d8002f1159c5b6da3`, 5,092,352 bytes, the same 4 imports; the patch
  applied cleanly with `/usr/bin/patch`. This is now the pinned dll. (Revision 1, builds 6-7 a43d9955, restored the
  cart's re-encrypted secure area on reset, which the built-in BIOS refuses: crash after retro_reset; revision 2 keeps the
  loaded 2 KB and writes it back.) the unpatched c64e2427 above is kept for rollback as
  `artifacts\V200-27d\melondsds_libretro-c64e2427.dll` (this folder no longer rebuilds it: build.ps1 applies every `*.patch`).
- `-Collect <n> -Task V200-27d-D3 -OutDir artifacts\V200-27d` puts the log and proof files in the task's places.
