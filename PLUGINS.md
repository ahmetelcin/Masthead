# Plugins

The rule: anything that needs a specific brand or app is a plugin. Anything useful on every Windows PC stays in the island.

## Available

| Plugin | What it shows |
|---|---|
| **G-Helper** (`ghelper`) | Power mode, temperatures, fans, next mode; mode and CPU temperature in the closed island |
| **SteelSeries** (`sonar`) | Sonar channels, ChatMix, EQ, Arctis GameBuds battery; earbuds in the closed island |

SteelSeries replaces the volume page only while GG is running, Sonar is in classic mode and the default output is Sonar's
device. Otherwise, or if the plugin stops or is turned off, the island goes back to Windows volume.

When GG closes and Windows' output is left on a virtual device of Sonar, or of FxSound when it isn't running, the plugin
switches to the real device Sonar was using, or to another connected device.

## Planned

The current **Downloads** plugin will be split in two:

| Plugin | What it shows | Status |
|---|---|---|
| **Steam** | The game being downloaded, with separate Download and Files bars as in Steam | Name and size work. Steam doesn't write progress to its files, so its network and disk counters still have to be measured during a real download |
| **Taskbar progress** (name not final) | Apps that show a percentage on the taskbar, such as Unreal | Works; not tested with Unreal |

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
"name": "Downloads",
"names": { "tr": "İndirmeler" }
```

The island picks the language; a text missing in it falls back to English.

## Ideas

Not decided: a plugin store, a "download finished" notification, download speed and time left.
