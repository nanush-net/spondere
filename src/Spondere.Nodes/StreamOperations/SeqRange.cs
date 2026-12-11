using System.Globalization;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Parses compact seq range strings into their individual seqs.</summary>
/// <remarks>
/// The format is a comma-separated list of items, where each item is either a single seq or an inclusive
/// range written with a dash, for example "1-20,35,182-190". Used by the extractor and the emit node to read
/// the target format the supersede events carry.
/// </remarks>
public static class SeqRange
{
    /// <summary>Parses a compact range string into its seqs.</summary>
    /// <param name="value">The compact range string to parse.</param>
    /// <returns>The seqs the string names, in the order they appear in the string. Duplicates are kept.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is null.</exception>
    /// <exception cref="FormatException">The string is empty, or an item is not a seq or an inclusive range.</exception>
    public static IEnumerable<int> Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        List<int> seqs = [];
        string[] items = value.Split(',', StringSplitOptions.TrimEntries);
        foreach (string item in items)
        {
            if (item.Length == 0)
                throw new FormatException($"Empty seq range item in \"{value}\".");

            int dash = item.IndexOf('-');
            if (dash < 0)
            {
                seqs.Add(ParseSeq(item, value));
                continue;
            }

            if (item.IndexOf('-', dash + 1) >= 0)
                throw new FormatException($"More than one dash in seq range item \"{item}\".");

            int from = ParseSeq(item[..dash], value);
            int to = ParseSeq(item[(dash + 1)..], value);
            if (from > to)
                throw new FormatException($"Range start exceeds range end in \"{item}\".");

            for (int seq = from; seq <= to; seq++)
                seqs.Add(seq);
        }

        return seqs;
    }

    private static int ParseSeq(string token, string source)
    {
        foreach (char c in token)
        {
            if (!char.IsAsciiDigit(c))
                throw new FormatException($"\"{token}\" in \"{source}\" is not a seq.");
        }

        if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out int seq))
            throw new FormatException($"\"{token}\" in \"{source}\" is not a seq.");

        return seq;
    }
}
