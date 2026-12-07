# Task D1-2: builds cores/melonds_libretro.dll from source (github.com/libretro/melonDS at a pinned commit) in Docker.
# Safe to run twice: skips the build when the DLL already matches the pinned SHA-256. No BIOS/firmware is involved:
# the core boots games directly with melonDS's built-in FreeBIOS (knowledge/libretro.md, melonDS section) and a
# generated firmware (patched in DS-FW with Wi-Fi calibration data; see tools/docker/melonds/*.patch).
param([switch]$Force)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
# V200 S0: machine lock first (tools\win\machine-lock.ps1): exit 3 (deferred) while another run holds EXCLUSIVE; 5 refused.
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'machine-lock.ps1') check docker
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$commit ="66b5d2634cd0a79030562811e6e05f5532f800ba"   # libretro/melonDS master, 2026-09-30
$pinnedSha = "f1a630127dac83c35f2a7e5d67882ac6c1c620614deba53a7319e92abfc75fb5"   # V118-3b build with tallgrass-mp-sync.patch (0.9.5 Wifi + Win32 LocalMP + 10 s MP timeout log), 2026-10-09 (first sync build 026699d4..., V118-2 build a2d197cf...)
$dll = Join-Path $root "cores/melonds_libretro.dll"
$tag = "tallgrass-melonds:$($commit.Substring(0, 12))"

if (-not $Force -and (Test-Path $dll) -and $pinnedSha) {
    $sha = (Get-FileHash $dll -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($sha -eq $pinnedSha) { Write-Output "melonds_libretro.dll already built ($sha)"; exit 0 }
}

# Source: cloned on the host (see the Dockerfile for why), shallow, at exactly the pinned commit.
$src = Join-Path $root ".tools/src/melonDS"
if (-not (Test-Path (Join-Path $src ".git"))) {
    New-Item -ItemType Directory -Force $src | Out-Null
    git -C $src init -q
    git -C $src config core.autocrlf false   # LF sources for the Linux toolchain
    git -C $src remote add origin https://github.com/libretro/melonDS
}
if ((git -C $src rev-parse -q --verify HEAD) -ne $commit) {   # -q: silent on a fresh repo (PS 5.1 + Stop turns stderr into a throw)
    git -C $src fetch -q --depth 1 origin $commit
    if ($LASTEXITCODE -ne 0) { throw "git fetch $commit failed ($LASTEXITCODE)" }
    git -C $src -c advice.detachedHead=false checkout -q FETCH_HEAD
}
# Task DS-FW (ESC-4): Tallgrass's patches on the pinned source, applied to a clean tree so a rerun never double-applies.
# tallgrass-firmware-wifi.patch gives the generated firmware upstream melonDS's Wi-Fi calibration header (fixed MAC,
# fixed user settings), without which Gen 4-5 Pokemon main menus hit "A communication error" and hang on CONTINUE.
git -C $src checkout -q -- .
foreach ($patch in Get-ChildItem (Join-Path $root "tools/docker/melonds") -Filter *.patch | Sort-Object Name) {
    git -C $src apply $patch.FullName
    if ($LASTEXITCODE -ne 0) { throw "git apply $($patch.Name) failed ($LASTEXITCODE)" }
}
docker build -q -t $tag -f (Join-Path $root "tools/docker/melonds/Dockerfile") $src
if ($LASTEXITCODE -ne 0) { throw "docker build failed ($LASTEXITCODE)" }
$out = (Join-Path $root "cores") -replace '\\', '/'
docker run --rm -v "${out}:/out" $tag
if ($LASTEXITCODE -ne 0) { throw "docker run (copy out) failed ($LASTEXITCODE)" }

$sha = (Get-FileHash $dll -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Output "built $dll ($((Get-Item $dll).Length) bytes) sha256=$sha"
if ($pinnedSha -and $sha -ne $pinnedSha) { Write-Output "NOTE: differs from pinned $pinnedSha (mingw builds are not bit-reproducible; update the pin if intended)" }
