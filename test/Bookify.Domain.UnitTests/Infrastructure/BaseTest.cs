using Bookify.Domain.Abstractions;

namespace Bookify.Domain.UnitTests.Infrastructure;

public abstract class BaseTest
{
    public static T AssertDomainEventWasPublished<T>(Entity entity)
        where T : class, IDomainEvent
    {
        return entity.GetDomainEvents().OfType<T>().SingleOrDefault()
               ?? throw new Exception($"{typeof(T).Name} was not published");
    }
}
