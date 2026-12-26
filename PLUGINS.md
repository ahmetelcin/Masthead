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
