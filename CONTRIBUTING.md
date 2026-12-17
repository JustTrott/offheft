# Contributing

## Add a cleanup rule

Most suggestions are a single line in [`src/rules.txt`](src/rules.txt). The top of that file explains the format. For example:

```
safe | dir | projects | target + Cargo.toml | Rust build output | Rebuilt by cargo build.
```

Only use `safe` if the files come back by themselves and the user can't lose anything they made. Use `review` if you aren't sure. In the pull request, please say how you know the files get recreated.

## Build and test

`build.cmd` uses the C# compiler that comes with Windows, so you don't need to install anything to build. That compiler is old and only knows C# 5, which means you can't use things like `?.` or `$""`.

```powershell
.\build.cmd
pwsh tests\run.ps1
.\Offheft.exe --demo
```

The tests need PowerShell 7 (`pwsh`). They make their own files in a temporary folder and only delete those. The file-table scan is only tested if you run them from an administrator prompt.

The window is WPF, which also comes with Windows. Its layout and styles are in `ui/window.xaml`, and that file is built into the exe, so rebuild after changing it.

Please take screenshots with `--demo`, which shows a made-up drive, so your own folder names don't end up in them. To record the README images again, run `pwsh tools\shots.ps1` (you'll need ffmpeg).

## Where things are

| file | what it does |
|---|---|
| `src/Program.cs` | start-up, scanning, marks, deleting |
| `src/Window.cs`, `ui/window.xaml` | the window |
| `src/Map.cs` | the treemap |
| `src/Server.cs` | the local API |
| `src/Walk.cs` | normal scan |
| `src/Mft.cs` | administrator scan of the NTFS file table |
| `src/Tree.cs` | the scanned tree in memory and on disk |
| `src/Rules.cs`, `src/rules.txt` | protected locations and suggestions |
| `src/Delete.cs` | Recycle Bin and permanent deletion |
| `src/Apps.cs` | finding and starting uninstallers |
| `src/Demo.cs` | the demo drive |

If you change `Delete.cs` or the protected locations, please add a test for it in `tests/run.ps1`.
