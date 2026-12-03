# TinyMetropolis

City-building game in Avalonia (.NET 10, CommunityToolkit.Mvvm), ported from the "PhilCity" code.

## Build & check
- `dotnet build` — there are no automated tests.
- The folder is **not a git repository**: there is no history to fall back on, so be careful with large edits.

## PhilCity port
- Items, rules and constants come from PhilCity, translated to English. Comments mark the origin, e.g. `(PhilCity: Produto)`.
- Item codes (`Models/Catalog/*`) are English names and are written to save files: renaming a code breaks existing saves.
- Item images live in `Assets/Images/Items/{Code}.png` and are loaded (cached) by `ViewModels/ItemImages.cs`. A new item needs an image named exactly after its code.

## Simulation
- After changing buildings or levels, call `City.Recompute()`: it refreshes road connectivity, power/water/sewage and police/fire/hospital/school coverage. The UI reads only these computed values.
- Sewage works like water: every building's `SewageUse` = its `WaterUse`; sewage plants (need power) treat it, untreated buildings stop. `City.SewageGraceUntil` (saved) waives this for 10 days in new cities and from the first load of older saves.
- Police/fire/hospital/school coverage is capacity-based (hospital = `Health*`, school = `Education*` flags/overlays; schools are optional and only add happiness): each house uses station capacity equal to its residents (`HouseLevels.ServiceLoad`); stations serve houses ring by ring, nearest first, by road distance. When a ring doesn't fit, the station is full and its reach shrinks (`EffectiveRange`). Logic: `City.AssignService`; tuning: `FacilityLevels.Capacity`. House coverage flags (`PoliceCovered`, `PoliceBy`, `PoliceOverloaded`, …) come from this assignment, not from road distance alone.

- Happiness (0–100 per house, `City.HappinessOf` / `HappinessFactors`, tuning in `Happiness`): base + points for police/fire/hospital coverage, school, plaza nearby, minus sickness. House tax = residents × `TaxPerResident` × `Happiness.TaxMultiplier` (0.5–1.5); there are no other tax modifiers. Plazas reach houses by road like stations but have no capacity (`PlazaDistance`).
- Disease (`City.SpreadDisease`, daily, skipped offline): houses without hospital coverage may fall sick (`Building.SickUntil`: no taxes, no upgrades) and infect uncovered houses nearby; hospital coverage cures at once (in `Recompute`).
- Auto-build (`City.RunAutoBuild`, "🤖 Auto-build" screen): per-material stock targets (`City.AutoBuildItems` = `Materials.All`); to make = target − warehouse − factory queues (ready items count). Runs every tick when enabled, including offline catch-up, so keep it cheap. Targets are saved (`SaveData.AutoBuildTargets`).

## UI layout
- Almost all UI is in `Views/MainWindow.axaml` and `ViewModels/MainWindowViewModel.cs` (the small item view models live in that file too).
- The map is drawn in code in `Controls/CityView.cs`, not XAML.
- Dark theme: on disabled buttons, use strong solid colors for warnings (e.g. `#FF4D3D`, semi-bold) — faded colors are hard to read.

## Deploy (Linux Mint)
- `deploy/linux-mint/install-local.sh` publishes self-contained (linux-x64) and installs to `~/.local/opt/tinymetropolis/publish`, with a menu launcher and an optional `systemd --user` service. `uninstall-local.sh` removes them. Based on PhilCity's `deploy/linux-mint`.
- Saves live in `~/TinyMetropolis/Saves`, outside the install folder, so reinstalling/uninstalling keeps them.
- UI preferences (e.g. the inspector's factory info open/folded) live in `~/TinyMetropolis/settings.json` (`Models/AppSettings.cs`), shared by all cities.
- Single instance: `SingleInstance.cs` holds an OS lock on `~/TinyMetropolis/app.lock` for the whole run; a second copy only shows an "already running" window and exits with code 0 (non-zero would make the `Restart=on-failure` service loop).
