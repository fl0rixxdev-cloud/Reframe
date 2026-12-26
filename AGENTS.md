# Reframe

- Build from the repository root with Build.cmd on Windows x64. Run Check.cmd on an unlocked desktop and inspect out/Reframe-check.txt. Keep all regression checks and report untested cases.
- Preserve old profiles, stop and restore paths, and the separation between native input and mapped input. Never inject code, change display modes or install input hooks.
- Keep user-facing strings in English and Russian. Use the built-in fixture for public images.
- Keep personal data, local tooling, temporary builds and diagnostics out of release archives. Ship matching source, license and hashes. Do not publish without the owner's approval.
