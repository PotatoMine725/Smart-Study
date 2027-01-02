# Programming Lessons — C# / WPF / EF Core

> Distilled 2026-05-21 from real bugs, refactors, and reviews shipped on this codebase.

## C# language

### Prefer instance + interface over `static class` for any logic with > 1 caller
A `static class` cannot be injected and cannot be mocked. In M1→M4.6 the entire `DecisionEngine` / `WorkloadService` / `SmartParser` / `StreakManager` family was static — making them untestable. Lesson: even for "obvious utility" code, if the function depends on state (`DateTime.Now`, a `WeightConfig`, a DB context), wrap it in an instance + interface from day one. Static helpers should only hold pure stateless pure functions.

### Use `DateTime.Now` through an `IClock`
Every direct `DateTime.Now` call in domain code is a hidden non-determinism. Introduce `IClock { DateTime Now { get; } }` with `SystemClock` for production and `FakeClock` for tests. This unlocked the entire urgency-rule chain test suite.

### Tuple returns are fine for small adapter boundaries
`(int Minutes, bool IsML)` from `StudyTimePredictorService.Predict` is a clean two-value return. Don't reach for a class until you have ≥ 3 fields or need behavior.

### Nullable reference types catch real bugs but require discipline
The project has `nullable enable`. Most pre-existing warnings are about pre-`enable` code. New code should resolve `?` correctly and not chase warnings into the codebase.

### `Uri.ToString()` mutates user-typed strings
`new Uri("https://example.com").ToString()` returns `"https://example.com/"`. Storing this loses what the user typed. **Use `uri.OriginalString` when persisting user-facing values.** This was the actual fix in `QuanLyTaskViewModel.AddLink()`.

### `Random(seed)` for reproducible test data
`DbSeedTests` uses `new Random(42)` so the same 180 synthetic logs are produced every run. Gaussian-style noise via `(rng.NextSingle() - 0.5f) * 0.3f` gives ±15% variation without external dependencies. Reproducible tests are debuggable; non-deterministic ones rot.

### The two-argument `double.TryParse` allows thousands separators — it fails *open*, not closed
`double.TryParse(s, out v)` implies `NumberStyles.Float | NumberStyles.AllowThousands` against `CurrentCulture`. Measured on .NET 10 under `en-US`: `"4,5"` parses **`true`/`45`** and `"4,500"` parses **`true`/`4500`**. So a value written on a `vi-VN` machine does not fail over to your default on an `en-US` one — it silently becomes an order of magnitude larger. This is live in `WorkloadServiceImpl.GetCapacity` (WP-5.2 owns the fix). **When parsing a persisted number, always pass explicit `NumberStyles.Float` and an explicit culture**; `NumberStyles.Float` excludes `AllowThousands`, so `"4,5"` correctly returns `false` under invariant and `en-US`, and `true`/`4.5` under `vi-VN`.

### `ToString("dd/MM/yyyy")` renders `/` as the *culture's* date separator, not a slash
The `/` in a custom date format is a placeholder, so the rendered string changes with `CurrentCulture`. A test asserting `Assert.Equal("13/04/2026", …)` passes on a dev machine and can break on a CI runner with a different culture. Assert against the same format expression (`expected.ToString("dd/MM/yyyy")`) — it still fails if someone changes the format to `MM/dd` or `ddd`, which is the regression worth catching, and it is culture-portable. (The `/` behaviour above is measured; by the same documented mechanism `:` in a time format should be the culture's `TimeSeparator` — that half is inferred, not tested here.)

### `[Trait("Category", "...")]` on xUnit lets you slice CI
- `[Trait("Category", "Seed")]` for dev tools you only run manually.
- `[Trait("Category", "ML")]` for slow training tests (~2-3 s each).
- Filter with `dotnet test --filter "Category!=Seed"` for fast CI loops.

## WPF / XAML

### Hook globally available actions at the shell level
The theme toggle was first wired into `DashboardViewModel`, which meant it only worked from the dashboard. Moved into `MainWindow.xaml.cs` calling `ThemeManager.ToggleTheme()` directly → works from every page. Lesson: global UX (theme, telemetry, dialogs) belongs on the shell, not on the page.

### `ToggleButton` + ControlTemplate beats per-button event handlers for nav
The sidebar refactor replaced 6 hand-styled `Button`s with `ToggleButton` + a shared `SidebarStyles.xaml` template. Active state is now `IsChecked = (btn == active)` instead of per-button background mutation. Less code, supports keyboard + screen reader naturally.

### `ItemsControl` + `UniformGrid` for fixed-grid visualizations
The 52×7 study heatmap is just an `ItemsControl` with `<ItemsPanelTemplate><UniformGrid Rows="7" Columns="52"/></ItemsPanelTemplate>`. No chart library needed, no D3, no canvas math.

### Theme-aware converters return a resource key, not a brush
A converter that returns a brush keeps the old colour after a theme switch. `HeatLevelToBrushKeyConverter` returns the token key, and the attached property resolves it as a live resource reference:
```xml
<Border controls:ThemeBrush.BackgroundKey="{Binding Level, Converter={StaticResource HeatLevelToBrushKeyConverter}}"/>
```
Colours come from `design-tokens.json`; do not hard-code them in a converter.

### Always provide an empty / loading state on data-bound views
Phase C added `IsLoading`, `HasData`, `HasError`, `EmptyStateMessage` to the Dashboard ViewModel. Before this, "no data yet" looked like a bug. Every async-loaded view should expose these four states.

## CommunityToolkit.Mvvm

- `[ObservableProperty] private string foo;` generates `Foo { get; set; }` + `OnFooChanged` partial method hooks. Use them for `OnFooChanged(string value) { ApplyFilter(); }` rather than overriding setters.
- `[RelayCommand(CanExecute = nameof(CanRetrain))]` keeps button-enabling logic in one place.
- Async commands: `[RelayCommand] private async Task LoadAsync() { ... }` generates an async `RelayCommand`. Bind via `{Binding LoadCommand}`.

## EF Core

### `Migrate()` over `EnsureCreated()` past the prototype stage
`EnsureCreated()` only creates the DB if missing — it never applies schema changes. Adding `StudyTask.NgayHoanThanh` broke every old local DB with `SqliteException: no such column: s.NgayHoanThanh`. Fix: `db.Database.Migrate()` runs pending migrations on launch. Keep migration assets in source control; they are not "production-only" boilerplate.

### Provide a `DbContextOptions` constructor on every `DbContext`
The default `AppDbContext()` configures its own connection string. That's fine for runtime but blocks in-memory SQLite tests. Adding `AppDbContext(DbContextOptions<AppDbContext> options) : base(options) {}` unlocks `UseSqlite("Data Source=:memory:")` in tests. The new Slice 4 repositories take `Func<AppDbContext>` factory exactly so callers can swap implementations per test.

### Configure cascades explicitly via Fluent API
M6.1 declared `TaskNote` 1-1 and `TaskReferenceLink` 1-N with explicit `OnDelete(DeleteBehavior.Cascade)` in `OnModelCreating`. Don't rely on convention — write it so the cascade story is greppable. See [`sync-data-model.md`](sync-data-model.md) for what happens to this config once deletes stop being real SQL deletes (it drives EF's in-memory fixup instead, and FK-only children need a hand-cascade helper).

### A projecting query tracks nothing, so `AsNoTracking()` on it proves nothing
A query that ends in `Select(...)` returning an anonymous type or a scalar leaves `ChangeTracker`
empty whether or not `AsNoTracking()` is present — EF only tracks materialised entities. A read-only
guard built on *"`ChangeTracker.Entries()` is empty"* therefore only discriminates for the queries
that materialise entities; for the projecting ones it passes for a reason unrelated to the call it
claims to protect. If the read-only property of a component actually rests on **projection shape**,
say so where a future edit will read it, because changing one `Select` to return an entity is then a
silent behaviour change that no guard catches. (Live example: `Sync/Fence/ImpactResolver.cs` — the
class comment on `FenceReadOnlyTests` still generalises the guard to all three components; finding
L-4 of the 2026-09-16 Slice-2 review, open.)

### Atomic file swap for any model artifact
`MLModelManager.RetrainAsync` writes to `model.tmp`, then `File.Move(tmp, canonical, overwrite: true)`. A crash during training leaves the old good file untouched. Apply the same pattern any time you serialize a model / config / cache.

## Repository pattern

- Don't pre-allocate a wide `IStudyRepository` for every aggregate from day one; the M1-M5 era taught us that a single mega-repo accumulates 20+ methods. Slice 4 split the new layer into per-aggregate repos (`IStudyTaskRepository`, `IStudyLogRepository`, `IMonHocRepository`, `IUserStatsRepository`).
- Pure aggregation services (`StudyAnalyticsService` is `IEnumerable<StudyLog> → reports`) are not repository consumers — keep them function-style and pass data in.

## Telemetry minimalism

`IStudyTelemetry` with a `DebugStudyTelemetry` no-op implementation costs almost nothing and lets you swap a real backend later. Track:
- view opens (`dashboard_open`, `analytics_open`)
- navigation (`nav_click_<id>`)
- core user actions (`task_add`, `task_update`, `task_delete`)
- focus mode lifecycle (`focus_start`, `focus_complete`, `focus_abort`)
- filter / parameter changes (with the parameters as properties)

## Validation rules from the project

- Don't change priority formula / risk calculation / balancer logic without an explicit instruction.
- No `DateTime.Now`, no `new Random()`, no DB calls inside algorithm logic.
- No `new DecisionEngine()` — depend on `IDecisionEngine`.
- Every engine change ships with unit tests + edge cases.
- `gitnexus_impact` before editing; `gitnexus_detect_changes` before committing.
- **Clamp both ends.** When a guard exists because an input is *untrusted*, the argument for it
  rarely stops at one bound. `GetCapacity` clamped `capacity.txt` to the slider's floor for months
  and not to its ceiling, so a hand-edited or migrated `12` reached the UI; the floor's own doc
  comment made the right argument and applied it to one end only. Read an existing one-sided guard as
  an unfinished one.
- **Guard user-facing copy that asserts behaviour.** After a behaviour change, a fluent, confident
  sentence describing the *old* rule does not self-correct on a documentation sweep — a later reader
  has no reason to doubt it. Where a string claims what the algorithm does, pin it with a source-text
  test (precedent: `ObjectiveEvaluatorTests.SourceFiles_ContainNoHanChotOrDeadlineToken`,
  `WorkloadBalancerPageSourceTests`). Writing the guard *before* the edit also works as a search: the
  copy guard on the balancer fix found a fourth stale string the design had not listed.
