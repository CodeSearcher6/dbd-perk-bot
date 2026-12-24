# Автотести

Перевіряють логіку бота без Discord і без токена. Кожен тест, якому потрібна база, створює власну тимчасову, тож твоя `data/bot.db` не змінюється.

## Як запустити

У PowerShell з кореня репозиторію. Спершу зупини бота, бо запущений бот блокує свої файли й збірка може впасти:

```powershell
.\stop-bot.bat
dotnet test tests\DBDPerkBot.Tests
```

Лише одна група або список усіх тестів:

```powershell
dotnet test tests\DBDPerkBot.Tests --filter SavedBuildsTests
dotnet test tests\DBDPerkBot.Tests --list-tests
```

## Що покрито

Тести лежать у папках за темами, назва файлу збігається з назвою класу.

| Папка | Файл | Що перевіряємо |
|:--|:--|:--|
| **Builds** | `BestBuildTests` | `/best` не бере два перки на виснаження, закриває різні ролі |
| | `BuildButtonsTests` | кнопки під білдом: ліміти Discord, реєстрація обробників |
| | `SavedBuildsTests` | `/mybuilds`: збереження, видалення, ліміт, без дублікатів |
| | `ChallengeTests` | `/challenge`: білд однаковий увесь тиждень, виконання зараховується раз, лідери |
| **Collection** | `CollectionTests` | `/collection`: галочки «є» / «немає», ліміти меню |
| | `BasePerkTests` | базові й загальні перки не можна позначити відсутніми, старі хибні позначки прибираються |
| | `KillerOwnershipTests` | `/ihave` і `/donthave-*` для вбивць, білд вбивці враховує твої перки |
| | `KillerCommandTests` | `/build` і `/best` для вбивці, запасний варіант, коли своїх перків мало |
| **Commands** | `CommandParserTests` | розбір `!` команд: регістр, пробіли |
| | `CooldownTests` | блокує повторні натискання, 0 вимикає, стоїть на важких командах |
| | `PrivateRepliesTests` | особисті команди приватні, білди публічні |
| **Perks** | `PerkInfoTests` | `/perk`: числа й ключові слова в описі, власник, невідомий перк |
| | `PerkTaggerTests` | ролі перків за описом: виснаження, погоня, інфо, сповільнення, hex |
| | `TrickyUserAgentTests` | запит до dbd.tricky.lol має `User-Agent` |
| **News** | `NewsServiceTests` | `/news`: порядок, кеш, автопост без повторів, відповідь, коли Steam недоступний |
| | `NewsTextTests` | очищення тексту новин, визначення патчів |
| **Settings** | `AutoLanguageTests` | мова з Discord для нового гравця, власний вибір не змінюється |
| | `ProSwitchTests` | функції Pro вимкнено за замовчуванням |
| | `DefaultSettingsTests` | у `appsettings.json` `/news` безкоштовна, `/guide` за Pro |
| **Storage** | `DatabaseTests` | міграції, збереження налаштувань, початковий каталог перків |
| | `MetricsTests` | підрахунок команд, вимкнення метрик |
| **Assets** | `IconPackTests` | імпорт zip не пише файли за межі своєї папки |
| | `NormalizeTests` | назви іконок і персонажів |
| | `FontLockTests` | запущений бот не блокує шрифти |
| | `UkrainianTextTests` | відомі помилки в `ua.json` не повертаються |

У папці **Support** тестів немає, там спільні помічники: `TestEnv` (тимчасова база), `FakeCtx` (відповіді бота замість Discord), `FakeSteam` (підставний Steam).

## Що не покрито

Це варто перевіряти вручну:

- `/build` для вцілілого та його режими (`meta`, `troll`, `streamer` тощо)
- `/meta`, `/guide`, `/missing`, `/profile`, `/newbie`, `/resetperks`
- `/admin`, зокрема синхронізація каталогу
- справжні відповіді Discord, Steam і dbd.tricky.lol (у тестах їх замінюють підставні)
- вигляд картинок: тести бачать лише те, що файл створено

## Як додати тест

Встав метод у клас відповідної теми або створи новий файл у її папці. `TestEnv` дає тимчасову базу, `FakeCtx` записує відповіді бота замість Discord:

```csharp
[Fact]
public void StateIsSaved()
{
    using var env = new TestEnv();
    env.Db.SetState("x", "1");
    Assert.Equal("1", env.Db.GetState("x"));
}
```

Для нового файлу додай рядок у таблицю вище.
