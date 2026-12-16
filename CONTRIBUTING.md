# Contributing

## Add a cleanup rule

This is the easiest way to help. Each suggestion is one line in [`src/rules.txt`](src/rules.txt), and the format is explained at the top of that file:

```
safe | dir | projects | target + Cargo.toml | Rust build output | Rebuilt by cargo build.
```

Use `safe` only when the files come back by themselves and nothing the user made is lost. If in doubt, use `review`. Say in the pull request how you know the files are recreated.

## Build and test

You need Windows and nothing else. `build.cmd` uses the C# compiler that comes with Windows, so the code has to stay within C# 5: no `?.`, `$""` or `out var`.

```powershell
.\build.cmd
pwsh tests\run.ps1
.\Offheft.exe --demo
```

The tests delete only files they create in a temporary folder. Run them from an administrator prompt to include the file-table scan. They need PowerShell 7 (`pwsh`).

While you work on the interface, edit `ui/index.html` and reload the window. The exe uses that file when it sits beside it, so there is no need to rebuild.

`--demo` shows a made-up drive and never touches real files. Please use it for screenshots, so yours don't show your own folders. `node tools/shots.mjs` re-records the images in the README (needs Node 22 and ffmpeg).

## Where things are

| file | what it does |
|---|---|
| `src/Program.cs` | start-up, local server, deleting |
| `src/Walk.cs` | normal scan |
| `src/Mft.cs` | administrator scan of the NTFS file table |
| `src/Tree.cs` | the scanned tree in memory and on disk |
| `src/Rules.cs`, `src/rules.txt` | protected locations and suggestions |
| `src/Delete.cs` | Recycle Bin and permanent deletion |
| `src/Apps.cs` | finding and starting uninstallers |
| `src/Demo.cs` | the demo drive |
| `ui/index.html` | the whole interface |

Changes to `Delete.cs` or to the protected locations need a test in `tests/run.ps1`.
