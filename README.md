# Dual Roster — Esports Manager 2026

[Русский](#русский) · [English](#english) · [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3819071177)

## Русский

Dual Roster позволяет заявить основу и академию вашего клуба на один турнир, если оба состава проходят по его условиям. Кнопки находятся в штатном обзоре турнира и в письме-приглашении. В письме можно отказаться от обоих приглашений, сохранив уже поданные заявки. Перелёт, отель и призы учитываются по составам. В «Финансы → Цифр. товары» есть переключатель составов для выплат за наклейки и автографов игроков.

### Реальные данные

Для новой карьеры подпишитесь на [World Updated](https://steamcommunity.com/sharedfiles/filedetails/?id=3789978860) и [World Updated images](https://steamcommunity.com/sharedfiles/filedetails/?id=3789995397) через список зависимостей Dual Roster. Если игра предлагает выбрать базу, откройте её меню Workshop, выберите World Updated и нажмите «Использовать» перед созданием карьеры. Форма [Fnatic 2026](https://steamcommunity.com/sharedfiles/filedetails/?id=3823368312) доступна на вкладке Workshop в штатном редакторе формы.

Проверенные псевдонимы применяются также в существующих карьерах. Они используются в профилях, рейтинге, письмах, турнирной сетке и деталях матча. Стартовые пятёрки проверенных академий подставляются при импорте совместимой версии базы. В уже созданной карьере остаются составы из сохранения. [Источники и охват](src/Identity/IDENTITY-SOURCES.md)

### Турниры и рейтинг

В поддерживаемых сетках за одну игровую дату может пройти несколько серий. После «Рискнуть и быстрый матч» следующая серия появляется, когда известны оба соперника. «Главная» и «Обзор» показывают подтверждённые матчи и возможные часы следующих раундов для основы и академии.

IEM Kraków 2026 использует плей-ин, две группы с верхней и нижней сеткой и плей-офф на шесть команд. EPL Season 23 включает два этапа Swiss до плей-офф на восемь команд. Глобальная квалификация IEM Atlanta 2026 передаёт четыре места из открытой сетки в закрытую и два места из закрытой в основной турнир. European Open League использует круговую систему на восемь команд.

В EPL Season 23 перелёт и отель бронируются при выходе в LAN-плей-офф. Расходы записываются на состав, который прошёл Swiss.

Штатный календарь использует подтверждённые названия и даты финалов для 22 турниров 2026 года и 20 анонсированных турниров 2027 года. Игра рассчитывает старт, квалификацию и сетку. Это дополнение к её собственным турнирам. Календарь применяется при создании сезона, уже запланированные турниры сохраняются из карьеры. [Каталог и источники](src/RealTournamentCalendar/RealTournamentCatalog.cs)

На главной рейтинг можно посмотреть по Европе, Америке и Азии. Регион определяется по гражданству игроков стартовой пятёрки. Приглашения и замены на мажоре идут по порядку внутри региона, по результатам симуляции игры. [Регламент мажоров Valve](https://github.com/ValveSoftware/counter-strike_rules_and_regs/blob/main/major-supplemental-rulebook.md)

### Сезон 0.9.0

- Ранние приглашения на поддерживаемые Major и LAN приходят в обычную почту по срезу рейтинга. Ответ резервирует место до штатной даты регистрации. Команды ИИ учитывают календарь и нагрузку, а освободившиеся места передаются дальше по списку приглашений.
- В письме о продаже игрока виден турнир, на который повлияет сделка. Заявленный запасной отмечается в штатном «Составе». Допуск зависит от формата события и состава на дату приглашения. [Правила прямых приглашений Valve](https://github.com/ValveSoftware/counter-strike_rules_and_regs/blob/main/tournament-operation-requirements.md)
- Игрок может сам попросить отдых в почте. Согласованные три дня подбираются с учётом известных матчей и поездок. Молодые игроки получают небольшой прирост навыка и репутации за результаты в официальных сериях. Генерация продолжает использовать штатную замену завершивших карьеру игроков.
- Европейские кубки ESL Challenger League Season 52 связаны со штатным региональным финалом и ESL Pro League 25. Отбор и приглашения идут через обычные турниры и почту. В карьере используется сетка игры. [Формат сезона ESL](https://pro.eslgaming.com/tour/2026/05/esl-challenger-league-season-52-additional-information/)

В 0.9.1 исправлена шкала развития. Заработанная прибавка применяется к игровому навыку и ограничивается индивидуальным потолком роста.

### Ранние звёзды в 0.9.2

Среди новых свободных агентов 15–17 лет с высоким потенциалом иногда появляется игрок с сильным стартовым профилем для своей роли. Между такими появлениями проходит минимум 330 игровых дней. Подписание, состав и участие в турнирах определяет штатная логика клубов.

Игроки 16–19 лет с высоким потенциалом могут ускорить развитие за сильные официальные выступления в последние 90 дней. Учитываются карты, результативность, уровень турниров и число разных соперников. Претендовать на ускорение могут и лидеры академий. Ежемесячно его получают до двух игроков в мире, прибавка ограничена индивидуальным потолком.

### Карьера в 0.9.4

- Стандартные перелёт и гостиница учитывают расстояние, ночи и размер делегации.
- В режиме «Рискнуть и быстрый матч» при 3:3 в овертайме начинается следующая серия MR3. Статистика и экономика учитывают все сыгранные раунды.
- В «Турнирах» и «Обзоре» видны регион, способ отбора, статус заявки и дата среза VRS. На «Главной» приоритет получают турниры, в которых сейчас играет клуб.
- В «Спонсоры → Фильтры» можно выбрать страну бренда. Исправлено имя GG.BET. В «Скаутинг → Игроки» кнопка «Цель из фильтров» сохраняет страну и возраст для рекомендаций скаута.
- При покупке сотрудника штатное окно показывает выкуп клуба. После найма свободного агента продажа открывается через 90 игровых дней.
- Правила новых переходов настраиваются в конфигурации мода. По умолчанию действуют прямые отказы Украина → Россия и Кипр → Турция. В переговорах Беларусь → Литва и Россия → Польша зарплатный ориентир выше на 10% и 25% соответственно.
- После отпуска игрок автоматически занимает прежнее место в пятёрке, если оно свободно или занято назначенным на время резервистом.

### Карьера в 0.9.5

- Навыки сотрудников растут за отработанные месяцы до индивидуального потолка. Это касается и созданного тобой менеджера. В штатной подсказке навыка видны потолок и прибавка за последний месяц.
- Если игрок травмирован, в обзоре турнира можно назначить штатного тренера запасным и выпустить его в быстром матче. На мейджоре тренера нужно заранее заявить в единственный резервный слот. После возвращения исходной пятёрки повторной замены тренером на этом мейджоре нет.
- Подтверждённые матчи и турниры имеют приоритет перед мероприятиями PR. Если даты пересекаются, мероприятие переносится на первый свободный период, а новая дата приходит в почту.

### Название и логотип клуба в 0.9.6

Открой профиль своего клуба через «Состав» и выбери «Название и логотип». Можно изменить полное название, сокращение и загрузить PNG с прозрачностью размером до 2048 × 2048. После сохранения игра подставляет новое оформление в этой карьере. Идентификатор клуба и результаты матчей сохраняются.

### Турниры, VRS и переходы

- В «Турнирах» фильтр «Допуск» показывает события, доступные основе, академии или любому из составов. Отдельно можно посмотреть свои заявки и участие.
- Мировая и региональная позиции VRS видны в блоке «Инфо о команде» в «Составе» и в профиле организации. Текущий регион определяется гражданством активной пятёрки. Три монгольских игрока, казахстанец и австралиец образуют состав региона Азия. Уже выданное приглашение опирается на записанный на дату среза состав.
- На мейджор можно заявиться, пока идёт другой турнир, если он заканчивается до приезда к своему этапу. Обзор мейджора показывает этап, первый матч и дату приезда по зафиксированному приглашению.
- Esports World Cup использует клубные заявки. Для сборных в карьере есть отдельный Esports Nations Cup.
- В календарь добавлены 26 событий с опубликованными датами на 2028 год, включая оба окна мейджоров, и семь турниров ESL на 2029 год. Для загруженной карьеры обновляются будущие турниры до регистрации и приглашений. Даты финалов берутся из анонсов. Старт, отбор и сетку рассчитывает игра.
- Десять направлений найма игроков и штаба можно настроить в разделе `Recruitment` конфигурации мода. Два направления дают отказ, остальные повышают зарплатный ориентир на 10%, 25% или 40%. Старые значения по умолчанию обновляются автоматически, пользовательские строки сохраняются.

### Карьера в 0.9.9

- У отданного в аренду игрока в контекстном меню есть отзыв с указанной компенсацией. После подтверждения игрок возвращается по штатному механизму аренды, а компенсация списывается из трансферного бюджета и поступает клубу, у которого он играл.
- В первый доступный квартал карьеры и далее в начале каждого квартала рынок пополняет позиции с дефицитом свободных специалистов. Приоритет получают нужные роли в стране клуба, включая психологов.
- Победы однородных национальных составов на мейджорах и турнирах T1–T2 постепенно повышают долю молодых игроков из этой страны в штатной генерации. Эффект начинается через несколько месяцев, со временем спадает и может дать местного новичка с высоким потенциалом.

### Карьера в 0.10.0

- В Esports Nations Cup участвуют 24 временные сборные из игроков разных клубов и свободных агентов. Восемь стран попадают в основной этап напрямую, ещё 16 разыгрывают восемь мест. Клуб отвечает на вызов игроков в почте. Если сборная входит в топ-16, пользовательская основа или академия получает компенсацию за игроков, которых она отпустила.
- По международным LAN с риском для заявленной пятёрки приходит письмо. В обзоре турнира можно подтвердить допущенного запасного. До жеребьёвки Мажора при снятии команды ИИ место может перейти следующей подходящей команде.
- В переговорах по аренде можно выбрать турнир. Игрок возвращается через штатный механизм после окончания выбранного события. Цена остаётся предметом переговоров.
- В профиле клуба «Пакетный выкуп» открывает штатную сделку. Если доступны трое игроков одной рейтинговой пятёрки, они предлагаются вместе. В окне видно, сколько игроков из одного ядра входит в пакет.
- Подсказка к изменению VRS объясняет вес серии и даёт пример апсета. Прогноз и пересчёт очных результатов используют одну формулу.

### Установка

Используйте пакет Dual Roster, выпущенный для вашей сборки игры. При первой установке закройте игру и запустите `Install.cmd` из пакета. Скопируйте строку из `DualRoster/Steam-LaunchOptions.txt` в параметры запуска игры в Steam. Версия 0.10.4 рассчитана на Windows x64 и Steam build `27286806`.

После обновления Steam лаунчер проверяет отпечатки GameAssembly и IL2CPP metadata и подхватывает совместимый пакет по подписке. Если пакет ещё недоступен, можно закрыть окно или подтвердить запуск обычной игры. Перед запуском без мода лаунчер сохраняет копию действующих сохранений в `DualRosterBackups`.

Сохраняйте всю папку `Save`, включая `DualRoster`, при переносе карьеры. Если запустить карьеру с совместными заявками без мода, штатная игра может снять одну из заявок. Загрузчик просит подтвердить такой вход и предварительно создаёт копию карьеры.

## English

Dual Roster lets you enter your club's main roster and academy in the same event when both meet its requirements. The controls are in the game's event overview and invitation emails. You can decline both invitations while keeping entries already made. Flights, hotels and prize money are tracked by roster. In **Finance → Digital Goods**, switch between squads to see their sticker income and player autographs.

### Real-world data

For a fresh career, subscribe to [World Updated](https://steamcommunity.com/sharedfiles/filedetails/?id=3789978860) and [World Updated images](https://steamcommunity.com/sharedfiles/filedetails/?id=3789995397) through the Dual Roster dependencies list. If the game asks you to pick a database, choose World Updated in its Workshop menu and apply it before starting the career. The [Fnatic 2026 kit](https://steamcommunity.com/sharedfiles/filedetails/?id=3823368312) is available in the game's kit editor under Workshop.

Verified aliases also apply to existing careers. They appear in profiles, standings, emails, tournament brackets and match details. Verified academy starting fives are applied when a compatible database is imported. Existing careers use their saved rosters. [Sources and coverage](src/Identity/IDENTITY-SOURCES.md)

### Tournaments and standings

Supported brackets can play multiple series on one in-game date. The next series becomes available after Quick Match once both opponents are known. Home and the tournament overview show confirmed fixtures and conditional slots for the first team and academy.

IEM Kraków 2026 has a play-in, two double-elimination groups and a six-team playoff. EPL Season 23 runs two Swiss stages before its eight-team playoff. The IEM Atlanta 2026 global qualifier advances four open winners into the closed bracket and two closed winners into the main event. European Open League runs as an eight-team round robin.

EPL Season 23 flights and hotel are booked at the LAN playoff transition and charged to the roster that reached it.

The built-in calendar uses confirmed names and final dates for 22 events in 2026 and 20 announced events in 2027, alongside the game's own tournaments. The game generates start dates, qualifying rounds and brackets. The catalog applies when a season is generated. A loaded career keeps events already on its calendar. [Event catalog and sources](src/RealTournamentCalendar/RealTournamentCatalog.cs)

Switch the Home standings between Europe, the Americas and Asia. The starting five's citizenship determines a roster's region. Major invitations and replacements follow the simulated standings within that region. [Valve Major rules](https://github.com/ValveSoftware/counter-strike_rules_and_regs/blob/main/major-supplemental-rulebook.md)

### Season 0.9.0

- Early invitations for supported Majors and LANs appear in the game inbox and use a standings snapshot. Replies carry forward to the native registration date. AI teams consider scheduling conflicts and workload, and vacant spots pass down the invite list.
- Outgoing transfer emails name the affected tournament. The native Squad screen shows the registered reserve. Eligibility follows the event format and the roster on the invitation date. [Valve direct invite rules](https://github.com/ValveSoftware/counter-strike_rules_and_regs/blob/main/tournament-operation-requirements.md)
- Players can request rest in the inbox. An approved three-day break avoids known scheduling conflicts. Young players earn small skill and reputation gains from official series. The game continues to produce newcomers through native retirement replacements.
- European ESL Challenger League Season 52 cups feed the regional final and ESL Pro League Season 25. Qualification and invitations use the game's events and inbox. Matches use the native brackets. [ESL season format](https://pro.eslgaming.com/tour/2026/05/esl-challenger-league-season-52-additional-information/)

Version 0.9.1 fixes the skill scale. Earned progress increases the game attribute up to the player's individual growth limit.

### Early stars in 0.9.2

A new high-potential free agent aged 15–17 can occasionally enter the market with a strong profile for their role. These prospects appear at least 330 game days apart. Clubs handle signings, lineup changes and tournament selection through the game's existing systems.

High-potential players aged 16–19 can progress faster if they have strong official results over the past 90 days. The mod checks maps played, round impact, event tier and the number of distinct opponents. Standout academy players can qualify too. Up to two players worldwide receive accelerated development each month, within their individual growth limits.

### Career improvements in 0.9.4

- Economy flights and hotels account for distance, nights and traveling party size.
- Risk and Quick Match plays another MR3 overtime whenever an overtime period ends 3–3. Match statistics and economy account for every round played.
- The tournament list and overview show entry region, qualification route, application status and VRS snapshot dates. Home prioritizes tournaments the club is currently playing.
- Sponsor filters include brand country. The GG.BET brand name is restored. In Scouting → Players, Set goal from filters saves nationality and age limits for scout recommendations.
- Staff transfer offers show the selling club's buyout. Free-agent staff signings can be sold after 90 game days.
- Directional recruitment rules are configurable. Ukraine → Russia and Cyprus → Turkey refuse new hires by default. Belarus → Lithuania and Russia → Poland use 10% and 25% higher wage benchmarks in negotiations respectively.
- A healthy starter returns to their former lineup spot after vacation when it is vacant or occupied by their designated temporary reserve.

### Career improvements in 0.9.5

- Staff gain professional skills in months worked, including the created manager. Native skill tooltips show the individual ceiling and the latest monthly gain.
- When a player is injured, you can designate the employed coach as a substitute in the tournament overview and field them in Quick Match. Majors require the coach to be named in the single substitute slot before the roster deadline. Returning to the original five uses up the substitution.
- Confirmed matches and tournament commitments take priority over PR activities. A conflicting activity moves to the first clear window, with the new date shown in an inbox message.

### Club name and logo in 0.9.6

Open your club's profile from Squad and choose Name and logo. Edit the full and short names, and choose a PNG up to 2048 × 2048. Transparent logos are supported. Save to apply the new branding in this career. The club ID and past match results remain intact.

### Events, VRS and recruitment

- Use the Entry filters in Tournaments to show events open to the main roster, the academy, or either squad. Another option shows your entries and active participation.
- Global and regional VRS positions appear in Team Info on the Squad page and in the organization profile. The active five's citizenship determines its current region. Three Mongolian starters, a Kazakhstani and an Australian form an Asian roster. Invitations use the lineup recorded on the ranking snapshot date.
- A roster can enter a Major while playing another tournament that ends before it needs to arrive for its own stage. The Major overview shows the assigned stage, first match, and arrival date from the frozen invitation.
- Esports World Cup uses club entries. The separate Esports Nations Cup is for national rosters.
- The calendar covers 26 dated events in 2028, including both Major windows, and seven ESL events in 2029. Existing careers gain upcoming events before registration and invitations. The game determines the start dates, qualifiers, and brackets from the published final dates.
- Configure ten directional player and staff recruitment rules in the `Recruitment` settings. Two routes refuse new offers. The other rules raise the salary benchmark by 10%, 25%, or 40%. Old defaults migrate automatically. Custom values are preserved.

### Career improvements in 0.9.9

- An outbound loanee's context menu lists early recall and the compensation due. After confirmation, the game returns the player through its native loan system and pays the borrowing club from the owner's transfer budget.
- The staff market fills shortages on career load and at quarterly intake. Home-country shortages, including psychologists, get priority.
- Wins by national rosters at Majors and T1–T2 events gradually raise that country's share of native youth recruitment. The effect starts after several months, fades with time, and can produce a young prospect with high potential.

### Career improvements in 0.10.0

- Esports Nations Cup fields 24 temporary national rosters of club players and free agents. Eight qualify directly for the main stage and 16 play for the remaining eight places. Player clubs answer call-ups in the inbox. When a national team finishes in the top 16, the user's main or academy roster receives compensation for the players it released.
- At-risk players on an international LAN roster prompt one email. Confirm an eligible reserve in the event overview. Before a Major draw, a confirmed AI team withdrawal may free a slot for the next eligible team.
- A loan negotiation can end with a selected event. The native return process handles the player when the event ends. The fee remains negotiable.
- The organization profile's roster buyout uses the native deal. The dialog suggests three available players from the same ranked lineup when possible and identifies how much of that core the selection retains.
- The VRS match tooltip explains event weight and illustrates an upset. Match previews and the head-to-head standings adjustment share the same formula.

### Setup

Use the Dual Roster package for your game build. For first-time setup, close the game and run the package's `Install.cmd`. Copy the line from `DualRoster/Steam-LaunchOptions.txt` into the game's Steam launch options. Version 0.10.4 supports Windows x64 and Steam build `27286806`.

After a Steam update, the launcher checks the GameAssembly and IL2CPP metadata fingerprints and picks up a compatible package from your subscription. If one is unavailable, you can cancel or confirm a stock-game launch. Before starting without the mod, the launcher copies active saves into `DualRosterBackups`.

Keep the full `Save` folder, including `DualRoster`, if you move a career. The stock game can remove one of the same-club entries if you open its save without the mod. The loader asks before opening a career without the mod and backs it up first.

## Build and license

Use .NET SDK 10 and `./Build.ps1 -GamePath '<game folder>'`. Test builds use `-p:TestBuild=true` and a separate game copy with a marked test save. See [build instructions](BUILD.txt) and [validation results](VALIDATION.txt).

Dual Roster source code is distributed under the [MIT License](LICENSE).
