# Codex Discord Presence · User guide

[← Project](../README.md) · **English** · [Русский](guide.ru.md)

[Settings](#settings) · [Action labels](#action-labels) · [Troubleshooting](#troubleshooting) · [Privacy](#privacy) · [Updates](#updates)

**Windows 10/11 x64** · .NET Framework 4.8 · Discord Desktop · Codex Desktop

<details>
<summary><strong>First launch · Get an Application ID and preview your card</strong></summary>

1. [Download CodexPresence.exe](https://github.com/tsushima52/codex-presence/releases/latest/download/CodexPresence.exe) to a writable local folder. The portable app is unsigned. Run it without administrator privileges.
2. Open Codex and Discord on the same PC. The first launch shows a private preview. Choose **RU / EN** at the top.
3. In the [Discord Developer Portal](https://discord.com/developers/applications), select **New Application**, name it **Codex** and click **Create**. The name becomes your card title. You can reuse an app you own.
4. Copy the numeric **Application ID** from **General Information** and paste it into the preview window. **Never enter a password, token or client secret.** No bot invitation is needed.
5. In Discord, open **User Settings → Activity Privacy**, enable **Share my activity** and [choose your audience](https://support.discord.com/hc/en-us/articles/7931156448919).
6. Check the preview, click **Show in Discord** and open your Discord profile.

<p align="center"><img src="images/preview-en.png" width="510" alt="English preview with the activity card, Application ID field and sharing controls. Sample data."></p>

</details>

## Settings

| Goal | Setting |
| --- | --- |
| Keep sharing in the background | **Minimize to tray**. Click the tray icon to reopen settings. **×** and **Exit** quit the app. |
| Stop sharing now | **Hide from Discord**. This also turns off automatic sharing. |
| Start alongside Codex | **Start in tray with Codex** adds a Windows Startup shortcut and waits for Codex at sign-in. |
| Share on future launches | Check **Resume sharing in Discord**, then click **Show in Discord**. The app saves your choice after Discord confirms. Unchecking takes effect next launch. |
| Switch from `Using Codex` to action labels | **Show current action**. Turn it off to restore the classic card. |
| Keep the labels with a static icon | Uncheck **Animated icon**. It turns on with the labels unless you use `codex_logo`. |

The card disappears when you close Codex and returns if sharing stays on. The timer starts with Codex.

## Action labels

Both options start disabled. Labels stay in English and leave the model and timer unchanged. The app may miss short actions or misclassify them.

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

1. Disable **Animated icon** and hide the card.
2. Choose **Where do I find my ID? → Missing the Discord icon? → Save PNG**.
3. In the Developer Portal, upload the PNG under **Rich Presence → Art Assets** with the key `codex_logo`. Save and wait for processing.
4. Check **Use codex_logo** and share again.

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

## Updates

Use **Check now → Install**. **Update automatically** is off by default. When enabled, it checks at launch and every six hours, then installs in the tray. Save changes or stop temporary sharing first.

<details>
<summary><strong>Release checks and upgrading from 1.2.3 or earlier</strong></summary>

The updater checks the publishing account, successful GitHub Actions build, SHA-256, size, product and version for newer stable releases. It relies on GitHub and HTTPS. Checks send no Discord ID, Codex data or login tokens. If startup fails, the app restores the `.previous` copy.

**Still on 1.2.3 or earlier after the repository rename?** Download the latest release once, exit from the tray and replace `CodexPresence.exe` in the same folder. Versions 1.2.4 and later support both repository names.

</details>

---

[Build and maintenance](build.md) · [Build script](../src/build.ps1) · [Tests](../tests/) · [Animations](../src/assets/art) · [MIT license](../LICENSE) · [Static logo license](../src/assets/LICENSE-icon.txt)

Independent project. Not affiliated with OpenAI or Discord.
