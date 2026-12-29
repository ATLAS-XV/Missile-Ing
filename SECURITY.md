# Security

Please do not write the details of a security problem in a public issue. If a Security tab of this project shows **Report a vulnerability**, use that. If it does not, open an issue that says only that you found a security problem, without the details.

Only the newest version gets fixes. This is a hobby project, so there is no promised time for an answer.

Good to know:

- Missile-Ing runs with your ordinary rights and never asks for an administrator.
- It listens only while its window says SENDING or WAITING. Closing the window stops the listener.
- It binds only to a private address of this PC, and to this PC itself. It refuses to start on a public address. It does not listen on every interface.
- The address in the QR contains a random token. Without that token the listener answers nothing useful.
- It accepts connections only from local-network addresses (the private ranges, and this PC itself). It does not open a path through the router.
- Files you send are read from the paths you chose. Files you receive are written only in the folder you chose, under their own file names.
- A file named `Missile-Ing.exe.config` next to the program is read by .NET itself before the program starts. If you find one that you did not put there, delete it.
