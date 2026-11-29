using Pero.Core.Common.Guards;
using Pero.Languages.Uk_UA.Tools.Console.Constants;

namespace Pero.Languages.Uk_UA.Tools.Console.Services;

public sealed class FrequencyQuantizer
{
    public Dictionary<string, byte> Quantize(IReadOnlyDictionary<string, long> rawFrequencies)
    {
        Guard.NotNull(rawFrequencies);

        var result = new Dictionary<string, byte>(rawFrequencies.Count, StringComparer.OrdinalIgnoreCase);
        if (rawFrequencies.Count == 0)
            return result;

        long maxFrequency = 0;
        foreach (long freq in rawFrequencies.Values)
        {
            if (freq > maxFrequency)
                maxFrequency = freq;
        }

        if (maxFrequency <= 0)
            return result;

        double logMax = Math.Log(maxFrequency + 1d);

        foreach ((string word, long count) in rawFrequencies)
        {
            double logCurrent = Math.Log(Math.Max(0L, count) + 1d);
            double scaled = Math.Round((logCurrent / logMax) * AppConstants.MaxFrequencyBucket);
            byte bucket = (byte)Math.Clamp(scaled, 1d, AppConstants.MaxFrequencyBucket);
            result[word] = bucket;
        }

        return result;
    }
}
