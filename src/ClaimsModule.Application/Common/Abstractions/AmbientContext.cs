namespace ClaimsModule.Application.Common.Abstractions;

/// <summary>
/// Tenant and user for code that runs outside an HTTP request (Hangfire jobs). The request context
/// consults it first, so query filters and audit stamping work the same way inside jobs.
/// </summary>
public static class AmbientContext
{
    private static readonly AsyncLocal<Scope?> Current = new();

    public static Guid? OrganisationId => Current.Value?.OrganisationId;
    public static bool IsActive => Current.Value is not null;
    public static Guid? UserId => Current.Value?.UserId;

    public static IDisposable Begin(Guid organisationId, Guid? userId = null)
    {
        var previous = Current.Value;
        Current.Value = new Scope(organisationId, userId);
        return new Restore(previous);
    }

    private sealed record Scope(Guid OrganisationId, Guid? UserId);

    private sealed class Restore(Scope? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
