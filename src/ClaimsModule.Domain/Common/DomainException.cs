namespace ClaimsModule.Domain.Common;

/// <summary>
/// A business rule was broken. The API maps it to HTTP 422 with the errors dictionary
/// in the format of spec 10.4. <see cref="Extensions"/> carries extra data such as the
/// allowed next statuses for an invalid transition (BR-ST-01).
/// </summary>
public class DomainException : Exception
{
    public DomainException(string field, string message, string? ruleCode = null)
        : this(new Dictionary<string, string[]> { [field] = [message] }, message, ruleCode)
    {
    }

    public DomainException(IReadOnlyDictionary<string, string[]> errors, string message, string? ruleCode = null)
        : base(message)
    {
        Errors = errors;
        RuleCode = ruleCode;
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
    public string? RuleCode { get; }
    public IDictionary<string, object?> Extensions { get; } = new Dictionary<string, object?>();
}
