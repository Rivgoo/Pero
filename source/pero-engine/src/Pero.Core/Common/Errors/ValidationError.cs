namespace Pero.Core.Common.Errors;

/// <summary>
/// Aggregates one or more validation errors produced while validating commands, profiles, or configuration models.
/// </summary>
public sealed class ValidationError : Error
{
    public ValidationError(IEnumerable<Error> errors)
        : base("Validation.General", "One or more validation errors occurred.", ErrorType.Validation)
    {
        ArgumentNullException.ThrowIfNull(errors);

        var list = errors.ToList();
        if (list.Count == 0)
            throw new ArgumentException("ValidationError must contain at least one Error entry.", nameof(errors));

        if (list.Exists(static e => e is null))
            throw new ArgumentException("ValidationError cannot contain null Error entries.", nameof(errors));

        Errors = list.AsReadOnly();
    }

    public IReadOnlyList<Error> Errors { get; }

    public static ValidationError FromErrors(IEnumerable<Error> errors) => new(errors);

    public override bool Equals(Error? other)
    {
        if (other is not ValidationError validationError || !base.Equals(validationError))
            return false;

        if (Errors.Count != validationError.Errors.Count)
            return false;

        for (int i = 0; i < Errors.Count; i++)
            if (!Errors[i].Equals(validationError.Errors[i]))
                return false;

        return true;
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(base.GetHashCode());

        foreach (var error in Errors)
            hash.Add(error);

        return hash.ToHashCode();
    }
}
