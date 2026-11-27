using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Quartz;

namespace Bookify.Infrastructure.Outbox;

internal static class ProcessOutboxMessagesJobSetup
{
    public static void Configure(IQuartzBuilder builder)
    {
        const string jobName = nameof(ProcessOutboxMessagesJob);

        builder
            .AddJob<ProcessOutboxMessagesJob>((_, job) => job.WithIdentity(jobName))
            .AddTrigger<ProcessOutboxMessagesJob>((serviceProvider, trigger) =>
            {
                OutboxOptions outboxOptions = serviceProvider
                    .GetRequiredService<IOptions<OutboxOptions>>()
                    .Value;

                trigger
                    .ForJob(jobName)
                    .WithSchedule(SimpleScheduleBuilder.Create()
                        .WithInterval(TimeSpan.FromSeconds(outboxOptions.IntervalInSeconds))
                        .RepeatForever());
            });
    }
}
