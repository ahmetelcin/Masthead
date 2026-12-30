# Plugins

The rule: anything that needs a specific brand or app is a plugin. Anything useful on every Windows PC stays in the island.

## Available

| Plugin | What it shows |
|---|---|
| **G-Helper** (`ghelper`) | Power mode, temperatures, fans, next mode; mode and CPU temperature in the closed island |
| **Steam** (`steam`) | The game being downloaded and its size. Steam often doesn't write its progress to its files, so there may be no percentage |
| **Taskbar progress** (`taskbar`) | Apps that show a percentage on the taskbar, such as Unreal (not tested with it) |
| **SteelSeries** (`sonar`) | Sonar channels, ChatMix, EQ, Arctis GameBuds battery; earbuds in the closed island |

SteelSeries replaces the volume page only while GG is running, Sonar is in classic mode and the default output is Sonar's
device. Otherwise, or if the plugin stops or is turned off, the island goes back to Windows volume.

When GG closes and Windows' output is left on a virtual device of Sonar, or of FxSound when it isn't running, the plugin
switches to the real device Sonar was using, or to another connected device.

## Security

A plugin runs inside the island and can do anything the island can. A new plugin stays off until you turn it on, and its code
isn't loaded before that.

When you turn a plugin on, the island remembers a SHA-256 hash of all files in its folder. If any file changes, is added or is
removed later, the plugin doesn't start and the island asks whether you trust it. While a plugin runs, its files can't be changed.
A plugin must therefore not write to its own folder; keep its data elsewhere.

This catches a plugin that was replaced without your knowledge. It doesn't make a plugin you approved safe, and it doesn't
protect against malware that already runs under your account, which could change the island's settings too.

A plugin can send at most 300 messages (contents, notifications, log lines) a second and keep 100 contents at once. Texts and lists
that are too long are cut, and broken content is ignored. A plugin that sends faster is turned off.

There is no permission list: code that runs inside the island could get around it. See [SECURITY.md](SECURITY.md).

## Languages

A plugin carries its own texts: `Languages/en.json` and one more file per language. In `plugin.json`, `name` is the English
name and `names` holds the others:

```json
"name": "Taskbar progress",
"names": { "tr": "Görev çubuğu ilerlemesi" }
```

The island picks the language; a text missing in it falls back to English.

## Settings

A plugin can declare switches in `plugin.json`. They appear when you select the plugin in the settings, and start on:

```json
"settings": [{ "id": "mode-notice", "name": "Show mode changes", "names": { "tr": "Mod değişince göster" },
  "note": "A short notice when the power mode changes." }]
```

The plugin asks `context.IsOn("mode-notice")` whenever it matters; the answer can change at any time. The page also has switches for
showing the plugin's pages in the small island and the large menu.

From version 1.0.4, which such a plugin must ask for with `"app": "1.0.4"`:

- `"default": false` makes a switch start off.
- `"type": "choice"` with `"options": [{ "id", "name", "names" }]` is a single choice. `"default"` is the id of an option; without
  it the first one is selected. The plugin asks `context.Choice("id")`.
- `"groups": [{ "id", "name", "names" }]` splits the page into tabs. A setting or overlay with `"group": "id"` goes there, the
  others stay in the first tab.

There can be 40 settings, 12 options in a choice and 8 groups. A setting with an unknown type is ignored.

## Overlays

An overlay is a small table shown over a game: `context.ShowOverlay(new IslandOverlay("score", rows) { Title = "…", OnlyInGame = true })`.
Calling it again with the same id updates it; `HideOverlay` removes it. Declare each one in `plugin.json`, so the user can choose its
screen and position:

```json
"overlays": [{ "id": "score", "name": "Score table", "names": { "tr": "Skor tablosu" }, "group": "score" }]
```

It's an ordinary window that stays on top: it doesn't touch the game, takes no clicks and no focus, and so can't be seen over a game in
exclusive full screen. A plugin can show 4 overlays of 8 rows. The user can choose a shortcut that hides and shows them all.
Set `Graph` on a row to draw a line under it: up to 240 values from 0 (bottom) to 1 (top), oldest first. Keep the number of values the
same so that it scrolls. Pages don't draw it.

## Badges and long texts

`IslandContent.Badge` is an icon at the left of the closed island for as long as the content is published. Pointing at it opens the
island on that page. `IslandContent.LongText` is up to 4000 characters that scroll inside a `Detail` page.

## Packages

`installer/plugins.ps1` builds the plugins, packs each one as a zip and writes `catalog.json`, the list of plugins with the
SHA-256 hash of every package. The list is signed with the same key as updates. A changed plugin needs a higher `version` in
its `plugin.json`; the script stops otherwise.

The app downloads `catalog.signed`, which holds the signature and the list in one file, checks it, and refuses a list older than
the last one it saw. A package must match its hash in the list. An update of a running plugin is applied when the island restarts.

## Ratings and comments

They're on a Supabase project. `supabase/store.sql` creates everything it needs: the tables aren't reachable from outside, and the
app can only call the functions in that file. The server can't check that someone really installed a plugin; the app only asks for
a rating after installing.

## Ideas

Not decided: a "download finished" notification, download speed and time left.
