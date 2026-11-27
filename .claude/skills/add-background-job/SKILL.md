---
name: add-background-job
description: Use when adding a recurring or scheduled task, worker, cleanup job, outbox processor, or Quartz job to Bookify.
argument-hint: <what the job does, e.g. "delete expired bookings hourly">
---

# Add a Background Job (Quartz)

Recurring work in Bookify runs as a **Quartz `IJob`** in **Bookify.Infrastructure**, registered on the `IQuartzBuilder` from `AddBackgroundJobs`. The repo uses Quartz 4 (the `Quartz` package; `Quartz.Extensions.Hosting` is empty in 4.x) and does not use `BackgroundService`.

## Workflow

1. **Create the options class** in `src/Bookify.Infrastructure/{Feature}/` (bind an `appsettings` section).
2. **Create the job** in the same folder: `IJob`, `[DisallowConcurrentExecution]`, scheduler settings injected through options.
3. **Create the setup** (a static `Configure(IQuartzBuilder)` method) with `AddJob` + `AddTrigger`.
4. **Wire it** in `Infrastructure/DependencyInjection.AddBackgroundJobs` by calling the setup from the existing `AddQuartz(...)` callback.
5. **Add configuration** to `appsettings.json` / `appsettings.Development.json`.
6. **Build and test** the operation the job performs.

## Options

```csharp
namespace Bookify.Infrastructure.Bookings;

internal sealed class ExpiredBookingsOptions
{
    public int IntervalInSeconds { get; init; } = 3600;

    public int BatchSize { get; init; } = 100;
}
```

## Job

```csharp
using System.Data;
using Bookify.Application.Abstractions.Clock;
using Bookify.Application.Abstractions.Data;
using Dapper;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Quartz;

namespace Bookify.Infrastructure.Bookings;

[DisallowConcurrentExecution]
internal sealed class ExpiredBookingsJob : IJob
{
    private readonly ISqlConnectionFactory _sqlConnectionFactory;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly ExpiredBookingsOptions _options;
    private readonly ILogger<ExpiredBookingsJob> _logger;

    public ExpiredBookingsJob(
        ISqlConnectionFactory sqlConnectionFactory,
        IDateTimeProvider dateTimeProvider,
        IOptions<ExpiredBookingsOptions> options,
        ILogger<ExpiredBookingsJob> logger)
    {
        _sqlConnectionFactory = sqlConnectionFactory;
        _dateTimeProvider = dateTimeProvider;
        _options = options.Value;
        _logger = logger;
    }

    public async ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Starting {Job}", nameof(ExpiredBookingsJob));

        using IDbConnection connection = _sqlConnectionFactory.CreateConnection();

        const string sql = """
            DELETE FROM bookings
            WHERE id IN (
                SELECT id FROM bookings
                WHERE duration_end < @UtcNow
                ORDER BY duration_end
                LIMIT @BatchSize
            )
            """;

        int deleted = await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new { _dateTimeProvider.UtcNow, _options.BatchSize },
                cancellationToken: cancellationToken));

        _logger.LogInformation("Finished {Job}: {Deleted} rows", nameof(ExpiredBookingsJob), deleted);
    }
}
```

When the job should run a use case, inject the handler interface (`ICommandHandler<T>` / `IQueryHandler<,>`; `ISender` only in the transitional MediatR state) and call `Handle` instead of duplicating logic. Quartz 4 uses the Microsoft DI job factory, which creates a scope per execution, so scoped services (handlers, repositories, `ApplicationDbContext`) can be injected.

## Setup and registration

```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Quartz;

namespace Bookify.Infrastructure.Bookings;

internal static class ExpiredBookingsJobSetup
{
    public static void Configure(IQuartzBuilder builder)
    {
        const string jobName = nameof(ExpiredBookingsJob);

        builder
            .AddJob<ExpiredBookingsJob>((_, job) => job.WithIdentity(jobName))
            .AddTrigger<ExpiredBookingsJob>((serviceProvider, trigger) =>
            {
                ExpiredBookingsOptions options = serviceProvider
                    .GetRequiredService<IOptions<ExpiredBookingsOptions>>()
                    .Value;

                trigger
                    .ForJob(jobName)
                    .WithSchedule(SimpleScheduleBuilder.Create()
                        .WithInterval(TimeSpan.FromSeconds(options.IntervalInSeconds))
                        .RepeatForever());
            });
    }
}
```

In `Infrastructure/DependencyInjection.AddBackgroundJobs`, bind the options and call the setup from the existing `AddQuartz` callback:

```csharp
services.Configure<ExpiredBookingsOptions>(configuration.GetSection("ExpiredBookings"));

services.AddQuartz(builder =>
{
    ProcessOutboxMessagesJobSetup.Configure(builder);
    ExpiredBookingsJobSetup.Configure(builder);
});

services.AddQuartzHostedService(options => options.WaitForJobsToComplete = true);
```

In `appsettings.json`:

```json
"ExpiredBookings": {
  "IntervalInSeconds": 3600,
  "BatchSize": 100
}
```

## Rules

- Use `[DisallowConcurrentExecution]` so a slow run never overlaps itself.
- Implement Quartz 4's `ValueTask Execute(IJobExecutionContext, CancellationToken = default)` and honor the `cancellationToken` on every database call (use `CommandDefinition` with Dapper).
- Make the operation idempotent; jobs can be retried or run twice.
- Batch large deletes/updates; never load an unbounded set.
- Log start/end and row counts; let exceptions propagate so Quartz records the failure (or catch only when the next run can recover).
- No `BackgroundService`, `PeriodicTimer`, or `Task.Delay` loops for scheduling.
- Prefer a use case (handler `Handle`, or `ISender.Send` in the transitional state) over duplicating business rules inside the job.
- Add an options section and read it through `IOptions<T>`; do not hardcode intervals.
- Build after wiring: `dotnet build Bookify.sln`. Trigger the job manually in a test or a local run to confirm it executes.
