# Fluent Clean & Uninstall (FCU)

**Fluent Clean & Uninstall** (сокращённо **FCU**) — двуязычная утилита (русский и английский) для удаления программ и очистки Windows с интерфейсом WinUI 3. Это порт рабочей логики [Bulk Crap Uninstaller](https://github.com/Klocman/Bulk-Crap-Uninstaller) и очистки по правилам FluentCleaner — без AI, без LLM-ключей и без генерации правил.

Репозиторий переименован в `smold22/Fluent-Clean-Uninstall` и полностью переведён на FCU: старые проекты FluentCleaner, Classic и Core удалены из исходников, история Git сохранена.

## Что умеет

- **Программы** — поиск, сортировка по столбцам, свойства с сертификатом, заметки, выбор нескольких программ и запуск только их собственных деинсталляторов. После удаления FCU ищет остатки папок, вложенных папок и отдельных файлов и предлагает удалить только отмеченное (с созданием ZIP-копии по желанию). Поиск работает и тогда, когда деинсталлятор вернул ошибку, но его ключ реестра уже удалён.
- **Мастер удаления** — пошаговый выбор программ, связанных записей и остатков, с подтверждением и окном хода удаления.
- **Очистка остатков** — поиск «хвостов» удалённых программ с архивацией найденного перед удалением.
- **Очистка** — полноценный движок правил Winapp2.ini: категории, поиск, анализ, исключения и часто используемые правила; отдельный режим «Очистка остатков» сохранён.
- **Автозагрузка** — включение и отключение записей реестра и папки автозагрузки с сортировкой по столбцам.
- **Куки и задачи после очистки** — менеджер cookie-файлов браузеров, команды после уборки, планировщик `FCU AutoClean` с фоновым запуском.
- **Настройки** — внешний вид (тема, фон, язык), сканирование, удаление, базы правил, история, резервная копия, экспорт и импорт настроек.
- **Обновление** — проверка последнего выпуска этого репозитория прямо в разделе «О программе».

Интерфейс доступен на русском и английском языках; по умолчанию используется русский. Язык выбирается в разделе «Настройки → Внешний вид» (значение «Системный» следует за языком Windows), после выбора требуется перезапуск. Блок «Внешний вид» перенесён из FluentCleaner; пункты Tweaks, Apps, терминал, «Объяснить через ИИ» и AI-зависимости не переносятся.

## Скриншоты

| | |
|---|---|
| ![Fluent Clean & Uninstall — скриншот 1](screenshots/01.png) | ![Fluent Clean & Uninstall — скриншот 2](screenshots/02.png) |
| ![Fluent Clean & Uninstall — скриншот 3](screenshots/03.png) | ![Fluent Clean & Uninstall — скриншот 4](screenshots/04.png) |
| ![Fluent Clean & Uninstall — скриншот 5](screenshots/05.png) | ![Fluent Clean & Uninstall — скриншот 6](screenshots/06.png) |

## Установка

Основной способ — установщик. Приложение также можно использовать портативно.

1. Скачайте `FCU-Setup-v1.4.0.exe` из [последнего релиза](https://github.com/smold22/Fluent-Clean-Uninstall/releases/latest) и запустите его. Установка выполняется в `%LOCALAPPDATA%\Programs\FCU`, ярлык называется `FCU`.
2. Портативный вариант: `FCU-v1.4.0-win-x64.zip` — распакуйте архив и запустите `FCU.exe`.

**Обновление:** в разделе «О программе» нажмите «Проверить обновления». Если доступна новая версия, появится кнопка «Скачать и установить» — FCU скачает exe-установщик, закроется и запустит установку автоматически.

**Требования:** Windows 10 версии 19041 или новее, x64. Если WinUI 3 не запускается, однократно установите [среду выполнения Windows App SDK 2.0.1](https://aka.ms/windowsappsdk/2.0/2.0.1/windowsappruntimeinstall-x64.exe).

Настройки, заметки, пользовательские правила и журналы хранятся в `%AppData%\FCU`.

## Сборка из исходников

Нужны .NET SDK 10.0 с Windows-нагрузкой (WinUI 3) и Inno Setup 6:

```powershell
dotnet restore FCU/FCU.csproj -p:Platform=x64
dotnet build FCU/FCU.csproj --configuration Release -p:Platform=x64
dotnet publish FCU/FCU.csproj --configuration Release -p:Platform=x64 -r win-x64 --self-contained false -o publish
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer\FCU.iss
```

Портативная сборка появится в `publish`, установщик — в `installer\output\FCU-Setup-v1.4.0.exe`.

## Лицензии и благодарности

- FCU основан на [Bulk Crap Uninstaller](https://github.com/Klocman/Bulk-Crap-Uninstaller) (Apache-2.0).
- Парсер и движок очистки Winapp2, база правил и отдельные элементы интерфейса портированы из [FluentCleaner](https://github.com/builtbybel/FluentCleaner), MIT, Copyright (c) 2026 A Belim app creation.
- `FCU/Resources/Winapp2.ini` — оригинальная работа проекта [Winapp2](https://github.com/MoscaDotTo/Winapp2), лицензия CC BY-SA 4.0, атрибуция сохранена в `FCU/Resources/Winapp2-LICENSE.txt`.
- Иконка приложения — от [naderi](https://github.com/naderi).

Полные тексты лицензий: [LICENSE](LICENSE) и [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
