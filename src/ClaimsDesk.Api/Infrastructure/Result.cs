using ClaimsDesk.Api.Domain;

namespace ClaimsDesk.Api.Infrastructure;

/// <summary>An expected failure. Endpoints turn it into a Problem Details response.</summary>
public abstract record Failure
{
    public sealed record NotFound : Failure;

    public sealed record Forbidden(string Message) : Failure;

    /// <summary>Someone else changed the record first.</summary>
    public sealed record Stale : Failure;

    public sealed record Refused(RuleError Error) : Failure;

    public sealed record Invalid(IReadOnlyDictionary<string, string[]> Errors) : Failure
    {
        public Invalid(string field, string message)
            : this(new Dictionary<string, string[]> { [field] = [message] })
        {
        }
    }

    public static readonly Failure Missing = new NotFound();
    public static readonly Failure Conflict = new Stale();
    public static readonly Failure NotOwner =
        new Forbidden("Only the adjuster who owns this claim can do that.");
}

public sealed class Result<T>
{
    private Result(T? value, Failure? failure)
    {
        Value = value;
        Failure = failure;
    }

    public T? Value { get; }
    public Failure? Failure { get; }

    public static implicit operator Result<T>(T value) => new(value, null);
    public static implicit operator Result<T>(Failure failure) => new(default, failure);
    public static implicit operator Result<T>(RuleError error) => new(default, new Failure.Refused(error));

    public TOut Match<TOut>(Func<T, TOut> ok, Func<Failure, TOut> failed) =>
        Failure is null ? ok(Value!) : failed(Failure);
}
