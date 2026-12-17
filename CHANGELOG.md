# Changelog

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
