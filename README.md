# QoLInc — management and rival strategy for Software Inc.

Experimental single-player code mod. Split a team into three shifts, plan staff coverage by room group, compare releases with competitors, automate bug-fix updates or give rival companies executive personalities. Each feature is opt-in.

**Status:** Local Linux x86-64 DLL for Steam build 24837201. The game asks for **full access**. Review the code before approving: this permission is broader than networking and credential storage. The new in-game integration has offline coverage; use a copy of a save for playtesting.

## Try it

1. Close the game. With a .NET SDK, curl, unzip and sha256sum installed, run the following from the repository root for the standard Linux Steam installation (PowerShell):

   ```powershell
   $dir = "$HOME/.local/share/Steam/steamapps/common/Software Inc/DLLMods/QoLInc"; bash check.sh --build && New-Item -Force -ItemType Directory $dir && Copy-Item ./build/QoLInc.dll $dir
   ```

   The build downloads [Lib.Harmony 2.4.3](https://www.nuget.org/packages/Lib.Harmony/2.4.3) from NuGet, verifies its pinned SHA-256, and embeds its Mono DLL and MIT license. Set `QOLINC_HARMONY` to the downloaded .nupkg for offline builds. There is no Workshop dependency, separate loader or in-game download.

   Only the locally built DLL belongs in the install. Existing source installs can keep their previous source and cache: this game loads the DLL first. To roll back, close the game and move the DLL out of the mod folder. Keep game assemblies, settings and saves private.
2. Start the game, review the DLL approval prompt and enable **QoLInc** in Options → Mods.
3. In **Manage Teams**, check **Shifts** after **Departure** for any eight-hour team. Hover over the checkbox to see hours and roster counts. No row selection is required. Uncheck it to return to a single schedule.
4. In **Manage Staff**, click **Coverage** beside **Schedule**. In narrow windows it appears one row lower, opposite **Permanent**. Select anyone you want to protect before opening the planner.
5. In **Your releases**, start support for a product and check **Auto patch** beside its name. Assign teams that can both handle tickets and program fixes.
6. Open **Development → Product Manager** or search for **Product Manager** in the game. This is a separate window. My Releases and All Releases can stay open.
7. **Development → Corporate Intrigue** shows rival executives. All other features work without signing in.

## Corporate Intrigue (experimental)

### Connect your ChatGPT plan

1. Press **Sign in**. Complete ChatGPT authorization in your browser and return to the game. QoLInc allows ten minutes for browser sign-in and for each KWallet approval request. If the tab doesn't open, use **Copy link**. The browser callback uses localhost port 1455. No terminal, companion, API key or Codex CLI is needed.
2. The mod saves only its own rotating OAuth refresh token in the Linux desktop keyring. On KDE Plasma 6 it talks directly to KWallet over the desktop session bus, including inside Steam. Other desktops use libsecret (Secret Service). If prompted, unlock the wallet and grant QoLInc access. **Session only** means the keyring could not save the login. **Keyring save unconfirmed** means login works now, but a saved copy may remain. Use **Sign out** to clear it and retry removal if prompted. No browser cookies or Pi credentials are read. **Sign out** removes this mod's login; it doesn't sign you out of the website. Stop meetings before signing out. Sign out before uninstalling to remove the credential. If switching desktop environments or upgrading a previously working libsecret install to native KWallet, sign out in the original environment first. The two keyring entries are independent.
3. Press **Start Codex → Confirm** for **all current and future eligible rivals**, including future leads. Confirmation authorizes monthly use of `gpt-6-luna` with low reasoning effort on your ChatGPT plan until **Stop Codex**, leaving the sandbox or reloading. The first meeting starts immediately unless a decision was already processed this month. Check **Activity** for results. Closing the window keeps meetings running. Stopping cannot recall a request already sent or undo a completed decision. Loading a save never authorizes inference.

The game runs a rolling pool of up to 24 executives. QoLInc requests capacity for 24 direct connections to ChatGPT; actual throughput depends on the runtime, proxy and provider. When one finishes, the next queued company can start without waiting for the others. Each starts with an actionable overview; specialty reports expand its options. Three responses is guidance. There is no elapsed-time or call-count cutoff for an executive. Pausing the game leaves time to deliberate. Valid orders take effect independently; a failed executive can continue next month. At rollover, queued and interrupted executives get priority. Unfinished research resumes with fresh data for the reports already read, never old orders, targets or private reasoning. Long public minutes and plan fields are shortened locally.

In a single-player sandbox with simulated companies, the roster is read-only. Each meeting includes every eligible independent rival with a lead designer. New and returning rivals join at the next meeting. If none are eligible, the session waits and checks again next month. Companies with open stores appear first, then other staffed companies, each group sorted by cash. Vacancies appear last.

Each company's current lead gets an independent Codex conversation, company finances and a persistent plan. Each of the 16 vanilla personalities has its own paragraph about ambition, judgment and blind spots. The lead weighs those instincts together, chooses whom to challenge and compares the best available move with the cost of waiting. A hold should name what waiting buys and what would trigger action. Traits never force a particular order. If the lead leaves, any unfinished order is discarded. The successor starts at the next meeting with current company facts and no inherited plan, lessons, minutes or unfinished research. A vacant position waits for a new lead. Losing company eligibility, for example through acquisition, ends that company's participation. The model chooses one action per meeting. There is no scripted strategy fallback.

### Executive control

Confirm loads Harmony in memory. QoLInc verifies the reviewed simulation methods and first-launch rules before starting any meetings. An incompatible game build, another loaded Harmony copy or a conflict on these methods can block Start. Stop, reload, exit or mod deactivation revoke the override. QoLInc never writes game assemblies or changes the saved autonomy flag.

During meetings, executives share one snapshot of market totals, leaders and share valuations. The game still rechecks live terms before settlement. While Corporate Intrigue is active on a compatible build, the employee and staff travel scans reuse temporary objects within each update. This optional optimization leaves scheduling, car occupancy, simulation speed and team settings unchanged.

- During the session the game skips eligible rivals’ automatic product and add-on starts, own-catalog advertising, new research selection, annual store fee resets and voluntary lead replacement. Startup executives can commission their first title. No executive tool currently starts add-ons.
- Projects commissioned and started in the same session rejoin the game’s work-offer and fan logic. Inherited queues retain ordinary queue behavior. The game still handles expenses, launches, existing research and patents, contracted advertising, product maintenance, ports, platform creation and distribution agreements, retirement, vacancy filling and insolvency.
- Managed rivals skip automatic corporate buybacks, accumulation from corporate holders and profit-taking. Automatic market placement (including newly issued shares) skips corporate matches involving participants and retains private investor placement. Executives can buy a first position from private investors at the native market price without negotiating or spending issuer funds. Player purchases from private investors, founders, takeover defense and control resolution, compulsory liquidation and transfers keep their native paths.

**Share negotiations.** While meetings run, open **Corporate Intrigue → Offers** or select an existing corporate holding in the stock window. Use **Buy** or **Sell** to choose a counterparty. A sale from the native stock window also offers a separate immediate private-investor sale. A corporate holder without an eligible representative cannot sign. The issuer need not sign a trade between two other companies.

- Review the quantity and **total in whole dollars** before confirming. Acting on a quote sends an offer. Nothing is reserved or transferred until the other side accepts, at which point the game settles automatically. A counter replaces the price for the same shares and needs fresh acceptance. You can decline, withdraw a sent offer, or let it expire at the end of the second following month.
- Executives see their own inbox and sent offers at the next monthly meeting. They can propose purchases or sales at rounded market value, counter at a different total, accept, decline, withdraw or ignore. Each decision uses their normal monthly action. Executives cannot accept on your behalf.
- Outstanding terms lapse on a signatory's succession, lost eligibility, changes to the holding or issue size, or an unfunded bid. Stop and reload discard all pending terms. **Recent** retains up to twelve factual outcomes per company in the save, including across leadership changes. Executives see the latest four.
- This covers existing share blocks. Negotiating primary issuance, acquisitions, IP, publishing and distribution agreements is outside this feature.

**Plan continuity.** Each executive sets a long-term strategy and a next milestone with a date or trigger. It can also keep lessons about competitors and past decisions. Every meeting starts with that record, the last public minute, current projects, ongoing research and valuations of up to eight of its largest rival holdings, even during trade cooldowns. The executive can keep or revise each part independently, including while holding. Revisions accompany the existing action call and require no extra model calls.

The game supplies the last attempted result and the last six applied actions with dates. Waiting does not push a project or investment out of that history. A rejected order leaves the plan and treasury baseline intact. A queued project still needs to enter production and launch. The model reviews evidence and chooses whether to stay the course; the mod never automatically repeats a move.

- **Research markets:** Compare category recognition, active users, leading products and prices. Each development offer marks a new IP or names its predecessor for a sequel. The preview checks mandatory tools and OS capabilities without making random design choices. Vanilla still makes the final platform selection; a mix lacking a required feature can fail. The reason is reported to Activity and the next briefing. Only opportunities shown in its overview or report are actionable.
- **Inspect portfolio:** Review lifetime units and product profit, active users, the last two closed months of unit sales when available, current projects and expected dates. Subscription counts do not count as additional unit sales. Executives see dollar prices and bounds and submit dollar prices to the cent. A move that leaves the displayed price unchanged is invalid. The executive can change an eligible product's price by up to 20% within 50–150% of its original price. Subscriptions, hardware, traded IP and published deals are excluded from repricing.
- **Inspect stores and investments:** Compare fees, change the company's own store fee, inspect eligible stakes and negotiate against current quotes or pending offers. The executive can also hold and explain why. Its next briefing includes the change in cash since its previous successful turn, including transfers and other spending.

**Operations** in the overview and full report include:

- **Accounts:** Compare signed categories from the last two closed months, including sales, salaries, bills, marketing, investments, loans and transfers. Balance is closing cash. Deals can include funding or IP sales. Salaries include development and research; bills can include taxes. These are net category amounts, not a profit calculation. When closing cash fell, runway assumes that same decline repeats, including financing and one-offs. Active project cost estimates extrapolate the current native daily charge over a month. They are part of payroll. Missing months are unavailable.
- **Release or delay:** Request launch on the next simulation tick after at least one calendar month boundary, or add 1–3 months to the schedule. The game still charges expenses and penalizes incomplete work. Queued projects, hardware, internal software, stores, work deals and projects flagged for printing are protected. A past printing offer can keep that flag set.
- **Promote:** Buy a one-off campaign for an eligible self-published release. The campaign ID and exact product name must agree. Spending is capped at the remaining marketing target, 10% of cash and $1 million. The company pays, the product records the expense and the simulation processes awareness. Active outsourced marketing work is excluded.
- **Research:** On the first day of a month, select an unlocked specialty from the company's software types. Starting a different field discards ongoing research progress. Patent work cannot be replaced. The report estimates monthly research wages. The game handles payroll, completion and any patent application.
- **Appoint:** Rival staffing is modeled through payroll and capacity. The only individual hire is a new lead designer. Between projects, an eligible executive may step down for a qualified, more creative free agent. The signing and a month's salary must fit within 10% of cash. No player bids, protected severance contracts or poaching. An appointment uses the company’s turn. The replacement can act at the next meeting.

A development order uses the game's own project queue. First launches apply the game’s historical technology cutoff before pricing and scheduling. Designer-owned sequels require the original designer to remain in charge. The order uses existing research and respects the company's framework policy. It needs an empty queue, no current project in that category and valid platforms, technology and dependencies. Some opportunities can fail those checks at execution. The game generates features, name, launch price and quality. New IP uses outright sales; sequels retain the predecessor's billing model. Premarketing immediately costs up to 10% of company cash. Production starts as capacity opens, with native expenses and scheduling. Projects remain in the save when you stop Codex.

### Optional decision journal

Before confirming, turn **Record** on to create private plaintext logs in `~/Documents/QoLInc/` (Linux mode `0600`). Recording defaults off. Files rotate every twelve meetings. Each closed meeting records gameplay briefings, consulted reports, supporting offers, public decisions and their game results. Interrupted actors without a result are skipped. Model call counts are attempts, not billing data. `callMs` measures each finished call, including failures; `interruptedCallMs` is elapsed time at interruption. A deferred turn records an allowlisted failure reason or a generic fallback. Journal repricing orders and raw release bounds retain integer cents for replay. No credentials, private reasoning or raw model output are included. Stopping or rewinding does not delete logs.

For optional offline analysis, `node companion/replay.mjs FILE` pairs proposals and receipts. A missing receipt is **unconfirmed**.

Compare a proposal to the next observation for that same lead. Cash changes include other companies’ actions and vanilla simulation. The journal cannot establish causation or calculate what a different decision would have earned. A decision to queue a product or request a release does not establish that it shipped.

**Privacy:** Confirmation allows the mod to send OpenAI the in-game date, rival company names, lead names, traits, creativity, business savvy, cash, treasury changes, fans, store fees, portfolio counts, owned rival stakes and their valuations, active and queued projects, ongoing research, prior minutes, strategy, milestones, lessons and dated action outcomes. The opening overview and inspection tools can send monthly accounts, lead and candidate ages, creativity, salary and hiring costs, capacity, research fields and dates, advertising targets and budgets, project progress, product and project names, estimated project costs, release dates, sales, product profit, prices, user counts, market leaders (including your company), category recognition, store names, owners (including yours), shares and commissions, and eligible stock quotes with issuer/holder names, prices, fans and ownership figures. Negotiating executives also receive buyer and seller names (including yours), offer terms, deadlines and recent trade outcomes. Only game tools are offered. No shell, browser or file tools. The mod never sends a full save. Authentication tokens are used only for the ChatGPT connection. Sign in only on a trusted installation: other full-access mods share the process.

The last 64 public decisions (or the full latest meeting if larger), plans, lessons, outcomes, per-leader minutes, treasury snapshots, meeting date and cooldowns use built-in save types. Loading an earlier save restores its own records. Older saves retain their previous minute and treasury baseline. No private chat transcript or provider credentials are saved.

**Effects persist after stopping or uninstalling.** Changes to existing distribution deals can affect you. Store fees move at most two percentage points per meeting within 5–30%. Executive purchases use the native stock budget and a 6% cash cap. They are limited to 5% per trade, 24% total for outside holdings, and corporate blocks below 25%. Buybacks respect the native minimum float. Rival participants and issuers have a three-month cooldown after settlement. Player purchases reserve outstanding loan payments and may cross 50% or acquire the remaining blocks. Subsidiaries, bankrupt companies and active takeovers are excluded from negotiations. Stale or conflicting orders can be rejected.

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

Run `bash check.sh` with Bash, Node 22.19+ and a .NET SDK, optionally passing the path to `Software Inc_Data/Managed`. This compiles the DLL against the installed assemblies in C# 3 mode and runs offline account, provider, scheduler and native action tests. No game files are distributed or modified.

On Linux, `bash check.sh --patch-test` runs the packaged DLL in an isolated process under the installed game’s Mono using Python 3. It checks mod discovery, native first-launch binding, selective gates, employee allocation guards, car occupancy, stock settlement, research dispatch and removal over two sessions. It does not launch a game or open a save.

On Linux, `bash check.sh --wallet-test` runs separate save, restart, rotation and sign-out processes against a private D-Bus daemon and mock KWallet. It requires dbus-daemon, Python 3, dbus-python and PyGObject. It never uses the desktop wallet.

The Node tools under `companion/` are for synthetic rehearsals, offline tests and journal analysis only. Run `bash check.sh --rehearse --rounds 4` for a scripted trial. The optional `--live-model gpt-6-luna` rehearsal requires its own login, uses your plan immediately on synthetic data and does not use the game keyring.

The bridge test uses a fake provider with eight independent tool loops covering a sequel, product price, store fee, an unaccepted share offer, research, advertising and two holds. A second meeting after a simulated reload checks plan isolation, live project and R&D status, and checkpoint revision. For offline provider and protocol checks run `cd companion && npm ci --ignore-scripts && npm test`. No sign-in or inference is required for tests.

For Corporate Intrigue, open a duplicate sandbox save with multiple digital stores and AI shareholders. Try cancelling confirmation, then run one meeting. Check that a sent offer moves no funds. Counter or withdraw from Offers, and compare any settlement to the exact agreed total. Compare Activity against company details, queued projects, release prices, store cuts and shareholders. Let a queued project enter production and check its date and cash flow. Check any launch or delay against the release calendar, paid advertising against marketing expenses and R&D against its expected date and payroll. If a lead changes, verify that the same eligible company remains in the next meeting and its replacement gets a fresh briefing next month without inherited minutes. Check that a new independent rival joins next month without another confirmation. Try stopping mid-request and advancing a month. Reload and verify history remains, with no automatic requests. After confirming again, check the following month's decisions against the previous plan and current projects. Confirm the duplicate opens without QoLInc. Also open both Development tools together and close them separately.

For Product Manager, keep My Releases and All Releases open with different filters and selections. Expand two markets, compare a rival, sort, search and scroll. Resize the window, hide a column and reopen. Check both Auto patch controls agree. Open **Details** on your own product and a rival, then reopen one to check focus. Cancel a sequel and try products with zero, one and several add-on types. Confirm the original lists are unchanged. Check **Digital distribution** with and without your own store, compare a rival platform and cancel a platform update. Check **Reach** against a single store, then compare **Net fees** with the itemized commission and exclusivity bills across a day change, month rollover and reload. Test closing the manager, changing saves and disabling the mod.

For auto patch, use a duplicate save with two supported products. Enable one, sort the list and switch tabs. Verify that only the checked product gets an update, with the right teams and no tech changes. Save and reload mid-patch. Check that release waits for completed fixes, leaves support running and does not create duplicates. Try opting out during the next update, then load without the mod.

For staff, test in a duplicate save. Protect one cleaner, move a second, then preview and cancel a security hire. Reopen the grid, confirm the hire and check the new guard's room group, hours and next trip. Verify all other groups and protected staff stayed unchanged.

For teams, try six employees at 08:00–16:00 and leave a second team untouched. Sort and scroll the Teams list, check the per-row previews, then move Arrival across midnight. Observe actual desk arrivals for several days, including fast-forward. Check for early carpool passengers and double shifts. Save during the morning commute, reload, then try a transfer, an absence, and switching the feature off. Verify normal attendance resumes on the next commute and the save opens without the mod.
