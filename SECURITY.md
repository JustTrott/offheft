# Security

Since Offheft deletes files, I treat all of these as security problems:

- it deletes something that was not marked, or something outside the marked folder;
- it deletes a protected location;
- a website or another computer can reach its local server;
- the administrator scan can be used to do anything other than read the file table.

If you find one, please use "Report a vulnerability" in the Security tab so it stays private until it's fixed. Tell me which versions of Offheft and Windows you have and how to make it happen. Fixes only go into the latest release.

## What the token does

Offheft's server only listens on `localhost` and turns away requests from other sites. To delete or uninstall something you also need a token that the server gives to its own window. This is enough to stop a website. It can't stop malware that's already running on your Windows account, but that could delete your files without Offheft anyway.
