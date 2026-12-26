# Reframe 1.0 RC6 for Windows x64

This candidate refines **Uniform mouse speed** for combined mouse movements and transitions between menu and camera control. **Display → Mouse → Game cursor** shows the speed factors for the current frame. The correction is on by default. To change it, open **Picture and mouse**, apply the change and save your profile. Existing profiles keep their original mouse mode.

Reframe can adjust a visible pointer over the active game and movement messages forwarded to a recentering camera. It cannot adjust Raw Input that the game reads directly. Direct input, mapped clicks and Windows speed settings are unchanged.

This build also improves toolbar sizing, button release on focus loss, shortcuts in Mini and profile recovery. Read the [change log](CHANGELOG.md) for details.

| Download | Purpose |
| --- | --- |
| `Reframe-1.0-rc6-win-x64.zip` | Standard settings in the current Windows account. Use this to upgrade an existing installation. |
| `Reframe-1.0-rc6-portable-win-x64.zip` | Separate settings beside the executable. Extract to a writable folder. |
| `Reframe-1.0-rc6-source.zip` | Matching source, build scripts, Windows tests and documentation. |
| `Reframe-1.0-rc6-SHA256SUMS.txt` | SHA-256 hashes for the archives and extracted executable. |

Exit earlier versions from the tray first. Back up your profile folder before upgrading. Extract the chosen ZIP, then run `Reframe.exe`. Use `Get-FileHash` in PowerShell to compare a download against the checksums. The executable is unsigned.

## Verification limits

A restricted Windows desktop denied the test window permission to reposition the pointer (Win32 error 5). The real pointer movement check remains open. The same environment denied global shortcut registration. The tests exercise the shortcut handler separately. Test free movement on a normal desktop before relying on this candidate. The camera check exercises forwarded movement messages with simulated recentering. It does not establish support for a particular game.

## What to check

- Exit Reframe and run `CheckMouse.cmd` from the extracted folder on an interactive desktop. Keep the mouse still while it runs. See [how to interpret the results](README.md#check-uneven-mouse-movement).
- Use **Open test** with Mapped clicks to check the five targets.
- In Game cursor mode, keep the entire source image on the selected monitor. Try a menu near an edge, switch to camera controls, then reopen the menu. Report offset clicks, duplicate cursors or a pointer that stays hidden.
- Compare horizontal and vertical movement with correction on and off. Check menus and camera control separately.
- If the app adds a toolbar, compare the requested and measured frame heights. A timing-sensitive shortfall was seen during testing. Stop and restart scaling after the app finishes loading if the height differs.
- Verify focus changes, wheel scrolling and restoring the original window after stopping. Include the app version, screen size, DPI, input and output modes. Remove personal details from diagnostics.

See the [user guide](README.md#user-guide), [limitations](README.md#limitations) and [license](LICENSE). This candidate is intended for testing before the stable release.
