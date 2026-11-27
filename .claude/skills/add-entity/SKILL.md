---
name: add-entity
description: Use when adding an entity, aggregate, value object, domain event, error catalog, repository, database table, or EF Core configuration to Bookify.
argument-hint: <entity description, e.g. "Review with a rating and comment" or "Apartment amenity">
---

# Add a Domain Entity

Wire the entity through every layer, following the existing `Booking`, `Review`, and `User` slices. `Apartment` is the exception: it has a public constructor for seeding and no factory.

`Result<T>` is a C# 15 union: factories return the error or value directly (`return ReviewErrors.NotEligible;`, `return review;`). Never use `Result.Failure`, `.IsFailure`, `.Error`, or the union's `object?`-typed `Value`.

## Workflow

1. **Add value objects** in `src/Bookify.Domain/{Feature}/` — `sealed record` with a validating factory when the value has invariants.
2. **Add the entity** in `src/Bookify.Domain/{Feature}/{Entity}.cs`.
3. **Add the error catalog** in `src/Bookify.Domain/{Feature}/{Entity}Errors.cs`.
4. **Add domain events** under `src/Bookify.Domain/{Feature}/Events/`, one file each.
5. **Add the repository interface** in the Domain feature folder.
6. **Add the EF configuration** in `src/Bookify.Infrastructure/Configurations/{Entity}Configuration.cs`.
7. **Add the repository implementation** in `src/Bookify.Infrastructure/Repositories/{Entity}Repository.cs`.
8. **Register the repository** in `src/Bookify.Infrastructure/DependencyInjection.cs` (`AddPersistence`).
9. **Create the migration** with `/add-migration` (or the command below).
10. **Test** the invariants and events with `/add-tests`, then build.

## Value object

```csharp
using Bookify.Domain.Abstractions;

namespace Bookify.Domain.Reviews;

public sealed record Rating
{
    public static readonly Error Invalid = new("Rating.Invalid", "The rating is invalid");

    private Rating(int value) => Value = value;

    public int Value { get; init; }

    public static Result<Rating> Create(int value)
    {
        if (value is < 1 or > 5)
        {
            return Invalid;
        }

        return new Rating(value);
    }
}
```

Simple values can be a positional record (`public sealed record Name(string Value);`). Add a factory only when construction can fail.

## Entity

```csharp
using Bookify.Domain.Abstractions;
using Bookify.Domain.Reviews.Events;

namespace Bookify.Domain.Reviews;

public sealed class Review : Entity
{
    private Review(
        Guid id,
        Guid apartmentId,
        Guid bookingId,
        Guid userId,
        Rating rating,
        Comment comment,
        DateTime createdOnUtc)
        : base(id)
    {
        ApartmentId = apartmentId;
        BookingId = bookingId;
        UserId = userId;
        Rating = rating;
        Comment = comment;
        CreatedOnUtc = createdOnUtc;
    }

    private Review()
    {
    }

    public Guid ApartmentId { get; private set; }

    public Guid BookingId { get; private set; }

    public Guid UserId { get; private set; }

    public Rating Rating { get; private set; }

    public Comment Comment { get; private set; }

    public DateTime CreatedOnUtc { get; private set; }

    public static Result<Review> Create(
        Booking booking,
        Rating rating,
        Comment comment,
        DateTime createdOnUtc)
    {
        if (booking.Status != BookingStatus.Completed)
        {
            return ReviewErrors.NotEligible;
        }

        var review = new Review(
            Guid.NewGuid(),
            booking.ApartmentId,
            booking.Id,
            booking.UserId,
            rating,
            comment,
            createdOnUtc);

        review.RaiseDomainEvent(new ReviewCreatedDomainEvent(review.Id));

        return review;
    }
}
```

Entity rules:

- `sealed class` inheriting `Entity`; private parameterless constructor for EF (architecture tests enforce it); private setters; static factory for creation. `Apartment` is the seeded exception (public constructor, no factory); do not copy it for a new aggregate.
- Raise domain events inside the factory or state-changing method. `Entity` gives you `RaiseDomainEvent` and `GetDomainEvents`.
- Name timestamps `{Verb}OnUtc` and pass the clock value in from Application (`IDateTimeProvider.UtcNow`). Never call `DateTime.UtcNow` in the Domain.
- No EF Core, Infrastructure, or Application types in the Domain.
- Collections that are not entities (for example `List<Amenity>`) can be stored as owned/primitive collections; relationships to other aggregates use FK ids, not navigation properties.

## Error catalog

```csharp
using Bookify.Domain.Abstractions;

namespace Bookify.Domain.Reviews;

public static class ReviewErrors
{
    public static readonly Error NotEligible = new(
        "Review.NotEligible",
        "The review is not eligible because the booking is not yet completed");
}
```

Codes are `"{FeatureSingular}.{Reason}"`. Use `static readonly` for singletons and a static factory when the message needs an id. The existing catalogs contain copy/paste bugs (`Booking.Found`, `User.Found`, and a duplicate `Booking.NotReserved` on `NotConfirmed`); use the correct `*.NotFound` / `*.NotConfirmed` codes in new code and do not copy those defects.

## Domain event

```csharp
using Bookify.Domain.Abstractions;

namespace Bookify.Domain.Reviews.Events;

public sealed record ReviewCreatedDomainEvent(Guid ReviewId) : IDomainEvent;
```

Sealed record, suffix `DomainEvent`, one per file, carrying ids rather than entities. Events are written to the outbox; the Quartz job dispatches them through `IDomainEventsDispatcher`. Do not dispatch them yourself.

Application handlers implement `IDomainEventHandler<TEvent>`; Scrutor registers them by assembly scan.

## Repository interface

```csharp
namespace Bookify.Domain.Reviews;

public interface IReviewRepository
{
    void Add(Review review);

    Task<Review?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
}
```

Only add the methods the use cases need. Load aggregates whole; queries that back a DTO go through Dapper, not the repository.

## EF configuration

```csharp
using Bookify.Domain.Abstractions;
using Bookify.Domain.Apartments;
using Bookify.Domain.Bookings;
using Bookify.Domain.Reviews;
using Bookify.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Bookify.Infrastructure.Configurations;

internal sealed class ReviewConfiguration : IEntityTypeConfiguration<Review>
{
    public void Configure(EntityTypeBuilder<Review> builder)
    {
        builder.ToTable("reviews");

        builder.HasKey(review => review.Id);

        builder.Property(review => review.Rating)
            .HasConversion(rating => rating.Value, value => ToRating(value));

        builder.Property(review => review.Comment)
            .HasMaxLength(200)
            .HasConversion(comment => comment.Value, value => new Comment(value));

        builder.HasOne<Booking>()
            .WithMany()
            .HasForeignKey(review => review.BookingId);
    }

    private static Rating ToRating(int value) => Rating.Create(value) switch
    {
        Rating rating => rating,
        Error error => throw new InvalidOperationException(
            $"Stored rating value {value} is invalid: {error.Code}"),
        null => throw new InvalidOperationException(
            $"Stored rating value {value} produced a default result")
    };
}
```

- `internal sealed`, `IEntityTypeConfiguration<T>`, picked up automatically by `ApplyConfigurationsFromAssembly`.
- `ToTable` with the plural snake_case name; PostgreSQL uses snake_case via `UseSnakeCaseNamingConvention()`.
- Value objects: `OwnsOne` for groups (`Address`, `Money`, `DateRange`), `HasConversion` for single-value objects (`Name`, `Comment`, `Rating`).
- Relationships are FK-only: `HasOne<T>().WithMany().HasForeignKey(...)`; no navigations.
- Add `builder.Property<uint>("Version").IsRowVersion();` when the aggregate needs optimistic concurrency (see `ApartmentConfiguration`).
- You do **not** add a `DbSet`; `ApplicationDbContext` uses `Set<T>()` and applies configurations from the assembly.

## Repository implementation

```csharp
using Bookify.Domain.Reviews;

namespace Bookify.Infrastructure.Repositories;

internal sealed class ReviewRepository : Repository<Review>, IReviewRepository
{
    public ReviewRepository(ApplicationDbContext dbContext)
        : base(dbContext)
    {
    }
}
```

Then register it:

```csharp
services.AddScoped<IReviewRepository, ReviewRepository>();
```

`Repository<T>` supplies `GetByIdAsync` and `Add`; override only when a relationship needs special handling (see `UserRepository`).

## Migration

```bash
dotnet ef migrations add Add_{Plural} --project src/Bookify.Infrastructure --startup-project src/Bookify.Api
```

Review the generated `Up`/`Down` for snake_case, keys, conversions, and unexpected drops. Details: `/add-migration`.

## Rules

- If the user also wants use cases, continue with `/add-feature`.
- Run `dotnet build Bookify.sln` and the relevant tests when done. Architecture tests enforce entity shape and layer boundaries.
