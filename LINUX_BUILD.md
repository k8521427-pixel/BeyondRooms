# Сборка BeyondRooms под Linux (GitHub Actions + GameCI)

Workflow: `.github/workflows/build-linux.yml`. Собирает StandaloneLinux64
на ubuntu-раннере через GameCI unity-builder, готовый билд кладёт
артефактом **BeyondRooms-Linux** (скачивается со страницы запуска в Actions).
Запуск: вручную (Actions → Build Linux → Run workflow) или автоматически
при пуше в `main`, если менялись Assets/Packages/ProjectSettings.

## Что нужно один раз: секреты лицензии Unity

Unity не собирает проект без активированной лицензии, даже в CI.
В репозитории: **Settings → Secrets and variables → Actions → New repository secret**.
Добавь три секрета:

| Секрет | Что внутри |
|---|---|
| `UNITY_EMAIL` | Email Unity-аккаунта |
| `UNITY_PASSWORD` | Пароль Unity-аккаунта |
| `UNITY_LICENSE` | Содержимое файла лицензии `.ulf` (Personal) целиком |

### Как получить `.ulf` для Personal-лицензии

1. На своём ПК с установленным Unity Hub активируй Personal-лицензию
   (Hub → Licenses → Add → Get a free personal license), если ещё не активирована.
2. Файл лицензии лежит локально:
   - Windows: `C:\ProgramData\Unity\Unity_lic.ulf`
   - macOS: `/Library/Application Support/Unity/Unity_lic.ulf`
   - Linux: `~/.local/share/unity3d/Unity/Unity_lic.ulf`
3. Открой файл как текст и скопируй всё содержимое в секрет `UNITY_LICENSE`.

Альтернатива без локального файла: GameCI action `game-ci/unity-activate`
генерирует `.alf`, который обменивается на `.ulf` на license.unity3d.com.
Подробно: https://game.ci/docs/github/activation

Если лицензия Pro/Plus с серийным номером — вместо `UNITY_LICENSE`
добавь секрет `UNITY_SERIAL` и пропиши его в `env:` шага сборки.

## Важные оговорки

- Версия Unity в проекте — **6000.6.0f1** (ProjectSettings/ProjectVersion.txt).
  GameCI подберёт образ редактора по этой версии; если образа именно под
  6000.6.0f1 у GameCI ещё нет, сборка упадёт на старте — тогда либо ждать
  образ, либо собирать локально в редакторе той же версии.
- Сцены должны быть в Build Settings (меню «Beyond Rooms/Создать сцены»),
  иначе сборка будет пустой/упадёт.
- Секреты никогда не коммитить в репозиторий — только через Secrets.
- Артефакт хранится ограниченное время (по умолчанию 90 дней) — это
  тестовая сборка, не релиз.
