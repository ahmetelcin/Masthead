# Security

## Reporting a problem

If the repository's **Security** tab offers "Report a vulnerability", use it. Otherwise open an issue that only says you found a
security problem, without details, and we'll agree on where to continue. Don't post working exploits or real secrets.

## What Masthead protects

**Clipboard history** (off by default). The first matching rule applies:

1. **Marked copies.** If the copying app set `ExcludeClipboardContentFromMonitorProcessing`, `Clipboard Viewer Ignore`,
   `CanIncludeInClipboardHistory=0` or `CanUploadToCloudClipboard=0`, the content isn't read.
2. **Programs.** Copies are skipped when the clipboard's owner or the window in front is on your list. Common password managers
   are on it from the start. Copies from browser extensions are recognized separately.
3. **Exact formats.** Private keys, JWTs, `otpauth://` links, links with a password or token, known access key prefixes, and card,
   IBAN and Turkish ID numbers whose check digits are correct are skipped. You can turn this off.
4. **Suspected passwords.** A single 8-64 character word that mixes character types is hidden and deleted after 30 seconds unless
   you press Keep. You can turn this off.
5. **Cleared clipboard.** If the clipboard is emptied within two minutes, that copy leaves the history too, unless you pinned or
   kept it.

The history stays in memory. Masthead doesn't write clipboard content to disk or to its log; the log only holds the name of the
rule. It can also be cleared when the screen locks (off by default).

**Plugins.** A new plugin stays off until you turn it on. If its files change, it doesn't start until you approve it again. Content
from a plugin is limited in size, number and speed; broken content is dropped, and a plugin that sends too much is turned off.

**Plugin store.** The list of plugins is signed like updates, with the same offline key, and an older list is refused. A package is
installed only if it matches its hash in that list. The ratings server has no part in this: it can't offer or change a plugin.

**Temperature service.** Only if you turn on the processor's temperature in the Performance plugin. It's the one part that runs with system
rights, so it takes no commands, files or settings: it publishes a single number that programs can only read. It's installed in a folder that
needs administrator rights to change, and stops when Masthead closes. The driver's setup is checked against a hash built into the plugin.

**Updates.** An update is installed only if its SHA-256 hash and Ed25519 signature match the public key built into the app, and the
version inside the signed file is the one offered and newer than yours. The file is checked again right before it runs. So someone who takes over the download page can't install
their own program, or bring back an old version. The private key is kept offline, encrypted, and not on GitHub.

**Crash reports** leave out error messages, because those can contain file names or text. Nothing is sent without you.

**Accounts.** The Google and store sign-in tokens and the calendar address are encrypted for your Windows account.

## What Masthead doesn't protect

- **Plugins aren't sandboxed.** They run inside Masthead and can do anything you can, including reading the clipboard and your
  files. The limits above catch mistakes, not malice, and there is no permission list. Only turn on plugins you trust.
- **Malware under your account** can read the clipboard directly, read Masthead's memory or change its settings.
- **Not every secret can be recognized.** A password such as `sunflower` looks like any other word. Images aren't checked at all.
- **Windows' own clipboard history** (Win+V) and other clipboard programs are separate; Masthead doesn't change them.
- **Memory can reach the disk** through Windows' page file, hibernation or crash dumps.
