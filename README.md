# Trackman Control

Configures the buttons and settings of a wired Logitech TrackMan Marble
(T-BC21, USB ID `046D:C408`) on Windows 10. No Logitech software or driver needed.

### [Download for Windows](https://github.com/wesvasher/trackman-control/releases/latest/download/TrackmanControl.zip)

[All releases and release notes](https://github.com/wesvasher/trackman-control/releases)

<img src="docs/screenshot.png" width="720" alt="The Trackman Control window: a picture of the trackball with a settings card for each button, and scrolling and pointer settings below">

## Download

[Download the zip](https://github.com/wesvasher/trackman-control/releases/latest/download/TrackmanControl.zip), unzip it somewhere you can keep it, and run
`TrackmanControl.exe`. There is no installer. The program is not signed, so Windows
may warn you the first time. Settings are saved next to the program.

## Use

Run `bin\TrackmanControl.exe`. It lives in the notification area; closing the
window hides it there, and right-clicking the icon gives you Exit.

- **Buttons:** each card points to its button on the picture, and the picture lights
  up when you press the real one. Give each of the four buttons a click, a keyboard shortcut, drag
  lock, media key and so on. Changes take effect when you press Apply.
- **Ball scrolling:** hold the chosen button and roll the ball to scroll. A quick
  tap of the same button does something else. By default this is the small left
  button, with Back as its tap.
- **Pointer settings:** speed, acceleration and double-click time. These are
  Windows' own settings and affect every mouse.
- **Ctrl+Alt+Shift+M** turns the button changes off and on if something goes wrong.

Settings are saved in `bin\settings.ini`. Delete it to go back to the defaults.

## Build

Run `build.cmd`. It uses the C# compiler that ships with Windows, so there is
nothing to install, but the code must stay within C# 5. It runs the tests first.
If the app is running, exit it from its tray icon and start it again afterwards.

To look at the window without it touching the mouse or any settings, run
`bin\TrackmanControl.exe --preview light` (or `dark`). Normally it follows the
Windows light or dark setting.

## Limits

- Button changes do not work inside programs running as administrator unless
  Trackman Control is also run as administrator.
- Windows does not tell a mouse hook which device was clicked. "Keep button
  changes off other mice" goes by whichever device was used last, so the first large-button click
  after switching devices without moving the ball can be misjudged. The small
  buttons always count as the trackball, even if another mouse has side buttons.
- Some games read the mouse directly and ignore button changes.

## Code

| File | Purpose |
| --- | --- |
| `src/Engine.cs` | Decides what each button and ball movement does; no Windows calls |
| `src/InputHost.cs` | Mouse hook, device detection, sending input |
| `src/Config.cs` | Settings and the settings file |
| `src/SystemSettings.cs` | Windows pointer settings and startup entry |
| `src/MainWindow.xaml`, `src/ButtonCard.xaml` | How the window looks, including the trackball drawing |
| `src/MainWindow.cs` | How the window behaves, and the light and dark colours |
| `src/TrayIcon.cs` | Icon near the clock |
| `tests/EngineTests.cs` | Tests for the engine and settings file |
