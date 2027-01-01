# Masthead

A small island at the top of the screen for Windows 11, similar in idea to the Dynamic Island. Point at it and it opens;
move away and it closes. Built with C#, .NET 10 and WPF.

[Website](https://ahmetelcin.github.io/Masthead/) · [Privacy policy](https://ahmetelcin.github.io/Masthead/privacy.html) · [Terms of use](https://ahmetelcin.github.io/Masthead/terms.html)

**[Download for Windows 11](https://github.com/ahmetelcin/Masthead/releases/latest/download/Masthead-Setup.exe)** · [Release notes](https://github.com/ahmetelcin/Masthead/releases/latest)

The interface is in English and Turkish: it follows Windows, and you can change it under **General** in the settings.

## What it shows

You can turn each part on or off in the settings, under **Features**.

| Part | What it does |
|---|---|
| Clock | Time and date |
| Music | Spotify, browsers and other players: song, cover, seeking and controls. Switch between players with their icons |
| Notifications | Windows notifications in a pill as they arrive, and the last eight on a page. Open, copy, mute for an hour, delete, or use the app's own buttons |
| Timer | Countdown (presets, or type `20`, `1:30`, `45 sec`, `2 h`) and stopwatch. One at a time; it continues after a restart |
| To-do list | Type an item, click it when it's done. Up to 21 items, stored encrypted on your PC |
| Volume | Windows volume, with the volume of each app in the second menu |
| Battery | Laptop battery |
| Bluetooth | Connected devices and their batteries |
| Microphone and camera | An orange (microphone) or green (camera) dot while an app is using them, and the app's name. Can mute every microphone |
| Small indicators | A short pill when Caps Lock, Num Lock or the laptop screen's brightness changes. With this and Volume on, Windows' own volume and brightness indicator is hidden |
| Quick controls | Wi-Fi, Bluetooth, microphone, brightness, sound output, screenshot and lock |
| File shelf | Drop up to 20 files or folders on the island, then drag them somewhere else. Only their locations are kept, in memory |
| Calendar | Week or month view, the day's events, and a reminder 10 minutes before each one. See [Calendar](#calendar) |
| Weather | Now, the next hours and five days. Starts when you type a city; only the city's name and approximate location are sent. Data from [Open-Meteo](https://open-meteo.com) (CC BY 4.0), whose free service is for non-commercial use |
| Clipboard history | The last 20 copies (text and images), with pinning. Off by default, kept in memory only, and skips copies from password managers and browser extensions, access keys, and card and ID numbers; copies that look like passwords are hidden and deleted after 30 seconds. Other copies are deleted after an hour; you can change this |

Some parts are plugins, because they need a specific brand or app. Install them under **Plugins › Store** in the settings:

| Plugin | What it does |
|---|---|
| SteelSeries | Arctis GameBuds battery. Sonar channels, mute, ChatMix and favorite media EQ presets (classic mode) |
| G-Helper | Power mode, temperatures and fans on ASUS laptops, and a button for the next mode |
| Steam | Your games to pin and start, downloads with speed and time left, and the game you're playing |
| Epic Games | Your games to pin and start, finished downloads and the week's free game |
| Performance | FPS, temperatures, usage and power, over games too, and a report when a game ends. FPS needs a one-time permission; the processor's temperature is optional and installs a driver |
| Counter-Strike 2 | Score, economy, bomb and your last matches, from the game's own Game State Integration |
| Claude Code | Claude's answers, a reply box and permission questions |
| Taskbar progress | Apps that show a percentage on the taskbar |

Plugins run inside the island and can do anything it can, so they stay off until you turn them on. If a plugin's files change
later, it doesn't start until you approve it again. Select a plugin to open its settings.

Installing needs no account. To rate and comment, sign in with Discord or GitHub. See the [terms of use](https://ahmetelcin.github.io/Masthead/terms.html)
and the [privacy policy](https://ahmetelcin.github.io/Masthead/privacy.html).

See [PLUGINS.md](PLUGINS.md) for what's planned.

## Using the island

- Scroll over the open island to change pages, or select the dots on the right. Drag a dot to reorder its page.
- The home icon opens the large menu, with every program at the top and wider pages below. Lay out your own home screens on a grid in the settings, as many as you like.
- Pin your favorite apps and open them from the island.
- While a song is playing, the island takes on the color of its cover. Under **Appearance › Theme** you can turn that off, choose a
  color theme, and set the transparency and corners.
- Settings let you choose the screen: the main one, the one with the mouse, a specific one or all of them. If a full-screen program hides the island, it can move to another screen.
- When a game opens, the island says so and switches to **game mode**: it hides, and calendar, weather and update downloads wait. Games in a window and games enlarged with Lossless Scaling count too. Under **Games** you can keep a small island instead, let volume, brightness and notifications appear over the game, correct which programs are games, lower the island's own frame rate, and choose a shortcut that turns the mode on and off. It's in quick controls and the tray menu too.
- Under **Appearance › Motion and quality** you can choose a preset, the highest FPS, blur and shadow.
- Ctrl+Alt+J hides the island and brings it back, from any program. You can change or turn off the shortcut under **General**.
- To click something behind the island, press Ctrl while pointing at it. It fades and lets clicks and dragged files through until you move away.
  You can choose Alt or Shift instead, or turn it off, under **General**.
- Animations follow Windows; under **General** you can also set them to full or reduced.
- To open the settings, use the gear in the large menu or the tray icon.
- The first time Masthead runs, a short setup covers the look, programs, notifications, connections and privacy. You can skip it, and reopen it under **General** in the settings. Notifications stay off until you turn them on.
- Under **Menus**, choose what appears in the small island and in the large menu, and in which order. Hidden programs keep running.
- Under **Closed island**, choose what the left, center and right of the closed island show, separately for when music is playing.

## Notifications

Notifications that one app sends in a row are combined in a single pill. If a message contains a verification code, **Copy**
copies only the code. If the app supports replies, you can answer from the second menu: Enter sends, Esc cancels.
Notifications you delete or open are also removed from Windows' list.

Under **Notifications** in the settings, choose which apps appear, whether message text is hidden, and which of ten sounds
plays. Message text stays in memory; it's never written to a file or log, or sent anywhere.

While the island is running:

- Windows' own notification banners are hidden (you can turn them back on). Calls and alarms still appear.
- Windows' standard notification sounds are set to "None" and restored when the island closes. After a crash, they're
  restored the next time the island starts.
- When **Do not disturb** is on in Windows, the island stays quiet too, and notifications collect on its page.

Buttons and fast detection rely on Windows' undocumented notification database (`wpndatabase.db`), which is only read. If it
can't be read, the list is checked every two seconds instead.

## Calendar

- **Signed in with Google:** shows your main calendar. Type an event, such as "tomorrow 7:30pm match" or "december 28
  birthday", and add it to Google without opening a browser. Masthead deletes only events that it added.
- **Without signing in:** reads the Windows calendar and, if you like, a secret iCal address. You can also keep events only on
  the island, or open them prefilled in Google Calendar in your browser.

The sign-in token, the iCal address and events kept on the island are stored encrypted on your PC.

## Lyrics

Time-synced lyrics for the song playing in Spotify, YouTube Music and other players, in the second menu or in a small pill that doesn't block clicks. They come
from [LRCLIB](https://lrclib.net), which receives only the song and artist names. If you turn lyrics off, nothing is sent.

Outside Spotify, only songs of up to 15 minutes with an album name or a square cover are looked up, so the titles of ordinary
videos in your browser aren't sent.

## Install and uninstall

`Masthead-Setup.exe` installs Masthead for your Windows account only. It asks nothing and doesn't need administrator rights or
.NET. Windows may show "Windows protected your PC", because the file has no paid publisher certificate: choose **More info**, then
**Run anyway**. Download it only from this repository's releases.

To uninstall, use **Installed apps** in Windows Settings. The Windows notification sounds, hidden Windows pop-ups and microphones
that Masthead muted go back to how they were. You're asked whether to delete your settings and plugins too, and
whether to remove the temperature service if you installed it with the Performance plugin.

## Updates

Every 15 minutes Masthead asks GitHub for the newest version. When there is one, you get a notification and an **Update**
button at the bottom of the big menu; **Later** hides both for 24 hours, and you can turn them off in the settings. Under **General** in the settings, choose whether it asks you first,
installs on its own while you're away from the PC, or never checks. An update is installed only if its Ed25519 signature matches
the key built into your copy, and it's newer than your version. Otherwise the file is deleted. Builds you make yourself don't
update themselves.

If Masthead crashes, it asks the next time it starts whether you want to report it. You see the whole text first, and it's sent
only if you submit the form on GitHub yourself.

To report a problem or send an idea, use **General › Report a problem** in the settings. It goes to the developer and needs no account.

## Build from source

You need Windows 11 and the .NET 10 SDK.

```powershell
dotnet build src/Masthead.App -c Release
```

```powershell
dotnet test tests/Masthead.Tests
```

Settings are stored in `%LOCALAPPDATA%\Masthead\settings.json`.

**Installer:** needs [Inno Setup](https://jrsoftware.org/isinfo.php) 6.7 or later. This creates `artifacts/Masthead-Setup.exe`,
which also works without .NET installed. The version is in `Masthead.App.csproj`.

```powershell
installer/build.ps1
```

`tools/MastheadSign` creates the signing key (`keygen`) and signs the installer (`sign`). The key is encrypted with a passphrase and
can't be saved inside a git repository. A fork that publishes its own updates needs its own key and address.

**Google sign-in (optional):** create an OAuth client of type **Desktop app** in Google Cloud, then save its JSON as
`src/Masthead.App/client_secret.json`. Git ignores this file. Without it, everything else works and the sign-in button isn't
shown.

**Test mode:** `Masthead.exe --test song,lyrics,countdown,mixer,fakeapps,open` opens a separate island with sample content. Add real
parts by name, such as `spotify` (music), `volume`, `apps`, `battery`, `bluetooth` and `timer`. Load plugins with
`plugins=<folder>`.

## Sources

These devices and apps have no official documentation. Only protocol facts (query numbers, byte layout, addresses, a shortcut)
were learned from the projects below. Their code wasn't copied or translated.

- [HeadsetControl](https://github.com/Sapd/HeadsetControl) (GPL-3.0): Arctis GameBuds battery query
- [G-Helper](https://github.com/seerge/g-helper) (GPL-3.0): ASUS temperature and fan sensor numbers, settings file fields, mode shortcut
- [SteelSeries-NET-API](https://github.com/DataNext27/SteelSeries-NET-API) (MIT): Sonar's local addresses

## Security

See [SECURITY.md](SECURITY.md) for what is and isn't protected.

## License

[MIT](LICENSE). Packages are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Masthead isn't affiliated with, or endorsed by, Spotify, SteelSeries, ASUS, Google, Apple, Microsoft, Valve, Epic Games or Anthropic. Their names are
trademarks of their owners.
