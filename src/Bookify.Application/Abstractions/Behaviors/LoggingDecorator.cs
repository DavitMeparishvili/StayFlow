using Bookify.Application.Abstractions.Messaging;
using Bookify.Domain.Abstractions;
using Microsoft.Extensions.Logging;
using Serilog.Context;

namespace Bookify.Application.Abstractions.Behaviors;

internal static class LoggingDecorator
{
    internal sealed class CommandBaseHandler<TCommand>(
        ICommandHandler<TCommand> innerHandler,
        ILogger<CommandBaseHandler<TCommand>> logger)
        : ICommandHandler<TCommand>
        where TCommand : ICommand
    {
        public async Task<Result> Handle(TCommand command, CancellationToken cancellationToken)
        {
            string name = typeof(TCommand).Name;

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Executing command {Command}", name);
            }

            Result result = await innerHandler.Handle(command, cancellationToken);

            Error? error = result switch
            {
                Success => null,
                Error failure => failure,
                _ => Error.NullValue
            };

            if (error is null)
            {
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("Command {Command} processed successfully", name);
                }
            }
            else
            {
                using (LogContext.PushProperty("Error", error, true))
                {
                    logger.LogError("Command {Command} processed with error", name);
                }
            }

            return result;
        }
    }

    internal sealed class CommandHandler<TCommand, TResponse>(
        ICommandHandler<TCommand, TResponse> innerHandler,
        ILogger<CommandHandler<TCommand, TResponse>> logger)
        : ICommandHandler<TCommand, TResponse>
        where TCommand : ICommand<TResponse>
    {
        public async Task<Result<TResponse>> Handle(
            TCommand command,
            CancellationToken cancellationToken)
        {
            string name = typeof(TCommand).Name;

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Executing command {Command}", name);
            }

            Result<TResponse> result = await innerHandler.Handle(command, cancellationToken);

            Error? error = result switch
            {
                TResponse => null,
                Error failure => failure,
                _ => Error.NullValue
            };

            if (error is null)
            {
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("Command {Command} processed successfully", name);
                }
            }
            else
            {
                using (LogContext.PushProperty("Error", error, true))
                {
                    logger.LogError("Command {Command} processed with error", name);
                }
            }

            return result;
        }
    }

    internal sealed class QueryHandler<TQuery, TResponse>(
        IQueryHandler<TQuery, TResponse> innerHandler,
        ILogger<QueryHandler<TQuery, TResponse>> logger)
        : IQueryHandler<TQuery, TResponse>
        where TQuery : IQuery<TResponse>
    {
        public async Task<Result<TResponse>> Handle(
            TQuery query,
            CancellationToken cancellationToken)
        {
            string name = typeof(TQuery).Name;

            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation("Executing query {Query}", name);
            }

            Result<TResponse> result = await innerHandler.Handle(query, cancellationToken);

            Error? error = result switch
            {
                TResponse => null,
                Error failure => failure,
                _ => Error.NullValue
            };

            if (error is null)
            {
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("Query {Query} processed successfully", name);
                }
            }
            else
            {
                using (LogContext.PushProperty("Error", error, true))
                {
                    logger.LogError("Query {Query} processed with error", name);
                }
            }

            return result;
        }
    }
}
