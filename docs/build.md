# Build · Сборка

[English](../README.md) · [Русский](ru.md) · [Releases](https://github.com/tsushima52/codex-presence/releases)

**Windows 10/11 x64 · .NET Framework 4.8 · PowerShell**

Run from the repository root. Both commands produce `bin\CodexPresence.exe` using the system compiler. The second also runs the offline tests.

Запусти из корня репозитория. Обе команды создают `bin\CodexPresence.exe` с помощью системного компилятора. Вторая также запускает автономные тесты.

```powershell
.\src\build.ps1
.\src\build.ps1 -Tests
```

| Folder | Contents | Содержимое |
| --- | --- | --- |
| [src/app](../src/app/) | Window, tray and language | Окно, трей и язык |
| [src/presence](../src/presence/) | Local Codex events and Discord RPC | События Codex и связь с Discord |
| [src/updates](../src/updates/) | Release verification and rollback | Проверка релизов и откат |
| [src/usage](../src/usage/) | Optional online counter | Добровольный счётчик онлайн |
| [src/assets](../src/assets/) | Icons and animation source | Значки и исходники анимаций |
| [tests](../tests/) | Test fixtures and a mock Discord client | Тестовые данные и имитация клиента Discord |

<details>
<summary>Preview images and animations · Скриншоты и анимации</summary>

After the tests, run `.\bin\PreviewTest.exe --docs` to refresh both setup screenshots with sample data. The build embeds the existing GIFs. To redraw them, run `python src/assets/art/render.py` with Pillow, NumPy and skia-python.

После тестов запусти `.\bin\PreviewTest.exe --docs`, чтобы обновить оба скриншота на демонстрационных данных. В программу встраиваются готовые GIF. Для их перерисовки есть `python src/assets/art/render.py` с библиотеками Pillow, NumPy и skia-python.

</details>

<details>
<summary>Online counter · Счётчик онлайн</summary>

Run `node --test tests/online.test.mjs` with Node.js 22+ for offline service tests. The desktop tests use a mock HTTP handler. No service is required to build or run the app.

The Cloudflare Worker uses `worker.mjs`, `online.mjs`, four in-memory shards of the `PresenceBucket` Durable Object class (binding `PRESENCE`), a `LIMIT` rate limiter and a secret `OWNER_SHA256` for aggregate reads. The secret is the lowercase SHA-256 digest of a random 64-character hexadecimal bearer key. The Windows owner stores that key protected by DPAPI for the current user, outside the repository. Forks should point [OnlinePanel.cs](../src/app/OnlinePanel.cs) at their own service before distribution. The total is an estimate. A service restart may temporarily clear it and the endpoint cannot independently confirm a Discord session.

Для автономной проверки сервиса запусти `node --test tests/online.test.mjs` на Node.js 22+. Тесты приложения используют имитацию HTTP. Сервис не нужен для сборки и запуска программы.

В Cloudflare Worker используется класс `PresenceBucket` с четырьмя сегментами в памяти. Секрет `OWNER_SHA256` проверяет доступ только к сумме. Ключ владельца хранится вне репозитория и защищён Windows DPAPI. При публикации форка укажи свой адрес в [OnlinePanel.cs](../src/app/OnlinePanel.cs). После перезапуска сервиса число может ненадолго обнулиться. Сервер не может самостоятельно подтвердить сеанс Discord.

</details>

<details>
<summary>Release checklist · Выпуск версии</summary>

Update [VERSION](../src/VERSION), the assembly version in [App.cs](../src/app/App.cs) and [release notes](RELEASE.md). The [workflow](../.github/workflows/release.yml) checks the build on version changes to main. It publishes only new tags. The Discord GIF links in [Activity.cs](../src/presence/Activity.cs) refer to the original artwork commit, where the path is still `art/`.

Обнови [VERSION](../src/VERSION), версию сборки в [App.cs](../src/app/App.cs) и [заметки о релизе](RELEASE.md). При изменении версии в main [GitHub Actions](../.github/workflows/release.yml) проверяет сборку и публикует только новые теги. Ссылки на GIF в [Activity.cs](../src/presence/Activity.cs) ведут к исходному коммиту с графикой, где папка ещё называется `art/`.

</details>

[MIT](../LICENSE) · [Static logo by Inerthel](https://github.com/inerthel-agi/codex-rpc/tree/3b6eb64ecfb4dea4efc30e79b52091aba272a234/assets) · [Logo license / Лицензия логотипа](../src/assets/LICENSE-icon.txt)
