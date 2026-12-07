# Task V200-22: builds one of the four cores the libretro buildbot used to supply (mGBA, SameBoy, gpSP, Gambatte) from the
# source commit pinned in tools/core-pins.json, in Docker (tools/docker/libretro-make/Dockerfile), the way build-melonds.ps1
# builds melonDS. Safe to run twice: skips the build when cores/<core>_libretro.dll already matches the pinned SHA-256 of a
# source build. While a pin still describes the buildbot dll ("how" starts with "libretro buildbot") the build always runs.
# The first time a core is rebuilt, the buildbot dll is kept as cores/<core>_libretro.buildbot.bak until the new one is proven.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools/win/build-core.ps1 -Core mgba|sameboy|gpsp|gambatte [-Force]
param(
    [Parameter(Mandatory = $true)][ValidateSet('mgba', 'sameboy', 'gpsp', 'gambatte')][string]$Core,
    [switch]$Force
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
# V200 S0: machine lock first (tools\win\machine-lock.ps1): exit 3 (deferred) while another run holds EXCLUSIVE; 5 refused.
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'machine-lock.ps1') check docker
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$fileName = "${Core}_libretro.dll"
$pin = (Get-Content -Raw (Join-Path $root "tools/core-pins.json") | ConvertFrom-Json).cores | Where-Object { $_.file -eq $fileName }
if (-not $pin) { throw "no entry for $fileName in tools/core-pins.json" }
$commit = $pin.commit
if ($commit -notmatch '^[0-9a-f]{40}$') { throw "core-pins.json: $fileName commit '$commit' is not 40 hex characters" }
$pinnedSha = $pin.sha256
$isBuildbotPin = "$($pin.how)" -like 'libretro buildbot*'
$dll = Join-Path $root "cores/$fileName"
$tag = "tallgrass-core-${Core}:$($commit.Substring(0, 12))"

if (-not $Force -and -not $isBuildbotPin -and (Test-Path $dll) -and $pinnedSha) {
    $sha = (Get-FileHash $dll -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($sha -eq $pinnedSha) { Write-Output "$fileName already built ($sha)"; exit 0 }
}

# The version string each core reports carries the short commit (and, for mGBA, a commit count): rebuild it exactly.
$gitShort = $commit.Substring(0, 7)
$gitRev = "0"
if ($Core -eq 'mgba') {
    if ("$($pin.version)" -match '^[0-9.]+-(\d+)-[0-9a-f]+$') { $gitRev = $Matches[1] } else { throw "core-pins.json: mGBA version '$($pin.version)' has no commit count" }
}

# Source: cloned on the host (see the Dockerfile for why) from the pinned repo, at exactly the pinned commit. A commit no
# branch holds any more (SameBoy's force-pushed libretro branch) is still fetchable from GitHub by its full SHA.
$src = Join-Path $root ".tools/src/$Core"
if (-not (Test-Path (Join-Path $src ".git"))) {
    New-Item -ItemType Directory -Force $src | Out-Null
    git -C $src init -q
    git -C $src remote add origin $pin.repo
}
git -C $src config core.autocrlf false   # LF sources for the Linux toolchain
if ((git -C $src remote get-url origin) -ne $pin.repo) { git -C $src remote set-url origin $pin.repo }
if ((git -C $src rev-parse -q --verify "$commit^{commit}") -ne $commit) {   # -q: silent when missing (PS 5.1 + Stop turns stderr into a throw)
    git -C $src fetch -q --depth 1 origin $commit
    if ($LASTEXITCODE -ne 0) { throw "git fetch $commit from $($pin.repo) failed ($LASTEXITCODE)" }
}
# --force: also fills a working tree that is missing or dirty (a --no-checkout clone already at the commit).
git -C $src -c advice.detachedHead=false checkout -q --force $commit
if ($LASTEXITCODE -ne 0) { throw "git checkout $commit failed ($LASTEXITCODE)" }
if ((git -C $src rev-parse HEAD) -ne $commit) { throw "$src is not at $commit" }

docker build -q -t $tag --build-arg CORE=$Core --build-arg GIT_SHORT=$gitShort --build-arg GIT_REV=$gitRev --build-arg GIT_COMMIT=$commit -f (Join-Path $root "tools/docker/libretro-make/Dockerfile") $src
if ($LASTEXITCODE -ne 0) { throw "docker build failed ($LASTEXITCODE)" }

# Keep the buildbot dll until the source build is proven (golden + link runs, V200-22 S6).
$bak = Join-Path $root "cores/${Core}_libretro.buildbot.bak"
if ($isBuildbotPin -and (Test-Path $dll) -and -not (Test-Path $bak)) {
    $sha = (Get-FileHash $dll -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($sha -eq $pinnedSha) { Copy-Item $dll $bak; Write-Output "kept the buildbot dll as $bak" }
}

$out = (Join-Path $root "cores") -replace '\\', '/'
docker run --rm -v "${out}:/out" $tag
if ($LASTEXITCODE -ne 0) { throw "docker run (copy out) failed ($LASTEXITCODE)" }

$sha = (Get-FileHash $dll -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Output "built $dll ($((Get-Item $dll).Length) bytes) sha256=$sha"
if ($pinnedSha -and $sha -ne $pinnedSha) { Write-Output "NOTE: differs from pinned $pinnedSha (mingw builds are not bit-reproducible; once proven, update sha256, built and how in tools/core-pins.json)" }
