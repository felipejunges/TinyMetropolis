# TinyMetropolis

A small city-building and production game for the desktop, written in C# with [Avalonia UI](https://avaloniaui.net/).

You lay out roads from the highway, place empty house lots and grow them into towers. Houses level up only when you deliver the products they ask for, and those products come from factories you build and keep running.

> **About the code:** I don't write the code for this project. All of it is written by an AI, [Claude Code](https://claude.com/claude-code) by Anthropic. I describe what I want, test the game and report problems, and Claude writes and changes the code.

## Features

- **Road-based city grid** (48 × 36). Every building must connect by road to the highway. Roads are planned automatically between two clicked tiles, routing around buildings.
- **Houses with 5 levels**: Shack, Cottage, Townhouse, Apartment and Tower. Each upgrade costs money plus a random request of items, and has a cooldown. Higher levels need hospital, police and fire coverage.
- **Utilities**: power plants, water pumps and sewage plants (every building makes as much sewage as the water it uses). They cost a base upkeep plus a price per unit the city actually uses.
- **Services by road distance**: police stations, fire stations, hospitals and schools serve residents up to a range and a capacity; plazas cheer up every house within their road range.
- **Happiness**: each house has a 0–100 happiness score from the services and plazas that reach it; taxes scale with it. You can upgrade them to Improved, Advanced or Elite.
- **Fires**: unprotected houses can catch fire and leave ruins. You can rebuild the ruins, bulldoze them or wait for them to be cleared.
- **10 factory types** that unlock as the city levels up (from Materials and Construction Supplies at level 1 up to Home Appliances at level 29). Each factory has a production queue that you can expand, and it produces either in parallel or in sequence.
- **Warehouse** that stores products and gains capacity when upgraded with special items.
- **City XP and levels** (up to 50), with a cash reward and new factories or items at each level.
- **Finances**: daily ledger by category, a 60-day history chart, loans and investments.
- **Traffic simulation**: cars drive the roads. Intersections can have no control, 4-way stops, 2-way stops or traffic lights with configurable timings.
- **Map overlays** for utilities, police coverage and fire coverage.
- **Game speed** controls: pause, 1x, 3x and 8x.
- **Multiple saved cities**, with offline progress. Time that passes while the game is closed is simulated, and a report is shown when you return.

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- Windows, Linux or macOS

## Build and run

```bash
dotnet run
```

Or build a release:

```bash
dotnet publish -c Release
```

## How to play

| Action | How |
| --- | --- |
| Build a road | Select Road, click the first tile, then click the last one |
| Bulldoze | Drag over the area |
| Cancel | Right-click or `Esc` |
| Inspect / upgrade | Select a building to open it in the **Inspector** tab |
| Traffic control | Select an intersection (a tile where 3 or 4 roads meet) |

Each day passes in 40 real seconds at 1x speed. Residents pay $4 in taxes each, and buildings charge their upkeep every day.

## Save files

Each city is saved to its own file in:

- Linux / macOS: `~/TinyMetropolis/Saves`
- Windows: `C:\Users\<you>\TinyMetropolis\Saves`

Saves are written atomically (a temporary file, then a rename), so a crash never corrupts them.

## Project structure

```
Controls/      Custom-drawn controls: CityView (map), FinanceChart, HouseArt
Models/        Game rules and state
  City.cs        Placement, connectivity, utilities, coverage, daily simulation
  Building*.cs   Building definitions and level tables
  Factories/     One class per factory type, plus the base Factory queue logic
  Catalog/       Materials, products, special items and the factory catalog
  Items/         Item interfaces and resolver
  Finance.cs     Daily ledger and history
  Traffic.cs     Car simulation and intersection control
  Save*.cs       Save data and file management
ViewModels/    MVVM view models (CommunityToolkit.Mvvm)
Views/         Main window (AXAML)
Assets/        Item icons and the app icon
```

## Tech stack

- Avalonia 11.3 (Fluent theme)
- CommunityToolkit.Mvvm 8.2
- .NET 10, C# with nullable reference types enabled
