# Имена команд и игроков / Team and player names

## Русский

Сравнили все 6 230 записей игроков и 331 команду из встроенной базы Steam 26012398 с архивной сборкой от 3 августа 2026 года. Совпадения подтверждают поля профиля и составы. Для 6 185 записей игроков и 317 команд добавлены отображаемые исправления. Остальные исходные поля совпадают с архивными. Клубы, составы, контракты и статистика в карьере сохраняют свои ID.

В архиве Vitality и пять игроков уже шли под вымышленными именами. Их сопоставили по датам рождения, странам и ролям и сверили имена по составу организации. Phoenix появился после даты архива. Его сопоставили по описанию команды и истории перехода состава ex-Epsilon в Endpoint. [Команда Vitality](https://vitality.gg/en-uk/pages/teams/counter-strike-2) · [Переход состава Phoenix](https://www.hltv.org/news/28836/endpoint-sign-phoenix)

Игроки, которым игра генерирует имя в ходе карьеры, сохраняют это имя. Если в архиве свободного агента указан только ник, восстанавливается ник. Пользовательский файл `BepInEx/config/DualRoster.IdentityAliases.json` позволяет переопределять отображение по ID.

## English

All 6,230 player records and 331 clubs in the built-in Steam build 26012398 database were checked against the August 3, 2026 archive. The comparison uses stable profile fields and roster links. The catalog restores display names or nicknames for 6,185 players and 317 teams. The other names already match the historical reference. Existing careers retain their team, player, contract and statistics IDs.

Vitality and its five players already had fictional names in the archive. The real identities are inferred from birthdays, countries and roles and the names are checked against the organization's roster. Phoenix was added later and is identified by its team history as ex-Epsilon. [Team Vitality roster](https://vitality.gg/en-uk/pages/teams/counter-strike-2) · [Phoenix roster joins Endpoint](https://www.hltv.org/news/28836/endpoint-sign-phoenix)

Free agents with no historical full name restore the available nickname. Career-generated players retain the names assigned by the game. Users may override display names by ID in `BepInEx/config/DualRoster.IdentityAliases.json`.

## Rebuild

The input is `Players.csv` and `Teams.csv` read by the game's importer from each `default.emdb`. The first directory comes from Windows Steam depot 2749951, manifest 1997231354360397587. The second comes from Steam build 26012398. The release includes the name catalog and generator. The two database exports stay local.

```text
python tools/build_identity_aliases.py <august-csv-directory> <current-csv-directory> src/Identity/BundledAliases.json
```
