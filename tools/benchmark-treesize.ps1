# Compares Offheft with TreeSize Free, which can't write a report and exit, so its window is timed instead:
# from starting it with a drive to the last moment it used the processor (then at least 2 quiet seconds).
# "TreeSize start-up" is the same measurement on an empty folder. Offheft is timed writing a full CSV and exiting.
#   pwsh tools\benchmark-treesize.ps1 -TreeSize C:\path\TreeSizeFree.exe -Out results.json
param([string]$Offheft = "$PSScriptRoot\..\Offheft.exe", [Parameter(Mandatory)][string]$TreeSize, [string]$Drive = 'C:',
      [int]$Rounds = 10, [string]$Work = "$env:TEMP\offheft-bench", [string]$Out = 'benchmark.json')
$ErrorActionPreference = 'Stop'
$admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$null = New-Item -ItemType Directory -Force "$Work\empty"; $Work = (Resolve-Path $Work).Path
Add-Type -Namespace W -Name U -MemberDefinition '[DllImport("user32")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f); [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, int[] r);'
Add-Type -AssemblyName System.Drawing

function Save-Window($p, $file) {                                           # only this app's own window, to check that the scan finished
  $r = New-Object int[] 4; $null = [W.U]::GetWindowRect($p.MainWindowHandle, $r)
  $b = New-Object Drawing.Bitmap ([Math]::Max(1, $r[2] - $r[0])), ([Math]::Max(1, $r[3] - $r[1])); $g = [Drawing.Graphics]::FromImage($b)
  $dc = $g.GetHdc(); $null = [W.U]::PrintWindow($p.MainWindowHandle, $dc, 2); $g.ReleaseHdc($dc); $b.Save($file); $g.Dispose(); $b.Dispose()
}
function Measure-Window($target, $shot) {
  $clock = [Diagnostics.Stopwatch]::StartNew(); $p = Start-Process $TreeSize "`"$target`"" -PassThru; $busy = 0; $seen = 0
  while ($clock.Elapsed.TotalSeconds -lt 120) {
    Start-Sleep -Milliseconds 50; $p.Refresh(); if ($p.HasExited) { throw 'TreeSize closed by itself' }
    $cpu = $p.TotalProcessorTime.TotalMilliseconds; $now = $clock.Elapsed.TotalSeconds
    if ($cpu - $seen -ge 30) { $seen = $cpu; $busy = $now } elseif ($now - $busy -gt 2 -and $p.MainWindowHandle -ne 0) { break }
  }
  if ($shot) { Save-Window $p $shot }
  $null = $p.CloseMainWindow(); if (-not $p.WaitForExit(1500)) { $p.Kill(); $p.WaitForExit() }
  $busy
}
function Measure-Offheft {
  $csv = "$Work\offheft.csv"; Remove-Item $csv -ErrorAction Ignore; $clock = [Diagnostics.Stopwatch]::StartNew()
  $p = Start-Process $Offheft "--root $Drive --export `"$csv`"$(if ($admin) { ' --admin' })" -PassThru; $p.WaitForExit(); $s = $clock.Elapsed.TotalSeconds
  if ($p.ExitCode) { throw 'Offheft failed' }; $s
}
$tests = [ordered]@{ 'Offheft' = { Measure-Offheft }; 'TreeSize' = { Measure-Window "$Drive\" $shot }; 'TreeSize start-up' = { Measure-Window "$Work\empty" $null } }
$names = @($tests.Keys); $all = @(); $shot = $null
foreach ($n in $names) { $null = & $tests[$n] }                             # warm-up, not counted
for ($r = 0; $r -lt $Rounds; $r++) {
  $shot = if ($r -eq $Rounds - 1) { "$Work\treesize.png" }
  for ($k = 0; $k -lt $names.Count; $k++) { $n = $names[($r + $k) % $names.Count]; $s = [Math]::Round((& $tests[$n]), 3); $all += [pscustomobject]@{ app = $n; admin = $admin; seconds = $s }; "$r $n $s s" }
  $all | ConvertTo-Json | Set-Content $Out
}
$all | Group-Object app | ForEach-Object { $s = @($_.Group.seconds | Sort-Object); $m = $s.Count
  [pscustomobject]@{ App = $_.Name; Admin = $admin; Median = [Math]::Round(($s[[Math]::Floor(($m - 1) / 2)] + $s[[Math]::Floor($m / 2)]) / 2, 2); Fastest = $s[0]; Slowest = $s[-1] } } | Format-Table | Out-String
