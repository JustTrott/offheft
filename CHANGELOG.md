# Changelog

## 0.1.0 (beta)

First version.

- Treemap of a whole drive, coloured by suggestion, age or file type.
- Two scans: a normal one, and a faster one that reads the NTFS file table with administrator rights.
- Cleanup suggestions with a reason for each, defined in [`src/rules.txt`](src/rules.txt).
- Recycle or permanently delete marked items after a review, and uninstall programs with their own uninstaller.
- Protected locations that cannot be marked, plus your own list in `protected.txt`.
- A local API that lets an AI assistant suggest and mark, but not delete.
- Export a whole scan to CSV: `Offheft.exe --export files.csv`.
- A demo drive: `Offheft.exe --demo`.
