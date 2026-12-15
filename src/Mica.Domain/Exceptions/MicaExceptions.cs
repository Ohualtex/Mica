namespace Mica.Domain.Exceptions;

/// <summary>
/// Base exception for all domain invariant and business rule violations in Mica.
/// </summary>
public class MicaDomainException : Exception
{
    public MicaDomainException(string message) : base(message)
    {
    }

    public MicaDomainException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// Raised when an entity receives invalid input or fails domain validation.
/// </summary>
public sealed class ValidationException : MicaDomainException
{
    public ValidationException(string message) : base(message)
    {
    }
}

/// <summary>
/// Raised when a space hierarchy change would introduce a parent-child cycle.
/// </summary>
public sealed class CycleDetectedException : MicaDomainException
{
    public CycleDetectedException(string message) : base(message)
    {
    }
}

/// <summary>
/// Raised when a duplicate semantic link or membership is attempted.
/// </summary>
public sealed class DuplicateRelationException : MicaDomainException
{
    public DuplicateRelationException(string message) : base(message)
    {
    }
}

/// <summary>
/// Raised when a requested domain record does not exist or is inaccessible.
/// </summary>
public sealed class EntityNotFoundException : MicaDomainException
{
    public EntityNotFoundException(string message) : base(message)
    {
    }
}

/// <summary>
/// Raised when an external AI provider call fails or returns an invalid response.
/// </summary>
public sealed class AiProviderException : Exception
{
    public AiProviderException(string message) : base(message)
    {
    }

    public AiProviderException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
