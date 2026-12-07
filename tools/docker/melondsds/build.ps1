# V200-27-B1: builds melondsds_libretro.dll (melonDS DS v1.4.0, static win-x64) offline in Docker. Two stages, so the
# caller waits on the container in bounded steps (README.md):
#   build.ps1 -Start <n> [-NoCache]   lock check, pins verified, image built, container tallgrass-melondsds-<n> started
#                                     with --network none --cpus 8 (the compile is the image's CMD)
#   build.ps1 -Collect <n>            after the container exited: log to logs\V200-27-B1-build<n>.txt, proof files to
#                                     artifacts\track\melondsds\ (run 1) or artifacts\track\melondsds\run<n>\, container removed
# In a worktree run it through track-env.cmd (machine-lock.ps1 refuses without those settings):
#   cmd /c "tools\win\track-env.cmd powershell -NoProfile -ExecutionPolicy Bypass -File tools\docker\melondsds\build.ps1 -Start 1"
# Exit 0 ok; 1 failed; 3 deferred (another owner holds the machine lock at EXCLUSIVE; nothing ran); 5 refused (no track env).
# V200-27d, with -Collect: -Task <id> logs to logs\<id>-build<n>.txt; -OutDir <dir> puts the proof files in <dir>\run<n>\
# (defaults: the B1 places above).
param([int]$Start = 0, [int]$Collect = 0, [switch]$NoCache, [string]$Task = 'V200-27-B1', [string]$OutDir = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
$ctx = Join-Path $root '.tools\src\melondsds'
function Native([scriptblock]$b) { $ErrorActionPreference = 'Continue'; $o = & $b 2>&1; $script:nx = $LASTEXITCODE; ($o | ForEach-Object { "$_" }) -join "`n" }

if ($Start -gt 0) {
    $n = $Start; $box = "tallgrass-melondsds-$n"; $image = "tallgrass-melondsds:$n"
    $o = Native { powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $root 'tools\win\machine-lock.ps1') check docker }
    if ($nx -ne 0) { "lock check exit ${nx}: $o"; exit $nx }
    $o = Native { powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'clone-deps.ps1') -VerifyOnly }
    if ($nx -ne 0) { "pins not verified:`n$o"; exit 1 }
    if (Native { docker ps -a -q --filter "name=^$box$" }) { "container $box already exists; Collect it or docker rm it first"; exit 1 }
    Set-Content -Path (Join-Path $ctx '.dockerignore') -Value "**/.git`nbuild`nbuild.log" -Encoding ascii
    # V200-27d: the carried source patches go into the context; the image's CMD applies them before the compile.
    $pdir = Join-Path $ctx 'tallgrass-patches'
    if (Test-Path $pdir) { Remove-Item $pdir -Recurse -Force }
    New-Item -ItemType Directory $pdir | Out-Null
    Copy-Item (Join-Path $PSScriptRoot '*.patch') $pdir
    $noCacheArg = if ($NoCache) { '--no-cache' } else { $null }
    $o = Native { docker build -q $noCacheArg -t $image -f (Join-Path $PSScriptRoot 'Dockerfile') $ctx }
    if ($nx -ne 0) { "docker build failed ($nx): $o"; exit 1 }
    $o = Native { docker run -d --network none --cpus 8 --name $box $image }
    if ($nx -ne 0) { "docker run failed ($nx): $o"; exit 1 }
    "started $box from $image; NetworkMode=$(Native { docker inspect -f '{{.HostConfig.NetworkMode}}' $box }); NanoCpus=$(Native { docker inspect -f '{{.HostConfig.NanoCpus}}' $box })"
    exit 0
}
if ($Collect -gt 0) {
    $n = $Collect; $box = "tallgrass-melondsds-$n"
    $state = Native { docker inspect -f '{{.State.Status}} {{.State.ExitCode}} {{.HostConfig.NetworkMode}} {{.State.StartedAt}} {{.State.FinishedAt}}' $box }
    if ($nx -ne 0) { "no container ${box}: $state"; exit 1 }
    $status, $code, $net, $t0, $t1 = $state.Split(' ')
    if ($status -ne 'exited') { "$box is $status, not exited; wait first"; exit 1 }
    $log = Join-Path $root "logs\$Task-build$n.txt"
    Native { docker cp "${box}:/src/build.log" $log } | Out-Null
    Add-Content -Path $log -Value "== container $box exit $code NetworkMode=$net started $t0 finished $t1" -Encoding ascii
    if ($code -ne '0') { Native { docker rm $box } | Out-Null; "FAILED: $box exit $code (NetworkMode $net); log $log; container removed"; exit 1 }
    $out = Join-Path $root 'artifacts\track\melondsds'
    if ($OutDir) { $out = Join-Path $root $OutDir }
    if ($n -ne 1 -or $OutDir) { $out = Join-Path $out "run$n" }
    New-Item -ItemType Directory -Force $out | Out-Null
    $o = Native { docker cp "${box}:/out/." $out }
    if ($nx -ne 0) { "copy out failed ($nx): $o"; exit 1 }
    Native { docker rm $box } | Out-Null
    "collected $box exit 0 NetworkMode=$net into $out; sha256 $((Get-Content (Join-Path $out 'sha256.txt')).Trim()); size $((Get-Content (Join-Path $out 'size.txt')).Trim())"
    exit 0
}
'usage: build.ps1 -Start <n> [-NoCache] | -Collect <n>'
exit 1
