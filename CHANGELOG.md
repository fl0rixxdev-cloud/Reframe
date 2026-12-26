# Change log

## 1.0 RC6

- Track each mouse axis separately when Windows combines movements. Preserve fractions of a pixel and ignore repeated center crossings when detecting camera lock.
- Keep camera corrections separate from menu clicks and wheel events. Release held side buttons when the output loses focus and recover a missed release during a drag.
- Show speed factors on the display panel and correction counts in Developer tools. Run the focused mouse checks with `CheckMouse.cmd` after exiting Reframe.
- Retry sizing once when a toolbar takes space after the first frame. Keep the current output and restore the original window on stop.
- Keep focus when opening Mini. The toggle now uses the mini selection. Both panels support the configured refresh and stop shortcuts.
- Respect title filters when launching and cycling profiles. Validate new settings before saving, preserve a good backup when the main file is damaged and separate profiles with duplicate identifiers.
- Refresh the English screenshots using the built-in test window.

## 1.0 RC5

- Added **Uniform mouse speed** to Game cursor. Correction follows the actual output and crop, including independent zoom. Save the setting per profile.
- Applied correction to visible menu pointer movement and forwarded movement messages for detected recentering cameras. Direct game Raw Input remains unchanged.
- Clarified **Drag in source pixels** for Mapped clicks. Its behavior is unchanged.

## 1.0 RC4 (help fix)

The settings help pane now fills the remaining height of its card. Six UI checks cover resizing and scrolling to the last line. The executable still reports RC4. Compare the SHA-256 digest to identify this revision.

## 1.0 RC4

- Added an optional **Game cursor** input mode. The overlay projects the pointer from the real client rectangle to the displayed image, including crop and aspect-ratio offsets. Existing profiles keep their input mode.
- Added automatic cursor hiding for repeated relative movement at a fixed client center in Game cursor mode. Suspending the session removes the pointer layer and releases its input registration.
- Fixed a focus race when Windows briefly reports no foreground window during a switch. The output now waits for the switch to complete before detaching the cursor observer.
- Added Windows checks for coordinate mapping, visibility, focus, click-through, profile persistence and cleanup. The visual test now waits for the fixture's first paint before sampling output.
- Included the GPL version 3 license, updated documentation and a separate portable package.

**Before the stable release**, check real mouse clicks in game menus, camera lock and unlock, physical wheel input in desktop apps, and restoration on mixed-DPI displays. See the [known limitations](README.md#limitations).

## 1.0 RC3

- Improved window selection and refresh, panel dragging, scrolling, compact mode and tray controls.
- Added setting explanations and improved wheel forwarding for Chromium-based windows.
