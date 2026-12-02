# Проверенные имена / Verified names

## Русский

Встроенная карта намеренно ограничена Team Spirit и четырьмя игроками из тестового сохранения: `Siprit` → Team Spirit, `dnok` → donk, `s1ho` → sh1ro, `maegrixx` → magixx, `znot1x` → zont1x. Другие команды и игроки не угадываются.

Совпадение проверяется по внутриигровому ID и исходным полям сущности. Для игрока должны совпасть исходный ник, имя, фамилия и дата рождения; для команды — исходное название и тег. Это защищает от случайного совпадения коротких ID в другой базе. Алиасы меняют только отображаемый текст: сохранения и игровая база не редактируются. В мод не включены логотипы, фотографии, биографии или файлы сторонних баз.

Имена и состав проверялись по [материалу Team Spirit о составе](https://teamspirit.gg/article/6891ee8869dddf002394f8dd), [материалу Team Spirit о magixx](https://teamspirit.gg/article/6869433d69dddf002394f8d1) и профилям игроков: [donk](https://www.hltv.org/player/21167/donk), [sh1ro](https://liquipedia.net/counterstrike/Sh1ro), [magixx](https://www.hltv.org/player/18317/magixx), [zont1x](https://www.hltv.org/player/20423/zont1x). Даты рождения сопоставлены с [donk](https://liquipedia.net/counterstrike/Donk), [sh1ro](https://liquipedia.net/counterstrike/Sh1ro), [magixx](https://escharts.com/players/magixx) и [zont1x](https://liquipedia.net/counterstrike/Zont1x). Сырые внутриигровые ID и поля сверены с локальными копиями сохранений; эти копии не входят в мод.

Пользовательский `DualRoster.IdentityAliases.json` из конфигурации переопределяет встроенный алиас для совпавшего ID. При отсутствии или ошибке пользовательского файла встроенная карта остаётся доступной.

## English

The bundled map intentionally covers only Team Spirit and four players in the test career: `Siprit` → Team Spirit, `dnok` → donk, `s1ho` → sh1ro, `maegrixx` → magixx, and `znot1x` → zont1x. No other club or player is guessed.

Each match requires the native in-game ID and raw entity fields. A player must also match the original nickname, first name, surname, and date of birth; a team must match its original name and tag. This guards against short IDs reused in another database. Aliases change display text only; they do not edit saves or the game database. No logos, photos, biographies, or third-party database files are included.

Names and roster membership were checked against [Team Spirit's roster article](https://teamspirit.gg/article/6891ee8869dddf002394f8dd), [Team Spirit's magixx article](https://teamspirit.gg/article/6869433d69dddf002394f8d1), and player profiles for [donk](https://www.hltv.org/player/21167/donk), [sh1ro](https://liquipedia.net/counterstrike/Sh1ro), [magixx](https://www.hltv.org/player/18317/magixx), and [zont1x](https://www.hltv.org/player/20423/zont1x). Dates of birth were cross-checked against [donk](https://liquipedia.net/counterstrike/Donk), [sh1ro](https://liquipedia.net/counterstrike/Sh1ro), [magixx](https://escharts.com/players/magixx), and [zont1x](https://liquipedia.net/counterstrike/Zont1x). Raw game IDs and fields were checked in local save copies; those copies are not part of the mod.

The user's `DualRoster.IdentityAliases.json` configuration overrides a bundled alias with the same ID. Bundled aliases remain available if the user file is absent or invalid.
