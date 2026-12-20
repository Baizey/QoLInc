# QoLInc development policy

- **Data — Compatible.** Existing game saves must remain usable with and without the mod. Never require mod-defined types to load a save.
- **Contracts — Breakable.** Internal mod interfaces can change without a transition.
- **Behaviour — Breakable.** Experimental features can change. Keep vanilla behaviour for teams that have not opted in.

Target Software Inc.'s Steam Workshop source compiler (C# 3). Do not commit or distribute game files, assemblies, saves, or local settings. Do not publish to the Workshop as part of a repository change.
