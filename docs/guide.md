# Codex Discord Presence · User guide

[← Project](../README.md) · **English** · [Русский](guide.ru.md)

[Settings](#settings) · [Personal ID](#personal-application-id) · [Online count](#online-count) · [Action labels](#action-labels) · [Troubleshooting](#troubleshooting) · [Privacy](#privacy) · [Updates](#updates)

**Windows 10/11 x64** · .NET Framework 4.8 · Discord Desktop · Codex Desktop

**No Application ID to enter.** The official download uses **Shared Codex icon** by default. Preview the card on **Activity** before sharing.

The app and your Discord card automatically show the percentage **remaining** for each limit Codex reports. For example, `5h 82% · week 68%` means you have 82% left for the five-hour window (300 minutes) and 68% for the week. Either can appear alone. When both bars are visible, hover over either bar to see when Codex last updated it. Reset times stay off Discord.

<details>
<summary><strong>First launch · Preview and share your card</strong></summary>

1. [Download CodexPresence.exe](https://github.com/tsushima52/codex-presence/releases/latest/download/CodexPresence.exe) to a writable local folder. The portable app is unsigned. Run it without administrator privileges.
2. Open Codex Desktop and Discord Desktop on the same PC. Review the [online count notice](#online-count).
3. In Discord, open **User Settings → Activity Privacy**, enable **Share my activity** and [choose your audience](https://support.discord.com/hc/en-us/articles/7931156448919).
4. On **Activity**, check the preview and click **Show in Discord**. Open your Discord profile to check the card.

<p align="center"><img src="images/v1.3.4/activity-en.png" width="478" alt="Activity preview showing the remaining five-hour and weekly allowances."></p>

</details>

## Settings

| Control | What it does |
| --- | --- |
| **Shared Codex icon** | Uses the project’s Discord application. Turn this off to reveal the [personal Application ID](#personal-application-id) field. |
| **Start with Codex** | Adds a Windows Startup shortcut. At sign-in, the app waits for Codex and starts in the tray. |
| **Resume sharing** | Turn this on, then click **Show in Discord**. Once Discord accepts the card, future launches can share automatically. Turning it off takes effect next launch. |
| **Auto-update** | Checks for new releases in the background. Use **Check now** for a manual check. |
| **Join the online count** | Controls whether your active Discord sharing session contributes to the [public total](#online-count). You can change this at any time. |

**To tray** keeps sharing. Click the tray icon to reopen the window. **Hide from Discord** removes the card immediately and turns off **Resume sharing**. **×** and **Exit** quit the app.

Closing Codex removes the card. Reopening it brings the card back if sharing stays on. The timer starts with Codex.

### Personal Application ID

The shared icon has been the default since **1.3.3**. Your previous ID stays saved. Sharing resumes automatically only if you already had **Resume sharing** enabled.

<details>
<summary><strong>Switch back to your saved ID or use a different app</strong></summary>

1. If your card is live, click **Hide from Discord**. This turns off **Resume sharing**.
2. In **Settings**, turn off **Shared Codex icon**. Check the saved **Application ID** or paste your own. Builds without a shared ID already use manual setup.
3. To get an ID, open the [Discord Developer Portal](https://discord.com/developers/applications). Choose an app you own or click **New Application**, name it **Codex** and click **Create**. Copy **Application ID** from **General Information**. **Never enter a password, token or client secret.**
4. Click **Show in Discord**. Discord must confirm the activity before the app saves your choice. Turn **Resume sharing** back on if you want to share automatically next time.

<p align="center"><img src="images/v1.3.3/settings-en.png" width="478" alt="Settings with the Shared Codex icon switch."></p>

</details>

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

- **No card?** Check activity sharing, server visibility and Invisible status. If using a personal ID, check it in **Settings**. The app uses the first available Discord client. Codex CLI alone won't trigger the card.
- **No icon in a voice channel?** Discord decides when to show activity icons and respects visibility settings. For your own application, set **General Information → App Icon** in the Developer Portal. The `codex_logo` asset changes only the image on the profile card.
- **Wrong model?** Send a message in the intended chat. Switching tabs alone isn't enough.
- **Missing percentage?** Each limit stays hidden while its data is missing or expired. A confirmed `0%` stays visible. After switching accounts, wait for a fresh report.
- **Still image?** Discord may pause GIFs while labels keep updating.

<details>
<summary><strong>Personal app · Upload a static PNG for the profile card</strong></summary>

1. Turn off **Animation** on **Activity**, hide the card and make sure you’re using your own Discord app.
2. Next to **Application ID**, choose **Where to find it? → Missing the Discord icon? → Save PNG**.
3. In the Developer Portal, upload the PNG under **Rich Presence → Art Assets** with the key `codex_logo`. Save and wait for processing.
4. Enable **Use codex_logo** and share again.

</details>

## Privacy

Your audience can see the model, the remaining percentages for available limits and the optional action label. Messages, commands, output, project names, paths and branches stay off the card.

<details>
<summary><strong>What the app reads, shares and saves · Uninstall</strong></summary>

- The app reads `config.toml` and recent `rollout-*.jsonl` logs, which can include conversations. It skips `auth.json`. Reads stop when Codex closes or when both preview and sharing are off.
- Action detection checks event types, tool names and parts of some commands locally. It keeps only the action category and timing.
- Discord receives the card text, timer, icon link or key, application ID, process ID and RPC fields. The preview uses embedded images.
- Preferences stay in `%LOCALAPPDATA%\CodexLocalPresence`. To uninstall, disable startup, exit and delete the executable. Remove this folder if you also want to erase preferences.

</details>

### Online count

The number beside the green dot estimates how many participating sessions are sharing in Discord. It’s a read-only indicator. A dash (`—`) means the count is unavailable. Only the total is public. One person can have multiple sessions.

**Participation defaults to on.** On first launch or upgrade from 1.3.1, choose **Keep on** or **Turn off** in the notice. If you take no action, participation starts after 15 seconds. The countdown runs only while the window is active and the notice is fully visible. Hovering over the notice or focusing a button pauses it. Starting in the tray waits until you open the window. The same rules apply to the maintainer.

Change **Settings → Join the online count** at any time. The app saves only `on` or `off` in `usage-online.txt`. The private count in 1.3.1 and its preference stay separate from the public count.

- **Viewing the total.** While the window is visible, the app requests the total every five seconds, even if you opt out. These requests send no session ID. Cloudflare sees your IP address for both reads and updates. Hiding the window stops these reads.
- **Participating.** Once Discord confirms sharing, the app sends a temporary random session ID about every 30 seconds, including in the tray. The request body contains only the ID. The app keeps it in memory. The counter stores its hash and expiration time in memory. No Discord ID, messages or project data are sent to the counter.
- **Leaving.** Hiding the Discord card, opting out or quitting sends an end signal when possible. Otherwise the session expires 90 seconds after its last signal.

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
