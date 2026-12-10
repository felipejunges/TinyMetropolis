# TinyMetropolis

City-building game in Avalonia (.NET 10, CommunityToolkit.Mvvm), ported from the "PhilCity" code.

## Build & check
- `dotnet build` — there are no automated tests.
- The folder is a git repository; commit before large edits so there is something to fall back on.

## PhilCity port
- Items, rules and constants come from PhilCity, translated to English. Comments mark the origin, e.g. `(PhilCity: Produto)`.
- Item codes (`Models/Catalog/*`) are English names and are written to save files: renaming a code breaks existing saves.
- Item images live in `Assets/Images/Items/{Code}.png` and are loaded (cached) by `ViewModels/ItemImages.cs`. A new item needs an image named exactly after its code.

## Simulation
- After changing buildings or levels, call `City.Recompute()`: it refreshes road connectivity, power/water/sewage and police/fire/hospital/school coverage. The UI reads only these computed values.
- Sewage works like water: every building's `SewageUse` = its `WaterUse`; sewage plants (need power) treat it, untreated buildings stop. `City.SewageGraceUntil` (saved) waives this for 10 days in new cities and from the first load of older saves.
- Services (police, fire, hospital, school, plaza) are one table: `Models/Services.cs` (`ServiceKind`, `Services.All`). Each entry sets the station type, overlay, texts, `HasCapacity`, `RequiredFromLevel` and happiness points; Recompute, upgrade checks, happiness, inspector text, overlays, build menu and finances all loop over it. Per building, coverage is `b.Coverage(kind)` / `b.IsCovered(kind)`; per road tile, `City.ServiceDistance(kind)` / `ServiceReach(kind)`. A new service = a `BuildingType`, its `Defs` entry, an `OverlayMode` (+ overlay ComboBox item), a `Services.All` entry and its map art in `CityView`.
- Capacity services: each house uses station capacity equal to its residents (`HouseLevels.ServiceLoad`); stations serve houses ring by ring, nearest first, by road distance. When a ring doesn't fit, the station is full and its reach shrinks (`EffectiveRange`). Logic: `City.AssignService`; tuning: `FacilityLevels.Capacity`. `Covered`/`By`/`Overloaded` come from this assignment, not from road distance alone. Services without capacity (plazas) reach every house in range.

- Happiness (0–100 per house, `City.HappinessOf` / `HappinessFactors`): `Happiness.Base` (50) + each service's `CoveredPoints`/`MissingPoints` + `Happiness.Sick`; all services covered = exactly 100 (keep it so when changing points). House tax = residents × `TaxPerResident` × `Happiness.TaxMultiplier` (0.5–1.5) × `TaxEfficiency.Multiplier(Population)` (city size: 1 up to 2,000 residents, then falling, floor 0.4); there are no other tax modifiers.
- Late-game balance (`Models/BuildingDefs.cs`): costs must grow with population, not just building count. Capacity stations cost base upkeep + `ServiceCosts.PerResidentServed` × `ServiceLoad` (in `Building.UsageCost`, like utilities); Apartment/Tower upgrades are steep (`HouseLevels.UpgradeCost`). Upgraded utilities/stations cost more per unit than level 1: `FacilityLevels.UpkeepMult` grows faster than output/capacity, and `UsageRateMult` raises the per-MW/kL/resident price (`Building.UsageRate`); level 1 = base values.
- XP (`City.AddXp`) comes only from house upgrades (25 × new level, incl. building on the lot) and service stations (`Services.ForStation`: +5 to build, 20 × new level to upgrade). Producing, sending to the warehouse, delivery orders, factories, utilities, warehouse upgrades and queue slots give none. Level curve: `City.XpForLevel`.
- Disease (`City.SpreadDisease`, daily, skipped offline): houses without hospital coverage may fall sick (`Building.SickUntil`: no taxes, no upgrades) and infect uncovered houses nearby; hospital coverage cures at once (in `Recompute`).
- Daily delivery order (`Models/City.Orders.cs`, tuning in `OrderRules` in `Models/DailyOrder.cs`): runs on the **computer's real clock**, not game time, and also while paused. From 12:00 to 20:00 one order per calendar day; a truck drives from the highway to the warehouse (`TrafficSim.SpawnHighwayTruck`). Manual delivery only (game open, warehouse operational): cash ×1.75 market value + streak bonus (+10%/day, max +50%), 1 random expansion item (always), 25% special item, +1 `Trophies` (use TBD). Missed = streak reset, no penalty. Refused (player choice) = nothing lost: the streak chain continues through that day without growing (`TryRefuseOrder`). Order, streak and trophies are saved per city. Shared item picker with house requests: `City.PickItems`.
- Overtime / Rush (`Models/City.Overtime.cs`, tuning in `OvertimeRules` in `Models/Overtime.cs`): a city-wide 👷 pool (max 10, +1/h on the **real clock, UTC**; refills while full are lost) spent to finish a *producing* slot at once (`TryRush`). Cost 2–20 by PhilCity minutes **left** (tier table × `PointsPerTier` = 2; Electrical components, 420 min, is the 20; above 120 min left the cost exceeds the pool, so it can't be rushed yet). After a rush the factory rests (`Building.RushReadyAtUtc`, 15 min real time per point). Manual only: auto-build never rushes. Pool, timer and per-factory rest are saved; older saves start full.
- Items that can't be produced (`SpecialItem`): warehouse specials (`Catalog/Specials.cs`: Drain, Lock, Camera) drop by chance (house evolution, delivery order, Christmas); expansion items (`Catalog/Expansions.cs`: Blade, Exhaust, Wheel) come only from delivered daily orders, always `OrderRules.ExpansionItemsPerOrder` (1), picked at random.
- Warehouse upgrades (`WarehouseLevels` in `Models/BuildingDefs.cs`): +10 capacity per level (40 at Lv 1; saves before version 11 had +20 and are converted on load, same capacity), $500 × (level − 1), plus special items by the capacity reached: 1 of each up to 100, 2 for 101–150, 3 for 151–200, +1 per 50 more (`SpecialItemsPerUpgrade`).
- Land (`Models/City.Land.cs`, tuning in `LandRules` in `Models/Land.cs`): the map is cut into 12×12 plots (20×15). A new city owns a 3×3 block around the highway; the "Expand land" tool buys a plot next to owned land for 2 of each expansion item. Building and road routing (`CheckPlacement`, `PlanRoad`) only use owned tiles. Owned plots are saved (`SaveData.OwnedLand`); older saves get the starting block plus every plot they already built on.
- Auto-build (`City.RunAutoBuild`, "🤖 Auto-build" screen): per-material stock targets (`City.AutoBuildItems` = `Materials.All`); to make = target − warehouse − factory queues (ready items count). Runs every tick when enabled, including offline catch-up, so keep it cheap. Targets are saved (`SaveData.AutoBuildTargets`).

## UI layout
- Almost all UI is in `Views/MainWindow.axaml` and `ViewModels/MainWindowViewModel.cs` (the small item view models live in that file too).
- The map is drawn in code in `Controls/CityView.cs`, not XAML.
- Full-window screens (finances, delivery order, auto-build **F5**, warehouse **F6**) are overlays in `MainWindow.axaml`; opening one closes the others (`CloseScreens`). Esc (`CancelTool`) closes a dialog first, then the open screen. Shortcuts: `HandleShortcut`, wired in `MainWindow.axaml.cs` with `handledEventsToo` so focused inputs don't swallow them.
- Dark theme: on disabled buttons, use strong solid colors for warnings (e.g. `#FF4D3D`, semi-bold) — faded colors are hard to read.

## Deploy (Linux Mint)
- `deploy/linux-mint/install-local.sh` publishes self-contained (linux-x64) and installs to `~/.local/opt/tinymetropolis/publish`, with a menu launcher and an optional `systemd --user` service. `uninstall-local.sh` removes them. Based on PhilCity's `deploy/linux-mint`.
- Saves live in `~/TinyMetropolis/Saves`, outside the install folder, so reinstalling/uninstalling keeps them.
- UI preferences (e.g. the inspector's factory info open/folded) live in `~/TinyMetropolis/settings.json` (`Models/AppSettings.cs`), shared by all cities.
- Single instance: `SingleInstance.cs` holds an OS lock on `~/TinyMetropolis/app.lock` for the whole run; a second copy only shows an "already running" window and exits with code 0 (non-zero would make the `Restart=on-failure` service loop).
