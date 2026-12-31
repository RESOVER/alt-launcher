# Alt Launcher

A small Windows app for opening your own Roblox accounts, each in its own
Chrome profile, on a separate Windows desktop.

**[Download the newest version](https://github.com/RESOVER/alt-launcher/releases/latest/download/AltLauncher.exe)**

You need Windows 10 or 11 and Google Chrome. Windows may warn you the first
time, because the app isn't signed by a known company.

## Using it

1. Paste your game link and click **Save and continue**.
2. Click **Log in** next to each account and sign in on Roblox. The window
   closes by itself, and the account's name appears. **Mass login** opens the
   next account after each one, so you only do the logins.
3. Click **Launch**. Signed-in accounts open side by side on a separate
   desktop. Click **Play** or **Play in browser** in each window. Roblox shows
   **Play in browser** only on accounts and PCs it has turned it on for.
4. **Close everything** shuts those windows and takes you back.

Shift-click picks several groups. **Ctrl + Windows + Left** and **Right** move
between your normal desktop and your games.

## Updates

**Check for updates** is at the bottom left, above **Settings**. The app also
checks when it opens and every 10 minutes. The button turns blue when there's a new
version.

## Privacy

The app never reads, stores or sends passwords, codes or cookies. Chrome keeps
the logins in `%LOCALAPPDATA%\AltLauncher\Profiles` on your PC. To see whether
an account is signed in, the app reads the address bar of the Chrome windows it
opened. It contacts only GitHub, for updates, and Roblox's public user list,
for account names.

## Making a new version

Change the number in `VERSION` and push to `main`. GitHub builds, tests and
releases it.
