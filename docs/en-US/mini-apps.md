# Mini apps

DeckIsland includes Pomodoro, Countdown and Stopwatch in the Timers module,
ported from [BrimDeck](https://github.com/MoFeng2223/BrimDeck).

Open **Timers** in the island to run a timer. In **Settings > Mini apps**, manage
the timers and open their individual settings. Use **Settings > Modules** to
manage the Timers module itself. The Pomodoro and Countdown tiles in Widgets
start or pause their timer and offer a settings shortcut.

On first activation, existing Focus and break lengths seed Pomodoro. A legacy
Countdown date becomes a duration to local midnight on that date, bounded by
the new timer's range (1 second to 99:59:59). Existing module preferences take
precedence. Active sessions are saved in the Timers module's storage.
