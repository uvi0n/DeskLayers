# Slot for macOS · Preview 0.1.0

A separate native SwiftUI + AppKit app for macOS 13 Ventura and newer. The
Windows executable, release feed and user profiles are not shared or modified.
The zip contains a universal Slot.app (Apple Silicon and Intel).

- Desktop clock, month calendar, note and desktop panel.
- Glass, dark, clean transparent and paper styles; placement, dimensions,
  display and opacity per widget; adjustable panel labels and note typography.
- Widgets use a non-interactive window level between the wallpaper and Finder
  icons. Manage them in Slot, not via a permission prompt or a Finder hook.
- Profiles and widget presets save locally. A disconnected display's assigned
  widgets remain hidden until that display returns. Closing the studio leaves
  the widgets and menu bar item running. Quit from the Slot menu to remove them.

This is not feature parity with Windows. Music, lyrics, visualizer, wallpaper
catalog, drawing board, auto-update and importing Windows layouts are not
included. Finder layering, Stage Manager and multiple displays should still be
checked on physical Macs; CI checks the logic and window level, not every
desktop configuration.

## Build and validate

On a Mac with Xcode Command Line Tools: `bash macOS/build.sh`.
Builds and verifies both architectures, runs profile and AppKit smoke tests and
writes the ZIP + checksum. The preview has an ad hoc local signature, not Apple
Developer ID or notarization. Gatekeeper may block the downloaded package.
Do not disable Gatekeeper. For a trusted public release, sign with Developer ID
and notarize the exact archive before distribution.
