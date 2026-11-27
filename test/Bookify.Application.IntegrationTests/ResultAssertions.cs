using Bookify.Domain.Abstractions;
using Xunit.Sdk;

namespace Bookify.Application.IntegrationTests;

internal static class ResultAssertions
{
    public static T AssertSuccess<T>(Result<T> result) => result switch
    {
        T value => value,
        Error error => throw new XunitException($"Expected success, got {error.Code}"),
        null => throw new XunitException("Default union result")
    };

    public static Success AssertSuccess(Result result) => result switch
    {
        Success success => success,
        Error error => throw new XunitException($"Expected success, got {error.Code}"),
        null => throw new XunitException("Default union result")
    };

    public static Error AssertFailure<T>(Result<T> result) => result switch
    {
        Error error => error,
        _ => throw new XunitException("Expected failure")
    };

    public static Error AssertFailure(Result result) => result switch
    {
        Error error => error,
        _ => throw new XunitException("Expected failure")
    };
}
