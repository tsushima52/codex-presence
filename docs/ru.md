<p align="center"><a href="../README.md">English</a>　·　<strong>Русский</strong></p>

<h1 align="center">Codex Discord Presence</h1>

<p align="center">Discord Rich Presence для <strong>OpenAI Codex Desktop</strong> на Windows.<br>
В профиле видны модель, таймер и остаток недельного лимита. Сообщения и названия проектов скрыты.</p>

<p align="center">
  <img src="images/demo.gif" width="512" alt="Пример карточки с таймером. Codex думает, пишет код и завершает задачу.">
</p>

<p align="center">
  <a href="https://github.com/tsushima52/codex-presence/releases/latest/download/CodexPresence.exe"><img src="images/download-ru.svg" width="234" alt="Скачать CodexPresence.exe для Windows"></a><br>
  <sub>Windows 10/11 x64　·　.NET Framework 4.8　·　Без установки　·　<a href="https://github.com/tsushima52/codex-presence/releases/latest/download/SHA256SUMS.txt">SHA-256</a></sub>
</p>

### Как подключить

1. Открой на компьютере **Codex**, **Discord** и `CodexPresence.exe`.
2. В [Discord Developer Portal](https://discord.com/developers/applications) создай приложение **Codex**. Скопируй **Application ID** из раздела **General Information**.
3. Вставь ID на вкладке **«Активность»**, включи в Discord **«Поделиться моей активностью»** и нажми **«Показывать в Discord»**.

### Интерфейс [1.3.2](https://github.com/tsushima52/codex-presence/releases/tag/v1.3.2)

В русской и английской версиях вкладки и переключатели теперь меняются плавно.

| Активность | Настройки |
| :---: | :---: |
| Отдельная полоска показывает остаток недельного лимита. Карточка в Discord осталась прежней. | Здесь можно изменить **Application ID**, настроить автозапуск, обновления и участие в счётчике онлайн. |
| ![Предпросмотр карточки Discord и полоска недельного лимита](images/activity-ru.png) | ![Настройки с переключателем участия в счётчике онлайн](images/settings-ru.png) |

Рядом с зелёной точкой виден [общий счётчик онлайн](guide.ru.md#счётчик-онлайн). В первом уведомлении выбери **«Оставить включённым»** или **«Отключить»**. Если оставить уведомление в активном окне на 15 секунд, **участие включится автоматически**. Выбор можно изменить в «Настройках».

Пока окно открыто, утилита запрашивает итог раз в пять секунд даже после отказа от участия. Запрос не содержит ID сеанса. Cloudflare видит IP-адрес.

<p align="center">Утилита пригодилась? Поддержи проект кнопкой <strong>★ Star</strong> на GitHub.</p>
<p align="center"><sub>Поделиться　·　<a href="https://t.me/share/url?url=https%3A%2F%2Fgithub.com%2Ftsushima52%2Fcodex-presence%2Fblob%2Fmain%2Fdocs%2Fru.md&amp;text=Codex%20%D0%B2%20Discord%20%D0%B4%D0%BB%D1%8F%20Windows.%20%D0%9F%D0%BE%D0%BA%D0%B0%D0%B7%D1%8B%D0%B2%D0%B0%D0%B5%D1%82%20%D0%BC%D0%BE%D0%B4%D0%B5%D0%BB%D1%8C%2C%20%D1%82%D0%B0%D0%B9%D0%BC%D0%B5%D1%80%20%D0%B8%20%D0%BE%D1%81%D1%82%D0%B0%D1%82%D0%BE%D0%BA%20%D0%BD%D0%B5%D0%B4%D0%B5%D0%BB%D1%8C%D0%BD%D0%BE%D0%B3%D0%BE%20%D0%BB%D0%B8%D0%BC%D0%B8%D1%82%D0%B0.%20%D0%9D%D0%B0%D0%B7%D0%B2%D0%B0%D0%BD%D0%B8%D1%8F%20%D0%BF%D1%80%D0%BE%D0%B5%D0%BA%D1%82%D0%BE%D0%B2%20%D0%B8%20%D1%81%D0%BE%D0%BE%D0%B1%D1%89%D0%B5%D0%BD%D0%B8%D1%8F%20%D1%81%D0%BA%D1%80%D1%8B%D1%82%D1%8B.">Telegram</a>　·　<a href="https://x.com/intent/tweet?url=https%3A%2F%2Fgithub.com%2Ftsushima52%2Fcodex-presence%2Fblob%2Fmain%2Fdocs%2Fru.md&amp;text=Codex%20%D0%B2%20Discord%20%D0%B4%D0%BB%D1%8F%20Windows.%20%D0%9F%D0%BE%D0%BA%D0%B0%D0%B7%D1%8B%D0%B2%D0%B0%D0%B5%D1%82%20%D0%BC%D0%BE%D0%B4%D0%B5%D0%BB%D1%8C%2C%20%D1%82%D0%B0%D0%B9%D0%BC%D0%B5%D1%80%20%D0%B8%20%D0%BE%D1%81%D1%82%D0%B0%D1%82%D0%BE%D0%BA%20%D0%BD%D0%B5%D0%B4%D0%B5%D0%BB%D1%8C%D0%BD%D0%BE%D0%B3%D0%BE%20%D0%BB%D0%B8%D0%BC%D0%B8%D1%82%D0%B0.%20%D0%9D%D0%B0%D0%B7%D0%B2%D0%B0%D0%BD%D0%B8%D1%8F%20%D0%BF%D1%80%D0%BE%D0%B5%D0%BA%D1%82%D0%BE%D0%B2%20%D0%B8%20%D1%81%D0%BE%D0%BE%D0%B1%D1%89%D0%B5%D0%BD%D0%B8%D1%8F%20%D1%81%D0%BA%D1%80%D1%8B%D1%82%D1%8B.">X</a>　·　<a href="images/share-ru.png">Обложка для поста</a></sub></p>

[Справка](guide.ru.md)　·　[Релизы](https://github.com/tsushima52/codex-presence/releases)　·　[Сборка](build.md)　·　[Лицензия MIT](../LICENSE)
