# Security

Since Offheft deletes files, I treat all of these as security problems:

- it deletes something that was not marked, or something outside the marked folder;
- it deletes a protected location;
- a website or another computer can reach its local server;
- anything can be deleted or uninstalled through that server;
- the administrator scan can be used to do anything other than read the file table.

If you find one, please use "Report a vulnerability" in the Security tab so it stays private until it's fixed. Tell me which versions of Offheft and Windows you have and how to make it happen. Fixes only go into the latest release.

## What the local server can do

Offheft's server only listens on `localhost` and turns away requests from websites. Programs on your PC can use it to read the scan, suggest things and mark them. It has no code for deleting or uninstalling, which only the window can do. Malware that's already running on your Windows account could still press the window's buttons, but it could delete your files without Offheft anyway.
