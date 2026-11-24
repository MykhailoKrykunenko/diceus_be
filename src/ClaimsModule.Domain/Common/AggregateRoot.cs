using MediatR;

namespace ClaimsModule.Domain.Common;

/// <summary>
/// Consistency boundary. Carries the ROWVERSION token for optimistic concurrency
/// and collects domain events that the unit of work publishes during save.
/// </summary>
public abstract class AggregateRoot : AuditableEntity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public byte[] RowVer { get; private set; } = [];

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public void ClearDomainEvents() => _domainEvents.Clear();
}

/// <summary>
/// Something that happened in the domain. Events carry entity references, not ids:
/// keys are assigned when the entity is tracked, so handlers read them at dispatch time.
/// </summary>
public interface IDomainEvent : INotification
{
    DateTimeOffset OccurredAt { get; }
}
