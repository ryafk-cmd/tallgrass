# Task V13-2: builds cores/azahar_libretro.dll from source (github.com/azahar-emu/azahar at a pinned tag) in Docker.
# Safe to run twice: skips the build when the DLL already matches the pinned SHA-256. No keys, system files or firmware
# are involved: the core runs decrypted dumps with its HLE services (knowledge/azahar.md).
# The full compile takes longer than one headless tool call, so it runs in a named container and this script waits at
# most -WaitMinutes per call: exit 0 = DLL copied to cores/, exit 2 = still compiling (run again to keep waiting),
# exit 1 = failed (tail of the container's build.log printed; run again to retry incrementally, or -Force to start over).
param([switch]$Force, [int]$WaitMinutes = 9)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
# V200 S0: machine lock first (tools\win\machine-lock.ps1): exit 3 (deferred) while another run holds EXCLUSIVE; 5 refused.
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'machine-lock.ps1') check docker
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$gitTag ="2126.1.2"
$commit = "9e6f523a57fac9564ac0bf8286db3c3702d301ec"   # azahar-emu/azahar tag 2126.1.2
$pinnedSha = "ccd18d767604f5b139f3cc15ff2d25c1736cb09c4e3a13ae7bdc7b8d6af4a76f"   # first verified build, 2026-09-30 (imports only system DLLs; boots Sun)
$buildbotSha = "2fe6adc3cd20aea32419548c03994cc4c0feea8322d033a09612193971d518c8"   # Spike C's buildbot DLL (tools/DOWNLOADS.md)
$dll = Join-Path $root "cores/azahar_libretro.dll"
$image = "tallgrass-azahar:$gitTag"
$box = "tallgrass-azahar-build"

if (-not $Force -and (Test-Path $dll) -and $pinnedSha) {
    $sha = (Get-FileHash $dll -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($sha -eq $pinnedSha) { Write-Output "azahar_libretro.dll already built ($sha)"; exit 0 }
}

# Keep the buildbot DLL Spike C used, for side-by-side comparison, before the local build replaces it.
if ((Test-Path $dll) -and (Get-FileHash $dll -Algorithm SHA256).Hash.ToLowerInvariant() -eq $buildbotSha) {
    $keep = Join-Path $root ".tools/azahar-buildbot"
    New-Item -ItemType Directory -Force $keep | Out-Null
    Copy-Item $dll (Join-Path $keep "azahar_libretro.dll") -Force
}

$state = (docker ps -a --filter "name=^$box$" --format "{{.State}}") | Select-Object -First 1
if ($Force -and $state) { docker rm -f $box | Out-Null; $state = $null }

if (-not $state) {
    # Source: cloned on the host (see the Dockerfile for why), shallow, at exactly the pinned tag, with all submodules.
    # LF everywhere (core.autocrlf false, also inside each submodule) for the Linux toolchain.
    $src = Join-Path $root ".tools/src/azahar"
    if (-not (Test-Path (Join-Path $src ".git"))) {
        git -c core.autocrlf=false -c advice.detachedHead=false clone -q --depth 1 --branch $gitTag https://github.com/azahar-emu/azahar $src
        if ($LASTEXITCODE -ne 0) { throw "git clone $gitTag failed ($LASTEXITCODE)" }
        git -C $src config core.autocrlf false
    }
    if ((git -C $src rev-parse HEAD) -ne $commit) { throw "$src is not at $commit; delete it and rerun" }
    git -C $src -c core.autocrlf=false submodule update -q --init --recursive --depth 1 --jobs 8
    if ($LASTEXITCODE -ne 0) { throw "git submodule update failed ($LASTEXITCODE)" }
    git -C $src submodule foreach -q --recursive "git config core.autocrlf false"
    Set-Content -Path (Join-Path $src ".dockerignore") -Value "**/.git`nbuild" -Encoding ascii

    docker build -q -t $image --build-arg GIT_COMMIT=$commit --build-arg GIT_TAG=$gitTag -f (Join-Path $root "tools/docker/azahar/Dockerfile") $src | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "docker build failed ($LASTEXITCODE)" }
    docker create --name $box $image | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "docker create failed ($LASTEXITCODE)" }
    $state = "created"
}

$exit = (docker inspect -f "{{.State.ExitCode}}" $box)
if ($state -eq "created" -or ($state -eq "exited" -and $exit -ne "0")) {
    docker start $box | Out-Null   # a restart continues from the container's own build/ folder
    if ($LASTEXITCODE -ne 0) { throw "docker start failed ($LASTEXITCODE)" }
    Write-Output "compile started $(Get-Date -Format s)"
}

$deadline = (Get-Date).AddMinutes($WaitMinutes)
while ((docker inspect -f "{{.State.Running}}" $box) -eq "true" -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 20 }

$log = Join-Path $env:TEMP "tallgrass-azahar-build.log"
docker cp "${box}:/src/azahar/build.log" $log | Out-Null
if ((docker inspect -f "{{.State.Running}}" $box) -eq "true") {
    $step = Get-Content $log -ErrorAction SilentlyContinue | Where-Object { $_ -match '^\[\d+/\d+\]' } | Select-Object -Last 1
    Write-Output "RUNNING: still compiling ($(if ($step) { $step.Substring(0, [Math]::Min(60, $step.Length)) } else { 'configuring' })); run again to keep waiting"
    exit 2
}
if ((docker inspect -f "{{.State.ExitCode}}" $box) -ne "0") {
    Write-Output "FAILED: compile exited $(docker inspect -f '{{.State.ExitCode}}' $box); last lines of build.log:"
    Get-Content $log -Tail 30 -ErrorAction SilentlyContinue
    exit 1
}

docker cp "${box}:/src/azahar/build/bin/Release/azahar_libretro.dll" $dll | Out-Null
if ($LASTEXITCODE -ne 0) { throw "docker cp (copy out) failed ($LASTEXITCODE)" }
docker rm $box | Out-Null
$sha = (Get-FileHash $dll -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Output "built $dll ($((Get-Item $dll).Length) bytes) sha256=$sha"
if ($pinnedSha -and $sha -ne $pinnedSha) { Write-Output "NOTE: differs from pinned $pinnedSha (mingw builds are not bit-reproducible; update the pin if intended)" }
