using System.Diagnostics.CodeAnalysis;

namespace Inventory.Core.Domain;

public enum DomainErrorCode
{
    ValidationFailed = 1,
    SkuNotFound = 2,
    ReservationNotFound = 3,
    InsufficientStock = 4,
    InvalidStateTransition = 5,
    IdempotencyConflict = 6
}

public sealed record DomainError(DomainErrorCode Code, string Message);

public readonly record struct DomainResult<T>
{
    private DomainResult(T value)
    {
        Value = value;
        Error = null;
        IsSuccess = true;
    }

    private DomainResult(DomainError error)
    {
        Value = default;
        Error = error;
        IsSuccess = false;
    }

    public T? Value { get; }

    public DomainError? Error { get; }

    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess { get; }

    public static DomainResult<T> Success(T value) => new(value);

    public static DomainResult<T> Failure(DomainErrorCode code, string message) =>
        new(new DomainError(code, message));
}
