CLICK
Settings for the Redragon Impact Elite (M913) mouse, without Redragon's software.


START IT
1. On the repository's page on GitHub, choose Code, then Download ZIP. No git is needed.
   Right-click the zip, choose Properties, tick Unblock if it is there, then extract it.
2. Double-click build.cmd. Your own Windows turns the source into Click.exe in a few seconds.
3. Start Click.exe with the mouse plugged in (receiver or cable) and switched on.

Nothing is installed. To remove it, delete this folder and Documents\Click.
To look around without a mouse, run:  Click.exe --demo
To save what the app sees without opening the window, which only reads:  Click.exe --report FILE


THE FIRST TIME
Opening the app only reads the mouse. Check that the Buttons page matches what your buttons do.
Nothing is written until you press "Write to mouse" and confirm the list of changes, and a full
backup is saved before that. Try one harmless change first, such as the light colour. The only thing
Click ever changes by itself is the light, and only if you switch on the battery colours.

If the mouse's memory isn't laid out the way this app expects, it refuses to write at all. In that
case use "Copy report" on the Backups page.


WHAT IT DOES
Buttons   All 16: keys and shortcuts (up to three keys at once), mouse buttons, media keys, macros,
          DPI, rapid clicks, polling rate, light on and off, or nothing.
Lighting  The RGB: off, steady, breathing or neon; any colour; brightness; speed.
Battery   In the window, and by the clock while the app is open, also when minimised. A graph of the
          last two weeks, and a guess at when to charge.
DPI       Five levels from 100 to 16000, and the polling rate.
Apps      The thumb buttons can do something else in each program, and stay a game's own in a game.
          Off until you switch it on. See THUMB BUTTONS BY PROGRAM.
Map       A name for each thumb button in your game, also with Shift, Ctrl or Alt held, and a cheat
          sheet to print. These are notes for you; the mouse and the game never see them.
Macros    15 of up to 70 steps, recorded or built by hand.
Backups   Save and restore everything in the active profile.

It is made of Windows' own controls, colours and fonts, so it follows your theme and display scaling.
Like other classic Windows programs it stays light when Windows is set to dark apps.

The settings live in the mouse, so they work with the app closed and on other computers. The mouse
has two profiles; the app works on the one that is active.


BATTERY COLOURS
Tick the box on the Battery page and the lights turn orange at 30% and red at 20%. Your own colour
comes back once the battery is at 50% or more, or when you clear the box. Off until you tick it.

Each of these is a small change in the mouse's memory, which nobody says how often it can take. So
there is one per colour, none for a wobble of the battery, and at most 6 a day. A full backup is
saved when you tick the box, and your own colour is on disk before the first change. Click has to be
open for the lights to change: close it while they are orange and they stay orange until it next runs.
Changes of yours that still wait come first, and lights that you switched off stay off.


THUMB BUTTONS BY PROGRAM
The PC does the switching, because rewriting the mouse for every program would wear out its memory.
The mouse is changed once: each thumb button gets a key combination of its own, such as Ctrl+Alt+F1.

1. In your game's key settings, press Ctrl+Alt+F1 on your keyboard to see that it takes such a key.
2. On the Apps page press "Set up the mouse", then "Put them on", then "Write to mouse".
3. In the game, set the 12 thumb buttons in its own key settings.
4. Choose what they do in other programs, and tick the box at the top.

While a program marked as a game is in front, Click catches nothing and sends nothing. The game gets
the keys straight from the mouse. Wow is marked from the start. In other programs Click asks Windows
for those 12 combinations and sends the key you chose instead. It doesn't watch your keyboard, and it
only looks at which program is in front, never inside it.

What it costs: outside games the thumb buttons only work while Click is open, a button does its action
once per press, and in a game only one of Shift, Ctrl and Alt (you choose) can still be held together
with a thumb button. Windows doesn't let Click send keys to a program that runs as administrator.


LIGHTS
All the lights share one setting, the thumb buttons too, so they can't have different colours.
Nothing lights up in eco mode, or while the mouse is asleep.


BATTERY
The mouse reports steps of 10%, and only while it is awake. It sleeps about 20 seconds after it was
last moved. Then you see the last level and when it was read, until you move the mouse again.

The guess at when to charge looks at how fast the level has dropped, so it starts once the app has
seen two drops, and it gets better the more the app is open. The history is a small file that a
spreadsheet can open.


CHECK FOR YOURSELF THAT IT STAYS OFF THE NETWORK
- The source is all here, in src. It uses four parts of Windows' own .NET (see build.cmd) and
  nothing else. In this folder, run:  findstr /s /i "System.Net Socket WebRequest WebClient" src\*.cs
  It should print nothing.
- With the app open, start Resource Monitor and look at its Network tab. Click.exe should never
  be listed.
- To make sure of it, block the app in Windows Firewall (an outbound rule for Click.exe).
  Everything keeps working.

It doesn't start with Windows, writes nothing to the registry, needs no administrator rights, and
only opens USB devices with the mouse's own vendor number. The only files it writes are backups,
your button map, the settings of the Apps page and the battery colours, and the battery history, all in
Documents\Click.


WHAT HAS BEEN TESTED
On a real Windows PC with a real Impact Elite, over the wireless receiver, by reading only. This was
version 1.1. The name changed in 1.2; the button map and the battery history came in 1.3,
and the Apps page in 1.4:
- It built with Windows' own compiler, and all 29 automatic tests passed.
- It read the whole active profile in just under a second: 129 requests, none repeated, no damaged
  answers. The memory was laid out as expected, and the battery read 80%.
- The twelve thumb buttons typed what the app said they would: 1 to 9, 0, + and -.

Version 1.4 on the same PC and mouse, also over the wireless receiver:
- It built, and all 43 automatic tests passed.
- It wrote one change, the light colour from red to blue, after saving a backup. Reports from before
  and after differ only in that colour. All the lights turned blue, the thumb buttons too.

Version 1.5 on the same PC: it built, and all 48 automatic tests passed. Nothing was written to the
mouse with it. Version 1.6 changes only Click's icon.

Against a simulated mouse only: writing anything but the lights, restoring a backup, the button map,
the battery history, the Apps page, and the battery colours, which came in 1.5. How Windows treats the
key combinations was tried on Wine, which copies Windows. Messages the app sends were also compared
with recorded traffic from real mice.

Not tested yet: writing buttons, DPI, polling rate or macros to a real mouse, restoring a backup to
one, the cable, printing, and the Apps page in use on real Windows and in a game.
The things to look at first:
- Do keys stay held while a side button is held? The published notes disagree.
- Does a button with only Shift, Ctrl or Alt on it work?
- What the byte after the polling rate means. Notes disagree on whether it is the active DPI level or
  the number of levels in use. On the real mouse it read 5, which doesn't settle it. The app shows it
  in the report and never changes it.

Left out because only one source describes them: scrolling, double click, sniper mode and switching
profiles from a button.


WHERE THE KNOWLEDGE CAME FROM
Every line of code here was written for this app. How the mouse talks to a PC was learned from work
other people published, by reading it; none of their code is copied or included:
  github.com/valentin-baron/m913ctl
  github.com/Olek97/Redragon_M913_Web_Configurator
  github.com/dokutan/mouse_m908
Key numbers are from the public USB HID usage tables.


FILES
src\Wire.cs, MouseLink.cs     the message format, reading and checked writing
src\UsbMouse.cs               the Windows calls
src\MouseImage.cs             where each setting lives in the mouse
src\ButtonAction.cs, Macro.cs, Dpi.cs, Keys.cs   how settings are stored
src\MouseSession.cs           the rules that protect the mouse
src\AppProfiles.cs, AppSwitch.cs, WindowsDesktop.cs   the thumb buttons by program
src\BatteryLights.cs          the battery colours
src\BatteryHistory.cs         the levels over time and the guess
src\ButtonMap.cs              the button map and its cheat sheet
src\BackupFile.cs, Report.cs  backups and the report
src\MainForm.cs, *Page.cs, Ui.cs   the window, made of Windows' own controls
Click.ico                     the icon, drawn for this app, one drawing for each size
tests\Tests.cs                the tests (run test.cmd)
