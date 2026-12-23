# Build · Сборка

[English](../README.md) · [Русский](ru.md) · [Releases](https://github.com/tsushima52/codex-presence/releases)

**Windows 10/11 x64 · .NET Framework 4.8 · PowerShell**

Run from the repository root. Both commands produce `bin\CodexPresence.exe` using the system compiler. The second also runs the offline tests.

Запусти из корня репозитория. Обе команды создают `bin\CodexPresence.exe` с помощью системного компилятора. Вторая также запускает автономные тесты.

```powershell
.\src\build.ps1
.\src\build.ps1 -Tests
```

### Discord Application ID

Without `DISCORD_APPLICATION_ID`, the build uses manual ID entry. For a shared icon in your own build, set this environment variable outside the repository to your application’s numeric ID from the [Discord Developer Portal](https://discord.com/developers/applications). Set **General Information → App Icon** for the voice channel icon. The `codex_logo` asset affects only the profile card.

Без `DISCORD_APPLICATION_ID` сборка работает с ручным вводом ID. Чтобы добавить общий значок в свою сборку, задай вне репозитория переменную окружения с числовым ID своего приложения из [Discord Developer Portal](https://discord.com/developers/applications). Значок для голосового канала задаётся в **General Information → App Icon**. Картинка `codex_logo` относится только к карточке профиля.

The official workflow supplies `DISCORD_APPLICATION_ID` through a GitHub Actions secret. The ID is visible in the compiled app. Never use a token or client secret here.

При официальной сборке GitHub Actions передаёт `DISCORD_APPLICATION_ID` через секрет репозитория. Сам ID доступен в готовом приложении. Не подставляй токен или Client Secret.

| Folder | Contents | Содержимое |
| --- | --- | --- |
| [src/app](../src/app/) | Window, tray and language | Окно, трей и язык |
| [src/presence](../src/presence/) | Local Codex events and Discord RPC | События Codex и связь с Discord |
| [src/updates](../src/updates/) | Release verification and rollback | Проверка релизов и откат |
| [src/usage](../src/usage/) | Public and legacy counters | Общий и закрытый счётчики |
| [src/assets](../src/assets/) | Icons and animation source | Значки и исходники анимаций |
| [tests](../tests/) | Test fixtures and a mock Discord client | Тестовые данные и имитация клиента Discord |

<details>
<summary>Preview images and animations · Скриншоты и анимации</summary>

After the tests, run `.\bin\PreviewTest.exe --docs` for screenshots with sample data. The guides use the Activity and Settings PNGs in [docs/images/v1.3.3](images/v1.3.3/). Each README uses its own interface GIF. The build embeds the existing mascot GIFs. To redraw them, run `python src/assets/art/render.py` with Pillow, NumPy and skia-python.

После тестов запусти `.\bin\PreviewTest.exe --docs` для скриншотов на демонстрационных данных. В справке используются PNG обеих вкладок из [docs/images/v1.3.3](images/v1.3.3/), в README — GIF интерфейса на соответствующем языке. В программу встраиваются готовые анимации персонажа. Для их перерисовки есть `python src/assets/art/render.py` с библиотеками Pillow, NumPy и skia-python.

</details>

<details>
<summary>Online counter · Счётчик онлайн</summary>

Run `node --test tests/online.test.mjs` with Node.js 22+ for offline service tests. The desktop tests use mock HTTP. Before distributing a fork, set your service address in [OnlinePanel.cs](../src/app/OnlinePanel.cs) and the edge cache key in [online.mjs](../src/usage/online.mjs).

Для автономной проверки сервиса запусти `node --test tests/online.test.mjs` на Node.js 22+. Тесты приложения имитируют HTTP. Перед публикацией форка укажи свой адрес сервиса в [OnlinePanel.cs](../src/app/OnlinePanel.cs) и ключ кеша в [online.mjs](../src/usage/online.mjs).

| Route | Behavior | Назначение |
| --- | --- | --- |
| `GET /v2/online` | Public total, no ID. Poll every 5 s while visible, including after opt-out. | Общая сумма без ID. Запрос раз в 5 с, пока окно открыто, даже при отключённом участии. |
| `POST /v2/live` | Temporary ID, 32 lowercase hex characters. Refresh about every 30 s while sharing. | Временный ID из 32 строчных шестнадцатеричных символов. Сигнал примерно раз в 30 с во время показа. |
| `POST /v2/live/leave` | Remove the same ID. Sessions expire after 90 s without a signal. | Завершение сеанса с тем же ID. Без сигнала сеанс истекает через 90 с. |

The [Cloudflare Worker](../src/usage/worker.mjs) uses four in-memory `PresenceBucket` shards per version via `PRESENCE`. Public reads use `READ_LIMIT` even on hits in the four-second edge cache. Writes use `LIMIT`. Cloudflare sees client IPs. The limiter uses a hash of the IP and current minute. The count is approximate and can reset on service restart.

У каждой версии четыре сегмента `PresenceBucket` в памяти, привязка `PRESENCE`. Для общего числа действует `READ_LIMIT`, в том числе при ответе из кеша Cloudflare со сроком 4 с. Для записи действует `LIMIT`. Cloudflare видит IP-адрес. Ограничитель использует хеш IP и текущей минуты. Итог приблизительный и может обнулиться при перезапуске сервиса.

**1.3.1 → 1.3.2.** Keep `/v1/` and its private total separate. Only `GET /v1/online` needs the bearer credential checked against `OWNER_SHA256`. Keep `usage-client.txt` for rollback. The public counter stores its own `on` or `off` choice in `usage-online.txt`.

Сеансы 1.3.1 остаются в закрытом счётчике `/v1/`. Только `GET /v1/online` требует ключ, который проверяется по `OWNER_SHA256`. Сохрани `usage-client.txt` для отката. Решение об участии в общем счётчике хранится отдельно в `usage-online.txt` как `on` или `off`.

</details>

<details>
<summary>Release checklist · Выпуск версии</summary>

Update [VERSION](../src/VERSION), the assembly version in [App.cs](../src/app/App.cs) and [release notes](RELEASE.md). The [workflow](../.github/workflows/release.yml) checks the build on version changes to main. It publishes only new tags. The Discord GIF links in [Activity.cs](../src/presence/Activity.cs) refer to the original artwork commit, where the path is still `art/`.

Обнови [VERSION](../src/VERSION), версию сборки в [App.cs](../src/app/App.cs) и [заметки о релизе](RELEASE.md). При изменении версии в main [GitHub Actions](../.github/workflows/release.yml) проверяет сборку и публикует только новые теги. Ссылки на GIF в [Activity.cs](../src/presence/Activity.cs) ведут к исходному коммиту с графикой, где папка ещё называется `art/`.

</details>

[MIT](../LICENSE) · [Static logo by Inerthel](https://github.com/inerthel-agi/codex-rpc/tree/3b6eb64ecfb4dea4efc30e79b52091aba272a234/assets) · [Logo license / Лицензия логотипа](../src/assets/LICENSE-icon.txt)
