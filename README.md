# Marten repro: `Snapshot<T>()` with identity from `Schema.For<T>().Identity(...)`

**TL;DR:** This repository reproduces [JasperFx/marten#6275](https://github.com/JasperFx/marten/issues/6275). A self-aggregating document with no `Id` member, whose identity is set with `Schema.For<T>().Identity(...)`, cannot be registered with `Projections.Snapshot<T>()`: the call throws an `ArgumentNullException`. It fails on Marten 10.0.1, 10.0.0 and 9.64.0. Run `./run.ps1` (Windows, or PowerShell anywhere) or `./run.sh` (Linux, macOS) to see a minimal failing program and then a twelve-variant matrix compared against what the issue reports.

Hello, and thank you for taking a look. I put this together so the bug can be seen, poked at and, ideally, a fix validated in a few minutes, without copying code out of the issue.

**First, the same question as in the issue:** is this shape *meant* to be supported? That is to say, should `Snapshot<T>()` honor an identity set through `Schema.For<T>().Identity(...)`, or is an `Id` member (or `[Identity]`) required for aggregates by design? If it is meant to be supported, the [fix sketch](#what-a-marten-only-fix-does) below shows how far a Marten-only change gets. If it is not, I believe a clear error would be beneficial, rather than a null reaching `MakeGenericType`.

## What you need

- The .NET 11 SDK (`global.json` asks for 11.0.100 or a later 11.0 feature band).
- Docker, for PostgreSQL 19. Only the passing variants touch the database. Every failing variant throws while the store is being configured, so the bug itself reproduces with no database at all.

To use a PostgreSQL of your own, set `REPRO_PG` to its connection string and pass `-NoDocker` (or `--no-docker`).

## Running it

```powershell
./run.ps1                                     # Windows PowerShell 5.1 or PowerShell 7
./run.ps1 -MartenVersion 10.0.1,10.0.0,9.64.0 # several versions
./run.ps1 -Variant A,H,L -Trace               # some variants, full stack traces
```

```bash
./run.sh                                      # Linux or macOS
./run.sh --marten 10.0.1,10.0.0,9.64.0
./run.sh --trace A H L
```

Each script starts PostgreSQL with `docker compose`, builds both projects for each Marten version, runs the minimal program, and then runs the variant matrix. `-SaveResults` (or `--save`) also writes the output to `results/`.

Plain `dotnet` works too:

```powershell
docker compose up -d --wait
dotnet run --project src/Minimal
dotnet run --project src/Variants
dotnet run --project src/Variants -p:MartenVersion=9.64.0 -- A H --trace
```

### Switching the Marten version

The version is one MSBuild property, `MartenVersion`, defaulting to 10.0.1 in `Directory.Build.props`. Pass `-p:MartenVersion=...` to `dotnet`, or a list to the scripts. Each version builds into its own folder under `artifacts/`, so switching back and forth never reuses a stale build. The variant runner prints the Marten and JasperFx.Events versions it actually loaded.

## The minimal case

[`src/Minimal/Program.cs`](src/Minimal/Program.cs) is the program from the issue, with one package reference. It throws at the `Snapshot<T>()` call:

```
Unhandled exception. System.ArgumentNullException: Value cannot be null.
   at System.RuntimeType.MakeGenericType(Type[] typeArguments)
   at JasperFx.Core.Reflection.TypeExtensions.CloseAndBuildAs[T](Type openType, Type[] parameterTypes) in /_/src/JasperFx/Core/Reflection/TypeExtensions.cs:line 416
   at Marten.Events.Projections.ProjectionOptions.SingleStreamProjection[T](...) in /_/src/Marten/Events/Projections/ProjectionOptions.cs:line 360
   at Marten.Events.Projections.ProjectionOptions.Snapshot[T](...) in /_/src/Marten/Events/Projections/ProjectionOptions.cs:line 317
```

The cause is `ProjectionOptions.SingleStreamProjection<T>`, which reads the identity type off a fresh `new DocumentMapping(typeof(T), _options)`. That mapping only finds an `[Identity]` member or an `Id` member. It never applies the `Identity(...)` that `Schema.For<T>()` queued, so `IdType` is `null`. The issue has the full analysis.

## The variant matrix

[`src/Variants`](src/Variants) holds one file per row of the issue's table, with the same letters. Each variant has its own document type, so no registration can affect another. Every variant appends the same stream (`CreditIssued` 50, then `CreditSpent` 20) and passes when it reads back a document with `Balance = 30`.

| | Setup | Reported in #6275 | Evolver generated |
|---|---|---|---|
| A | No `Id` member, `Schema.For<T>().Identity(x => x.CustomerId)`, then `Snapshot<T>(Inline)` | **Fails**, `ArgumentNullException` | no |
| B | As A, plus a `Guid Id` member, no `Schema.Identity` | Passes | yes |
| C | Plain mutable class with instance `Apply`, `Schema.For<T>().Identity(...)`, `Snapshot<T>(Inline)` | **Fails**, `ArgumentNullException` | no |
| D | `[Identity]` on `CustomerId`, no `Schema.Identity`, `Snapshot<T>(Inline)` | Passes | yes |
| E | As A, but `Snapshot<T>()` registered before `Schema.For<T>().Identity(...)` | **Fails**, `ArgumentNullException` | no |
| F | `Schema.For<T>().Identity(...)` plus a `SingleStreamProjection<T, Guid>` class, `Projections.Add<>(Inline)` | Passes | yes |
| G | As A, but `Snapshot<T>(SnapshotLifecycle.Async)` | **Fails**, `ArgumentNullException` | no |
| H | As A, but the `Snapshot<T, Guid>(Inline)` overload | **Fails**, `InvalidProjectionException` (no source-generated dispatcher) | no |
| I | Record with a `Guid Id` member, `Snapshot<T, Guid>(Inline)` | Passes | yes |
| J | As H, plus `[AggregateIdentity(typeof(Guid))]` | Passes | yes |
| K | As A, plus `[AggregateIdentity(typeof(Guid))]` | **Fails**, `ArgumentNullException` | yes |
| L | As A, but `LiveStreamAggregation<T>()` | **Fails**, `ArgumentNullException` | yes |

The runner prints this table with an **Actual** column next to **Reported**, marks any row that differs with `** CHANGED **`, and then prints the exception for each failing variant. By default it exits 0 when every variant behaves as reported. With `--expect-fixed` it exits 0 only when every variant passes.

The **Evolver generated** column comes from the assembly itself: the JasperFx.Events source generator marks each aggregate it emitted an evolver for with `[assembly: GeneratedEvolver(typeof(...))]`, and the runner reads those. The generated code is written to `artifacts/obj/Variants/<version>/Release/net11.0/generated/`. Two things there are worth knowing:

- The generator declines A, C, E, G and H because it cannot infer an identity for them, and the build stays silent (0 warnings).
- L gets an evolver only because of its read path. `AggregateStreamAsync<CreditL>(streamId)` is a call site with a `Guid` argument, which the generator takes as the identity hint. With that call removed, L gets no evolver.

## Testing a fix

Point the scripts at a Marten checkout. They pack `src/Marten` into `local-packages/` under a unique `99.0.0-local.<timestamp>` version and run everything against that package, the same way a consumer would get it, bundled source generator included:

```powershell
./run.ps1 -MartenSource C:\src\marten -ExpectFixed
```

```bash
./run.sh --marten-source ~/src/marten --expect-fixed
```

If a fix also needs a JasperFx.Events change, pack that too into `local-packages/` and point the Marten checkout's `Directory.Packages.props` at its version. `nuget.config` restores from nuget.org and `local-packages/` only, so a machine-wide NuGet configuration does not change what this repro resolves.

### What a Marten-only fix does

[`fix-sketch/marten-6275-configured-identity.patch`](fix-sketch/marten-6275-configured-identity.patch) is a sketch against the `V10.0.1` tag, not a proposed fix. It reads the identity off the configured mapping (`_options.Storage.Build(typeof(T), _options)`) and throws a descriptive exception when there is none. Run against it (`fix-sketch/results-windows.txt`), the matrix shows that the Marten line is only half of the problem:

| | Today | With the sketch |
|---|---|---|
| K, L | `ArgumentNullException` | Pass (the generator had already emitted an evolver) |
| A, C, G | `ArgumentNullException` | `InvalidProjectionException`: no source-generated dispatcher |
| E | `ArgumentNullException` | `InvalidOperationException` naming the problem, because `Identity(...)` has not been called yet |
| H | `InvalidProjectionException` | Unchanged |

So for the plain shape in A to work, the generator also needs an identity it can use: for example, accepting `Snapshot<T, TId>` call sites as the hint, or reading `Schema.For<T>().Identity(...)`. Reporting JFXEVT002 when it declines the type would at least make the build say so.

## Workarounds

Any one of these works today, on every version tested:

- Register a `SingleStreamProjection<T, Guid>` class with `Projections.Add<>()`, and keep `Schema.For<T>().Identity(...)` (variant F).
- Put `[Identity]` on the identity member (variant D).
- Add `[AggregateIdentity(typeof(Guid))]` and register with `Snapshot<T, Guid>()` (variant J).

## Results

`results/` holds the saved output for Marten 10.0.1, 10.0.0 and 9.64.0, all against PostgreSQL 19.0 and the .NET 11.0.1 runtime:

- `*-windows.txt`: `./run.ps1 -MartenVersion 10.0.1,10.0.0,9.64.0 -SaveResults` on Windows 11 (x64).
- `*-linux.txt`: `./run.sh --marten 10.0.1,10.0.0,9.64.0 --save` on Ubuntu 26.04 (x64), in the `mcr.microsoft.com/dotnet/sdk:11.0` container.

Every run shows all 12 variants behaving as the issue reports: 5 pass, 7 fail. `fix-sketch/results-windows.txt` is the run against the sketch.

## Layout

```
src/Minimal/          the smallest failing program
src/Variants/         the matrix runner; Variants/A.cs to L.cs are the rows
fix-sketch/           the Marten-only sketch described above
results/              saved runs
Directory.Build.props the Marten version and shared build settings
docker-compose.yml    PostgreSQL 19 on port 54329
run.ps1, run.sh       run everything
```
