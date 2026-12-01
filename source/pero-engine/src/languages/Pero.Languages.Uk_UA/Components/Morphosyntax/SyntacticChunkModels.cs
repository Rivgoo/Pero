using Pero.Core.Document;
using Pero.Languages.Uk_UA.Components.Spelling.Context;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Morphosyntax;

public enum SyntacticChunkKind : byte
{
    None = 0,
    PrepositionalPhrase = 1,
    NounPhrase = 2,
    NumeralPhrase = 3,
    VerbPhrase = 4
}

public enum ConflictRelationKind : byte
{
    PrepositionCase = 0,
    AdjectiveNounAgreement = 1,
    NumeralNounAgreement = 2,
    NumeralGenderAgreement = 3,
    SubjectVerbAgreement = 4,
    ModalInfinitiveGovernment = 5
}

/// <summary>
/// Compact shallow constituent span detected within a single Ukrainian clause.
/// </summary>
public sealed record SyntacticChunk(
    SyntacticChunkKind Kind,
    int SentenceIndex,
    int ClauseIndex,
    int StartTokenDocIndex,
    int EndTokenDocIndex,
    int GovernorTokenDocIndex,
    int HeadTokenDocIndex,
    IReadOnlyList<int> ModifierTokenDocIndices,
    bool ContainsOovSlot,
    int OovTokenDocIndex,
    CaseMask GoverningCaseMask,
    bool PrecededByCoordinatingConjunction = false,
    bool HasCoordinatedModifiers = false);

/// <summary>
/// Represents an unresolved morphosyntactic disagreement detected during bidirectional AC-3 analysis
/// after preserving the soft-fallback invariant on candidate domains.
/// </summary>
public readonly record struct AgreementConflict(
    ConflictRelationKind Relation,
    SyntacticChunkKind ChunkKind,
    int GovernorTokenDocIndex,
    int CulpritTokenDocIndex,
    PartOfSpeech ExpectedPos,
    CaseMask ExpectedCases,
    GenderMask ExpectedGenders,
    NumberMask ExpectedNumbers,
    AnimacyMask ExpectedAnimacy,
    PersonMask ExpectedPersons,
    TenseMask ExpectedTenses,
    bool RequiresInfinitive);

/// <summary>
/// Ukrainian-specific syntactic annotation layer extending <see cref="ISyntacticChunkLayer"/>
/// with bidirectional spell-check constraints, packed bitmask domains, and detected agreement conflicts.
/// </summary>
public interface IUkSyntacticChunkLayer : ISyntacticChunkLayer
{
    bool TryGetTokenConstraint(int tokenDocumentIndex, out UkrainianAgreementContext constraint);
    IReadOnlyList<AgreementConflict> GetSentenceConflicts(int sentenceIndex);
    IReadOnlyList<SyntacticChunk> GetSentenceChunks(int sentenceIndex);
    IReadOnlyList<PackedUkTag> GetPackedTags(int tokenDocumentIndex);
}

public sealed class UkSyntacticChunkLayer : IUkSyntacticChunkLayer
{
    private readonly IReadOnlyList<SyntacticChunk>[] _chunksBySentence;
    private readonly IReadOnlyList<AgreementConflict>[] _conflictsBySentence;
    private readonly IReadOnlyList<SyntacticConstituentSpan>[] _coreSpansBySentence;
    private readonly Dictionary<int, UkrainianAgreementContext> _constraintsByToken;
    private readonly PackedUkTag[][] _packedTagsByToken;

    public UkSyntacticChunkLayer(
        IReadOnlyList<SyntacticChunk>[] chunksBySentence,
        IReadOnlyList<AgreementConflict>[] conflictsBySentence,
        Dictionary<int, UkrainianAgreementContext> constraintsByToken,
        PackedUkTag[][] packedTagsByToken)
    {
        ArgumentNullException.ThrowIfNull(chunksBySentence);
        ArgumentNullException.ThrowIfNull(conflictsBySentence);
        ArgumentNullException.ThrowIfNull(constraintsByToken);
        ArgumentNullException.ThrowIfNull(packedTagsByToken);

        _chunksBySentence = chunksBySentence;
        _conflictsBySentence = conflictsBySentence;
        _constraintsByToken = constraintsByToken;
        _packedTagsByToken = packedTagsByToken;
        _coreSpansBySentence = BuildCoreConstituents(chunksBySentence, conflictsBySentence);
    }

    public string LayerId => "uk-UA.syntactic-chunks";

    public IReadOnlyList<SyntacticConstituentSpan> GetSentenceConstituents(int sentenceIndex) =>
        (uint)sentenceIndex < (uint)_coreSpansBySentence.Length
            ? _coreSpansBySentence[sentenceIndex] ?? []
            : [];

    public bool TryGetTokenConstraint(int tokenDocumentIndex, out UkrainianAgreementContext constraint)
    {
        if (_constraintsByToken.TryGetValue(tokenDocumentIndex, out UkrainianAgreementContext? found))
        {
            constraint = found;
            return true;
        }

        constraint = UkrainianAgreementContext.Unconstrained;
        return false;
    }

    public IReadOnlyList<AgreementConflict> GetSentenceConflicts(int sentenceIndex) =>
        (uint)sentenceIndex < (uint)_conflictsBySentence.Length
            ? _conflictsBySentence[sentenceIndex] ?? []
            : [];

    public IReadOnlyList<SyntacticChunk> GetSentenceChunks(int sentenceIndex) =>
        (uint)sentenceIndex < (uint)_chunksBySentence.Length
            ? _chunksBySentence[sentenceIndex] ?? []
            : [];

    public IReadOnlyList<PackedUkTag> GetPackedTags(int tokenDocumentIndex) =>
        (uint)tokenDocumentIndex < (uint)_packedTagsByToken.Length
            ? _packedTagsByToken[tokenDocumentIndex] ?? []
            : [];

    private static IReadOnlyList<SyntacticConstituentSpan>[] BuildCoreConstituents(
        IReadOnlyList<SyntacticChunk>[] chunksBySentence,
        IReadOnlyList<AgreementConflict>[] conflictsBySentence)
    {
        var result = new IReadOnlyList<SyntacticConstituentSpan>[chunksBySentence.Length];

        for (int s = 0; s < chunksBySentence.Length; s++)
        {
            IReadOnlyList<SyntacticChunk>? chunks = chunksBySentence[s];
            if (chunks is null || chunks.Count == 0)
            {
                result[s] = [];
                continue;
            }

            IReadOnlyList<AgreementConflict>? conflicts = s < conflictsBySentence.Length ? conflictsBySentence[s] : null;
            var spans = new SyntacticConstituentSpan[chunks.Count];

            for (int c = 0; c < chunks.Count; c++)
            {
                SyntacticChunk ch = chunks[c];
                bool hasConflict = HasOverlappingConflict(ch, conflicts);
                spans[c] = new SyntacticConstituentSpan(
                    ch.Kind.ToString(),
                    ch.SentenceIndex,
                    ch.StartTokenDocIndex,
                    ch.EndTokenDocIndex,
                    ch.HeadTokenDocIndex,
                    hasConflict);
            }

            result[s] = spans;
        }

        return result;
    }

    private static bool HasOverlappingConflict(SyntacticChunk chunk, IReadOnlyList<AgreementConflict>? conflicts)
    {
        if (conflicts is null || conflicts.Count == 0)
            return false;

        for (int i = 0; i < conflicts.Count; i++)
        {
            int culprit = conflicts[i].CulpritTokenDocIndex;
            if (culprit >= chunk.StartTokenDocIndex && culprit <= chunk.EndTokenDocIndex)
                return true;
        }

        return false;
    }
}
