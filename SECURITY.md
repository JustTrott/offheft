# Security

Offheft deletes files, so these count as security problems:

- it deletes something that was not marked, or something outside the marked folder;
- it deletes a protected location;
- a website or another computer can reach its local server;
- the administrator scan can be used to do anything other than read the file table.

Please report them privately with **Report a vulnerability** in the repository's Security tab, not in a public issue. Include the Offheft version, your Windows version and the steps. Only the latest release gets fixes.

## What is in scope

Offheft listens on `localhost` only, refuses requests from other sites, and needs a token held by its window before it deletes or uninstalls anything. The token stops websites and well-behaved tools. It does not stop malware already running under your Windows account, which could delete your files without Offheft.
