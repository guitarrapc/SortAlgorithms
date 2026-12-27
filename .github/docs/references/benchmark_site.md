# Benchmark Site Reference

How CI benchmark results reach the README and the benchmark site. [specs/benchmark_results.md](../specs/benchmark_results.md) defines the published figures and the reasons for them.

## Flow

```text
Benchmark workflow (workflow_dispatch, benchmark = "*")
  benchmark       BenchmarkDotNet -> *-report-github.md + *-report-full-compressed.json (artifact)
  update-readme   BenchmarkData.cs convert -> run.json
                  UpdateBenchmarkReadme.cs -> README.md + .github/images/benchmark/pareto-{light,dark}.svg
  publish-data    BenchmarkData.cs convert -> benchmark-data:runs/<id>.json
                  BenchmarkData.cs index   -> benchmark-data:index.json, history.json
  deploy-site     pages.yaml: site/ from main + data from benchmark-data -> GitHub Pages

Benchmark Site workflow (pages.yaml) also runs on pushes to main that touch site/.
```

A filtered run (any value other than `*`) updates neither the README nor the data branch. Its results cover only some classes and are not comparable to a full run.

## One-time Setup

1. In the repository settings, set **Pages → Build and deployment → Source** to **GitHub Actions**.
2. Run the Benchmark workflow with all benchmarks. The first `publish-data` creates the orphan branch `benchmark-data` and imports earlier runs from the README history with `import-readme`.

Until `benchmark-data` exists, `pages.yaml` deploys the site without data, and the site shows a "no data" message.

## Running The Benchmark

```powershell
./scripts/run-benchmark.ps1                  # full run on main
./scripts/run-benchmark.ps1 -Wait            # also wait for the README, data, and site jobs
./scripts/run-benchmark.ps1 -RunId <id>      # continue with a run that is already re-running
```

GitHub-hosted runners come with several CPU models, and runners of one model differ in AVX-512. The workflow's `Check runner CPU` step fails within a minute on any model other than the pinned one, and on a runner of that model without the `avx512f` flag; `Program.cs` repeats both checks. The script reads that runner's CPU from the step's annotation and re-runs the failed jobs until the check passes. On 2026-11-22 the pinned CPU came on the 20th attempt, and 14 of the 19 misses were Xeon 6975P-C.

## Scripts

Both scripts are file-based apps. Run them from the repository root.

```powershell
# BenchmarkDotNet JSON -> one run file
dotnet run --file .github/scripts/BenchmarkData.cs -- convert --artifacts BenchmarkDotNet.Artifacts/results --repo . --out out/run.json [--run-url <url>] [--commit <sha>]

# README sections in git history -> one run file per past run
dotnet run --file .github/scripts/BenchmarkData.cs -- import-readme --repo . --out-dir out/data/runs

# runs/*.json -> index.json + history.json
dotnet run --file .github/scripts/BenchmarkData.cs -- index --data out/data

# README summary + SVG charts (no BenchmarkDotNet tables)
dotnet run --file .github/scripts/UpdateBenchmarkReadme.cs -- README.md <run-url> --run out/run.json --image-dir .github/images/benchmark --site-url https://guitarrapc.github.io/SortAlgorithms/
```

`convert` reads only benchmarks that have `Size` and `Pattern` parameters. It maps each benchmark method to an algorithm type through the `SortAlgorithm.Algorithms.<Type>.` call in the method body. It then reads Family, Stable, In-place, Best case, Average case, and Worst case from that type's Performance Characteristics.

## Benchmark Class Requirements

- `[Params]` on `Size` and on `Pattern` (the six `DataPattern` values used everywhere). Only `ScalingBenchmark` leaves out single cases, as described below.
- One method per algorithm that calls `SortAlgorithm.Algorithms.<Type>.Sort(...)` directly, so the converter can find the documentation.
- A `DotnetSort` method that calls `_buffers.Next().AsSpan().Sort()`. It is the cross-class reference.
- Algorithms that are not quadratic should be measured up to 8192, so that they enter the largest league.
- An algorithm that is not quadratic on any of the six patterns also gets a method in `ScalingBenchmark`, which measures 16384 to 1048576. Before adding one, time a single sort of each pattern at 2^20 elements: a pattern whose time grows about 16-fold per 4-fold size is quadratic, and the algorithm stays out.
- `SimdQuickSort` is the exception. It is quadratic on SingleElementMoved, Sorted, Reversed, and ManyDuplicates, so `ScalingBenchmark.Measures` keeps only its Random and PipeOrgan cases, and a filter in `Program.cs` drops the others before BenchmarkDotNet runs them. To measure another algorithm on some of the patterns, extend `Measures`. Do not split it into a class of its own: the class name is the category, so the site would show the sizes twice.
- `ScalingBenchmark` overrides the job with `[InvocationCount(SortBuffers.LargeInvocationsPerIteration)]` and builds its pool with the same count. A pool of 64 inputs at 2^20 elements would hold 512 MB, and one sort already takes milliseconds.
- `ScalingBenchmark` marks no method `Baseline = true` and has no `[RankColumn]`. Both make the BenchmarkDotNet summary of a class grow with about the cube of its case count; at 2,136 cases they cost 52 minutes. The converter finds the reference by its method name, so the run file does not need them.
- Its sizes start above every other class, so no league or Explorer table ranks the same algorithm twice at one size.
- Every algorithm also gets a method in `SmallBenchmark`, which measures 64 elements. The class overrides the job with `[InvocationCount(SortBuffers.SmallInvocationsPerIteration)]` and builds its pool with the same count, and it has no baseline and no rank column, as `ScalingBenchmark`.

## Data Files

`runs/<id>.json` (schema 1). `id` is `yyyyMMddTHHmmZ-<short sha>`. Runs imported from README history use the suffix `readme`.

| Field | Meaning |
|---|---|
| `source` | `ci` or `readme` |
| `timestamp`, `commit`, `runUrl` | When the run was converted, the benchmarked commit (null for imports), and the workflow run |
| `reference` | Name of the reference method (`DotnetSort`) |
| `environment` | `cpu` (processor and clock), `cores`, `os`, `runtime` (with the JIT and its x86-64 level, such as `X64 RyuJIT x86-64-v4`), `sdk`, `benchmarkDotNet`. `convert` takes the clock and the runtime from the class's `*-report-github.md`, because the JSON report has neither. |
| `algorithms.<method>` | `type`, `file`, `family`, `stable`, `inPlace`, `best`, `average`, `worst`; `reference: true` for the reference |
| `cases[]` | `category`, `method`, `size`, `pattern`, `mean`, `median`, `stdDev`, `error`, `n`, `allocated`, `measurements[]` (ns per sort for each WorkloadActual iteration) |

`index.json` lists runs in time order with `id`, `source`, `timestamp`, `commit`, `runUrl`, `cpu`, `isa`, `file`, and `cases`. `isa` is the x86-64 level from `environment.runtime` (`x86-64-v4` has AVX-512), or null when the runtime does not name one. `latest` names the newest run. `history.json` maps `category|method|size|pattern` to rows of `[runIndex, mean, error, stdDev]`. `runIndex` refers to `index.json` `runs`. `history.json` grows with every run, by about 50 KB per run at the current case count.

## Site Code

`site/` is plain HTML and ES modules with no build step. d3 7.9.0 loads from cdnjs with an SRI hash.

| File | Role |
|---|---|
| `index.html`, `assets/style.css` | Shell, header, run picker, tabs; color tokens for light and dark |
| `assets/app.js` | Hash router (`#view?param=…`) and run loading |
| `assets/lib.js` | Data access, formatting, CPU-model grouping, anchor correction, layout helpers (`intro`, `foldFilters`, `chartWidth`, `narrow`), chart helpers |
| `assets/views/*.js` | One module per view; each exports `render(root, context)` |

Views keep their state in the hash, so a view can be linked with its filters. A URL without a view opens the first entry of `VIEWS` in `app.js`, which is Leagues.

`machineOf` in `lib.js` names a run's machine: the CPU model from `cpuModel` and, when `index.json` has it, the instruction set from `isa` ("EPYC 9V74 · AVX-512"). History colors points, draws rules, and computes changes by machine, so a runner without AVX-512 starts a line of its own. Its `y=ref` value divides by the reference of the same run, class, size, and pattern, and combines the relative errors of both measurements. A machine change that finds no free label row within four rows keeps its rule without a label.

Leagues drops the `Distribution` class (`KEYED` in `lib.js`) with `cmp=1`; a `Small` or `Scaling` row counts as the class of its algorithm. Stability does the same for its Highlight and per-iteration category, so they work at the sizes only those classes measure. `placeLabels` in `lib.js` labels the frontier of Stability and Patterns. It puts each label where it covers the fewest other labels, step-line segments, and dots.

Patterns divides each row's time on Random by the `DotnetSort` of its own class, so it needs no drift correction. The frontier walks the points by x and keeps each one whose x × y is below every point before it. Its line keeps each point's x × y up to the next point's x, then drops to that point. The URL keeps `y`, `c`, `cmp`, and `m` (the selected `category|method`). The matrix sits in a `.tbox`. On phones it hides the class, `Random vs DotnetSort`, and `Geomean` columns and shows a Sort by select, so five pattern columns fit 320px. Above phone width the table takes the box width up to `52rem`, and the name column takes what the ratio columns leave and ends in an ellipsis; up to 760px the ratio columns narrow to 44px, so the table fits 601px. A cell shows at most five characters (`<.001` below 0.001), and its title has the full ratio. The cell color mixes `--dv-lo` or `--dv-hi` into `--dv-mid` by |log₁₀ ratio|, with full color at 32 times. From 85%, a cell changes its ink color, separately for light and dark mode.

Phones break at 600px (`narrow()` in `lib.js` matches the CSS), and tablets at 900px, where tables switch to short dates and CPU models and Explorer rows become cards.

Text sizes come from the `--fs-*` tokens at the top of `style.css`, so a role has one size on every view: `xs` 11px for field labels, table headers, tags, chart text, and compact figures; `sm` 12px for notes, legends, tooltips, and table text; `md` 13px for controls; `base` 14px for body text, the lead and the text behind "How to read this", and tabs; then 16, 18, and 20px for `h3`, the site title, and `h2`. On phones selects and search fields use `field` (16px), because iOS Safari zooms the page into a smaller field when it takes focus. `2xs` (10px) is only for the phone matrices, whose columns are sized to fit 320px. Scripts set no font size: SVG text inherits `xs`, so a label measured with `getComputedTextLength` follows the token. History estimates a machine label at 6.4px per character in 13px rows, about 1.17 times the measured width at 11px.

All text, figures included, uses one font: `--font` lists the platform UI fonts (SF, Segoe UI, Noto Sans, Roboto), and the site loads no font file. Fonts named in the stack that the site did not load, such as Inter or JetBrains Mono before, showed only where a viewer had installed them; elsewhere text and figures fell back to two different fonts. `system-ui` is left out because Windows in a CJK locale maps it to a CJK UI font. `body` sets `font-variant-numeric: tabular-nums`, so figures line up without a monospaced font. The `font` shorthand resets that property, so rules below `body` set only size, weight, or line height; form controls take `font: inherit`, and SVG text names `--font` itself because d3 axes put `font-family="sans-serif"` on their group. Chart text uses `--muted`: `--v-muted` is for marks, and as 11px text on the light panel it reached only 3.6:1.

On a phone the first screen must reach the content. `intro` also writes the lead sentence as the first paragraph of "How to read this", and CSS shows one copy or the other at 600px. Each view calls `foldFilters` on its first panel after writing its HTML. It moves the panel's top-level `.filters` into a `.fbar`, which takes no box above phone width (`display: contents`), so the desktop layout is unchanged. On a phone the bar is an Options button that lists the current choices: the selected option of each select, the pressed button of each `.seg`, each checked box, and the search text. A `data-sum` on a label replaces a checked box's text, and an empty one leaves an action out, such as Compare's Add algorithm and Quick pick. The line follows `change` and `input` events and, through a `MutationObserver`, pressed buttons and selects that a view writes again. A note or legend with the `after-sm` class moves after the content on a phone, and a `.tbox` after it stays last. Check the first screen at 375 × 553, the size of Safari on an iPhone SE with its bars shown.

The `Scaling` category is the `ScalingBenchmark` class and the `Small` category the `SmallBenchmark` class. `lib.js` names them `SCALING` and `SMALL`; `isExtra` tells them from the other classes, and `homeOf` gives the class an algorithm belongs to. Compare chooses an algorithm by its own class and extends its line with the points of both, dividing those by the `DotnetSort` of the class that measured them. Leagues adds the sizes only they measure and opens on `defaultLeague`, the largest size two classes share; Explorer and Stability open on that size too. An algorithm that lacks a pattern at a size has rows in Explorer and Stability and points in Compare for the patterns it has. Leagues does not rank it and names it in the note below the list. Patterns leaves its geometric mean, best, and worst empty, so it appears in the chart only for a single pattern that it has. Leagues and Explorer label their rows with the class of the algorithm. Complexity leaves `Small` out, because a class needs two sizes for a slope.

Compare and Complexity pick the line nearest the pointer with `nearestLine` in `lib.js`, within `pickRadius` (wider for touch). A line under a mouse is the focused one; a finger does not hover, so a tap acts through the click: it pins the line in Compare and selects the pattern in Complexity. The focused series is moved to the end of its SVG so that it draws above the others. `chartDialog` opens a chart at the size of the screen and draws it again when the dialog changes size. The dialog takes the focus itself (`tabIndex = -1`), so the close button does not open with a focus ring. A modal dialog sits in the top layer above every `z-index`, so the tooltip element moves into the dialog while it is open. The first drawing runs right after `showModal`, because a `ResizeObserver` reports only on the next rendered frame. `app.js` closes the dialog when the route changes.

The Complexity matrix keeps the selected row in view by scrolling its own box. `td.l` is sticky, which makes its `offsetParent` the page, so the row position comes from `getBoundingClientRect`, not `offsetTop`.

Compare keeps its choice in the URL: `a` lists the eight color slots in order, with an empty entry for a free slot, so that removing an algorithm does not repaint the others; `a=-` means no algorithm. `y` selects the y value and `ys=one` the shared y axis. Complexity links to `#compare?add=<category>|<method>`, which adds that algorithm to the default set. The values table under the charts sits in a `.scroll` box, not a `.tbox`: with up to ten size columns it cannot fit a phone, so it scrolls sideways and keeps the algorithm column sticky. Seven tabs do not fit a phone, so the tab row scrolls. `app.js` centers the current tab and fades an end that hides tabs (`more-l`, `more-r`).

Tables that end a view (Explorer, History) sit in a `.tbox` that grows with the table, so the page scrolls instead of a nested box, and their header sticks below the tabs. A box with `overflow: auto` would become the scroll container and stop that header from sticking to the page, so `.tbox` uses `overflow: clip`, which clips without scrolling. Its table must therefore fit at every width; check that at 320, 601, and 901px. Only the Complexity matrix keeps a fixed-height scroll box, because its detail panel sits below it and must stay near the cell that selects it. A `.panel` sizes its column `minmax(0, 1fr)` so that a wide child, such as a select as wide as its longest option, cannot widen the panel past the screen. In mobile emulation the layout viewport grows with an overflowing page, so `scrollWidth > innerWidth` does not detect the overflow; compare element edges with the emulated width instead. Charts are drawn at the pixel width of their container (`chartWidth`), so a view that draws an SVG registers its drawing function with `context.onResize`; `app.js` calls it when the content width changes. Explorer and Leagues are HTML and reflow with CSS alone. On phones a League row keeps a fixed-width right column, because each row is its own grid: an `auto` column sized to the row's text would give every row, and the axis row, a different bar width. A sticky header inside a view uses `top: var(--tabs-h)`; `app.js` sets that variable to the height of the sticky tabs whenever it renders them, because a `ResizeObserver` reports only on the next rendered frame. Tooltips also open on tap, because touch screens have no hover.

## Local Preview

The site fetches JSON, so opening `index.html` from the file system does not work. Build a data directory and serve `site/` with `data/` beside it:

```powershell
dotnet run -c Release --project src/SortAlgorithm.Benchmark/SortAlgorithm.Benchmark.csproj -- --filter "*TreeBenchmark*"
dotnet run --file .github/scripts/BenchmarkData.cs -- import-readme --repo . --out-dir site/data/runs
dotnet run --file .github/scripts/BenchmarkData.cs -- convert --artifacts BenchmarkDotNet.Artifacts/results --repo . --out site/data/runs/local.json
dotnet run --file .github/scripts/BenchmarkData.cs -- index --data site/data
```

Then serve `site/` with any static file server. `site/data/` is ignored by git.
