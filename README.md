# Codex Discord Presence

**English** · [Русский](README.ru.md)

Show Codex Desktop as **Playing Codex** on your Discord profile. The card includes your model, reasoning effort, speed, remaining weekly allowance and time since Codex started. You can preview it before sharing.

**[Download CodexPresence.exe](https://github.com/tsushima52/codex-presence/releases/latest/download/CodexPresence.exe)** · [Release notes and files](https://github.com/tsushima52/codex-presence/releases/latest) · [Build from source](#build-and-test)

Windows 10 or 11 x64 · .NET Framework 4.8 · Discord Desktop · Codex Desktop

One portable executable, with English and Russian built in. No installer or administrator access required. The executable is unsigned.

<p align="center">
  <img src="docs/preview-en.png" width="510" alt="Codex Discord Presence preview with a model, weekly allowance, session timer and sharing controls. Sample data.">
</p>

## Get started

1. Open Codex and Discord on the same PC. Save `CodexPresence.exe` in a folder where you can leave it and run it. The first launch opens a local preview. Switch languages with **RU / EN** at the top. Russian is the default for Russian-language systems, English for all others.
2. Open the [Discord Developer Portal](https://discord.com/developers/applications). Choose **New Application**, name it **Codex** and select **Create**. Discord uses your application's name as the card title. You can reuse an existing application you own.
3. Under **General Information**, copy the numeric **Application ID** and paste it into Codex Discord Presence. That's the only value you need. **Never paste a password, bot token or client secret.** You don't need to invite a bot to a server.
4. In Discord, open **User Settings → Activity Privacy**, turn on **Share my activity** and [choose who can see it](https://support.discord.com/hc/en-us/articles/7931156448919).
5. Check the preview and click **Show in Discord**. Once Discord accepts the activity, open your profile to check the card.

## Sharing and startup

Use **Minimize to tray** to keep sharing. Click the tray icon to reopen settings. Closing the window with **×** or choosing **Exit** from the tray stops the utility.

| Option | What it does |
| --- | --- |
| **Start in tray with Codex** | Off by default. Adds a shortcut to your Windows Startup folder. At sign-in, a background process waits for a Codex window before showing the tray icon. You can open settings at any time by running the executable again. |
| **Resume sharing in Discord** | Allows future launches to share automatically. To grant permission, check this option and click **Show in Discord**. The app saves the choice and ID after Discord accepts the activity. Unchecking it during sharing affects the next launch. |
| **Hide from Discord** | Removes the card now and turns off automatic sharing on future launches. |

Closing Codex removes the card. If sharing is still enabled in the running utility, reopening Codex brings it back. The timer follows the Codex process, so restarting Codex Discord Presence alone keeps the elapsed time.

## Action labels and animated icons

<p align="center">
  <img src="art/thinking.gif" width="100" alt="A blue cloud thinking as three dots appear overhead">
  <img src="art/typing.gif" width="100" alt="The cloud typing on a glowing keyboard">
  <img src="art/sleeping.gif" width="100" alt="The cloud sleeping as little Zs float up">
</p>

Both options are off by default on first launch and when upgrading from earlier versions. Try them in the preview before sharing.

1. Turn on **Show current action** to replace `Using Codex` with a short English label, even in the Russian interface. The model line and session timer stay in place.
2. **Animated icon** turns on with the labels unless you use `codex_logo`. In that case, check it yourself to switch to the animated mascot. Turn it off to keep the labels with your static icon. Turn off **Show current action** to restore the classic card.

| Action | Discord label | Animation |
| --- | --- | --- |
| Thinking | 🧠 Thinking... | Thinking |
| Editing files | ⌨️ Writing code | Typing |
| Reading files or images | 📖 Reading files | Typing |
| Searching files or the web | 🔍 Searching | Typing |
| Building or running tools | ⚙️ Working... | Typing |
| Testing or debugging | 🐛 Debugging | Typing |
| Task finished | ✅ Task complete! | Sleeping |
| Tool or task failed | ⚠️ Hit a snag | Typing |
| Idle or interrupted | 😴 Sleeping | Sleeping |
| Pushing or publishing | 🚀 Shipping it | Typing |

These are estimates from recent activity in the main Codex chat. A short action can go by between checks, and an individual tool can fail while the task continues. After three minutes without a recognized event, the mascot sleeps. If Discord has animations turned off, the icon may appear still while the label keeps updating.

## Updates

**Using 1.2.3 or earlier?** Versions **1.2.4 and later** support both repository names, `codex-presence` and `codex-discord-presence`. If you're still on an older version after the rename, download the latest executable once. Choose **Exit** in the tray, replace the old file in the same folder and run it. Keep the filename `CodexPresence.exe` to preserve the startup shortcut. The Discord Application ID, language, sharing settings and the name shown on your profile stay the same.

Enable **Update automatically** to check GitHub at startup and every six hours. This is optional and off by default. You can also use **Check now** and then **Install**. Automatic installation waits until the app is in the tray. Unsaved connection settings or a temporary sharing session can defer a restart. In that case, finish setup or hide your activity first.

Only newer stable releases from this repository are eligible. The updater checks the publishing account, successful GitHub Actions build, SHA-256 digest, file size, product and version. These checks rely on GitHub and HTTPS. The executable has no independent publisher signature. GitHub receives ordinary web requests without the Discord ID, Codex data or login tokens.

Keep the executable in a writable folder on a local disk and run it without elevation. The app keeps the previous executable beside it with the suffix `.previous`. It restores the previous file if the new process fails its startup check. The update setting and last successful check are stored locally in `updates.txt` and `last-check.txt`. A failed check leaves the current app running. Automatic checks retry after 30 minutes. If build metadata is unavailable, you can still download a release manually.

## Privacy

If you run several Discord clients, the first available local connection is used. Check the active Discord account before sharing. After switching Codex accounts, wait for a fresh usage report.

- When previewing or sharing, the app checks `config.toml` and recent `rollout-*.jsonl` session logs in the Codex data folder. Logs may contain conversations. The app skips `auth.json`. Reads stop while Codex is closed or when the preview is hidden and sharing is off.
- With **Show current action** enabled, the app checks event types, tool names and parts of some commands locally to estimate the action. The tracker keeps only the category and timing. Your Discord audience can see the label, model and remaining allowance. Commands, output, messages, chat titles, project names, paths and Git branches stay off the card.
- A [local RPC connection](https://docs.discord.com/developers/topics/rpc) sends your application ID, the utility's process ID, protocol fields, the two activity lines, a start time and an icon URL or asset key. The preview uses embedded images. In animated mode Discord receives one of three fixed GitHub GIF links.
- Saved preferences, including the language, application ID, icon choice and permission to resume sharing, stay in the `CodexLocalPresence` folder in Windows Local AppData. To uninstall, disable startup, exit and delete the executable. You can also remove the saved preferences there.

## Troubleshooting

**No card?** Use the desktop Discord client. Check the Application ID, activity sharing, server visibility and Invisible status. The utility retries if Discord disconnects. The Store version of Codex can appear as `ChatGPT.exe`. The CLI alone won't trigger the card.

**Wrong model?** Send a message in the intended Codex chat and allow a few seconds. The app uses the last recorded main conversation or newer settings. It cannot detect a tab switch alone. `Ultra` describes reasoning effort, while `Standard` and `Fast` describe speed.

**Missing percentage?** `week` shows the percentage **remaining**. Missing or expired reports are omitted. After switching accounts, wait for a fresh usage report.

**Missing icon?** Turn off **Animated icon** for the static PNG. To use a [Discord-hosted asset](https://docs.discord.com/developers/discord-social-sdk/development-guides/setting-rich-presence#uploading-assets) instead, hide the card and choose **Where do I find my ID? → Missing the Discord icon? → Save PNG**. Upload it in the Developer Portal under **Rich Presence → Art Assets** with the key `codex_logo`. Save, wait for processing, check **Use codex_logo** and share again.

## Build and test

Run either command in PowerShell at the repository root.

```powershell
.\build.ps1          # Build CodexPresence.exe
.\build.ps1 -Tests   # Build and run the test suites
```

The script uses the x64 .NET Framework compiler and WPF libraries already on Windows. It downloads no packages. The [tests](tests/) cover session data, action detection, startup, the preview and a mock Discord connection. They do not publish to Discord.

The build embeds the supplied GIFs. To redraw them, run `python art/render.py` with Python 3, Pillow, NumPy and skia-python. This step is optional.

## License and credits

The project's [MIT License](LICENSE) covers the app, its original animations and their [rendering code](art/render.py). The [separate MIT notice](LICENSE-icon.txt) applies only to the [original static logo by Inerthel](https://github.com/inerthel-agi/codex-rpc/tree/3b6eb64ecfb4dea4efc30e79b52091aba272a234/assets).

Codex Discord Presence is an independent project with no affiliation to OpenAI or Discord. All trademarks belong to their respective owners.
