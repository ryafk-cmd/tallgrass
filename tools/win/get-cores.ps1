# Puts the four buildbot-era libretro cores (mGBA, gpSP, SameBoy, Gambatte) into cores/ (gitignored). Task V200-22: they are
# no longer downloaded from the buildbot's floating "latest" URLs; each is built in Docker from the source commit pinned in
# tools/core-pins.json by tools/win/build-core.ps1 (which skips a core whose dll already matches its pinned SHA-256, so this
# is safe to run twice). melonDS and Azahar come from tools/win/build-melonds.ps1 and tools/win/build-azahar.ps1; melonDS DS
# (V200-27) from tools/docker/melondsds/build.ps1.
$ErrorActionPreference = 'Stop'
foreach ($core in 'mgba', 'gpsp', 'sameboy', 'gambatte') {
  & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'build-core.ps1') -Core $core
  if ($LASTEXITCODE -ne 0) { throw "build-core.ps1 -Core $core failed ($LASTEXITCODE)" }
}
