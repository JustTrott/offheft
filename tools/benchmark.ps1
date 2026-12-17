# Times a full scan of one drive, from starting each app to a finished CSV of every file and folder.
# Run it twice: from a normal prompt, and from an administrator prompt (each app then uses its fastest scan).
#   pwsh tools\benchmark.ps1 -WizTree C:\path\WizTree64.exe -WinDirStat C:\path\WinDirStat.exe -Out results.json
param([string]$Offheft = "$PSScriptRoot\..\Offheft.exe", [string]$WizTree, [string]$WinDirStat, [string]$Drive = 'C:',
      [int]$Rounds = 10, [string]$Work = "$env:TEMP\offheft-bench", [string]$Out = 'benchmark.json')
$ErrorActionPreference = 'Stop'
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$null = New-Item -ItemType Directory -Force $Work; $Work = (Resolve-Path $Work).Path
$apps = [ordered]@{ Offheft = @($Offheft, "--root $Drive --export `"{0}`"$(if ($admin) { ' --admin' })") }
if ($WizTree) { $apps.WizTree = @($WizTree, "`"$Drive`" /export=`"{0}`" /admin=$([int]$admin)") }
if ($WinDirStat) { $apps.WinDirStat = @($WinDirStat, "/SaveTo `"{0}`" $Drive\") }

# One run. The report is read afterwards, outside the timed part, to check that it is complete.
function Measure-Run($name) {
  $csv = "$Work\$name.csv"; Remove-Item $csv -ErrorAction Ignore
  $clock = [Diagnostics.Stopwatch]::StartNew()
  $p = Start-Process $apps[$name][0] ($apps[$name][1] -f $csv) -PassThru
  if (-not $p.WaitForExit(180000)) { $p.Kill(); throw "$name did not finish" }
  $sec = $clock.Elapsed.TotalSeconds
  if (-not (Test-Path $csv)) { throw "$name wrote no report (exit code $($p.ExitCode))" }
  $rows = 0; foreach ($l in [IO.File]::ReadLines($csv)) { $rows++ }
  [pscustomobject]@{ app = $name; admin = $admin; seconds = [Math]::Round($sec, 3); rows = $rows; mb = [Math]::Round((Get-Item $csv).Length / 1MB, 1); exit = $p.ExitCode }
}
$names = @($apps.Keys); $all = @()
foreach ($n in $names) { $null = Measure-Run $n }                          # warm-up, not counted: fills Windows' file cache for everyone
for ($r = 0; $r -lt $Rounds; $r++) {
  for ($k = 0; $k -lt $names.Count; $k++) { $x = Measure-Run $names[($r + $k) % $names.Count]; $all += $x; "$r $($x.app) $($x.seconds) s, $($x.rows) rows" }   # the order rotates
  $all | ConvertTo-Json | Set-Content $Out
}
$all | Group-Object app | ForEach-Object {
  $s = @($_.Group.seconds | Sort-Object); $m = $s.Count
  [pscustomobject]@{ App = $_.Name; Admin = $admin; Median = [Math]::Round(($s[[Math]::Floor(($m - 1) / 2)] + $s[[Math]::Floor($m / 2)]) / 2, 2); Fastest = $s[0]; Slowest = $s[-1]; Rows = $_.Group[-1].rows }
} | Format-Table | Out-String
