# End-to-end tests. They start a private copy of Offheft (own port, own data folder), and only ever delete
# files they created themselves in a temporary folder.  Usage:  pwsh tests\run.ps1
# From an administrator prompt they also check the direct file-table scan against the normal one.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot; $exe = "$root\Offheft.exe"; $open = "$root\test-door.exe"; $show = "$root\test-window.exe"
if (-not (Test-Path $exe)) { throw 'Run build.cmd first.' }
& "$root\build.cmd" test-door.exe Door tests\Door.cs; if ($LASTEXITCODE) { throw 'The test build failed.' }       # the app plus a way to delete from here
& "$root\build.cmd" test-window.exe Shots tools\Shots.cs; if ($LASTEXITCODE) { throw 'The test build failed.' }    # drives the real window off-screen
$base = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { [IO.Path]::GetTempPath().TrimEnd('\') }
$box = (New-Item -ItemType Directory "$base\offheft-test-$PID").FullName; $box = (Get-Item -LiteralPath $box).FullName
$canary = "$box-canary"; $url = 'http://localhost:7799'; $script:failed = 0; $script:passed = 0; $procs = @(); $held = $null

function Check($name, $ok) { if ($ok) { $script:passed++; "  ok    $name" } else { $script:failed++; "  FAIL  $name" } }
function Start-App([string[]]$more) {
  $a = @('--no-window') + $more + @('--port', '7799', '--data', "`"$box-data`"")
  $i = [Diagnostics.ProcessStartInfo]::new($open, ($a -join ' ')); $i.UseShellExecute = $false; $i.CreateNoWindow = $true; $i.RedirectStandardInput = $i.RedirectStandardOutput = $true
  $script:procs += $script:app = [Diagnostics.Process]::Start($i)
  $null = Wait-For { $args[0].phase -eq 'ready' }
}
function Wait-For($want) {
  foreach ($i in 1..400) { Start-Sleep -Milliseconds 500; try { $s = Invoke-RestMethod "$url/api/state" } catch { continue }; if (& $want $s) { return $s } }
  throw 'Timed out waiting for Offheft.'
}
function Ask($line) { $app.StandardInput.WriteLine($line); $app.StandardOutput.ReadLine() }
function Post($path, $body) {
  try { Invoke-RestMethod "$url$path" -Method Post -ContentType 'application/json' -Body ($body | ConvertTo-Json) }
  catch { [pscustomobject]@{ error = "$($_.ErrorDetails.Message)$($_.Exception.Message)" } }
}
function Get-Api($path, $q) { Invoke-RestMethod "$url$path`?path=$([uri]::EscapeDataString($q))" }
function Rescan($mode) { $g = (Invoke-RestMethod "$url/api/state").gen; $null = Post '/api/scan' @{ mode = $mode }; Wait-For { $args[0].phase -eq 'ready' -and ($args[0].gen -gt $g -or $args[0].message) } }
function Delete($mode, $paths) {
  $g = (Invoke-RestMethod "$url/api/state").gen; $r = Ask (@($mode) + @($paths) -join '|')
  if ($r -ne 'ok') { throw $r }; (Wait-For { $args[0].job.finished -gt $g }).job
}
function New-Bytes($path, $size) { $null = New-Item -ItemType Directory -Force (Split-Path $path); $f = [IO.File]::Create($path); $f.SetLength($size); $f.Close() }
function Remove-Link($path) { if (Test-Path -LiteralPath $path) { [IO.Directory]::Delete($path) } }

try {
  # ------------------------------------------------------------------ made-up drive: suggestions and protection
  'Demo drive'
  Start-App @('--demo'); $s = Invoke-RestMethod "$url/api/state"
  $tip = @{}; foreach ($t in $s.tips) { $tip[$t.path] = $t.verdict }
  $u = 'C:\Users\Alex'
  Check 'is marked as a demo' ($s.demo -eq $true)
  Check 'node_modules beside package.json is safe' ($tip["$u\code\shop-frontend\node_modules"] -eq 'safe')
  Check 'browser cache is safe' ($tip["$u\AppData\Local\Google\Chrome\User Data\Default\Cache"] -eq 'safe')
  Check 'old installer is safe' ($tip["$u\Downloads\StudioSuite_Setup.exe"] -eq 'safe')
  Check 'virtual machine disk needs review' ($tip["$u\AppData\Local\Docker\wsl\disk\docker_data.vhdx"] -eq 'review')
  Check 'Python environment needs review' ($tip["$u\code\image-model\.venv"] -eq 'review')
  Check 'shared cache needs review' ($tip['C:\ProgramData\PeripheralHub\cache'] -eq 'review')
  Check 'a program is offered for uninstall' ($tip['C:\Program Files\Starfall Odyssey'] -eq 'uninstall')
  Check 'no suggestion sits inside another' (-not ($s.tips.path | Where-Object { $p = $_; $s.tips.path | Where-Object { $p -ne $_ -and $p.StartsWith("$_\") } }))
  foreach ($p in 'C:\Windows', 'C:\Windows\System32', 'C:\Program Files\Blender Foundation', 'C:\pagefile.sys', 'C:\Users', $u, "$u\Documents", "$u\AppData\Local", 'C:\ProgramData\Package Cache') {
    Check "refuses to mark $p" ((Post '/api/mark' @{ path = $p }).refused.Count -eq 1)
  }
  $free = $s.free; $null = Post '/api/mark' @{ path = "$u\AppData\Local\CrashDumps" }; $j = Delete 'permanent' "$u\AppData\Local\CrashDumps"
  Check 'demo deletion frees demo space' ($j.failed -eq 0 -and (Invoke-RestMethod "$url/api/state").free -gt $free)
  $app.Kill(); $app.WaitForExit()

  # ------------------------------------------------------------------ real files, in our own folder
  'Real files'
  $null = New-Item -ItemType Directory $canary; Set-Content "$canary\alive.txt" 'alive'
  foreach ($w in 'bin', 'perm') {
    New-Bytes "$box\$w\sub\a.bin" 5000000; Set-Content "$box\$w\readonly.txt" 'ro'; (Get-Item "$box\$w\readonly.txt").IsReadOnly = $true
    $null = New-Item -ItemType Junction "$box\$w\link" -Target $canary
  }
  $deep = "\\?\$box\perm\" + ((1..5 | ForEach-Object { 'x' * 80 }) -join '\'); $null = [IO.Directory]::CreateDirectory($deep); [IO.File]::WriteAllText("$deep\deep.txt", 'deep')
  New-Bytes "$box\locked\free.bin" 3000000; New-Bytes "$box\locked\held.bin" 2000000; $held = [IO.File]::Open("$box\locked\held.bin", 'Open', 'Read', 'None')
  New-Bytes "$box\twin1.bin" 9000000; $null = New-Item -ItemType HardLink "$box\twin2.bin" -Target "$box\twin1.bin"
  New-Bytes "$box\mine\keep.bin" 1000000
  $null = New-Item -ItemType Directory -Force "$box-data"; Set-Content "$box-data\protected.txt" "# comment`n$box\mine | Test says no"

  Start-App @('--root', $box.Substring(0, 2)); $null = Rescan 'walk'
  $ls = @{}; foreach ($i in (Get-Api '/api/ls' $box).items) { $ls[$i.name] = $i }
  Check 'folder sizes add up' ([Math]::Abs($ls['bin'].size - 5000000) -lt 20000)
  Check 'a junction is not followed' ($ls['bin'].files -eq 2)
  Check 'a hard-linked file counts once' (($ls['twin1.bin'].size + $ls['twin2.bin'].size) -lt 9100000)
  $csv = "$box-data\scan.csv"; $x = Start-Process $exe "--root $($box.Substring(0, 2)) --export `"$csv`"" -PassThru; $null = $x.WaitForExit(120000)
  $row = Import-Csv $csv | Where-Object Path -eq "$box\bin"
  Check 'export lists the same sizes' ($x.ExitCode -eq 0 -and [long]$row.'Size on disk' -eq $ls['bin'].size -and $row.Files -eq 2)
  Check 'protected.txt is honoured' ((Post '/api/mark' @{ path = "$box\mine" }).refused[0] -match 'Test says no')
  Check 'its parent is protected too' ((Post '/api/mark' @{ path = $box }).refused.Count -eq 1)
  foreach ($p in 'delete', 'uninstall', 'emptybin') { Check "the API refuses to $p" ((Post "/api/$p" @{ mode = 'permanent'; paths = @("$box\bin"); key = 'x' }).error -match 'Only the person') }
  Check 'deleting something unmarked is refused' ((Ask "recycle|$box\bin") -match 'Not marked')
  $other = try { $null = Invoke-WebRequest "$url/api/state" -Headers @{ Origin = 'http://evil.test' } -UseBasicParsing; 200 } catch { [int]$_.Exception.Response.StatusCode }
  Check 'other websites are refused' ($other -eq 403)

  $null = Post '/api/mark' @{ paths = @("$box\bin", "$box\locked") }
  $j = Delete 'recycle' @("$box\bin", "$box\locked")
  $bin = $j.results | Where-Object path -eq "$box\bin"
  if ($bin.error -match 'switched off|would not put') { "  skip  recycling: $($bin.error)"; Check 'nothing was erased instead' (Test-Path "$box\bin\sub\a.bin") }
  else { Check 'a folder goes to the Recycle Bin' ($bin.ok -and -not (Test-Path "$box\bin")) }
  Check 'a folder in use is left in place' (Test-Path "$box\locked\held.bin")

  $drive = New-Object IO.DriveInfo $box.Substring(0, 1); $cap = [long](Ask 'bin size')
  if ($cap -gt 0 -and $drive.AvailableFreeSpace -gt $cap + 8GB) {
    New-Bytes "$box\huge.bin" ($cap + 1GB); $null = Rescan 'walk'; $null = Post '/api/mark' @{ path = "$box\huge.bin" }; $j = Delete 'recycle' "$box\huge.bin"
    Check 'a file too big for the bin is skipped, not erased' ($j.failed -eq 1 -and (Test-Path "$box\huge.bin")); Remove-Item "$box\huge.bin"
  } else { '  skip  file too big for the bin (bin size unknown or not enough space)' }

  $null = Post '/api/mark' @{ path = "$box\perm" }; $j = Delete 'permanent' @("$box\perm", "$box\locked")
  Check 'permanent delete handles read-only files and very long paths' (-not (Test-Path "$box\perm"))
  Check 'a partly deleted folder is reported, with the right size' ($j.failed -eq 1 -and ($j.results | Where-Object path -eq "$box\locked").size -ge 2900000)
  Check 'nothing behind a junction was touched' ((Get-Content "$canary\alive.txt") -eq 'alive')
  $held.Close(); $held = $null

  # ------------------------------------------------------------------ the window, on the made-up drive and off-screen
  'Window'
  $x = Start-Process $show "look `"$box-data\look`"" -PassThru -WindowStyle Hidden; $script:procs += $x; $null = $x.WaitForExit(120000)
  Check 'every screen opens and a deletion runs to the end' ($x.ExitCode -eq 0 -and @(Get-ChildItem "$box-data\look\*.png").Count -eq 16)

  # ------------------------------------------------------------------ direct file-table scan
  $admin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
  if ($admin -and $drive.DriveFormat -eq 'NTFS') {
    'File-table scan'
    $w = Rescan 'walk'; $a = Get-Api '/api/ls' $box; $f = Rescan 'fast'; $b = Get-Api '/api/ls' $box
    "        walk $([Math]::Round($w.seconds, 2)) s, $($w.files) files; file table $([Math]::Round($f.seconds, 2)) s, $($f.files) files"
    Check 'it ran' ($f.mode -eq 'fast')
    Check 'it finds at least as many files' ($f.files -ge $w.files * 0.99)
    Check 'it agrees on our folder' ($a.self.files -eq $b.self.files -and [Math]::Abs($a.self.size - $b.self.size) -lt 100000)
  } else { '  skip  file-table scan (needs an administrator prompt and NTFS)' }
}
finally {
  if ($held) { $held.Close() }
  foreach ($p in $procs) { if (-not $p.HasExited) { $p.Kill(); $p.WaitForExit() } }
  foreach ($w in 'bin', 'perm') { Remove-Link "$box\$w\link" }
  $sh = (New-Object -ComObject Shell.Application).Namespace(10)               # take our own test folder back out of the bin
  foreach ($i in @($sh.Items())) {
    if ($sh.GetDetailsOf($i, 1) -eq $box) {
      $p = $i.Path; Remove-Link "$p\link"; cmd /c rmdir /s /q "$p"
      $n = Split-Path $p -Leaf; if ($n.StartsWith('$R')) { Remove-Item -LiteralPath (Join-Path (Split-Path $p) ('$I' + $n.Substring(2))) -Force -ErrorAction Ignore }
    }
  }
  Start-Sleep 1; Remove-Item $open, $show -Force -ErrorAction Ignore
  foreach ($d in $box, $canary, "$box-data") { if (Test-Path -LiteralPath $d) { cmd /c rmdir /s /q "\\?\$d" } }
}
''; "$passed passed, $failed failed"; if ($failed) { exit 1 }
