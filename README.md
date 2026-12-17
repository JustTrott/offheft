<p align="center"><img src="ui/icon.png" width="96" alt="Offheft icon"></p>
<h1 align="center">Offheft</h1>
<p align="center">The fastest disk space analyzer for Windows. Free and open source.<br>See what is filling your drive, and clean it up safely.</p>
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

Offheft scans and lists about 460,000 files in 2.5 seconds, which is faster than WizTree, TreeSize Free and WinDirStat on the same PC ([benchmark](#how-does-it-compare-with-wiztree-windirstat-and-treesize)). It's a single 150 KB exe that you can run straight away. You need 64-bit Windows 10 or 11, and Microsoft Edge, which Offheft uses to draw its window.

This is a beta. If you'd like to try it without it touching your files, run `Offheft.exe --demo` and you'll get the made-up drive from the recordings on this page.

## What it does

![Opening folders in the treemap, then colouring it by age and by file type](docs/explore.gif)

You get a map of the whole drive where bigger blocks take up more space. Double-click a block to go inside it. The colours can show cleanup suggestions, how old the files are, or what type they are.

Offheft also suggests things to clear and gives a reason for each one. Caches, old installers, crash dumps and `node_modules` folders count as safe because you either don't need them any more or can easily get them back. If something takes some thought, like a virtual machine disk, it goes in a separate "Your call" list.

Programs get an Uninstall button that starts their own uninstaller, and the map updates once that's done. For Steam games you can also see when you last played.

As you mark things for deletion, the bar at the top shows how much space you'd get back. You check the list once more before any of it is deleted. For a single item there's also a "Recycle now" button that skips this.

## Is it safe?

It only deletes what you click on, and it uses the Recycle Bin unless you pick permanent deletion. Windows will quietly erase a file that's too big for the bin, so Offheft skips those and tells you about it.

You can't mark Windows itself, program folders, the page file, or your user folder and the standard folders in it. There's a [`protected.txt`](#protect-your-own-folders) for adding your own. If a folder you delete has a junction (a link to another folder) inside, the link is removed and the folder it points to is left alone.

The main app doesn't ask for administrator rights. If you choose the faster scan, a second copy of Offheft starts as administrator to read the drive's file table and closes when it's done.

Offheft doesn't connect to the internet. The window does talk to a small server on `localhost`, which turns away requests from websites.

[The tests](tests/run.ps1) run on GitHub for every change, using real files. They include locked files, very long paths and files too big for the bin. Everything you delete is also logged in `history.jsonl` in Offheft's data folder.

## Use it with an AI assistant

![An assistant adds three suggestions with reasons, and the person marks one](docs/assistant.gif)

If you use an assistant that can run commands on your PC, such as Claude Code, it can look through the scan using Offheft's [local API](docs/api.md) and add its own suggestions. They show up in your window with an "AI" label and a reason.

It can mark things too, but it can't delete or uninstall them through the API, because that needs a token that's only given to the window. There's no AI built into Offheft. Keep in mind that your assistant will see the names of any files it asks about.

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

The normal scan asks Windows what's in each folder and does many folders at the same time. It works on any drive and doesn't need special rights.

The admin scan reads the NTFS master file table, which is the list the drive itself keeps of every file, so it doesn't have to open any folders. On my PC, with about 500,000 files on an SSD, that took 1.4 seconds. The normal scan took between 2 and 3 seconds there, and 7 the first time.

Sizes are the space files really take up on the disk, and a file with several hard links is only counted once.

## Questions

### What is taking up space on my C: drive?

Open Offheft and look for the biggest blocks, or open the "Largest" tab to see them as a list. It's usually games, videos and virtual machine disks, plus old downloads you forgot about.

### Can I delete `hiberfil.sys`?

Yes, but you have to do it through Windows. It's where your PC saves its memory when it hibernates. Run `powercfg /h off` as administrator and Windows will remove the file. You lose hibernation and Fast Startup by doing that. Offheft won't let you delete the file directly.

### Can I delete Windows temporary files?

Mostly, yes. Offheft says temporary files are safe to clear once they haven't changed for three days, since newer ones might still be in use. For Windows Update leftovers and `WinSxS` you should use Disk Cleanup or the Storage page in Windows Settings.

### Why does Windows warn me about the download?

Because the exe isn't signed, and signing certificates cost money. GitHub builds every release from the code you see here, and there's a SHA-256 checksum next to the download. You can also [build it yourself](#build-it), which takes a few seconds.

### How does it compare with WizTree, WinDirStat and TreeSize?

It's faster than all three on my PC, and it has cleanup suggestions and an API for assistants. They've been around a lot longer, though, and have been tested by many more people.

I timed how long each one took to start, scan a drive with about 460,000 files, write all of them to a CSV and exit. These are medians of 10 runs, with the fastest and slowest in brackets:

| | Without admin rights | With admin rights |
|---|---|---|
| Offheft 0.1.0 | 2.5 s (2.3 to 3.0) | 2.3 s (2.2 to 2.4) |
| WizTree 4.35 | 3.9 s (3.6 to 4.4) | 2.8 s (2.8 to 3.1) |
| WinDirStat 2.9.3 | 6.5 s (6.3 to 7.1) | 3.3 s (3.3 to 3.5) |

TreeSize Free 4.8.1 can't write a CSV and exit, so I timed its window instead, from starting it until the scan was done. Its best run out of 10 was 9.1 s without admin rights and 5.2 s with them, and 2 to 3 seconds of that is the window opening. In that test Offheft's median was 2.6 s without admin rights and 2.3 s with them, CSV included.

This was in December 2026 on a Ryzen 7 7735HS with an NVMe SSD and Windows 11. With admin rights the gap to WizTree is only about half a second, so it could go the other way on your PC. The times include start-up and writing the CSV, and the apps don't write exactly the same columns. Windows also had the file list cached already, and I haven't timed a first scan after a restart.

The three apps in the table found the same number of files to within 25. I left out SpaceSniffer because I couldn't find a way to run it from the command line. If you want to try this on your own PC, here are the scripts ([table](tools/benchmark.ps1), [TreeSize](tools/benchmark-treesize.ps1)) and all of my results ([table](docs/benchmark.json), [TreeSize](docs/benchmark-treesize.json)).

### Does it work on Linux or macOS?

No, it's only for Windows.

## Limits

The admin scan only works on NTFS drives, and network drives aren't listed at all. Without admin rights some system folders can't be read, so they're lumped together in one block called "System and unreadable". The "last change" date is when a file was last written to, and Windows doesn't reliably record when you last opened it.

## Export a scan

`Offheft.exe --export files.csv` writes every file and folder on the drive to a CSV. You can add `--root D:` for a different drive and `--admin` for the faster scan.

## Protect your own folders

Make a file called `protected.txt` in Offheft's data folder and put one path on each line. You can add a reason after a `|`. Then rescan.

```
D:\Photos | The only copy
```

The data folder is `%LOCALAPPDATA%\Offheft`. If you'd rather keep everything in one place, make a folder called `data` next to the exe and Offheft will use that.

## Build it

```powershell
git clone https://github.com/JustTrott/offheft
cd offheft
.\build.cmd
```

There's nothing to install first, because the C# compiler it uses comes with Windows.

If you want to help, the easiest thing to add is a cleanup rule, which is a single line of text. [CONTRIBUTING.md](CONTRIBUTING.md) explains how.

## License

[MIT](LICENSE)
