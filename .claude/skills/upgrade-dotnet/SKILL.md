---
name: upgrade-dotnet
description: Use when upgrading Bookify to a newer .NET SDK or target framework, or when asked to modernize the solution's runtime and packages.
argument-hint: [target, e.g. "latest" or "net11.0"; defaults to confirming the latest stable]
---

# Upgrade Bookify's .NET target

This is a versioned migration with several traps specific to this repo. Do it in one branch, build after each package family, and do not combine it with feature work.

## 0. Confirm the target

- **Latest** — the newest stable SDK (currently .NET 11 / C# 15).
- **LTS** — the current long-term-support release (currently .NET 10).

The user said "latest"; confirm the exact `TargetFramework` before changing files. Check what is installed:

```bash
dotnet --list-sdks
dotnet --version
```

Read the current targets from every `src/*/*.csproj` and `test/*/*.csproj` (Bookify sets `TargetFramework` per project; there is no TFM in `Directory.Build.props`).

## 1. Pin the SDK

Add or update `global.json` at the repo root:

```json
{
  "sdk": {
    "version": "11.0.100",
    "rollForward": "latestFeature"
  }
}
```

Use the version actually installed. `latestFeature` keeps patch/feature-band updates working.

## 2. Update every target

Change `TargetFramework` in all nine projects (`src/Bookify.Domain`, `Bookify.Application`, `Bookify.Infrastructure`, `Bookify.Api`; the five test projects). Do not leave one project behind — the build fails or silently multi-targets.

## 3. Inventory package drift

The solution includes `docker-compose.dcproj`. Solution-level `dotnet list Bookify.sln package --outdated` fails with `NU1105: Invalid target framework ''`; solution-level restore/build may work, but fall back per project if it does not. Run the audit per project:

```bash
for p in $(find src test -name '*.csproj'); do
  echo "=== $p ==="
  dotnet list "$p" package --outdated
done
```

Bump families together and restore/build after each:

| Family | Watch for |
|---|---|
| ASP.NET Core (`Microsoft.AspNetCore.*`) | Major bump must match the TFM; Swashbuckle/OpenAPI compatibility. |
| EF Core, `Npgsql.EntityFrameworkCore.PostgreSQL`, `EFCore.NamingConventions`, `Microsoft.EntityFrameworkCore.Tools` | Keep all four in the same major; tools version must match EF Core. |
| `Asp.Versioning.Mvc` + `ApiExplorer` | Version that supports the new ASP.NET Core; route/group-name behavior. |
| `MediatR` / `MediatR.Contracts` | **Do not upgrade — remove both.** MediatR is no longer free; run `/migrate-off-mediatr`. |
| `FluentAssertions` | v8+ has a commercial license. Decide before bumping: stay on the last free version or switch to Shouldly. Do not silently change the test stack. |
| `xunit` | v3 is a major migration; stay on v2 unless the user wants it. |
| `Testcontainers.*` | v4 changed builder APIs; update all three (Postgres, Redis, Keycloak) together. |
| `Quartz` (4.x) | `Quartz.Extensions.Hosting` is an empty shim in 4.x — reference `Quartz` instead. Jobs use `ValueTask Execute(IJobExecutionContext, CancellationToken = default)` and registration moves to `AddQuartz(builder => ...)` with `AddJob`/`AddTrigger` on `IQuartzBuilder`; `SimpleScheduleBuilder.Create().WithInterval(TimeSpan).RepeatForever()` replaces `WithSimpleSchedule`/`WithIntervalInSeconds`. |
| `Serilog.*`, `NSubstitute`, `NetArchTest.Rules`, `Dapper`, `Bogus`, `Newtonsoft.Json`, `FluentValidation.*`, `AspNetCore.HealthChecks.*` | Normal major bumps; build after each. |
| `SonarAnalyzer.CSharp` | New rules can break `TreatWarningsAsErrors`; fix or document suppressions in `.editorconfig`. |

Resolve the newest compatible versions from NuGet rather than hardcoding versions from this file.

## 4. Docker and infrastructure

- Update `src/Bookify.Api/Dockerfile`: `mcr.microsoft.com/dotnet/aspnet:{major}.0` and `mcr.microsoft.com/dotnet/sdk:{major}.0`.
- Keep `docker-compose.yml` images on supported tags (`postgres`, `redis`, Keycloak, Seq); pin a major only if reproducibility matters.
- Testcontainers images in `IntegrationTestWebAppFactory` / `FunctionalTestWebAppFactory` remain `postgres:latest` and `redis:latest`; confirm the Keycloak realm import still works on the current image.
- If the solution is later moved to `.slnx`, use the file the repo actually has; do not keep both.

## 5. Build/fix loop

```bash
dotnet restore Bookify.sln
dotnet build Bookify.sln
```

If either command reports `NU1105` for `docker-compose.dcproj`, restore/build the eight csproj files directly; do not edit the dcproj:

```bash
for p in $(find src test -name '*.csproj'); do dotnet build "$p"; done
```

Expect new analyzer diagnostics because `TreatWarningsAsErrors` is on. Fix them; do not suppress broadly. If a new SDK changes a nullable/analyzer default, document a narrow `.editorconfig` change.

## 6. Data and migrations

- EF Core major upgrades can change the model snapshot. Add a new migration; never hand-edit an applied one or the snapshot.
- Run `docker compose up -d` and start the API to apply migrations in Development.
- If the migration only reflects provider/version metadata, review `Up`/`Down` carefully before committing.

## 7. Tests

```bash
dotnet test Bookify.sln
```

Docker is required for the integration and functional suites (PostgreSQL, Redis, Keycloak containers). If Docker is unavailable, run the unit and architecture projects explicitly and report what was skipped.

## 8. Update the workflow

After the build and tests pass:

- `CLAUDE.md` — change the target-framework note; remove the "migrating" caveat when done.
- `.claude/rules/csharp.md` — the language version gate now allows the new features.
- `.claude/skills/csharp-standards/SKILL.md` — keep the version map, but make clear which level is now the default.
- `.claude/skills/add-feature`, `add-entity`, `add-tests`, `add-migration`, `add-background-job`, `ca-review` — update commands only if the solution/migration paths changed.
- If MediatR removal is part of the upgrade, run `/migrate-off-mediatr` first and remove the packages in the same branch.

## 9. Verify

```bash
dotnet build Bookify.sln
dotnet test Bookify.sln
docker compose build
dotnet run --project src/Bookify.Api
```

Check `/health`, Swagger, login, and one read plus one write endpoint. Report any suite that could not run.

## Traps

- The `docker-compose.dcproj` project breaks `dotnet list Bookify.sln package --outdated`; audit per project.
- MediatR and FluentAssertions both have licensing changes — decide before bumping, and never bump them implicitly.
- Testcontainers major versions change builder APIs; update the test factories deliberately.
- A package that claims to support the new TFM may still pull a transitive ASP.NET/EF version that conflicts; check the restore graph when a build fails with downgrade warnings.
- Do not change the language version to `preview`; use stable features only.
