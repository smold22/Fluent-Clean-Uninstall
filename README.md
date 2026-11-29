# Fluent Clean & Uninstall (FCU)

**Fluent Clean & Uninstall** (сокращённо **FCU**) — русскоязычная утилита для удаления программ и очистки Windows с интерфейсом WinUI 3. Это порт рабочей логики [Bulk Crap Uninstaller](https://github.com/Klocman/Bulk-Crap-Uninstaller) и очистки по правилам FluentCleaner — без AI, без LLM-ключей и без генерации правил.

С этого выпуска репозиторий `smold22/FluentCleaner` полностью переведён на FCU: старые проекты FluentCleaner, Classic и Core удалены из исходников, история Git сохранена.

## Что умеет

- **Программы** — поиск, сортировка по столбцам, свойства с сертификатом, заметки, выбор нескольких программ и запуск только их собственных деинсталляторов.
- **Мастер удаления** — пошаговый выбор программ, связанных записей и остатков, с подтверждением и окном хода удаления.
- **Очистка остатков** — поиск «хвостов» удалённых программ с архивацией найденного перед удалением.
- **Очистка** — полноценный движок правил Winapp2.ini: категории, поиск, анализ, исключения и часто используемые правила; отдельный режим «Очистка остатков» сохранён.
- **Автозагрузка** — включение и отключение записей реестра и папки автозагрузки с сортировкой по столбцам.
- **Куки и задачи после очистки** — менеджер cookie-файлов браузеров, команды после уборки, планировщик `FCU AutoClean` с фоновым запуском.
- **Настройки** — внешний вид (тема, фон, язык), сканирование, удаление, базы правил, история, резервная копия, экспорт и импорт настроек.
- **Обновление** — проверка последнего выпуска этого репозитория прямо в разделе «О программе».

Интерфейс полностью на русском языке. Блок «Внешний вид» перенесён из FluentCleaner; пункты Tweaks, Apps, терминал, «Объяснить через ИИ» и AI-зависимости не переносятся.

## Установка

Приложение портативное — установка не требуется.

1. Скачайте `FCU-v1.0.0-win-x64.zip` из [последнего релиза](https://github.com/smold22/FluentCleaner/releases/latest).
2. Распакуйте архив в любую папку.
3. Запустите `FCU.exe`. При желании создайте ярлык с именем `FCU`.

**Требования:** Windows 10 версии 19041 или новее, x64. Если WinUI 3 не запускается, однократно установите [среду выполнения Windows App SDK 2.0.1](https://aka.ms/windowsappsdk/2.0/2.0.1/windowsappruntimeinstall-x64.exe).

Настройки, заметки, пользовательские правила и журналы хранятся в `%AppData%\FCU`.

## Сборка из исходников

Нужен .NET SDK 10.0 с Windows-нагрузкой (WinUI 3):

```powershell
dotnet restore FCU/FCU.csproj -p:Platform=x64
dotnet build FCU/FCU.csproj --configuration Release -p:Platform=x64
dotnet publish FCU/FCU.csproj --configuration Release -p:Platform=x64 -r win-x64 --self-contained false -o publish
```

Готовое приложение появится в `publish`. Архив релиза содержит именно содержимое этой папки.

## Лицензии и благодарности

- FCU основан на [Bulk Crap Uninstaller](https://github.com/Klocman/Bulk-Crap-Uninstaller) (Apache-2.0).
- Парсер и движок очистки Winapp2, база правил и отдельные элементы интерфейса портированы из [FluentCleaner](https://github.com/builtbybel/FluentCleaner), MIT, Copyright (c) 2026 A Belim app creation.
- `FCU/Resources/Winapp2.ini` — оригинальная работа проекта [Winapp2](https://github.com/MoscaDotTo/Winapp2), лицензия CC BY-SA 4.0, атрибуция сохранена в `FCU/Resources/Winapp2-LICENSE.txt`.
- Иконка приложения — от [naderi](https://github.com/naderi).

Полные тексты лицензий: [LICENSE](LICENSE) и [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
