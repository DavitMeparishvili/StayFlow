# C# 12–15 feature catalog

Use this file only when the summary in `SKILL.md` is not enough. Gate every feature on the project's declared `TargetFramework` / `LangVersion`; the levels below are cumulative. Never enable `preview`.

## C# 12 (.NET 8)

| Feature | Example | Notes |
|---|---|---|
| Primary constructors | `public sealed class Handler(IRepo repo) { public Task Run() => repo.SaveAsync(); }` | Captures parameters; not a replacement for every constructor. |
| Collection expressions | `int[] a = [1, 2, 3];`<br>`List<int> b = [.. a, 4];` | Target type is required. |
| Alias any type | `using Point = (int X, int Y);`<br>`using IntList = List<int>;` | Works for tuples and constructed generics. |
| Default lambda parameters | `Func<int, int> inc = (x = 1) => x + 1;` | Callers may omit the argument. |
| `ref readonly` parameters | `void Read(ref readonly BigStruct value)` | Pass by reference without allowing mutation. |
| Inline arrays | `[InlineArray(10)] struct Buffer { private int _element0; }` | Fixed-size stack buffer with span access. |
| Interceptors | — | **Experimental / preview** — do not use. |

Official: https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-12

## C# 13 (.NET 9)

| Feature | Example | Notes |
|---|---|---|
| `params` collections | `void Log(params ReadOnlySpan<string> items)` | Also works with `IEnumerable<T>` and other collection types. |
| `System.Threading.Lock` | `Lock gate = new(); lock (gate) { ... }` | Prefer over `object` locks on .NET 9+. |
| `\e` escape | `char esc = '\e';` | U+001B. |
| Method group natural type | `var action = Console.WriteLine;` | Overload resolution prunes inapplicable candidates. |
| Implicit `^` in initializers | `new T { Items = { [^1] = 0 } }` | Index from the end inside object/collection initializers. |
| `ref`/`unsafe` in iterators and async | `IEnumerable<int> Read(ref int value) { yield return value; }` | Not allowed across `await`/`yield`. |
| `ref struct` interfaces | `ref struct SpanReader : IReader { ... }` | No boxing. |
| `allows ref struct` | `where T : IFoo, allows ref struct` | Must be the **last** constraint. |
| Partial properties/indexers | `public partial int Value { get; set; }` | Defining + implementing declarations. |
| `OverloadResolutionPriority` | `[OverloadResolutionPriority(1)] void M(...)` | Prefer an overload without changing call sites. |

Official: https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-13

## C# 14 (.NET 10)

| Feature | Example | Notes |
|---|---|---|
| Extension members | `extension<T>(IEnumerable<T> s) { public bool IsEmpty => !s.Any(); }` | Static and instance members; called through the receiver type. |
| `field` keyword | `set => field = value ?? throw new ArgumentNullException();` | Replaces a manual backing field. |
| Null-conditional assignment | `customer?.Order = GetOrder();` | Assign only when the receiver is non-null. |
| `nameof` unbound generic | `nameof(List<>)` → `"List"` | Also `nameof(Dictionary<,>)`. |
| Span implicit conversions | Spans as receivers, in inference, and composed conversions | Reduces `.AsSpan()` noise. |
| Simple lambda modifiers | `TryParse<int> p = (text, out result) => ...;` | Modifiers without a full parameter list. |
| Partial constructors/events | `partial` defining + implementing declarations | A partial event cannot be raised from its declaring part. |
| User-defined compound assignment | `public void operator +=(int amount) => ...;` | Instance operator. |
| File-based app directives | `#:package`, `#:sdk`, `#:property` | Single-file programs. |

Official: https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-14

## C# 15 (.NET 11)

| Feature | Example | Notes |
|---|---|---|
| Collection expression arguments | `[with(capacity: 4), .. items]`<br>`[with(StringComparer.OrdinalIgnoreCase), ...]` | Configure the constructed collection. |
| Union types | `public union Pet(Cat, Dog, Bird);` | Implicit conversion from each case; exhaustive `switch`. |
| Closed hierarchies | `public closed record class State;` | Exhaustive `switch` over permitted subtypes. |
| Extension indexers | `extension(IEnumerable<int> s) { public int this[int i] => s.ElementAt(i); }` | Indexer support in extension blocks. |
| Labeled `break`/`continue` | `continue outer;` / `break outer;` | Jump to an outer loop label. |
| Static interface members on older runtimes | `public static double ToMeters(double cm) => cm / 100;` | Static abstract/virtual members usable from older callers. |
| Memory safety | `unsafe` expressions, `safe`, pointer relaxations | **Preview only — forbidden in this repo.** |

Official: https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-15

### Union results (Bookify target)

Generic unions work, including the `Result` shape:

```csharp
public record Error(string Code, string Name);

public readonly record struct Success
{
    public static Success Value => default;
}

public union Result(Success, Error);
public union Result<T>(T, Error);
```

Verified on SDK 11.0.100:

- Generated unions are **structs** storing `object?`; value-type cases box.
- `default(Result<T>)` contains null — add a `null` arm to every boundary `switch`.
- `Result<Error>` is **CS0457** (the success and error cases are the same type); `Result<object>` overlaps the `Error` case. Avoid success types that are `Error` or a base of it.
- System.Text.Json serializes a union as its contents, but deserializing a multi-object-case union throws `JsonException: ... ambiguous ...` without a custom classifier. Cache a `CachedSuccess<T>` envelope instead.
- Unions do not add `Map`/`Bind`/`IsSuccess`; computed members/methods in the union body are allowed (`public bool IsSuccess => this is T;` compiles).

Full design, handler/controller/test patterns, caching, and migration: `/migrate-to-union-results` and its `references/union-result-cookbook.md`.

References:
- https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/union
- https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/proposals/csharp-15.0/unions
- https://learn.microsoft.com/en-us/dotnet/csharp/whats-new/tutorials/unions

## Applying a feature

Before using a feature:

1. Read `TargetFramework` in the project you are editing (and `Directory.Build.props`).
2. Confirm the feature's minimum version is ≤ the declared language version.
3. Prefer the newest syntax that makes the intent clearer — but do not rewrite a working slice just to use a new feature.
4. Keep the analyzer build green (`TreatWarningsAsErrors` + SonarAnalyzer).

## Modernization order

When a slice is deliberately modernized:

1. File-scoped namespaces and nullable annotations.
2. Collection expressions with explicit target types.
3. Primary constructors where they remove boilerplate without changing the public shape.
4. `field`, null-conditional assignment, and extension members only after the TFM supports them.
5. Leave the domain model and public API shape unchanged unless the task asks for it.

## Upgrade notes

When the repository moves to a newer TFM:

- Update every `TargetFramework`, not only the API project.
- Bump package families together (EF Core, Npgsql provider, ASP.NET packages, test stack) so restore succeeds.
- Update the Docker base images and any CI `dotnet-version` to match.
- Add a migration after the package bump if the EF model surface changes; regenerate the snapshot through a new migration, never by hand-editing it.
- Re-run `dotnet build Bookify.sln` and `dotnet test Bookify.sln` before adopting any new language feature.
