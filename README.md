# poe-two-planner
[![Line coverage](https://modmynitro.github.io/poe-two-planner/coverage/badge_linecoverage.svg)](https://modmynitro.github.io/poe-two-planner/coverage/)
[![Branch coverage](https://modmynitro.github.io/poe-two-planner/coverage/badge_branchcoverage.svg)](https://modmynitro.github.io/poe-two-planner/coverage/)

Simple POE2 skill planner with sync.

A Blazor WebAssembly passive tree planner for Path of Exile 2. It reads and writes the game's own
Build Planner format (`*.build`, JSON). That is the format Mobalytics' "Build Planner Export" produces.

## Features
- Import a `.build` file, or paste its JSON. Passives, ascendancy, weapon sets, level ranges and notes are shown.
- Edit the tree. Click a node to allocate the shortest path to it. Click an allocated node to remove it and everything that depends on it. Hovering shows what a click would change.
- Export a `.build` file again. Skills, inventory hints, notes and unknown fields are kept unchanged.
  Put the file in `Documents/My Games/Path of Exile 2/BuildPlanner` to use it in game.
- Character sync: paste your character's passive tree link (or character JSON from the PoE API) to compare it with
  the plan. The planner shows what is left to take, in order, what to refund, and nodes in a different weapon set,
  both in a list and on the tree.
- Nodes are drawn with the in-game icons and frames: dimmed when unallocated, bright when allocated.
- Search nodes by name or stat. The current build is kept in the browser between visits.

## Run
```sh
dotnet run --project src/PoeTwoPlanner.Web
dotnet test
```

## Code coverage
Every push to `main` measures coverage. The summary is shown on the workflow run's page, and the full report is
published at <https://modmynitro.github.io/poe-two-planner/coverage/> (also kept as the run's `coverage-report`
artifact). To make the same report locally:
```sh
dotnet test PoeTwoPlanner.slnx --settings coverage.runsettings --collect "XPlat Code Coverage" --results-directory coverage-results
dotnet tool restore
dotnet reportgenerator -reports:'coverage-results/*/coverage.cobertura.xml' -targetdir:coverage -reporttypes:Html
```
Then open `coverage/index.html`. Generated code is left out. The Razor components are tested with
[bUnit](https://bunit.dev), with the page's JavaScript mocked; the pan/zoom script itself is checked in a browser.

## Hosting
Every push to `main` runs the tests and publishes the app to GitHub Pages
(`.github/workflows/pages.yml`), at `https://<owner>.github.io/<repository>/`. Pages has to be turned on once:
Settings → Pages → Source: "GitHub Actions". On narrow screens the tree sits above the controls; pinch to zoom.

## Layout
- `src/PoeTwoPlanner.Core`: tree loading, `.build` (de)serialization, allocation rules. No UI.
- `src/PoeTwoPlanner.Web`: Blazor WASM app. The tree is drawn as SVG; pan and zoom live in `wwwroot/js/treeView.js`.
- `tests/PoeTwoPlanner.Core.Tests`: xUnit tests against the real tree data.

## Tree data
`src/PoeTwoPlanner.Web/wwwroot/data/tree.json` and the sprite sheets in `wwwroot/data/assets/` come from GGG's official export,
[grindinggear/poe2-skilltree-export](https://github.com/grindinggear/poe2-skilltree-export).
To update it, run `tools/update-tree.sh [tag-or-branch]`.

Format references: https://www.pathofexile.com/developer/docs/game (Build Planner section) and
https://www.pathofexile.com/developer/docs/reference ("Passive Skill Tree URLs", version 7, and the Character type).

Logging in with a PoE account to fetch the character directly is not built yet. It needs an OAuth app registered
with GGG; the `CharacterJsonReader` already reads the API's character format, so the login only has to fetch it.
