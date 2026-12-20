# QoLInc — three shifts for Software Inc.

Experimental single-player code mod. Keep one native team, leader, HR setup, room and project assignments. Split the roster into three eight-hour shifts without moving employees between teams.

**Status:** source compiles against Steam build 24837201. Queue tests use a simulation, not a running game. The in-game UI, save round trip, Workshop loader and actual employee attendance still need playtesting. Use a copy of a save.

## Try it

1. Close the game. Copy **only the inner [QoLInc](QoLInc/) folder** into the game's `DLLMods` folder. The game recursively compiles source files; do not copy the repository root or tests.
2. Start the game, review the source prompt and enable **QoLInc** in Options → Mods.
3. In **Manage Teams**, check **Shifts** after **Departure** for any eight-hour team. Hover over the checkbox to see hours and roster counts. No row selection is required. Uncheck it to return to a single schedule.

For a standard Linux Steam installation, from this checkout:

```bash
game="$HOME/.local/share/Steam/steamapps/common/Software Inc"
mkdir -p "$game/DLLMods/QoLInc"
cp QoLInc/*.cs "$game/DLLMods/QoLInc/"
```

## Expected behavior

With native hours 08:00–16:00, roster positions 1, 4, 7… start at 08:00; 2, 5, 8… at 16:00; 3, 6, 9… at 00:00. This uses the team's internal roster, not the current UI sort. Removing an employee may change other employees' shifts.

For a checked team, use the row's **Arrival −/+** buttons to move all three shifts together. Departure follows eight hours later. For example, changing Arrival to 09:00 gives 09:00–17:00, 17:00–01:00 and 01:00–09:00. Editing Departure or bulk-applying hours to make the workday longer or shorter opts that team out.

The mod adjusts queued trips, not people at work or already on the bus. The game still handles commutes, actual departure, salary, meetings, absences and leadership. The native calendar still shows one schedule. Expect gaps or overlap at handoff. Some employees may work their first day back from leave on native hours. Do not combine with other shift automation on the same team.

**Carpools:** the game chooses passengers by team and date, ignoring the hour. During a pickup, QoLInc temporarily moves later trips to the next date, then restores them when the earlier group leaves. The save records team names, pending pickup corrections and deferred trips using built-in data types. To remove the mod cleanly, switch off shifts in-game, advance the clock briefly, save, then remove the mod folder with the game closed. Loading without the mod should not require any custom types, but a trip saved during pickup may be a day late.

## Validation

Run `bash check.sh` with Bash and a .NET SDK, optionally passing the path to `Software Inc_Data/Managed`. This compiles the Workshop source in C# 3 mode against the installed assemblies and runs the scheduler against test doubles. No game files are distributed or modified.

In a duplicate save, try six employees at 08:00–16:00 and leave a second team untouched. Sort and scroll the Teams list, check the per-row previews, then move Arrival across midnight. Observe actual desk arrivals for several days, including fast-forward. Check for early carpool passengers and double shifts. Save during the morning commute, reload, then try a transfer, an absence, and switching the feature off. Verify normal attendance resumes on the next commute and the save opens without the mod.
