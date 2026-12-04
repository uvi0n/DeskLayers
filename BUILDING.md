# Сборка Slot

На Windows установите .NET Framework 4.8, Windows SDK и Rust MSVC. Запустите `./build.ps1`. Для сборки с уже подготовленным Rust-модулем задайте `SLOT_AUDIO_DLL`.

- Фоновые тесты: `Slot.exe --redesign-self-test "<абсолютный путь к отчёту>"`.
- Ручная проверка в отдельном профиле: `Slot.exe --redesign-preview`.

## Выпуск

Опубликуйте проверенный `Slot.exe` и соответствующий `update.json`. Создайте тег командой `./make-update-tag.ps1 -Tag v0.10.23`, подставив номер выпуска. Скрипт сохраняет совместимость автообновления со старыми версиями. Затем создайте GitHub Release для этого тега и прикрепите `Slot.exe`.

### Проверка доставки после публикации

- Проверяйте автообновление именно с предыдущей опубликованной сборки, в изолированной копии. Новая сборка должна реально заменить EXE, а не только показать номер в настройках.
- Дождитесь, пока `main/update.json` в публичных каналах `uvi0n/Slot` и `uvi0n/DeskLayers` отдаст новый номер. Если один из адресов ещё в кэше, повторите запрос.
- Сверьте SHA-256 и версию у трёх файлов: `Slot.exe` из GitHub Release, `Slot.exe` по сырому URL тега и `DeskLayers.exe` по сырому URL того же тега. Без одинаковых хэшей не объявляйте обновление готовым.
- Проверяйте отказ при неверном хэше и установку после обычного выхода без повторного запуска. Используйте отдельную копию программы, не личный профиль.


## Windows release checks on GitHub

Open **Actions → Slot Windows release checks → Run workflow** on main. Leave the candidate blank to verify main, or supply the full SHA of a candidate already available in this repository. The workflow infers the expected version from the source and verifies upgrades from the latest older release with a checked-in manifest and a matching binary checksum. Uploads are test artifacts only; this workflow does not publish releases.

Run local Windows tests before uploading a candidate. The historical QA branch is retained for its logs, but is no longer the release-check trigger. After a successful run, use the exact checked Slot.exe artifact when publishing.
