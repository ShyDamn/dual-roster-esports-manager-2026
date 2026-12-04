# Имена команд и игроков / Team and player names

## Русский

Сравнили все 6 230 записей игроков и 331 команду встроенной базы Steam 26012398 с архивной сборкой от 3 августа 2026 года. В каталоге есть отображаемые исправления для 6 194 записей игроков и 321 команды. Часть архива тоже использует вымышленные имена. Клубы, составы, контракты и статистика в карьере сохраняют свои ID.

В архиве Vitality и пять игроков уже шли под вымышленными именами. Их сопоставили по датам рождения, странам и ролям и сверили имена по составу организации. Phoenix появился после даты архива. Его сопоставили по описанию команды и истории перехода состава ex-Epsilon в Endpoint. [Команда Vitality](https://vitality.gg/en-uk/pages/teams/counter-strike-2) · [Переход состава Phoenix](https://www.hltv.org/news/28836/endpoint-sign-phoenix)

FURIA, MOUZ и MOUZ NXT также сверены со страницами клубов. Для FURIA Academy использовано историческое название существующей записи академии, а для игроков MOUZ NXT подставлены подтверждённые имена. [Состав FURIA](https://us.furia.gg/teams/cs2) · [FURIA Academy](https://www.hltv.org/team/8885/furia-academy) · [Состав MOUZ](https://mousesports.com/teams/cs/) · [Состав MOUZ NXT](https://mousesports.com/teams/mouz-nxt/) · [Анонс Joey](https://www.youtube.com/watch?v=di9WgM3sm2Q)

Игроки, которым игра генерирует имя в ходе карьеры, сохраняют это имя. Если в архиве свободного агента указан только ник, восстанавливается ник. Пользовательский файл `BepInEx/config/DualRoster.IdentityAliases.json` позволяет переопределять отображение по ID.

## English

All 6,230 player records and 331 clubs in the built-in Steam build 26012398 database were checked against the August 3, 2026 archive. The catalog has display corrections for 6,194 player records and 321 teams. Some fictional names already appear in the archive. Existing careers retain their team, player, contract and statistics IDs.

Vitality and its five players already had fictional names in the archive. The real identities are inferred from birthdays, countries and roles and the names are checked against the organization's roster. Phoenix was added later and is identified by its team history as ex-Epsilon. [Team Vitality roster](https://vitality.gg/en-uk/pages/teams/counter-strike-2) · [Phoenix roster joins Endpoint](https://www.hltv.org/news/28836/endpoint-sign-phoenix)

Club sources also confirm the FURIA and MOUZ main rosters and the four MOUZ NXT players in the stock database. The existing FURIA Academy record receives its historical display name. [FURIA roster](https://us.furia.gg/teams/cs2) · [FURIA Academy](https://www.hltv.org/team/8885/furia-academy) · [MOUZ roster](https://mousesports.com/teams/cs/) · [MOUZ NXT roster](https://mousesports.com/teams/mouz-nxt/) · [Joey announcement](https://www.youtube.com/watch?v=di9WgM3sm2Q)

Free agents with no historical full name restore the available nickname. Career-generated players retain the names assigned by the game. Users may override display names by ID in `BepInEx/config/DualRoster.IdentityAliases.json`.

## Player profiles

Full-name corrections keep the same historical player IDs. The default game's exact spelling is preserved for deaNz. [Dy4ka](https://www.hltv.org/player/24809/dy4ka) · [ELUSIVE](https://www.hltv.org/player/8446/elusive) · [RoberttMP](https://akavish.gg/esport/players/roberttmp) · [kraghen](https://www.hltv.org/player/20300/kraghen)

World Updated's MOUZ NXT starts deeN when its six exact players and obsolete starter order match. The academy includes opdust in its squad. [MOUZ signing announcement](https://www.youtube.com/watch?v=Z-gMa3UsAp0) · [Valve roster](https://github.com/ValveSoftware/counter-strike_regional_standings/blob/main/invitation/2026/standings_global_2026_11_02.md) · [December fixture](https://www.hltv.org/matches/2401046/mouz-nxt-vs-lavked-esl-challenger-league-season-52-europe-cup-13)

The same import check starts Yoghi and keeps Dafra1D in reserve for the compatible Vitality Academy snapshot. The verified five played on December 2. Vitality announced the project would end after the season. [Match scoreboard](https://www.faceit.com/en/cs2/room/1-1a96968d-585c-41f2-9925-81c00a49c372/scoreboard) · [Club announcement](https://x.com/TeamVitalityCS/status/2123400946575372388)

## Rebuild

The input is `Players.csv` and `Teams.csv` read by the game's importer from each `default.emdb`. The first directory comes from Windows Steam depot 2749951, manifest 1997231354360397587. The second comes from Steam build 26012398. The release includes the name catalog and generator. The two database exports stay local.

```text
python tools/build_identity_aliases.py <august-csv-directory> <current-csv-directory> src/Identity/BundledAliases.json
```
