using System.Globalization;
using System.Text;

namespace Spondere.Nodes.ContextWindow.Helpers;

/// <summary>Parses and formats compact seq range strings.</summary>
/// <remarks>
/// The format is a comma-separated list of items, where each item is either a single seq or an inclusive
/// range written with a dash, for example "1-20,35,182-190". <see cref="Parse"/> reads the target format the
/// supersede events carry; <see cref="Format"/> produces it, for the node that writes those targets.
/// </remarks>
public static class SeqRange
{
    /// <summary>Formats seqs as a compact range string.</summary>
    /// <remarks>
    /// Round-trips with <see cref="Parse"/>: consecutive runs of seqs collapse into inclusive ranges, joined with
    /// commas, for example "1-3,7,9-11". Seqs are taken in ascending order; duplicates are dropped.
    /// An empty input formats as an empty string.
    /// </remarks>
    /// <param name="seqs">The seqs to format. Any order; duplicates are dropped.</param>
    /// <returns>The compact range string.</returns>
    public static string Format(IEnumerable<int> seqs)
    {
        ArgumentNullException.ThrowIfNull(seqs);

        List<int> sorted = seqs.Distinct().OrderBy(seq => seq).ToList();
        if (sorted.Count == 0)
            return string.Empty;

        StringBuilder builder = new();
        int rangeStart = sorted[0];
        int rangeEnd = sorted[0];

        for (int i = 1; i < sorted.Count; i++)
        {
            int current = sorted[i];
            if (current == rangeEnd + 1)
            {
                rangeEnd = current;
                continue;
            }

            AppendRange(builder, rangeStart, rangeEnd);
            rangeStart = rangeEnd = current;
        }

        AppendRange(builder, rangeStart, rangeEnd);
        return builder.ToString();
    }

    private static void AppendRange(StringBuilder builder, int from, int to)
    {
        if (builder.Length > 0)
            builder.Append(',');
        builder.Append(from);
        if (to != from)
            builder.Append('-').Append(to);
    }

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
