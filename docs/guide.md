# Codex Discord Presence · User guide

[← Project](../README.md) · **English** · [Русский](guide.ru.md)

[Settings](#settings) · [Action labels](#action-labels) · [Troubleshooting](#troubleshooting) · [Privacy](#privacy) · [Updates](#updates)

**Windows 10/11 x64** · .NET Framework 4.8 · Discord Desktop · Codex Desktop

Open **Activity** to preview your card and check whether it’s live. Open **Settings** for your saved Application ID, startup and updates.

<details>
<summary><strong>First launch · Get an Application ID and preview your card</strong></summary>

1. [Download CodexPresence.exe](https://github.com/tsushima52/codex-presence/releases/latest/download/CodexPresence.exe) to a writable local folder. The portable app is unsigned. Run it without administrator privileges.
2. Open Codex and Discord on the same PC. On first launch, **Activity** shows a private preview and an **Application ID** field. Click **Where to find it?** to expand the instructions.
3. In the [Discord Developer Portal](https://discord.com/developers/applications), select **New Application**, name it **Codex** and click **Create**. The name becomes your card title. You can reuse an app you own.
4. Copy the numeric **Application ID** from **General Information** and paste it into **Activity**. **Never enter a password, token or client secret.** No bot invitation is needed.
5. In Discord, open **User Settings → Activity Privacy**, enable **Share my activity** and [choose your audience](https://support.discord.com/hc/en-us/articles/7931156448919).
6. Check the preview, click **Show in Discord** and open your Discord profile.

<p align="center"><img src="images/preview-en.png" width="478" alt="First launch of the Activity tab with the card preview, action switches and Application ID field."></p>

</details>

## Settings

| Control | What it does |
| --- | --- |
| **Application ID** | Find your saved ID in **Settings**. Hide your activity before changing it. |
| **Start with Codex** | Adds a Windows Startup shortcut. At sign-in, the app waits for Codex and starts in the tray. |
| **Resume sharing** | Turn this on, then click **Show in Discord**. Once Discord accepts the card, future launches can share automatically. Turning it off takes effect next launch. |
| **Auto-update** | Checks for new releases in the background. Use **Check now** for a manual check. |
| **Join the online count** | Off by default. Include your current sharing session in the project’s [private online count](#online-count). |

**To tray** keeps sharing. Click the tray icon to reopen the window. **Hide from Discord** removes the card immediately and turns off **Resume sharing**. **×** and **Exit** quit the app.

Closing Codex removes the card. Reopening it brings the card back if sharing stays on. The timer starts with Codex.

## Action labels

Both switches on **Activity** are off by default.

- **Codex actions** replaces `Using Codex` with an English label. Turn it off to restore the classic card.
- **Animation** turns on with the labels unless you use `codex_logo`. Switch it off for labels with a static icon.

The model and timer stay in place. The app may miss short actions or misclassify them.

<details>
<summary><strong>All 10 labels and their animations</strong></summary>

| Discord label | What it means | Animation |
| --- | --- | --- |
| 🧠 Thinking... | Working through a task | Thinking |
| ⌨️ Writing code | Editing files | Typing |
| 📖 Reading files | Reading files or viewing images | Typing |
| 🔍 Searching | Searching files or the web | Typing |
| ⚙️ Working... | Building or running tools | Typing |
| 🐛 Debugging | Testing or debugging | Typing |
| ✅ Task complete! | Task finished | Sleeping |
| ⚠️ Hit a snag | A tool or task failed. Work may continue. | Typing |
| 😴 Sleeping | Interrupted or no recognized activity for three minutes | Sleeping |
| 🚀 Shipping it | Pushing changes or publishing | Typing |

</details>

## Troubleshooting

- **No card?** Check the Application ID, activity sharing, server visibility and Invisible status. The app uses the first available Discord client. Codex CLI alone won't trigger the card.
- **Wrong model or missing percentage?** Send a message in the intended chat. Switching tabs alone isn't enough. `week` shows the remaining allowance. Missing or expired reports stay hidden. After switching accounts, wait for a fresh report.
- **Still image?** Discord may pause GIFs while labels keep updating.

<details>
<summary><strong>Missing icon · Upload a static PNG to Discord</strong></summary>

1. Turn off **Animation** on **Activity** and hide the card.
2. Next to **Application ID**, choose **Where to find it? → Missing the Discord icon? → Save PNG**.
3. In the Developer Portal, upload the PNG under **Rich Presence → Art Assets** with the key `codex_logo`. Save and wait for processing.
4. Enable **Use codex_logo** and share again.

</details>

## Privacy

Your audience can see the model, remaining allowance and optional action label. Messages, commands, output, project names, paths and branches stay off the card.

<details>
<summary><strong>What the app reads, shares and saves · Uninstall</strong></summary>

- The app reads `config.toml` and recent `rollout-*.jsonl` logs, which can include conversations. It skips `auth.json`. Reads stop when Codex closes or when both preview and sharing are off.
- Action detection checks event types, tool names and parts of some commands locally. It keeps only the action category and timing.
- Discord receives the card text, timer, icon link or key, application ID, process ID and RPC fields. The preview uses embedded images.
- Preferences stay in `%LOCALAPPDATA%\CodexLocalPresence`. To uninstall, disable startup, exit and delete the executable. Remove this folder if you also want to erase preferences.

</details>

### Online count

The app sends nothing to the counter unless you enable **Settings → Join the online count**. The maintainer sees only the total number of participating sessions currently sharing in Discord. One person can have multiple sessions. There’s no participant list or activity history.

- **While sharing.** After Discord confirms your activity, the app sends a signal about every 30 seconds. The request body contains only a random, temporary session ID (32 hexadecimal characters). It includes no Discord ID, account details or project data. Cloudflare handles the connection and can see your IP address. Rate limiting uses a short-lived hash of the IP address and current minute. Your choice persists until you opt out.
- **Storage.** The counter keeps only a hash of the ID and its expiration time in memory. The app never writes the session ID to disk or assigns a permanent installation ID. The local file `usage-client.txt` stores only your on/off choice.
- **When sharing ends.** If you hide the card, disable the option or quit, the app tries to end the session using the same ID. If the connection drops, the session stops counting 90 seconds after the last signal.

## Updates

Open **Settings → Check now → Install**. **Auto-update** is off by default. When enabled, it checks at launch and every six hours, then installs in the tray. Save changes or stop temporary sharing first.

<details>
<summary><strong>Release checks and upgrading from 1.2.3 or earlier</strong></summary>

The updater checks the publishing account, successful GitHub Actions build, SHA-256, size, product and version for newer stable releases. It relies on GitHub and HTTPS. Checks send no Discord ID, Codex data or login tokens. If startup fails, the app restores the `.previous` copy.

**Still on 1.2.3 or earlier after the repository rename?** Download the latest release once, exit from the tray and replace `CodexPresence.exe` in the same folder. Versions 1.2.4 and later support both repository names.

</details>

---

[Build and maintenance](build.md) · [Build script](../src/build.ps1) · [Tests](../tests/) · [Animations](../src/assets/art) · [MIT license](../LICENSE) · [Static logo license](../src/assets/LICENSE-icon.txt)

Independent project. Not affiliated with OpenAI or Discord.
