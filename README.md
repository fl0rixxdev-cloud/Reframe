# Reframe

**1.0 RC6 · Windows x64 · English and Russian · [GPL-3.0-only](LICENSE)**

Reframe puts an open app or windowed game on a full screen while keeping the desktop at its current resolution. Use it to fill a wide monitor with a narrower picture, keep the original proportions with borders, or crop window controls out of the frame.

Start with the built-in test scene to check mouse alignment before using an app you care about.

[Features](#features) · [Screenshots](#screenshots) · [Requirements](#requirements) · [Install or update](#install-or-update) · [User guide](#user-guide) · [Limitations](#limitations) · [Development](#development) · [Roadmap](#roadmap) · [Feedback](#feedback) · [License and credits](#license-and-credits)

## Features

- **Window selection** — choose a window from the list, drag the crosshair onto it or reopen a recent target.
- **Framing** — choose a source ratio, request a content size, trim edges and compare the crop. Pick an output monitor and adjust horizontal and vertical zoom independently.
- **Live output** — display a Desktop Window Manager (DWM) thumbnail or try PrintWindow with CPU filtering and adjustable sharpness.
- **Input** — choose mapped clicks, direct input or a projected game cursor for menus with offset clicks. In Game cursor mode, adjust for uneven horizontal and vertical stretch automatically.
- **Profiles** — save per-app settings, match a title fragment, associate a second executable and import or export XML.
- **Quick access** — use configurable shortcuts, a compact panel or the Windows notification area. Optionally start at sign-in.

## Screenshots

These images show RC6 with its built-in test pattern. The diagram compares the source and display proportions. The dimensions and speed factors follow your own window and monitor.

![Display panel with a source diagram, framing options and input controls](docs/images/display.png)

| Settings | Mini mode |
| --- | --- |
| ![Application preferences and built-in help](docs/images/settings.png) | ![Compact window selector with start, refresh and expand actions](docs/images/mini.png) |

## Requirements

- Target platform — Windows 10 or Windows 11, 64-bit x64, in an interactive desktop session. Compatibility across every Windows build has not been verified.
- .NET Framework 4.8 or later in the 4.x line. The prebuilt executable runs without the .NET SDK.
- DWM composition for the default output. No specific GPU model is required by the application. CPU use increases with capture size and software filters.

## Install or update

This is a **release candidate**. See the [change log](CHANGELOG.md) for changes and remaining checks.

**Using a binary release** — when the repository has a published release, open **Releases** and choose the Windows x64 ZIP. Extract it to a permanent folder and run `Reframe.exe`. There is no installer. If a binary is unavailable, [build from source](#development).

**Portable ZIP** — extract to a writable folder. The included `portable.flag` makes Reframe store settings in a local `Data` folder. This starts with separate settings. To use your usual Windows profile folder, choose the standard ZIP. Only one instance can run at a time.

**Updating** — stop scaling, then right-click the Reframe tray icon and choose **Exit**. Back up your profile folder. Replace the executable with the new build and keep your data. In portable mode keep both `Data` and `portable.flag` next to the executable. If you move the program, turn sign-in startup off and on again to register the new path.

### Removing Reframe

1. Stop scaling. Open **Settings → Open profile folder** and back up any profiles you want to keep.
2. If you enabled **Start at Windows sign-in**, turn it off before removing the app. This setting belongs to your Windows account and is shared across copies.
3. Choose **Exit** from the tray. Closing the panel normally leaves Reframe running.
4. Remove the extracted program files. Keep the portable `Data` folder if you want to reuse its settings. Standard settings remain in `%LOCALAPPDATA%\Reframe\Desktop` until you remove them.

### Local data

Reframe stores profile rules, shortcuts and recent application paths locally. While changing a window, it can keep recovery information under `Restore` in the active profile folder. If a session was interrupted, reopen the same copy to allow recovery before removing that folder. Check exported XML, diagnostics and screenshots for personal information before sharing them.

Reframe validates settings before replacing `profiles.xml`. A normal save retains the previous version as `profiles.xml.bak`. If startup uses the backup, check the loaded profiles. On the next save, Reframe keeps a damaged primary file as `profiles.xml.damaged-<id>.xml` and preserves the good backup. Copy the whole folder before attempting a manual recovery.

## User guide

### First run

1. Choose **Settings** (Настройки) → **Language** (Язык) → **English** if needed. Hover over a setting for an explanation.
2. Return to **Display** and choose **Open test**. Once the test window is selected, choose **Scale**. Click the five targets to check alignment.
3. Press **Ctrl + Alt + F10** to stop. You can also switch back to Reframe with **Alt + Tab** and select **Stop**.

### Select an application

Open the app in windowed mode. Choose it from **Application window**, or drag the crosshair over it and release. Press **F5** or click the refresh button to rescan. The status line shows the window count and time. If Windows denies access to a process, the refresh result includes a count of unavailable windows.

If the target is minimized, Reframe requests a restore. If Windows keeps another window in focus, switch to the target to start. The output hides while another app has focus and can return with the source.

### Set the frame

| Goal | Setting | Result |
| --- | --- | --- |
| Show the available picture | **Original** | Uses the current content after trimming. Supported windows may be adjusted automatically. |
| Hide edges | Select a ratio → **Center crop** | Keeps the middle of the picture and cuts off the excess. |
| Resize the source | Select a ratio → **Fit window** | Requests a window at that ratio sized for the display. |
| Specify dimensions | **Custom** → **Exact size, px** | Requests a content width and height in pixels. The app may enforce its own limits. |
| Avoid distortion | **Picture and mouse** → **Preserve aspect ratio** | Leaves space around the picture where needed. Keep both zoom percentages equal. |

**Content only** tries to identify the inner view. When a toolbar appears shortly after resizing, Reframe can make one more size request to keep the content at the requested height. Turn it off if a toolbar or part of the picture disappears. Manual **Trim edges** values apply after automatic trimming. **Crop and compare** helps check the result. **Apply** updates a running session. Use **Save profile** to keep changes.

For a custom size, use the display dimensions shown on the panel as a reference. To fit a ratio within the display, choose the largest width and height at that ratio that fit both display dimensions. Raising the requested window size cannot force the app to render more detail internally.

### Choose input and output

| Mouse mode | When to use it | How it works |
| --- | --- | --- |
| **Mapped clicks** | Start here for desktop apps. | Reframe converts the position on the output to a point in the source. Drag sensitivity settings apply here. |
| **Direct input** | The app captures your mouse for camera control. | Windows routes input straight through the output. Menu clicks can be offset. |
| **Game cursor** (experimental) | Clicks line up in the center of a game menu but drift near the edges. | The pointer is drawn at the scaled position of the game's physical client coordinates. Reframe forwards the same client coordinates on clicks. |

For **Game cursor**, switch to windowed mode and keep the entire source picture on the output display. Choose the mode before scaling and select **Save profile** to reuse it. Check a safe menu control near an edge. The mode uses relative movement to detect a camera repeatedly recentering the pointer. Returning to free movement should bring the pointer back. **Ctrl + Alt + M** overrides automatic visibility until the lock state changes.

**Uniform mouse speed** is enabled by default for **Game cursor**. Reframe slows the axis stretched more, using the final image after cropping and zoom. For example, a 4:3 image filling a 16:9 display uses 75% horizontal speed and 100% vertical speed. The factors update with the image. With equal scaling on both axes, there is no adjustment.

For a visible menu pointer, Reframe adjusts the Windows pointer position over the active game image so the pointer and clicks stay aligned. It leaves the Windows speed setting alone. For a camera that repeatedly recenters the pointer, Reframe can only adjust movement messages it forwards. Games reading Raw Input directly receive their original motion. To turn correction off for a game, open **Picture and mouse**, clear **Uniform mouse speed**, apply and save the profile.

With **Mapped clicks** or **Game cursor**, **Shift + right-click** in the upper-left corner of the output is an emergency stop. You can also use **Alt + Tab** to return to the panel and select **Stop**.

Keep **DWM** for everyday use. If the image stays black, try **PrintWindow**. Selecting an image filter or sharpness uses the CPU path. Automatic black-bar detection can miss very dark edges.

### Check uneven mouse movement

1. With **Game cursor** selected, check the X and Y percentages below the mouse selector. Change **Uniform mouse speed** in **Picture and mouse** and compare the same movement in a menu and during camera control.
2. For more detail, enable **Settings → Developer mode** and open **Tools**. During scaling, **Pointer** counts successful position corrections. **Camera** counts adjusted moves sent to the target. A rising count cannot confirm that the game used the messages.
3. To isolate a Windows input issue, exit Reframe from the tray and run `CheckMouse.cmd`. Keep the test in focus and the mouse still. The check briefly moves the pointer over a test window and attempts to return it to its original position. It opens no games and leaves your profiles alone. A line beginning with **FAIL** identifies a problem. Windows error 5 means access was denied.

### Save and reuse a profile

- Choose the source, adjust its settings and select **Save profile**. In **Profiles**, edit the name or enter part of a window title to distinguish windows of the same class and executable. More specific title matches take priority.
- Enable **Auto-scale on focus** and save. Keep Reframe running. It waits for the matching window to be stable and focused. Manual stop pauses auto profiles. Select **Resume auto profiles** in the tray to re-enable them.
- For a launcher that transfers control to another process, select the second open window in **Picture and mouse**. Both use the same title filter.
- Right-click a profile for more actions. Duplicate rules can be kept as manual variations. Import resets shortcuts and automatic activation. **Review exported XML before sharing** because paths and title filters may identify you.

Data normally lives in `%LOCALAPPDATA%\Reframe\Desktop`. **Open profile folder** shows the current location. Stop scaling before changing **Store settings in the Reframe folder**. This copies settings and profiles into `Data` beside the executable and requires a writable folder.

### Mini mode and tray

Choose **Mini** for a compact window selector with start, stop and refresh controls. With the mini panel in focus, the toggle shortcut starts the selected window. **F5** refreshes the list and **Esc** stops scaling. **Expand** returns to the full panel with the selection intact. While a session is running, **Stop** acts on that session.

| Action | Default behavior |
| --- | --- |
| Minimize (−) | Keep the panel on the taskbar. Enable **Minimize to tray** to hide it instead. |
| Close (×) | Hide the panel and keep Reframe running. Disable **Close to tray** to quit on close. |
| Double-click the tray icon or start Reframe again | Reopen the main panel. |
| Right-click the tray icon | Open Reframe, use Quick launch, run a profile, stop scaling, resume automatic profiles or exit. |
| **Exit** | Stop processing, attempt to restore the source window and release the tray icon. |

### Default shortcuts

| Action | Shortcut |
| --- | --- |
| Toggle scaling | Ctrl + Alt + F10 |
| Temporarily hide the output | Hold Ctrl + Alt + F11 |
| Cycle profiles | Ctrl + Alt + F9 |
| Open the panel | Ctrl + Alt + F8 |
| Toggle cursor in Mapped clicks or Game cursor | Ctrl + Alt + M |
| Refresh the panel | F5 |
| Stop from either panel | Esc |

Change bindings in **Settings** by clicking the current shortcut. Extra bindings use polling, so very brief presses may be missed.

### Command line

Run from the extracted folder. Replace `Example.exe` with the process name of an open app. A process ID can also identify a target.

```powershell
.\Reframe.exe --start --target Example.exe
.\Reframe.exe --status
.\Reframe.exe --toggle
.\Reframe.exe --stop
.\Reframe.exe --resume
.\Reframe.exe --help
.\Reframe.exe --check-mouse
```

Use `--profile "Name"` to select a saved rule. Combining a named profile with an explicit target applies its settings once. Use `--silent` alone to start in the tray. For scripts, wait for the client process to finish and check its exit code. Run `--check-mouse` separately after exiting the main instance. It performs the same checks as `CheckMouse.cmd`.

## Limitations

- Reframe lists eligible desktop windows. Background services, hidden windows, some utility surfaces, protected processes and windows on other virtual desktops may be absent.
- Exclusive fullscreen, protected video, different permission levels and custom renderers can prevent capture or input. Some apps reject forwarded clicks or scroll events. A widget test covers wheel routing across processes. Compatibility with individual app versions still needs hands-on checks.
- Game cursor does not confine the system pointer. Speed correction requires relative mouse movement data. If Windows denies pointer movement, Reframe warns you, keeps clicks aligned and leaves free movement unchanged for that session. If the physical pointer leaves the source picture, the drawn pointer stops at its edge and clicks outside are ignored. Move back toward the center. Games that draw their own cursors, use a different coordinate system or recenter irregularly may still show an extra pointer or miss clicks.
- If a program enforces a minimum or maximum size, the actual content can differ from the requested size. Restoration depends on the source window still existing. A separate recovery process helps restore modified windows after interruption.
- DWM scaling, software interpolation and sharpening are available. This release contains no FSR, temporal reconstruction or frame generation.

## Development

Install the **.NET SDK 8 or newer for Windows x64** and **.NET Framework 4.8**. From the repository root, run `Build.cmd`. It invokes Roslyn, embeds the interface and icon, and runs a self-check. The result is `out\Reframe.exe`. Use `Start.cmd` to launch a previously verified build or build one if missing.

Close other Reframe instances with **Exit** before running `Check.cmd`. The suite opens temporary windows, moves them and samples pixels. Leave the desktop unlocked and avoid switching focus. Results go to `out\Reframe-check.txt`. Startup tests use an isolated backend. The optional portable checks in `verify/portable.py` require Python 3 and g++.

## Roadmap

- Verify input, focus changes and restoration across more desktop applications, monitor layouts and DPI settings.
- Validate menu alignment and cursor visibility when switching between camera control and menus in more windowed games.

## Feedback

When the repository accepts issues, report a bug with the Reframe version, Windows build, target app version, display resolution and scaling, output and mouse modes, reproduction steps, and expected and observed behavior. Mention whether the built-in test also fails. **Settings → Developer mode → Tools** provides diagnostics. Review logs and screenshots for private data before posting.

For feature requests, describe the task, the current limitation and the result you need.

## License and credits

Reframe is licensed under the [GNU General Public License, version 3 only](LICENSE) (`GPL-3.0-only`). It is provided without warranty. The matching source archive includes the application, tests, build scripts and icon generator. The project uses Windows desktop APIs and .NET Framework. Contributor information belongs in the repository history.

