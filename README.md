# QoLInc — management and rival strategy for Software Inc.

Experimental single-player code mod. Split a team into three shifts, plan staff coverage by room group, compare releases with competitors, automate bug-fix updates or give rival companies executive personalities. Each feature is opt-in.

**Status:** source compiles against Steam build 24837201. Queue tests use a simulation, not a running game. The in-game UI, save round trip, Workshop loader and actual employee attendance still need playtesting. Use a copy of a save.

## Try it

1. Close the game. Copy **only the inner [QoLInc](QoLInc/) folder** into the game's `DLLMods` folder. The game recursively compiles source files; do not copy the repository root or tests.
2. Start the game, review the source prompt and enable **QoLInc** in Options → Mods.
3. In **Manage Teams**, check **Shifts** after **Departure** for any eight-hour team. Hover over the checkbox to see hours and roster counts. No row selection is required. Uncheck it to return to a single schedule.
4. In **Manage Staff**, click **Coverage** beside **Schedule**. In narrow windows it appears one row lower, opposite **Permanent**. Select anyone you want to protect before opening the planner.
5. In **Your releases**, start support for a product and check **Auto patch** beside its name. Assign teams that can both handle tickets and program fixes.
6. Open **Market → Product Manager** or search for **Product Manager** in the game. This is a separate window. My Releases and All Releases can stay open.
7. **Market → Corporate Intrigue** previews rival plans. Use **Enable → Confirm** on a duplicate save to run them monthly. Leave it off for vanilla decisions.

For a standard Linux Steam installation, from this checkout:

```bash
game="$HOME/.local/share/Steam/steamapps/common/Software Inc"
mkdir -p "$game/DLLMods/QoLInc"
cp QoLInc/*.cs "$game/DLLMods/QoLInc/"
```

## Corporate Intrigue (experimental)

Available in single-player sandbox games with simulated companies. **Off by default, per save.** Read the executive list to see who is likely to act next. **Activity** keeps the last 64 decisions and leadership changes. Previews use current conditions; the game state is checked again at the monthly meeting. **Disable** stops future decisions. Completed trades and fee changes (including changes on existing distribution deals) remain in the game after disabling or uninstalling.

Beta 1.8.42 has no separate CEO role. Each independent rival's current lead designer sets its strategy using personality and creativity. A successor brings a new strategy and forgets the old rivalry. The simulation runs locally alongside vanilla AI, without an AI service or network requests.

- **Store competition:** An open rival store can focus on a competitor at least 10 percentage points ahead. Aggressive leaders undercut; cautious ones protect their margins and keep larger reserves. Stubborn leaders remember a competitor for six months. The mod moves cuts by at most two percentage points per month. Ordinary game changes still apply.
- **Investments:** Talent scouts favor creative leadership; others favor established audiences. A poorer holder may sell for liquidity or trim an off-strategy position. Buyers observe the game's available stock budget, keep $20M ($40M for cautious leaders) in reserve and spend at most 1–6% of cash, depending on style. At most one extra trade occurs across the market per month, with three months between deals involving the same companies. Trades move existing minority blocks in steps of at most 5% of the issuer, up to 24% ownership.
- **Boundaries:** No player shares are bought or sold by the mod. Subsidiaries, rivals at least half owned by the player, companies under takeover and bankrupt companies are excluded. There are no automated acquisitions. Only built-in values and collections store the opt-in, meeting date, leaders, rivalries, cooldowns and history.

## Product Manager

Click **+** beside a release to compare it with the three largest competitors in the same software category. Expand several products at once, or use **Expand all**. **Show all rivals** removes the limit. Search by product, category or competitor name. Select a rival for the difference in users, review score and price relative to your release.

- **Share** uses active users across the category, including products outside the visible results. **Units / mo** charts the last 12 recorded months of digital and physical sales, oldest first, scaled per row. **Past day** is income after daily losses. **Bugs** counts verified bugs still fixable.
- Click a sortable heading to change the order within each group. **Columns** shows controls to hide or restore metrics. Column choices are local mod settings, not save data. Resize the window to move the details between the side and bottom.
- Select your product or a rival and click **Details** to open or focus its native detail window. Your release lists keep their selections and filters.
- Your releases have **Update**, **Port**, **Marketing**, **Price**, **Make sequel** and **Develop add-on**. As in the game’s release list, **Make sequel** continues from the latest entry in the series. The game opens the add-on designer directly for one eligible type or lets you choose among several. **Auto patch** shares the setting in My Releases.
- **Digital distribution** opens the game's platform and deal controls, even before you have a store. Your store appears as a separate row. Expand it to compare cuts, users and the game's digital sales share. **Review** shows each store's consumer **Reach**, not the combined reach of your distribution deals. **Details** selects the store in Digital distribution. **Update platform** opens its normal update dialog. Ordinary releases show digital units within total sales.
- **Net fees** under **Past day** are your store commissions minus exclusivity purchases, before shared costs such as servers and staff. Fees paid to other stores are excluded. Select your store for this month's and last month's company store totals. After loading a multi-day month, a dash means there isn't a full day's data yet. Monthly totals are available immediately.

## Auto patch

Once per game hour, QoLInc checks for verified bugs that still need fixing. It starts a normal, visible update with the current support teams. Programmers do the work. Once they catch up with all verified bugs, QoLInc releases the update. Support continues. No tech upgrades or Project Management leader are required.

- Only your own unarchived products with independent support are eligible. Deals, outsourced support and products with manager-controlled updates are excluded. Existing manual updates block new patches and are never released by the mod.
- Pausing support stops automatic starts and releases, not work on an existing update. Pause the update itself to stop that work.
- Uncheck **Auto patch** to take over an existing update. Cancelling or releasing an automatic update yourself turns automation off at the next check. Ending support also stops automation.
- Opt-ins and in-flight patch IDs are saved using built-in types. Removing the mod leaves any open updates under manual control.

## Staff coverage

Choose **Unassigned** or one room group, then set **First shift**. The grid shows permanent staff on that schedule. Most roles have six four-hour blocks. Security has three eight-hour blocks. Changing the group, first hour or selection protection reloads the grid and discards the draft.

Use −/+ to set headcounts. For example, take one cleaner off 08–12 and add one at 16–20. **Review** should show one move and no hires. The planner keeps staff in their existing slots where possible and fills gaps from the same role and group before recommending hires. Extra staff keep their current schedules. Nobody is fired.

- Selected staff count toward coverage but cannot be moved while **Protect selected** is on. Temporary staff, people assigned to multiple groups and starts outside this grid stay under manual control. Grid payroll excludes them.
- **Review** shows new hires and the added monthly payroll. Only confirming applies the schedule. Closing or resetting the editor does not change staff. Reopen it if the roster or group changed.
- This sets normal game schedules once, not an ongoing hiring rule. Staff at work or commuting finish their current trip. Existing leave-when-done settings still apply. Avoid managing the same couriers with two mods.
- Confirmed hires and schedule changes are native game state and remain if the mod is removed.

## Team shifts

With native hours 08:00–16:00, roster positions 1, 4, 7… start at 08:00; 2, 5, 8… at 16:00; 3, 6, 9… at 00:00. This uses the team's internal roster, not the current UI sort. Removing an employee may change other employees' shifts.

For a checked team, use the row's **Arrival −/+** buttons to move all three shifts together. Departure follows eight hours later. For example, changing Arrival to 09:00 gives 09:00–17:00, 17:00–01:00 and 01:00–09:00. Editing Departure or bulk-applying hours to make the workday longer or shorter opts that team out.

The mod adjusts queued trips, not people at work or already on the bus. The game still handles commutes, actual departure, salary, meetings, absences and leadership. The native calendar still shows one schedule. Expect gaps or overlap at handoff. Some employees may work their first day back from leave on native hours. Do not combine with other shift automation on the same team.

**Carpools:** the game chooses passengers by team and date, ignoring the hour. During a pickup, QoLInc temporarily moves later trips to the next date, then restores them when the earlier group leaves. The save records team names, pending pickup corrections and deferred trips using built-in data types. To remove the mod cleanly, switch off shifts in-game, advance the clock briefly, save, then remove the mod folder with the game closed. Loading without the mod should not require any custom types, but a trip saved during pickup may be a day late.

## Validation

Run `bash check.sh` with Bash and a .NET SDK, optionally passing the path to `Software Inc_Data/Managed`. This compiles the Workshop source in C# 3 mode against the installed assemblies and runs the schedulers against test doubles. No game files are distributed or modified.

For Corporate Intrigue, open a duplicate sandbox save with multiple digital stores and AI shareholders. Check forecasts while disabled, cancel enabling, then confirm and cross a month boundary with the window closed. Compare Activity against store cuts and the shareholders' portfolios. Reload, check history, disable, and cross another month. Check a different save starts disabled. Confirm the duplicate opens without QoLInc. Also open both Market tools together and close them separately.

For Product Manager, keep My Releases and All Releases open with different filters and selections. Expand two markets, compare a rival, sort, search and scroll. Resize the window, hide a column and reopen. Check both Auto patch controls agree. Open **Details** on your own product and a rival, then reopen one to check focus. Cancel a sequel and try products with zero, one and several add-on types. Confirm the original lists are unchanged. Check **Digital distribution** with and without your own store, compare a rival platform and cancel a platform update. Check **Reach** against a single store, then compare **Net fees** with the itemized commission and exclusivity bills across a day change, month rollover and reload. Test closing the manager, changing saves and disabling the mod.

For auto patch, use a duplicate save with two supported products. Enable one, sort the list and switch tabs. Verify that only the checked product gets an update, with the right teams and no tech changes. Save and reload mid-patch. Check that release waits for completed fixes, leaves support running and does not create duplicates. Try opting out during the next update, then load without the mod.

For staff, test in a duplicate save. Protect one cleaner, move a second, then preview and cancel a security hire. Reopen the grid, confirm the hire and check the new guard's room group, hours and next trip. Verify all other groups and protected staff stayed unchanged.

For teams, try six employees at 08:00–16:00 and leave a second team untouched. Sort and scroll the Teams list, check the per-row previews, then move Arrival across midnight. Observe actual desk arrivals for several days, including fast-forward. Check for early carpool passengers and double shifts. Save during the morning commute, reload, then try a transfer, an absence, and switching the feature off. Verify normal attendance resumes on the next commute and the save opens without the mod.
