using Pero.Core.Common.Results;
using Pero.Engine.Spelling.Penalty;
using Pero.Languages.Uk_UA.Configuration;

namespace Pero.Languages.Uk_UA.Dictionaries.Fuzzy;

/// <summary>
/// Builds a bounds-verified <see cref="SafePenaltyMatrix"/> directly from externalized <c>penalty_matrix.json</c>.
/// </summary>
public static class UkrainianPenaltyMatrixFactory
{
    internal static Result<SafePenaltyMatrix> CreateFromDto(PenaltyMatrixAssetDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        Result<PenaltyMatrixDefinition> defResult = PenaltyMatrixAssetMapper.ToDefinition(dto);
        if (defResult.IsFailure)
            return defResult.ToFailure<SafePenaltyMatrix>();

        return SafePenaltyMatrix.Create(defResult.Value);
    }
}
