# Read-only inspection. Does not change profiles, devices, scans or network settings.
param([string] $Workspace = "")
$ErrorActionPreference = 'Stop'
$homeDir = Join-Path $env:LOCALAPPDATA 'NetworkManagerDesktop'
if ([string]::IsNullOrWhiteSpace($Workspace)) {
    $pointer = Join-Path $homeDir 'workspace-location.json'
    if (Test-Path -LiteralPath $pointer) {
        $Workspace = Get-Content -LiteralPath $pointer -Raw -Encoding UTF8 | ConvertFrom-Json
    } else { $Workspace = $homeDir }
}
$profilesPath = Join-Path $Workspace 'profiles.json'
if (-not (Test-Path -LiteralPath $profilesPath)) {
    Write-Host "profiles.json was not found in: $Workspace"; exit 1
}
$profiles = @(Get-Content -LiteralPath $profilesPath -Raw -Encoding UTF8 | ConvertFrom-Json)
Write-Host "Data workspace: $Workspace"
Write-Host "History is scoped to a profile ID, not an IP address or adapter."
$scanOwners = @{}
foreach ($p in $profiles) {
    $folder = Join-Path (Join-Path (Join-Path $Workspace 'Data') 'Profiles') $p.Id
    $folder = Join-Path $folder 'Scans'
    $items = @(Get-ChildItem -LiteralPath $folder -Filter '*.json' -File -ErrorAction SilentlyContinue)
    $mismatches = 0
    foreach ($item in $items) {
        try {
            $scan = Get-Content -LiteralPath $item.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($scan.ProfileId -and $scan.ProfileId -ne $p.Id) { $mismatches++ }
            if ($scan.Id) {
                $id = [string]$scan.Id
                if (-not $scanOwners.ContainsKey($id)) { $scanOwners[$id] = @() }
                $scanOwners[$id] += [string]$p.Name
            }
        } catch { Write-Warning "Unreadable scan: $($item.FullName)" }
    }
    Write-Host ("{0} | ID={1} | Scans={2} | Foreign-ID={3}" -f $p.Name,$p.Id,$items.Count,$mismatches)
}
$dupes = @($scanOwners.GetEnumerator() | Where-Object { $_.Value.Count -gt 1 })
if ($dupes.Count -gt 0) {
    Write-Warning ("Same scan IDs found in multiple profile folders: {0}. Existing files were not changed." -f $dupes.Count)
    foreach ($d in $dupes) { Write-Host ("  {0}: {1}" -f $d.Key,($d.Value -join ', ')) }
}
