# Voidwright · Galaxy Lab 0.2

Double-click **Galaxy Lab.cmd** on Windows. The launcher builds the C# project and opens Godot. Wheel zooms around the pointer, right-drag pans, left-click inspects a star. Fit galaxy recentres. Use presets, adjust geometry/cluster/void settings, toggle lanes, region outlines and density overlay, or load and save JSON snapshots. Enter the same settings as a CLI run to reproduce a map. If generation fails the previous map remains visible.

[Game design document](docs/GDD.md) · [Formatted copy](docs/GDD.html)

## From this folder in PowerShell

    .\voidwright.cmd test
    .\voidwright.cmd smoke
    .\voidwright.cmd viewer
    .\voidwright.cmd generate --preset rift --systems 1000 --seed 12345 --out my-map.json
    .\voidwright.cmd inspect --input Reports/example.json
    .\voidwright.cmd validate --shape ellipse --systems 100 --seeds 1000
    .\voidwright.cmd benchmark --module galaxy --systems 1000 --runs 25 --out my-run.json

The CLI and tests only require .NET 10. The viewer uses Godot 4.8 .NET. The local Windows setup uses ../../../Tools/dotnet-10.0.405 and ../../../Tools/Godot_v4.8-stable_mono_win64 with an offline NuGet feed in ../../../Tools/Voidwright-cache/profile/NuGet (and falls back to ../../Tools). If relocating the source separately, install the SDK and put Godot .NET on PATH as godot with its SDK packages available to NuGet. The launcher resolves relative output paths from this folder and overwrites the named output. Omit --out for JSON on standard output. Failures return nonzero.

## Galaxy v2

Settings default to seed 42 (signed 32-bit), 500 systems (1–10000), spacing 12 (1–500), radius 1000 (100–100000), and 4 arms (1–12). Supported shapes are `spiral`, `ellipse`, `barred`, `ring`, `irregular` and `clustered`. Six presets (`classic`, `islands`, `rift`, `bar`, `halo`, `cloud`) configure common layouts and can be overridden by explicit options. Independent seeded cluster and void regions overlay any shape. A bounded rejection sampler enforces spacing and void exclusion using a spatial grid. Dense Prim connects every star and second-nearest links add loops. No maximum lane length. Stellar types, planet counts and ore indices are illustrative. No orbital, economic or civilisation simulation yet. JSON is a v2 snapshot export (with v1 import support), not a playable save.

## Regression workflow

Tests is a dependency-free executable. Run test after changes, then validate both shapes. Validate starts at --seed, reports the first failing seed and checks pairwise separation, bounds, IDs, lane uniqueness, reachability and same-runtime JSON replay. Repeat that seed with generate. Run smoke for Godot integration. The renderer uses the same Galaxy project as Cli. Version deliberate generation changes and review the known coordinate fixture.

Reports contains initial runs for seeds 42–1041 per shape, a 100-star snapshot and Release timings. Benchmark uses five warmups and repeats one seed. Compare median, nearest-rank p95, current-thread managed allocations and raw samples on the same machine. Excludes startup, validation, JSON and drawing. Timing is diagnostic, not a CI threshold. Both routing and independent spacing validation are quadratic. Use small maps for large sweeps. The lab generates synchronously, so large maps may pause briefly.


## GitHub Actions

[Voidwright CI](https://github.com/IROverRated/Voidwright/actions/workflows/ci.yml) runs on pushes to main and pull requests. Use **Run workflow** to repeat a measurement manually. Two Windows runners isolate the headless Godot smoke test from the Release CLI and regression suite.

Each successful galaxy job checks seeds 42–1041 for both shapes and measures spiral generation at 100, 1,000 and 10,000 systems with seed 42. Open the run summary for timings and allocations. Download **galaxy-results** within 30 days for the two validation reports and three raw benchmark files. Hosted CPU performance varies. Investigate timing changes on the same machine before treating them as regressions.
