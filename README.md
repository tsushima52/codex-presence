<p align="center"><strong>English</strong>　·　<a href="docs/ru.md">Русский</a></p>

<h1 align="center">Codex Discord Presence</h1>

<p align="center">Discord Rich Presence for <strong>OpenAI Codex Desktop</strong> on Windows.<br>
Show your model, session timer and remaining weekly allowance. Keep prompts and project names private.</p>

<p align="center">
  <img src="docs/images/demo.gif" width="512" alt="Sample Discord card showing Codex thinking, writing code and finishing a task.">
</p>

<p align="center">
  <a href="https://github.com/tsushima52/codex-presence/releases/latest/download/CodexPresence.exe"><img src="docs/images/download-en.svg" width="234" alt="Download CodexPresence.exe for Windows"></a><br>
  <sub>Windows 10/11 x64　·　.NET Framework 4.8　·　No installer　·　<a href="https://github.com/tsushima52/codex-presence/releases/latest/download/SHA256SUMS.txt">SHA-256</a></sub>
</p>

### Get started

1. Open **Codex Desktop**, **Discord Desktop** and `CodexPresence.exe`.
2. In the [Discord Developer Portal](https://discord.com/developers/applications), create an application named **Codex**. Copy its **Application ID** from **General Information**.
3. Paste the ID on the **Activity** tab, enable **Share my activity** in Discord and click **Show in Discord**.

### Inside [1.3.2](https://github.com/tsushima52/codex-presence/releases/tag/v1.3.2)

The English and Russian interfaces now have smooth tab transitions and animated switches.

| Activity | Settings |
| :---: | :---: |
| A separate bar shows how much of your weekly allowance remains. Your Discord card stays the same. | Manage your **Application ID**, startup, updates and participation in the online count. |
| ![Activity with a Discord preview and weekly allowance bar](docs/images/activity-en.png) | ![Settings with the online count switch](docs/images/settings-en.png) |

The green dot marks the [public online count](docs/guide.md#online-count). Choose **Keep on** or **Turn off** in the first notice. **Participation turns on automatically** after 15 seconds with the notice visible and the window active. You can change this in **Settings**.

While the window is open, the app requests the total every five seconds even if you opt out. These checks send no session ID. Cloudflare sees your IP address.

<p align="center">Find it useful? Give the project a <strong>★ Star</strong> on GitHub.</p>
<p align="center"><sub>Share　·　<a href="https://t.me/share/url?url=https%3A%2F%2Fgithub.com%2Ftsushima52%2Fcodex-presence&amp;text=Discord%20Rich%20Presence%20for%20OpenAI%20Codex%20on%20Windows.%20Share%20your%20model%2C%20session%20timer%20and%20weekly%20allowance.%20Prompts%20and%20project%20names%20stay%20private.">Telegram</a>　·　<a href="https://x.com/intent/tweet?url=https%3A%2F%2Fgithub.com%2Ftsushima52%2Fcodex-presence&amp;text=Discord%20Rich%20Presence%20for%20OpenAI%20Codex%20on%20Windows.%20Share%20your%20model%2C%20session%20timer%20and%20weekly%20allowance.%20Prompts%20and%20project%20names%20stay%20private.">X</a>　·　<a href="docs/images/share-en.png">Social card</a></sub></p>

[User guide](docs/guide.md)　·　[Releases](https://github.com/tsushima52/codex-presence/releases)　·　[Build](docs/build.md)　·　[MIT](LICENSE)
