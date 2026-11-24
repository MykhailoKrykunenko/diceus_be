namespace ClaimsModule.Domain.Common;

/// <summary>A business rule was broken. Mapped to HTTP 422 by the API.</summary>
public class DomainException(string message, string? ruleCode = null) : Exception(message)
{
    public string? RuleCode { get; } = ruleCode;
}
