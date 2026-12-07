# V200-27-B1: clones melonDS DS and its 11 dependencies on the host, each at the full commit ID in deps.txt, into
# <checkout>\.tools\src\melondsds\ (git-ignored; FetchContent's layout, so the Docker build needs no network).
# The tools/win/build-core.ps1 way: init, fetch --depth 1 origin <sha> when the commit is missing, checkout --force <sha>,
# then HEAD must equal the pin and the tree must be clean, else it stops. Network is used only when a commit is missing.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\docker\melondsds\clone-deps.ps1 [-VerifyOnly]
#   -VerifyOnly  no fetch or checkout: only checks that every folder is at its pin with a clean tree (build.ps1 runs this).
# Exit 0: all 12 at their pins. Exit 1: a row without a 40-hex ID, a fetch/checkout failure, or a HEAD or tree mismatch.
param([switch]$VerifyOnly)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
$base = Join-Path $root '.tools\src\melondsds'

function Invoke-Git([string]$dir, [string[]]$a) {
    $ErrorActionPreference = 'Continue'   # PS 5.1 turns native stderr into a throw under Stop
    $out = & git -C $dir @a 2>&1
    $script:gitExit = $LASTEXITCODE
    ($out | ForEach-Object { "$_" }) -join "`n"
}

$rows = Get-Content (Join-Path $PSScriptRoot 'deps.txt') | Where-Object { $_ -and -not $_.StartsWith('#') }
if ($rows.Count -ne 12) { "FAIL: deps.txt has $($rows.Count) rows, expected 12"; exit 1 }
$bad = 0
foreach ($row in $rows) {
    $folder, $url, $ref, $sha = $row.Split('|')
    if ($sha -notmatch '^[0-9a-f]{40}$') { "FAIL: $folder has no full commit ID ('$sha')"; exit 1 }
    $dir = Join-Path $base $folder
    if (-not $VerifyOnly) {
        if (-not (Test-Path (Join-Path $dir '.git'))) {
            New-Item -ItemType Directory -Force $dir | Out-Null
            Invoke-Git $dir @('init', '-q') | Out-Null
            Invoke-Git $dir @('remote', 'add', 'origin', $url) | Out-Null
        }
        Invoke-Git $dir @('config', 'core.autocrlf', 'false') | Out-Null   # LF sources for the Linux toolchain
        if ((Invoke-Git $dir @('remote', 'get-url', 'origin')) -ne $url) { Invoke-Git $dir @('remote', 'set-url', 'origin', $url) | Out-Null }
        if ((Invoke-Git $dir @('rev-parse', '-q', '--verify', "$sha^{commit}")) -ne $sha) {
            $o = Invoke-Git $dir @('fetch', '-q', '--depth', '1', 'origin', $sha)
            if ($gitExit -ne 0) { "FAIL: fetch $sha from $url ($gitExit): $o"; exit 1 }
        }
        $o = Invoke-Git $dir @('-c', 'advice.detachedHead=false', 'checkout', '-q', '--force', $sha)
        if ($gitExit -ne 0) { "FAIL: checkout $sha in $folder ($gitExit): $o"; exit 1 }
    }
    $head = Invoke-Git $dir @('rev-parse', 'HEAD')
    $dirty = Invoke-Git $dir @('status', '--porcelain', '--untracked-files=all')
    if ($head -ne $sha) { "FAIL: $folder HEAD $head is not the pin $sha"; $bad++ }
    elseif ($dirty) { "FAIL: $folder has changes or untracked files"; $bad++ }
    else { "OK $folder $sha ($ref)" }
}
if ($bad) { "FAIL: $bad of 12 not at their pins"; exit 1 }
"ALL 12 AT PINS"
exit 0
