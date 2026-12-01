using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.Kinematics;
using Pero.Engine.Spelling.Penalty;

namespace Pero.Engine.Spelling.Resolvers;

/// <summary>
/// Tier-1C O(L) keyboard column/row and single-hand shift recovery (TYP-A16..TYP-A19).
/// Recovers 100%-garbled words caused by hands resting +/-1 column or +/-1 row off home position.
/// </summary>
public sealed class KeyboardShiftResolver<TTag>(
    IMorphologicalLexicon<TTag> lexicon,
    SafePenaltyMatrix penaltyMatrix)
    where TTag : MorphologicalTag
{
    private const int MinWholeShiftLength = 4;
    private const int MinSingleHandShiftLength = 5;
    private const int MaxShiftWordLength = 32;
    private const float WholeShiftEditCost = 0.35f;
    private const float SingleHandShiftEditCost = 0.42f;
    private const float ShiftConfidence = 0.90f;

    private readonly IMorphologicalLexicon<TTag> _lexicon = lexicon ?? throw new ArgumentNullException(nameof(lexicon));
    private readonly SafePenaltyMatrix _penaltyMatrix = penaltyMatrix ?? throw new ArgumentNullException(nameof(penaltyMatrix));

    public void CollectCandidates(
        ReadOnlySpan<char> word,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);

        KeyboardKinematicsTable kinematics = _penaltyMatrix.Kinematics;
        if (kinematics.AlphabetSize == 0 || word.Length < MinWholeShiftLength || word.Length > MaxShiftWordLength)
            return;

        Span<char> buffer = stackalloc char[word.Length];
        IReadOnlyList<char> alphabet = _penaltyMatrix.Alphabet;

        ProbeShift(word, buffer, alphabet, ShiftDirection.Left, HandScope.Both, WholeShiftEditCost, destination);
        ProbeShift(word, buffer, alphabet, ShiftDirection.Right, HandScope.Both, WholeShiftEditCost, destination);
        ProbeShift(word, buffer, alphabet, ShiftDirection.Up, HandScope.Both, WholeShiftEditCost, destination);
        ProbeShift(word, buffer, alphabet, ShiftDirection.Down, HandScope.Both, WholeShiftEditCost, destination);

        if (kinematics.HasBiomechanics && word.Length >= MinSingleHandShiftLength)
        {
            ProbeShift(word, buffer, alphabet, ShiftDirection.Left, HandScope.LeftOnly, SingleHandShiftEditCost, destination);
            ProbeShift(word, buffer, alphabet, ShiftDirection.Right, HandScope.LeftOnly, SingleHandShiftEditCost, destination);
            ProbeShift(word, buffer, alphabet, ShiftDirection.Left, HandScope.RightOnly, SingleHandShiftEditCost, destination);
            ProbeShift(word, buffer, alphabet, ShiftDirection.Right, HandScope.RightOnly, SingleHandShiftEditCost, destination);
        }
    }

    private void ProbeShift(
        ReadOnlySpan<char> word,
        Span<char> buffer,
        IReadOnlyList<char> alphabet,
        ShiftDirection direction,
        HandScope scope,
        float editCost,
        ICollection<CorrectionCandidate<TTag>> destination)
    {
        KeyboardKinematicsTable kinematics = _penaltyMatrix.Kinematics;
        int shiftedCount = 0;

        for (int i = 0; i < word.Length; i++)
        {
            int idx = _penaltyMatrix.GetCharIndex(word[i]);
            if (idx < 0)
                return;

            bool shouldShift = scope switch
            {
                HandScope.LeftOnly => !kinematics.IsRightHand(idx),
                HandScope.RightOnly => kinematics.IsRightHand(idx),
                _ => true
            };

            if (!shouldShift)
            {
                buffer[i] = word[i];
                continue;
            }

            int nextIdx = direction switch
            {
                ShiftDirection.Left => kinematics.GetShiftLeft(idx),
                ShiftDirection.Right => kinematics.GetShiftRight(idx),
                ShiftDirection.Up => kinematics.GetShiftUp(idx),
                ShiftDirection.Down => kinematics.GetShiftDown(idx),
                _ => -1
            };

            if (nextIdx < 0)
                return;

            buffer[i] = alphabet[nextIdx];
            shiftedCount++;
        }

        if (shiftedCount < 2)
            return;

        if (!_lexicon.TryGetFrequencyAndTags(buffer, out byte freq, out TTag[] tags))
            return;

        float baseScore = editCost - (freq * 0.025f) - (ShiftConfidence * 0.35f);
        destination.Add(new CorrectionCandidate<TTag>(
            buffer.ToString(),
            editCost,
            freq,
            baseScore,
            tags,
            ShiftConfidence,
            "KeyboardShift"));
    }

    private enum ShiftDirection
    {
        Left,
        Right,
        Up,
        Down
    }

    private enum HandScope
    {
        Both,
        LeftOnly,
        RightOnly
    }
}
