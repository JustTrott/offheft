# Records the README images from the demo drive, with the real window off-screen.  Needs ffmpeg:  pwsh tools\shots.ps1
$ErrorActionPreference = 'Stop'; $root = Split-Path $PSScriptRoot; Set-Location $root; $tmp = "$([IO.Path]::GetTempPath())offheft-shots-$PID"
try {
  .\build.cmd shots.exe Shots tools\Shots.cs; if ($LASTEXITCODE) { throw 'The build failed.' }
  function Shoot { $p = Start-Process .\shots.exe $args -PassThru -Wait -WindowStyle Hidden; if ($p.ExitCode) { throw "shots.exe $args failed." } }
  foreach ($loop in 'demo', 'explore', 'assistant') {
    Shoot $loop "$tmp\$loop"
    ffmpeg -y -loglevel error -f concat -safe 0 -i "$tmp\$loop\list.txt" -vf 'fps=10,scale=1000:-1:flags=lanczos,split[a][b];[a]palettegen=max_colors=160:stats_mode=diff[p];[b][p]paletteuse=dither=none:diff_mode=rectangle' "docs\$loop.gif"
    if ($LASTEXITCODE) { throw 'ffmpeg failed.' }; "$loop.gif  $((Get-ChildItem "$tmp\$loop\*.png").Count) frames, $([Math]::Round((Get-Item "docs\$loop.gif").Length / 1MB, 1)) MB"
  }
  Shoot map "$tmp\map"; Copy-Item "$tmp\map\map.png" docs\map.png
  Shoot social "$tmp\social" docs\map.png; Copy-Item "$tmp\social\social.png" docs\social.png
}
finally { Remove-Item .\shots.exe -ErrorAction Ignore; Remove-Item $tmp -Recurse -Force -ErrorAction Ignore }
