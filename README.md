# Dual Roster — Esports Manager 2026

[Русский](#русский) · [English](#english) · [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3819071177)

## Русский

Dual Roster позволяет заявить основу и академию вашего клуба на один турнир, если оба состава проходят по его условиям. Кнопки находятся в штатном обзоре турнира и в письме-приглашении. В письме можно отказаться от обоих приглашений, сохранив уже поданные заявки. Перелёт, отель и призы учитываются по составам. В «Финансы → Цифр. товары» есть переключатель составов для выплат за наклейки и автографов игроков.

### Реальные данные

Для новой карьеры подпишитесь на [World Updated](https://steamcommunity.com/sharedfiles/filedetails/?id=3789978860) и [World Updated images](https://steamcommunity.com/sharedfiles/filedetails/?id=3789995397) через список зависимостей Dual Roster. Если игра предлагает выбрать базу, откройте её меню Workshop, выберите World Updated и нажмите «Использовать» перед созданием карьеры. Форма [Fnatic 2026](https://steamcommunity.com/sharedfiles/filedetails/?id=3823368312) доступна на вкладке Workshop в штатном редакторе формы.

Проверенные псевдонимы применяются также в существующих карьерах. Они используются в профилях, рейтинге, письмах, турнирной сетке и деталях матча. Стартовые пятёрки проверенных академий подставляются при импорте совместимой версии базы. В уже созданной карьере остаются составы из сохранения. [Источники и охват](src/Identity/IDENTITY-SOURCES.md)

### Турниры и рейтинг

Штатный календарь использует подтверждённые названия и даты финалов для 22 турниров 2026 года и 20 анонсированных турниров 2027 года. Игра рассчитывает старт, квалификацию и сетку. Это дополнение к её собственным турнирам. Календарь применяется при создании сезона, уже запланированные турниры сохраняются из карьеры. [Каталог и источники](src/RealTournamentCalendar/RealTournamentCatalog.cs)

На главной рейтинг можно посмотреть по Европе, Америке и Азии. Регион определяется по гражданству игроков стартовой пятёрки. Приглашения и замены на мажоре идут по порядку внутри региона, по результатам симуляции игры. [Регламент мажоров Valve](https://github.com/ValveSoftware/counter-strike_rules_and_regs/blob/main/major-supplemental-rulebook.md)

### Установка

Подпишитесь на Dual Roster и дождитесь загрузки. При первой установке закройте игру и запустите `Install.cmd` из `steamapps/workshop/content/2749950/3819071177`. Скопируйте строку из `DualRoster/Steam-LaunchOptions.txt` в параметры запуска игры в Steam. Дальнейшие совместимые обновления загрузчик подхватывает по подписке при следующем запуске. Сборка рассчитана на Windows x64 и Steam build `26012398`.

Сохраняйте всю папку `Save`, включая `DualRoster`, при переносе карьеры. Если запустить карьеру с совместными заявками без мода, штатная игра может снять одну из заявок. Загрузчик просит подтвердить такой вход и предварительно создаёт копию карьеры.

## English

Dual Roster lets you enter your club's main roster and academy in the same event when both meet its requirements. The controls are in the game's event overview and invitation emails. You can decline both invitations while keeping entries already made. Flights, hotels and prize money are tracked by roster. In **Finance → Digital Goods**, switch between squads to see their sticker income and player autographs.

### Real-world data

For a fresh career, subscribe to [World Updated](https://steamcommunity.com/sharedfiles/filedetails/?id=3789978860) and [World Updated images](https://steamcommunity.com/sharedfiles/filedetails/?id=3789995397) through the Dual Roster dependencies list. If the game asks you to pick a database, choose World Updated in its Workshop menu and apply it before starting the career. The [Fnatic 2026 kit](https://steamcommunity.com/sharedfiles/filedetails/?id=3823368312) is available in the game's kit editor under Workshop.

Verified aliases also apply to existing careers. They appear in profiles, standings, emails, tournament brackets and match details. Verified academy starting fives are applied when a compatible database is imported. Existing careers use their saved rosters. [Sources and coverage](src/Identity/IDENTITY-SOURCES.md)

### Tournaments and standings

The built-in calendar uses confirmed names and final dates for 22 events in 2026 and 20 announced events in 2027, alongside the game's own tournaments. The game generates start dates, qualifying rounds and brackets. The catalog applies when a season is generated. A loaded career keeps events already on its calendar. [Event catalog and sources](src/RealTournamentCalendar/RealTournamentCatalog.cs)

Switch the Home standings between Europe, the Americas and Asia. The starting five's citizenship determines a roster's region. Major invitations and replacements follow the simulated standings within that region. [Valve Major rules](https://github.com/ValveSoftware/counter-strike_rules_and_regs/blob/main/major-supplemental-rulebook.md)

### Setup

Subscribe to Dual Roster and wait for Steam to finish downloading. For first-time setup, close the game and run `Install.cmd` from `steamapps/workshop/content/2749950/3819071177`. Copy the line from `DualRoster/Steam-LaunchOptions.txt` into the game's Steam launch options. The loader picks up subsequent compatible Workshop updates on restart. This build supports Windows x64 and Steam build `26012398`.

Keep the full `Save` folder, including `DualRoster`, if you move a career. The stock game can remove one of the same-club entries if you open its save without the mod. The loader asks before opening a career without the mod and backs it up first.

## Build and license

Use .NET SDK 10 and `./Build.ps1 -GamePath '<game folder>'`. Test builds use `-p:TestBuild=true` and a separate game copy with a marked test save. See [build instructions](BUILD.txt) and [validation results](VALIDATION.txt).

Dual Roster source code is distributed under the [MIT License](LICENSE).
