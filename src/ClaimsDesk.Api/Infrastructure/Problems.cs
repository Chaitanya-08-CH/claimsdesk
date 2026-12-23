using System.Diagnostics;
using ClaimsDesk.Api.Domain;
using Microsoft.AspNetCore.Diagnostics;
using Npgsql;

namespace ClaimsDesk.Api.Infrastructure;

/// <summary>One error format for the whole API: Problem Details with a code and a trace ID.</summary>
public static class Problems
{
    public static IResult ToHttp(this Failure failure) => failure switch
    {
        Failure.NotFound => Create(404, "not_found", "Not found."),
        Failure.Forbidden f => Create(403, "forbidden", f.Message),
        Failure.Stale => Create(412, "edit_conflict", "Someone changed this claim. Reload to see the latest version."),
        Failure.Refused f => Create(f.Error == RuleError.SelfApproval ? 403 : 409, f.Error.Code, f.Error.Message),
        Failure.Invalid f => Create(422, "validation_failed", "Some fields need attention.", f.Errors),
        _ => throw new UnreachableException(),
    };

    public static IResult Create(
        int status, string code, string title, IReadOnlyDictionary<string, string[]>? errors = null)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = code };
        if (errors is not null)
        {
            extensions["errors"] = errors;
        }

        return TypedResults.Problem(statusCode: status, title: title, extensions: extensions);
    }

    /// <summary>Fills in what every problem response must have, including those made by the framework.</summary>
    public static void Customize(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;
        problem.Extensions["traceId"] = Activity.Current?.TraceId.ToString() ?? context.HttpContext.TraceIdentifier;
        problem.Type ??= problem.Status switch // The framework has no type for these.
        {
            413 => "https://tools.ietf.org/html/rfc9110#section-15.5.14",
            428 => "https://tools.ietf.org/html/rfc6585#section-3",
            429 => "https://tools.ietf.org/html/rfc6585#section-4",
            _ => "about:blank",
        };
        if (problem.Extensions.ContainsKey("code"))
        {
            return;
        }

        var (code, title) = problem.Status switch
        {
            400 => ("bad_request", "The request could not be read."),
            401 => ("not_signed_in", "Sign in to continue."),
            403 => ("forbidden", "Your role doesn't allow this."),
            404 => ("not_found", "Not found."),
            405 => ("method_not_allowed", "This address doesn't support that method."),
            413 => ("too_large", "The request is too large."),
            415 => ("unsupported_media_type", "Send JSON."),
            429 => ("too_many_requests", "Too many requests. Wait a minute and try again."),
            503 => ("unavailable", "The database can't be reached. Try again soon."),
            _ => ("unexpected", "Something went wrong."),
        };
        problem.Extensions["code"] = code;
        problem.Title = title;
        problem.Detail = null;
    }
}

public sealed partial class UnexpectedErrorHandler(
    IProblemDetailsService problems, ILogger<UnexpectedErrorHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.StatusCode = 499; // The browser left; nobody reads this.
            return true;
        }

        var status = exception switch
        {
            BadHttpRequestException bad => bad.StatusCode,
            _ when IsDatabaseDown(exception) => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        };
        if (status >= 500)
        {
            // Database messages can quote row values, so only the kind, code and place are logged.
            var sqlState = Causes(exception).OfType<PostgresException>().FirstOrDefault()?.SqlState ?? "none";
            LogUnexpected(
                exception.GetType().Name, sqlState, httpContext.Request.Method,
                httpContext.GetEndpoint()?.DisplayName ?? "unknown", exception.StackTrace);
        }

        httpContext.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = { Status = status },
        });
    }

    private static bool IsDatabaseDown(Exception exception) =>
        Causes(exception).Any(e =>
            e is NpgsqlException and not PostgresException
            || e is PostgresException { SqlState: "57P01" or "57P02" or "57P03" or "53300" });

    private static IEnumerable<Exception> Causes(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
        {
            yield return exception;
        }
    }

    [LoggerMessage(LogLevel.Error, "{Kind} (database code {SqlState}) in {Method} {Endpoint}\n{Trace}")]
    private partial void LogUnexpected(string kind, string sqlState, string method, string endpoint, string? trace);
}
