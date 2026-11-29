namespace Pero.Core.Common.Errors;

/// <summary>
/// Domain-neutral classification of engine and compilation errors.
/// Host adapters translate these values into transport-specific status codes.
/// </summary>
public enum ErrorType
{
    Failure = 0,
    NotFound = 1,
    Validation = 2,
    Conflict = 3,
    Format = 4,
    NotInitialized = 5,
    ResourceUnavailable = 6,
    Timeout = 7,
    Cancelled = 8
}
