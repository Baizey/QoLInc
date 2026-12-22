# QoLInc — management and rival strategy for Software Inc.

Experimental single-player code mod. Split a team into three shifts, plan staff coverage by room group, compare releases with competitors, automate bug-fix updates or give rival companies executive personalities. Each feature is opt-in.

**Status:** source compiles against Steam build 24837201. Queue tests use a simulation, not a running game. The in-game UI, save round trip, Workshop loader and actual employee attendance still need playtesting. Use a copy of a save.

## Try it

1. Close the game. Copy **only the inner [QoLInc](QoLInc/) folder** into the game's `DLLMods` folder. The game recursively compiles source files; do not copy the repository root or tests.
2. Start the game, review the source prompt and enable **QoLInc** in Options → Mods.
3. In **Manage Teams**, check **Shifts** after **Departure** for any eight-hour team. Hover over the checkbox to see hours and roster counts. No row selection is required. Uncheck it to return to a single schedule.
4. In **Manage Staff**, click **Coverage** beside **Schedule**. In narrow windows it appears one row lower, opposite **Permanent**. Select anyone you want to protect before opening the planner.
5. In **Your releases**, start support for a product and check **Auto patch** beside its name. Assign teams that can both handle tickets and program fixes.
6. Open **Development → Product Manager** or search for **Product Manager** in the game. This is a separate window. My Releases and All Releases can stay open.
7. **Development → Corporate Intrigue** shows rival executives. Optional [Codex setup](#corporate-intrigue-experimental) below. Other features work without the companion.

For a standard Linux Steam installation, from this checkout:

```bash
game="$HOME/.local/share/Steam/steamapps/common/Software Inc"
mkdir -p "$game/DLLMods/QoLInc"
# MarketTool.cs replaced ProductManager.cs. Remove only the obsolete source when upgrading.
rm -f "$game/DLLMods/QoLInc/ProductManager.cs"
cp QoLInc/*.cs "$game/DLLMods/QoLInc/"
```

## Corporate Intrigue (experimental)

In a single-player sandbox with simulated companies, choose any eligible rivals. Companies with open stores appear first, then other companies. Each group is sorted by cash, highest first. **Add all** selects every eligible rival across all pages at that moment. Click a selected row’s button to exclude it, or **Clear** to start over. Newly eligible rivals and replacement leads never join automatically.

Each selected executive gets its own Codex conversation, the current lead designer's traits and creativity, company finances, business savvy and a persistent plan. A change of lead requires fresh consent. A successor starts without the predecessor's plan or personal minutes. The model chooses one action per meeting. Vanilla AI still acts independently. It can start other projects, spend on advertising, change prices and fees, and replace leaders. There is no scripted strategy fallback.

**Plan continuity.** Each executive sets a long-term strategy and a next milestone with a date or trigger. It can also keep lessons about competitors and past decisions. Every meeting starts with that record, the last public minute, current projects, ongoing research and valuations of up to eight of its largest rival holdings, even during trade cooldowns. The executive can keep or revise each part independently, including while holding. Revisions accompany the existing action call and require no extra model calls.

The game supplies the last attempted result and the last six applied actions with dates. Waiting does not push a project or investment out of that history. A rejected order leaves the plan and treasury baseline intact. A queued project still needs to enter production and launch. The model reviews evidence and chooses whether to stay the course; the mod never automatically repeats a move.

- **Research markets:** Compare category recognition, active users, leading products and prices. The executive can commission a new IP or a sequel in an unlocked software market the company supports. It must read the available opportunities first.
- **Inspect portfolio:** Review the company's releases, lifetime units, active users, current projects and expected dates. The executive can change an eligible product's price by up to 20% within 50–150% of its original price. Subscriptions, hardware, traded IP and published deals are excluded from repricing.
- **Inspect stores and investments:** Compare fees, change the company's own store fee, inspect eligible minority stakes and buy shares from a quote seen this meeting. The executive can also hold and explain why. Its next briefing includes the change in cash since its previous successful turn, including transfers and other spending.

**Inspect operations** unlocks additional decisions for that executive:

- **Accounts:** Compare signed categories from the last two closed months, including sales, salaries, bills, marketing, investments, loans and transfers. Balance is closing cash. Deals can include funding or IP sales. Salaries include development and research; bills can include taxes. These are net category amounts, not a profit calculation. Missing months are unavailable.
- **Release or delay:** Request launch on the next simulation tick after at least one calendar month boundary, or add 1–3 months to the schedule. The game still charges expenses and penalizes incomplete work. Queued projects, hardware, internal software, stores, work deals and projects flagged for printing are protected. A past printing offer can keep that flag set.
- **Promote:** Buy a one-off campaign for an eligible self-published release. Spending is capped at the remaining marketing target, 10% of cash and $1 million. The company pays, the product records the expense and the simulation processes awareness. Active outsourced marketing work is excluded.
- **Research:** On the first day of a month, select an unlocked specialty from the company's software types. Starting a different field discards ongoing research progress. Patent work cannot be replaced. The report estimates monthly research wages. The game handles payroll, completion and any patent application.
- **Appoint:** Rival staffing is modeled through payroll and capacity. The only individual hire is a new lead designer. Between projects, an eligible executive may step down for a qualified, more creative free agent. The signing and a month's salary must fit within 10% of cash. No player bids, protected severance contracts or poaching. A leadership change ends the session and requires fresh selection and confirmation.

A development order uses the game's own project queue. Newly founded studios handle their first launch themselves. Designer-owned sequels require the original designer to remain in charge. The order uses existing research and respects the company's framework policy. It needs an empty queue, no current project in that category and valid platforms, technology and dependencies. Some opportunities can fail those checks at execution. The game generates features, name, launch price and quality. New IP uses outright sales; sequels retain the predecessor's billing model. Premarketing immediately costs up to 10% of company cash. Production starts as capacity opens, with native expenses and scheduling. Projects remain in the save when you stop Codex.

### Rehearse and review decisions

From the repository root, exercise two synthetic companies over 1–12 meetings. This uses the regular Node mailbox, executive tools, C# validation and plan memory with scripted model replies and a small simulated economy. It requires the same installed game assemblies and .NET SDK as `check.sh`, plus Node 22.19+. The game can stay open. No sign-in, provider request, real save or installed mod directory is used.

```bash
bash check.sh --rehearse --rounds 12 --record "$HOME/boardroom-test.jsonl"
node companion/replay.mjs "$HOME/boardroom-test.jsonl"
```

The scripted run defaults to three months. Run at least four to see the stale fee proposal, price change, advertising and research. Without `--record` its test file is temporary.

For a **live ChatGPT trial on synthetic companies**, install the companion dependencies below, then explicitly run `bash check.sh --rehearse --live-model gpt-6-luna --rounds 1 --record "$HOME/boardroom-live.jsonl"` from the repository root. This uses your plan immediately after login (one month by default; two executives aim for three calls each, with a combined worst case of 24 per month). There is no in-game confirmation in this mode. It tests decision-making, not Unity, real development speed, sales or research completion.

### Connect your ChatGPT plan

Use a **duplicate save** and a local source install. Update the mod and companion together; planning changes the meeting format. Start the game with QoLInc enabled at least once. From the repository root, use Node 22.19+ and npm outside the game directory:

```bash
cd companion
npm ci --ignore-scripts
node index.mjs --models
node index.mjs --game "$HOME/.local/share/Steam/steamapps/common/Software Inc" --model gpt-6-luna --rounds 1
```

1. Open the link printed by the companion and sign in with ChatGPT. This uses Pi AI's `openai-codex` OAuth provider directly. No Codex CLI, Pi account files, or API key. The login lives in memory until the companion exits. The model list is the packaged catalog; actual access and usage limits depend on your plan. Pick an explicit ID; no automatic substitution.
2. Wait for **Ready**, then open **Development → Corporate Intrigue**. Choose rivals individually or use **Add all**. Check the selected count before **Start Codex → Confirm**. Keep the game paused while testing a large roster; advancing to a new month expires pending orders. Check **Activity** for the order and the executive's explanation.
3. The first meeting starts immediately unless a meeting already ran this month. Subsequent meetings occur monthly, even with the window closed. One meeting per launch by default; `--rounds` accepts 1–12. Each executive is asked to finish in three model responses or fewer, including one final action. Further investigation is allowed. A runaway executive stops after 12 calls with no fallback action. Up to six executives run at a time; each has 110 seconds once its turn starts. Plan usage scales with the whole selection. All orders are returned together; the game validates the full batch before execution. If the encoded briefing exceeds 8 MiB, choose fewer rivals. A failed turn stops further meetings; other valid decisions in that batch can still take effect. Check Activity for individual outcomes. The companion identifies failed companies and reports a fixed reason where available. With recording, it summarizes confirmed outcomes after the game acknowledges the batch.
4. **Stop Codex** cancels pending game actions; Ctrl+C exits the companion. Already sent requests may count toward your plan. A lost connection or expired meeting never triggers a fallback move. Loading a save requires fresh selection and confirmation.

### Optional decision journal

For the installed game, add `--record "$HOME/boardroom-game.jsonl"` to the companion command. Look for **local log** at in-game confirmation. Recording is off by default. Choose a new file each run. Logs contain private game data in plaintext (created with mode `0600` on Linux); keep them outside the mod and delete them when done. Stopping or rewinding a save does not erase the file.

`node companion/replay.mjs FILE` works offline. Each JSONL proposal batch contains the model ID, meeting ID, each executive’s briefing, model call attempts (not billing data), a failure code if applicable, the reports requested, public rationale, proposed plan changes and order. The matching game receipt records applied, held, rejected, skipped or failed orders and post-batch cash where available. A missing receipt is **unconfirmed**. No raw model responses, hidden reasoning, credentials, full settings or game saves are recorded.

Compare a proposal to the next observation for that same lead. Cash changes include other companies’ actions and vanilla simulation. The journal cannot establish causation or calculate what a different decision would have earned. A decision to queue a product or request a release does not establish that it shipped.

**Privacy:** Confirmation allows the companion to send OpenAI the in-game date, selected company names, lead names, traits, creativity, business savvy, cash, treasury changes, fans, store fees, portfolio counts, owned rival stakes and their valuations, active and queued projects, ongoing research, prior minutes, strategy, milestones, lessons and dated action outcomes. Inspection tools can send monthly accounts, lead and candidate ages, creativity, salary and hiring costs, capacity, research fields and dates, advertising targets and budgets, project progress, product and project names, release dates, sales, prices, user counts, market leaders (including your company), category recognition, store names, owners (including yours), shares and commissions, and eligible stock quotes with issuer/holder names, prices, fans and ownership figures. Only game tools are offered. No shell, browser or file tools. No save files or ChatGPT credentials are passed through the mod.

The local mailbox uses the game's native `DLLMods/QoLIncSetting.txt` and `DLLMods/QoLInc/Intrigue.xml`. Run one companion on a trusted machine. The session and meeting IDs prevent stale replies; local files are not a security boundary. A crash can leave readable game data there. If a stale reply prevents startup, verify no companion is running before removing only `DLLMods/QoLInc/Intrigue.xml`. The last 64 public decisions (or the full latest meeting if larger), plans, lessons, outcomes, per-leader minutes, treasury snapshots, meeting date and cooldowns use built-in save types. Loading an earlier save restores its own records. Older saves retain their previous minute and treasury baseline. No private chat transcript or provider credentials are saved.

**Effects persist after stopping or uninstalling.** Changes to existing distribution deals can affect you. Store fees move at most two percentage points per meeting within 5–30%. Purchases use eligible AI minority positions, including unselected AI holders, up to 5% of the issuer per trade and 24% total ownership. The native stock budget and a 6% cash cap apply, with three months between trades involving the same participants. Player shares, subsidiaries, companies at least half owned by the player, bankrupt companies and takeovers are excluded. Stale or conflicting orders can be rejected.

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

Run `bash check.sh` with Bash, Node 22.19+ and a .NET SDK, optionally passing the path to `Software Inc_Data/Managed`. This compiles the Workshop source in C# 3 mode against the installed assemblies and runs the schedulers against test doubles. No game files are distributed or modified.

The bridge test uses a fake provider with six independent tool loops for a sequel, product price, store fee, stock trade, research and advertising. A second meeting after a simulated reload checks plan isolation, live project and R&D status, and checkpoint revision. For offline provider and protocol checks run `cd companion && npm ci --ignore-scripts && npm test`. No sign-in or inference is required for tests.

For Corporate Intrigue, open a duplicate sandbox save with multiple digital stores and AI shareholders. Try cancelling confirmation, then run one meeting. Compare Activity against company details, queued projects, release prices, store cuts and shareholders. Let a queued project enter production and check its date and cash flow. Check any launch or delay against the release calendar, paid advertising against marketing expenses and R&D against its expected date and payroll. If a lead changes, verify that meetings stop and the replacement has no inherited minutes. Try stopping mid-request and advancing a month. Reload and verify history remains, with no automatic requests. After confirming again, check the following month's decisions against the previous plan and current projects. Confirm the duplicate opens without QoLInc. Also open both Development tools together and close them separately.

For Product Manager, keep My Releases and All Releases open with different filters and selections. Expand two markets, compare a rival, sort, search and scroll. Resize the window, hide a column and reopen. Check both Auto patch controls agree. Open **Details** on your own product and a rival, then reopen one to check focus. Cancel a sequel and try products with zero, one and several add-on types. Confirm the original lists are unchanged. Check **Digital distribution** with and without your own store, compare a rival platform and cancel a platform update. Check **Reach** against a single store, then compare **Net fees** with the itemized commission and exclusivity bills across a day change, month rollover and reload. Test closing the manager, changing saves and disabling the mod.

For auto patch, use a duplicate save with two supported products. Enable one, sort the list and switch tabs. Verify that only the checked product gets an update, with the right teams and no tech changes. Save and reload mid-patch. Check that release waits for completed fixes, leaves support running and does not create duplicates. Try opting out during the next update, then load without the mod.

For staff, test in a duplicate save. Protect one cleaner, move a second, then preview and cancel a security hire. Reopen the grid, confirm the hire and check the new guard's room group, hours and next trip. Verify all other groups and protected staff stayed unchanged.

For teams, try six employees at 08:00–16:00 and leave a second team untouched. Sort and scroll the Teams list, check the per-row previews, then move Arrival across midnight. Observe actual desk arrivals for several days, including fast-forward. Check for early carpool passengers and double shifts. Save during the morning commute, reload, then try a transfer, an absence, and switching the feature off. Verify normal attendance resumes on the next commute and the save opens without the mod.
