<p align="center"><img src="ui/icon.png" width="96" alt="Offheft icon"></p>
<h1 align="center">Offheft</h1>
<p align="center">A fast, open-source disk space analyzer for Windows.<br>See what is filling your drive, and clean it up safely.</p>
<p align="center">
  <a href="https://github.com/JustTrott/offheft/releases"><b>Download</b></a> ·
  <a href="#is-it-safe">Is it safe?</a> ·
  <a href="#use-it-with-an-ai-assistant">AI assistants</a> ·
  <a href="#questions">Questions</a>
</p>
<p align="center">
  <a href="https://github.com/JustTrott/offheft/actions/workflows/build.yml"><img src="https://github.com/JustTrott/offheft/actions/workflows/build.yml/badge.svg" alt="Build and test status"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue" alt="MIT license"></a>
</p>

![Offheft uninstalls a game, then deletes caches and old installers, and the free space goes up](docs/demo.gif)

**The fastest of the four disk analyzers in [our benchmark](#how-does-it-compare-with-wiztree-windirstat-and-treesize), ahead of WizTree, TreeSize Free and WinDirStat:** it scanned and listed about 460,000 files in 2.5 seconds, or 2.3 with admin rights.

Offheft is a single 150 KB file. There is nothing to install, no account and no telemetry. It needs 64-bit Windows 10 or 11 with Microsoft Edge, which draws the window.

It is in **beta**. To look around without touching your files, run `Offheft.exe --demo`, which opens the made-up drive shown on this page.

## What it does

![Opening folders in the treemap, then colouring it by age and by file type](docs/explore.gif)

- **Shows the whole drive as a map.** A bigger block takes up more space. Double-click to go in, and colour by suggestion, age or file type.
- **Suggests what to clear, and says why.** Caches, old installers, crash dumps and `node_modules` folders are marked as safe to clear. Anything that needs a decision, such as a virtual machine disk, is left as your call.
- **Uninstalls programs properly.** It starts the program's own uninstaller and updates the map when that finishes. For Steam games it also shows when you last played.
- **Lets you decide before anything goes.** Mark as much as you like and see how much space it frees. Then review the list, and recycle or delete it.

## Is it safe?

A tool that deletes files should be able to answer this.

- **Nothing is deleted on its own.** Every deletion starts with your click.
- **Important places can't be marked.** This covers Windows, program folders, your user folder and its standard folders, and the page file. You can add your own places in [`protected.txt`](#protect-your-own-folders).
- **The Recycle Bin is the default.** Windows silently erases files that are too big for the bin. Offheft leaves those alone and tells you.
- **Links are never followed.** Deleting a folder that contains a junction removes the junction, not what it points to.
- **The app never runs as administrator.** The optional faster scan starts a second copy that reads the file table, sends the result back and exits.
- **It stays on your PC.** Offheft makes no internet connections. Its window talks to a server on `localhost` that refuses requests from websites.
- **It is tested on real files.** [The tests](tests/run.ps1) cover locked and read-only files, very long paths, junctions, protected folders and files too big for the bin. They run on GitHub for every change.

Each deletion is also written to a log, `history.jsonl`, in Offheft's data folder.

## Use it with an AI assistant

![An assistant adds three suggestions with reasons, and the person marks one](docs/assistant.gif)

An assistant that can run commands on your PC, such as Claude Code, can use Offheft's [local API](docs/api.md) to look through the scan and add suggestions with reasons. They appear in your window with an **AI** label.

The assistant can suggest and mark. The API refuses to delete or uninstall without a token that only the window gets, so that click stays with you. Offheft has no AI built in and sends nothing to anyone, but your assistant will see the file names it asks for.

Try: *"Offheft is running on localhost:7791. Read docs/api.md in JustTrott/offheft, then suggest what I can clear."*

## How it scans

```mermaid
flowchart LR
  A[Rescan] -->|lists folders in parallel| T[Tree in memory]
  B[Full scan as admin] -->|reads the NTFS file table| H[Short-lived helper] --> T
  T --> M[Treemap]
  R[rules.txt] --> S[Suggestions]
  T --> S
  S --> M
```

**Rescan** asks Windows for the contents of each folder, many at a time. It needs no special rights and works on any drive.

**Full scan as admin** reads the NTFS master file table, the drive's own index of every file, instead of opening folders one by one. On the development PC, with about 500,000 files on an SSD, it took 1.4 seconds. The normal scan took 2 to 3 seconds, or 7 the first time. Your times will differ.

Sizes are the space files take on disk. Files with several hard links count once.

## Questions

### What is taking up space on my C: drive?

Open Offheft and look for the biggest blocks. Usually they are games, videos, virtual machine disks and old downloads. The **Largest** tab lists them in order.

### Can I delete `hiberfil.sys`?

Not directly, so Offheft protects it. It holds your PC's memory while it hibernates. If you don't use hibernation, run `powercfg /h off` as administrator and Windows removes the file. This also turns off Fast Startup.

### Can I delete Windows temporary files?

Usually. Offheft calls temporary files safe once they haven't changed for three days, because newer ones may still be in use. For Windows Update leftovers and `WinSxS`, use Disk Cleanup or **Settings > System > Storage**.

### Why does Windows warn me about the download?

The exe isn't signed, because code-signing certificates cost money. Each release lists a SHA-256 checksum and is built by GitHub from the public code. You can also [build it yourself](#build-it) in a few seconds.

### How does it compare with WizTree, WinDirStat and TreeSize?

All three are good, well-established tools that show what is using your space. Offheft adds suggestions with reasons and an API for assistants. It is also newer and less proven.

Offheft was the fastest of the four we tested, with and without admin rights. This is how long three of them took to start, scan a drive with about 460,000 files, write a CSV listing everything, and exit. Lower is better; the figure is the median of 10 runs, with the range in brackets.

| | Without admin rights | With admin rights |
|---|---|---|
| Offheft 0.1.0 | 2.5 s (2.3 to 3.0) | 2.3 s (2.2 to 2.4) |
| WizTree 4.35 | 3.9 s (3.6 to 4.4) | 2.8 s (2.8 to 3.1) |
| WinDirStat 2.9.3 | 6.5 s (6.3 to 7.1) | 3.3 s (3.3 to 3.5) |

TreeSize Free 4.8.1 can't write a report and exit, so we timed its window in a separate test, from starting it to the end of the scan. Its fastest of 10 runs took 9.1 s without admin rights and 5.2 s with them. About 2 to 3 seconds of that is opening its window. Offheft's median in the same test was 2.6 s and 2.3 s, including writing its report.

What to know about these numbers:

- They come from one PC, tested by Offheft's author in December 2026: Ryzen 7 7735HS, NVMe SSD, Windows 11. With admin rights the lead over WizTree is about half a second, so your PC may rank them differently.
- The time includes starting up and writing the report, and each app's report has slightly different columns. It isn't pure scanning time.
- Windows had already cached the drive's file list. A first scan after a restart is slower, and I didn't measure that.
- With admin rights the apps also see about 20,000 more files. In each mode, the file counts of the three apps in the table agreed to within 25.

SpaceSniffer isn't included because I found no way to run it from a command line. The scripts ([table](tools/benchmark.ps1), [TreeSize](tools/benchmark-treesize.ps1)) and every result ([table](docs/benchmark.json), [TreeSize](docs/benchmark-treesize.json)) are in this repository, so you can check the numbers on your own PC.

### Does it work on Linux or macOS?

No, and there are no plans for it.

## Limits

- Windows only. The administrator scan works only on NTFS drives.
- Network drives are not listed.
- Some system folders can't be read without administrator rights. They are shown together as one "System and unreadable" block.
- "Last change" is when files were last written, not when you last opened them.

## Export a scan

`Offheft.exe --export files.csv` scans the drive, writes every file and folder to a CSV and exits. Add `--root D:` for another drive, or `--admin` for the faster scan.

## Protect your own folders

Create `protected.txt` in Offheft's data folder, with one path per line and an optional reason, then rescan:

```
D:\Photos | The only copy
```

The data folder is `%LOCALAPPDATA%\Offheft`. If there is a folder called `data` beside the exe, Offheft uses that instead, which makes it portable.

## Build it

```powershell
git clone https://github.com/JustTrott/offheft
cd offheft
.\build.cmd
```

This uses the C# compiler that comes with Windows, so there is nothing else to install.

Contributions are welcome, and adding a cleanup rule takes one line. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE)
