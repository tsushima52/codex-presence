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
| [src/assets](../src/assets/) | Icons and animation source | Значки и исходники анимаций |
| [tests](../tests/) | Test fixtures and a mock Discord client | Тестовые данные и имитация клиента Discord |

<details>
<summary>Preview images and animations · Скриншоты и анимации</summary>

After the tests, run `.\bin\PreviewTest.exe --docs` to refresh both setup screenshots with sample data. The build embeds the existing GIFs. To redraw them, run `python src/assets/art/render.py` with Pillow, NumPy and skia-python.

После тестов запусти `.\bin\PreviewTest.exe --docs`, чтобы обновить оба скриншота на демонстрационных данных. В программу встраиваются готовые GIF. Для их перерисовки есть `python src/assets/art/render.py` с библиотеками Pillow, NumPy и skia-python.

</details>

<details>
<summary>Release checklist · Выпуск версии</summary>

Update [VERSION](../src/VERSION), the assembly version in [App.cs](../src/app/App.cs), the XAML version labels and [release notes](RELEASE.md). The [workflow](../.github/workflows/release.yml) checks the build on version changes to main. It publishes only new tags. The Discord GIF links in [Activity.cs](../src/presence/Activity.cs) refer to the original artwork commit, where the path is still `art/`.

Обнови [VERSION](../src/VERSION), версию сборки в [App.cs](../src/app/App.cs), подписи версии в XAML и [заметки о релизе](RELEASE.md). При изменении версии в main [GitHub Actions](../.github/workflows/release.yml) проверяет сборку и публикует только новые теги. Ссылки на GIF в [Activity.cs](../src/presence/Activity.cs) ведут к исходному коммиту с графикой, где папка ещё называется `art/`.

</details>

[MIT](../LICENSE) · [Static logo by Inerthel](https://github.com/inerthel-agi/codex-rpc/tree/3b6eb64ecfb4dea4efc30e79b52091aba272a234/assets) · [Logo license / Лицензия логотипа](../src/assets/LICENSE-icon.txt)
