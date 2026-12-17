# Changelog

## 0.2.0 (beta)

- Offheft now draws its own window, so it no longer needs Microsoft Edge.
- Deleting and uninstalling have been taken out of the local API. Only the window can do them.
- If Offheft is already running, starting it again brings its window to the front.
- If you close the window during a deletion, Offheft finishes it before it exits.

## 0.1.0 (beta)

First version.

- Treemap of a drive that can be coloured by suggestion, age or file type.
- A normal scan and a faster admin scan that reads the NTFS file table.
- Cleanup suggestions that come with a reason. Most of them are in [`src/rules.txt`](src/rules.txt).
- You can recycle or permanently delete what you've marked, and uninstall programs.
- Important folders can't be marked. You can add more in `protected.txt`.
- A local API so an AI assistant can suggest and mark things.
- Export to CSV with `Offheft.exe --export files.csv`.
- A made-up demo drive, `Offheft.exe --demo`.
