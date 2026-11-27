---
paths:
  - "**/*.cs"
  - "**/*.csproj"
---

# C# musts

These load whenever a C# file or project file is touched.

- Read `TargetFramework` / `LangVersion` from the csproj and `Directory.Build.props`. Use the newest stable features that target supports; never set `LangVersion=preview`.
- Keep the build warning-free. `TreatWarningsAsErrors` and SonarAnalyzer are on; do not suppress a warning to make it pass.
- `Nullable` is enabled. Annotate nullability; never use `!` to hide a real null risk.
- File-scoped namespaces only. `using` directives outside the namespace, System first.
- Prefer collection expressions with an explicit target type: `List<int> ids = [];`, not `var ids = new List<int>()`.
- Prefer `is null` / `is not null`, pattern-matching `switch` expressions, `?.` assignment, and raw string literals for SQL/JSON.
- Match the surrounding slice. Bookify handlers use `internal sealed` + explicit constructors with `_camelCase` fields; keep that shape unless the task is a deliberate modernization. Primary constructors are fine in new code when the whole slice is consistent.
- Domain entities: private parameterless constructor for EF, private setters, static factory methods that raise domain events. No EF Core or Infrastructure types in Domain.
- Domain/Application must not call `DateTime.UtcNow` / `DateTime.Now`. Inject `IDateTimeProvider` or accept `DateTime utcNow`.
- Return `Result` / `Result<T>` for expected failures; do not throw.
- Async all the way: `async`/`await`, accept and forward `CancellationToken`, never `.Result` or `.Wait()`.
- SQL is parameterized only; never concatenate user input into a query.
- Handlers, validators, and repository implementations are `internal` (architecture tests enforce the public ones).
- `union` syntax is C# 15 and the projects target `net11.0`, so it is available. Migrate `Result` through `/migrate-to-union-results` instead of introducing unions ad-hoc; afterwards return union cases directly and do not reintroduce the class-era `Result.Success`/`Result.Failure`/`IsFailure`/`Error` APIs.
- Run `dotnet build Bookify.sln` before calling work done. Run `dotnet test Bookify.sln` when behavior changed and Docker is available.
