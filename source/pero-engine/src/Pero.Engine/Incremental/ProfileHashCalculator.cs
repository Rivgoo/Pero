using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Lexicon;
using Pero.Engine.Data.Lexicon;

namespace Pero.Engine.Incremental;

/// <summary>
/// Computes deterministic, order-independent 64-bit fingerprints for <see cref="AnalysisProfile"/>
/// and <see cref="IUserLexicon"/> instances for incremental cache invalidation.
/// </summary>
internal static class ProfileHashCalculator
{
    public static ulong ComputeProfileHash(AnalysisProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        ulong hash = (ulong)profile.MaxSuggestionsPerDiagnostic * 0x9E3779B97F4A7C15UL;

        if (profile.DisabledRules is { Count: > 0 })
        {
            ulong xorSet = 0UL;
            foreach (RuleId ruleId in profile.DisabledRules)
                xorSet ^= Fnv1aHash.Compute64(ruleId.Value.AsSpan());

            hash = Fnv1aHash.Combine64(hash, xorSet ^ ((ulong)profile.DisabledRules.Count << 32));
        }

        if (profile.EnabledRules is { Count: > 0 })
        {
            ulong xorSet = 0UL;
            foreach (RuleId ruleId in profile.EnabledRules)
                xorSet ^= Fnv1aHash.Compute64(ruleId.Value.AsSpan());

            hash = Fnv1aHash.Combine64(hash, xorSet ^ 0xA5A5A5A5A5A5A5A5UL);
        }

        if (profile.DisabledCategories is { Count: > 0 })
        {
            ulong catMask = 0UL;
            foreach (DiagnosticCategory cat in profile.DisabledCategories)
                catMask |= 1UL << ((int)cat & 63);

            hash = Fnv1aHash.Combine64(hash, catMask);
        }

        if (profile.SeverityOverrides is { Count: > 0 })
        {
            ulong xorMap = 0UL;
            foreach ((RuleId ruleId, DiagnosticSeverity severity) in profile.SeverityOverrides)
            {
                ulong entryHash = Fnv1aHash.Combine64(
                    Fnv1aHash.Compute64(ruleId.Value.AsSpan()),
                    (ulong)(int)severity + 1UL);
                xorMap ^= entryHash;
            }

            hash = Fnv1aHash.Combine64(hash, xorMap);
        }

        if (profile.SessionIgnoredWords is { Count: > 0 })
        {
            ulong xorWords = 0UL;
            foreach (string word in profile.SessionIgnoredWords)
                xorWords ^= ComputeCaseFoldedHash(word.AsSpan());

            hash = Fnv1aHash.Combine64(hash, xorWords ^ ((ulong)profile.SessionIgnoredWords.Count << 24));
        }

        if (profile.LanguageOptions is { Count: > 0 })
        {
            ulong xorOpts = 0UL;
            foreach ((string key, string val) in profile.LanguageOptions)
            {
                ulong kvHash = Fnv1aHash.Combine64(
                    Fnv1aHash.Compute64(key.AsSpan()),
                    Fnv1aHash.Compute64(val.AsSpan()));
                xorOpts ^= kvHash;
            }

            hash = Fnv1aHash.Combine64(hash, xorOpts);
        }

        return hash;
    }

    public static ulong ComputeUserLexiconStamp(IUserLexicon? userLexicon)
    {
        if (userLexicon is null)
            return 0UL;

        if (userLexicon is InMemoryUserLexicon inMemory)
            return unchecked((ulong)inMemory.Revision + 1UL);

        IReadOnlyCollection<string> words = userLexicon.Words;
        ulong xorHash = (ulong)words.Count * 0x517CC1B727220A95UL;
        foreach (string word in words)
            xorHash ^= ComputeCaseFoldedHash(word.AsSpan());

        return xorHash;
    }

    private static ulong ComputeCaseFoldedHash(ReadOnlySpan<char> text)
    {
        ulong hash = 14695981039346656037UL;
        for (int i = 0; i < text.Length; i++)
        {
            char c = char.ToLowerInvariant(text[i]);
            hash ^= (byte)(c & 0xFF);
            hash *= 1099511628211UL;
            hash ^= (byte)(c >> 8);
            hash *= 1099511628211UL;
        }

        return hash;
    }
}
