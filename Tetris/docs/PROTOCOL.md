# Протокол клиент ↔ сервер

Транспорт: SignalR (WebSocket), сообщения в JSON. Адрес хаба: `/game`. Версия протокола: 1 (`ProtocolInfo.Version`).
Описание типов — в проекте `Tetris.Contracts` (его используют и клиент, и сервер, поэтому форматы не могут разойтись).

Принцип: по сети ходят только **вводы игроков**. Поле, счёт и фигуры не передаются: у обеих сторон одинаковые `seed` и
настройки партии, поэтому, проиграв те же вводы (`BatchSimulator`), каждый получает ту же игру.

## Вызовы клиента

| Метод | Аргументы | Результат |
|---|---|---|
| `Login` | `nick` | `LoginResult {ok, error, details[], lobbies[]}` — первым вызовом, до него всё возвращает `not_logged_in` |
| `CreateLobby` | `GameSettings {linesPerLevel, startLevel, timeLimitSeconds}` (в дуэли лимит времени обязателен: 60, 120, 180 или 300 с) | `CommandResult {ok, error}` |
| `CancelLobby` | — | `CommandResult` |
| `JoinLobby` | `lobbyId` | `CommandResult` |
| `SendInputs` | `matchId`, `upToTick`, `inputs[] {t, a}` | `CommandResult` |
| `LeaveMatch` | `matchId` | `CommandResult` (сдача) |
| `GetLeaderboard` | `count` | `LeaderboardEntry[]` |

`SendInputs`: «все мои нажатия до тика `upToTick` (не включая его)». `t` — номер тика, `a` — действие (`PlayerAction`).

## События сервера

| Событие | Данные |
|---|---|
| `LobbyAdded` | `LobbyInfo {id, hostName, settings}` — всем вошедшим |
| `LobbyRemoved` | `lobbyId` — кто-то зашёл, отменил или отключился |
| `MatchStarted` | `{matchId, seed, settings, opponent, countdownMs}` — обоим игрокам |
| `OpponentInputs` | `{matchId, upToTick, inputs[]}` — вводы соперника для показа его доски |
| `MatchEnded` | `{matchId, winner, reason, players[] {nick, score, lines}}`; `winner = null` — ничья |

## Коды ошибок (`ErrorCodes`)

`not_logged_in`, `already_logged_in`, `invalid_nickname`, `nickname_taken`, `invalid_settings`, `invalid_state`,
`lobby_not_found`, `own_lobby`, `no_lobby`, `match_not_found`, `match_finished`, `invalid_batch`, `tick_not_increasing`,
`tick_too_far_ahead`, `batch_too_large`, `too_many_inputs`, `invalid_input`.
Сервер присылает только коды; тексты для пользователя формирует клиент (`ErrorTexts`).

Причины конца матча (`EndReasons`): `game_over`, `time_up`, `disconnected`, `surrender`, `timeout`, `protocol_violation`.

## Кто победил

Матч идёт **фиксированное время** (его выбирает хост при создании лобби). Сервер сам проигрывает партию каждого игрока
по его вводам. Партия игрока заканчивается, когда его поле заполнилось или вышло время; после этого очки не растут.

Побеждает **тот, у кого больше очков** (при равенстве — больше линий, иначе ничья). Скорость вознаграждается: можно быстро
набрать очки и проиграть, но всё равно победить, а одно только осторожное выживание ничего не даёт.
Очки только растут, поэтому результат объявляется, как только он стал необратим:

- обе партии закончились → сравниваем очки;
- одна закончилась, а у соперника, который ещё играет, очков уже больше → он побеждает сразу.

Отключение, сдача, молчание дольше 5 секунд и серия некорректных пакетов — поражение.

## Проверки на сервере (клиенту не доверяем)

Ник (регулярное выражение), параметры лобби (белый список), принадлежность матча, тик строго растёт и не опережает
серверные часы (допуск 180 тиков), размер пакета (≤ 300 тиков, ≤ 400 вводов, ≤ 6 вводов на тик), допустимость действий
и упорядоченность вводов. Некорректный пакет отклоняется целиком; 5 нарушений — дисквалификация. Всё пишется в аудит.
