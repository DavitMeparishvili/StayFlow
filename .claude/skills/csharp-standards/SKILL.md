---
name: csharp-standards
description: Use when writing, reviewing, refactoring, or modernizing C# code in Bookify, or when choosing between language features.
---

# C# standards for Bookify

Bookify targets .NET 11 (`net11.0`), so **C# 15 is the default and current level**; `global.json` pins SDK `11.0.100`. This catalog covers C# 12 through C# 15; still read `src/*/*.csproj` before reaching for a feature that a project might not support. Never use `preview`.

## House rules

- Read the actual TFM. The solution is on `net11.0`, so C# 15 (the current default) is available; C# 12–14 remain valid.
- Never set `LangVersion=preview` or use preview-only features (including the C# 15 memory-safety preview).
- Keep the build warning-free; `TreatWarningsAsErrors` and SonarAnalyzer are on. Do not suppress warnings.
- Give collection expressions an explicit target type: `List<int> ids = [];`. Do not write `var ids = new List<int>()`.
- Match the surrounding slice. Existing Bookify handlers use `internal sealed` + explicit constructors; keep that shape unless the task is a deliberate modernization.
- Run `dotnet build Bookify.sln` after edits.

## Version map

| Language | Ships with | Feature level |
|---|---|---|
| C# 12 | .NET 8 | primary constructors, collection expressions, alias any type |
| C# 13 | .NET 9 | `params` collections, `Lock`, partial properties, `allows ref struct` |
| C# 14 | .NET 10 | extension members, `field`, null-conditional assignment, partial constructors |
| C# 15 | .NET 11 | **current default**: collection-expression arguments, union types, closed hierarchies, extension indexers |

## C# 12

| Feature | Use |
|---|---|
| Primary constructors | `public sealed class Handler(IRepo repo, IUnitOfWork uow) { ... }` |
| Collection expressions | `List<int> ids = [1, 2, ..other];` |
| Alias any type | `using Point = (int X, int Y);` / `using IntList = List<int>;` |
| Default lambda parameters | `Func<int, int> inc = (x = 1) => x + 1;` |
| `ref readonly` parameters | `void Read(ref readonly BigStruct value)` |
| Inline arrays | `[System.Runtime.CompilerServices.InlineArray(10)] struct Buffer { private int _e0; }` |
| Interceptors | **Experimental preview** — do not use |

## C# 13

| Feature | Use |
|---|---|
| `params` collections | `void Log(params ReadOnlySpan<string> items)` |
| `System.Threading.Lock` | `Lock gate = new(); lock (gate) { ... }` |
| `\e` escape | `'\e'` is U+001B |
| Method group natural type | Overload resolution prunes inapplicable candidates |
| Implicit `^` in initializers | `new T { Items = { [^1] = 0 } }` |
| `ref`/`unsafe` in iterators and async | Allowed, but not across `await`/`yield` |
| `ref struct` interfaces | A `ref struct` can implement an interface (no boxing) |
| `allows ref struct` | `where T : IFoo, allows ref struct` (constraint **last**) |
| Partial properties and indexers | `public partial int Value { get; set; }` |
| `OverloadResolutionPriority` | `[OverloadResolutionPriority(1)]` prefers an overload |

## C# 14

| Feature | Use |
|---|---|
| Extension members | `extension<T>(IEnumerable<T> s) { public bool IsEmpty => !s.Any(); }` |
| `field` keyword | `set => field = value ?? throw new ArgumentNullException();` |
| Null-conditional assignment | `customer?.Order = GetOrder();` |
| `nameof` unbound generic | `nameof(List<>)` → `"List"` |
| Span implicit conversions | Spans as receivers, in inference, and composed conversions |
| Simple lambda modifiers | `TryParse<int> p = (text, out result) => ...;` |
| Partial constructors/events | One defining + one implementing declaration |
| User-defined compound assignment | `public void operator +=(int amount) => ...;` |
| File-based app directives | `#:package`, `#:sdk`, etc. for single-file programs |

## C# 15

| Feature | Use |
|---|---|
| Collection expression arguments | `[with(capacity: 4), ..items]`; `[with(StringComparer.OrdinalIgnoreCase), ...]` |
| Union types | `public union Pet(Cat, Dog, Bird);` with exhaustive `switch`; see `/migrate-to-union-results` for `Result<T>` |
| Closed hierarchies | `public closed record class State;` with exhaustive `switch` |
| Extension indexers | `extension(IEnumerable<int> s) { public int this[int i] => s.ElementAt(i); }` |
| Labeled `break`/`continue` | `continue outer;` / `break outer;` |
| Static interface members on older runtimes | `public static double ToMeters(double cm) => cm / 100;` |
| Memory safety (**preview**) | **Do not use** — requires `LangVersion=preview` |

### Union results

`public union Result(Success, Error);` and `public union Result<T>(T, Error);` are valid C# 15 (verified on SDK 11.0.100). Generated unions are structs, box value-type cases, and default to null — always add a `null` arm. They do not round-trip through System.Text.Json with multiple object case types, so caching needs a `CachedSuccess<T>` envelope. Never use `Result<Error>` (CS0457) or a success type that is a base of `Error`. Full design and migration: `/migrate-to-union-results`.

## Bookify idioms

| Thing | Shape |
|---|---|
| Command / query | `public sealed record CancelBookingCommand(Guid BookingId) : ICommand;` |
| Domain event | `public sealed record BookingCancelledDomainEvent(Guid BookingId) : IDomainEvent;` |
| Value object | `public sealed record Rating { private Rating(int value) => Value = value; public int Value { get; init; } public static Result<Rating> Create(int value) => ...; }` |
| Entity | `public sealed class Review : Entity` with private ctor, private parameterless ctor, private setters, static factory |
| Error | `public static readonly Error NotFound = new("Booking.NotFound", "...");` |
| Handler | `internal sealed class XCommandHandler : ICommandHandler<XCommand>` with explicit ctor and `_camelCase` fields |
| Query | Dapper + raw string SQL, snake_case columns aliased to PascalCase DTO properties |
| Result check | `if (result is Error error) { return error; }` / `result switch { T value => Ok(value), Error error => NotFound(error), null => NotFound() }` |

## Old → new

| Old | New | Minimum |
|---|---|---|
| block-scoped namespace | file-scoped namespace | C# 10 |
| `var list = new List<int>(); list.Add(1);` | `List<int> list = [1];` | C# 12 |
| `new[] { 1, 2, 3 }` | `[1, 2, 3]` | C# 12 |
| constructor assigning fields | primary constructor | C# 12 |
| explicit backing field | `field` keyword | C# 14 |
| `if (x is not null) { x.P = v; }` | `x?.P = v;` | C# 14 |
| `params T[]` | `params ReadOnlySpan<T>` | C# 13 |
| `if`/`else` chain on types | pattern `switch` expression | C# 8 |

Only apply a row when the target supports its minimum version.

## Gotchas

- `allows ref struct` must be the **last** constraint: `where T : IBox, allows ref struct`.
- Static extension members are called through the receiver type: `IEnumerable<int>.Identity`, not `Extensions.Identity`.
- A non-nullable `field`-backed property needs `required` (or a nullable type) to satisfy nullable analysis.
- A partial event cannot be raised from its declaring part; raise the backing delegate from the implementing part.
- Collection expressions need a target type; `var ids = [1, 2]` does not compile without one.
- All projects target `net11.0`; if a project is ever retargeted lower, do not introduce syntax above its language version — it will fail the build.

## Where to look

- Deep catalog: [references/csharp-12-15.md](references/csharp-12-15.md)
- Union Result migration: `/migrate-to-union-results` (+ `references/union-result-cookbook.md`)
- Existing slices: `src/Bookify.Application/Bookings/ReserveBooking/`, `src/Bookify.Domain/Bookings/Booking.cs`
- Official pages:
  - https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-12
  - https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-13
  - https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-14
  - https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-15
