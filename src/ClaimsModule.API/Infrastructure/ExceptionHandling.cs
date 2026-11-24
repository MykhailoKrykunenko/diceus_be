using ClaimsModule.Application.Common.Exceptions;
using ClaimsModule.Domain.Common;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace ClaimsModule.API.Infrastructure;

/// <summary>
/// One place that turns exceptions into the error body of spec 10.4:
/// { type, title, status, errors: { field: [messages] } } plus ruleCode / allowedTransitions where relevant.
/// </summary>
public sealed class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger, IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problem = exception switch
        {
            ValidationException validation => Validation(validation),
            DomainException domain => Domain(domain),
            NotFoundException notFound => Problem(StatusCodes.Status404NotFound, "NotFound", notFound.Message),
            ConcurrencyConflictException conflict => Problem(StatusCodes.Status409Conflict, "ConcurrencyConflict", conflict.Message),
            UnauthenticatedException auth => Problem(StatusCodes.Status401Unauthorized, "Unauthenticated", auth.Message),
            BadHttpRequestException bad => Problem(StatusCodes.Status400BadRequest, "BadRequest", bad.Message),
            _ => null
        };

        if (problem is null)
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
            problem = Problem(StatusCodes.Status500InternalServerError, "ServerError", "An unexpected error occurred.");
        }

        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception
        });
    }

    private static ProblemDetails Validation(ValidationException exception)
    {
        var errors = exception.Errors
            .GroupBy(e => NormaliseField(e.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray());

        return new ValidationProblemDetails(errors)
        {
            Type = "ValidationError",
            Title = "One or more validation errors occurred.",
            Status = StatusCodes.Status422UnprocessableEntity
        };
    }

    private static ProblemDetails Domain(DomainException exception)
    {
        var problem = new ValidationProblemDetails(exception.Errors.ToDictionary(e => e.Key, e => e.Value))
        {
            Type = "ValidationError",
            Title = exception.Message,
            Status = StatusCodes.Status422UnprocessableEntity
        };

        if (exception.RuleCode is not null)
        {
            problem.Extensions["ruleCode"] = exception.RuleCode;
        }

        foreach (var (key, value) in exception.Extensions)
        {
            problem.Extensions[key] = value;
        }

        return problem;
    }

    private static ProblemDetails Problem(int status, string type, string title) =>
        new() { Status = status, Type = type, Title = title };

    /// <summary>"InitialReserve.Amount" stays as is; "Parties[0].LastName" too. Only empty names get a key.</summary>
    private static string NormaliseField(string propertyName) => string.IsNullOrWhiteSpace(propertyName) ? "Request" : propertyName;
}
