using System.Globalization;
using System.Text.RegularExpressions;
using Trilogus.Core.Domain;

namespace Trilogus.Core.Bridge;

public sealed record DistilledAcEvidence(
    string Description,
    List<string> ViewpointTags);

public static class TsEvidenceDistiller
{
    private const int MaxEvidenceSummaryItems = 6;

    private static readonly Regex PrefixedIdRegex = new(
        @"^([A-Z]+)-(\d+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ExistingEvidenceBlockRegex = new(
        @"\r?\n*-\s*境界・例外根拠:[\s\S]*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ExistingStampRegex = new(
        @"\r?\n*\[Trilogus:[^\]]+\]\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string FormatIdRange(IEnumerable<string>? ids)
    {
        if (ids is null)
        {
            return string.Empty;
        }

        var sorted = ids
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        if (sorted.Count == 0)
        {
            return string.Empty;
        }

        if (sorted.Count <= 2)
        {
            return string.Join(", ", sorted);
        }

        var parsed = new List<(string Raw, string Prefix, int Num, int Pad)>(sorted.Count);
        foreach (var id in sorted)
        {
            var match = PrefixedIdRegex.Match(id);
            if (!match.Success || !int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var num))
            {
                return string.Join(", ", sorted);
            }

            parsed.Add((id, match.Groups[1].Value, num, match.Groups[2].Value.Length));
        }

        var firstPrefix = parsed[0].Prefix;
        var samePrefix = parsed.All(p => string.Equals(p.Prefix, firstPrefix, StringComparison.Ordinal));
        if (!samePrefix)
        {
            return string.Join(", ", sorted);
        }

        var byNum = parsed.OrderBy(p => p.Num).ToList();
        var contiguous = true;
        for (var i = 1; i < byNum.Count; i++)
        {
            if (byNum[i].Num != byNum[i - 1].Num + 1)
            {
                contiguous = false;
                break;
            }
        }

        if (contiguous)
        {
            var lastNum = byNum[^1].Num.ToString($"D{byNum[0].Pad}", CultureInfo.InvariantCulture);
            return $"{byNum[0].Raw}..{lastNum}";
        }

        return string.Join(", ", sorted);
    }

    public static string StripExistingEvidenceBlock(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
        {
            return string.Empty;
        }

        var stripped = ExistingEvidenceBlockRegex.Replace(description, string.Empty);
        stripped = ExistingStampRegex.Replace(stripped, string.Empty);
        return stripped.Trim();
    }

    public static DistilledAcEvidence Distill(
        TrilogusNode acNode,
        IReadOnlyList<TrilogusNode> downstreamViewpoints,
        IReadOnlyList<TrilogusNode> downstreamTestSpecs,
        bool stampTsEvidence = true)
    {
        ArgumentNullException.ThrowIfNull(acNode);
        ArgumentNullException.ThrowIfNull(downstreamViewpoints);
        ArgumentNullException.ThrowIfNull(downstreamTestSpecs);

        var tagSet = new HashSet<string>(StringComparer.Ordinal);
        var tags = new List<string>();

        static void AddTags(IEnumerable<string>? source, HashSet<string> seen, List<string> target)
        {
            if (source is null)
            {
                return;
            }

            foreach (var rawTag in source)
            {
                var tag = rawTag?.Trim();
                if (!string.IsNullOrEmpty(tag) && seen.Add(tag))
                {
                    target.Add(tag);
                }
            }
        }

        AddTags(acNode.ViewpointTags, tagSet, tags);
        foreach (var tv in downstreamViewpoints)
        {
            AddTags(tv.ViewpointTags, tagSet, tags);
        }

        foreach (var ts in downstreamTestSpecs)
        {
            AddTags(ts.ViewpointTags, tagSet, tags);
        }

        var baseDesc = StripExistingEvidenceBlock(
            string.IsNullOrWhiteSpace(acNode.Description) ? acNode.Title : acNode.Description);

        if (stampTsEvidence && (downstreamViewpoints.Count > 0 || downstreamTestSpecs.Count > 0))
        {
            var evidenceItems = downstreamTestSpecs
                .Where(ts => !string.IsNullOrWhiteSpace(ts.Title))
                .Select(ts => ts.Title.Trim())
                .Take(MaxEvidenceSummaryItems)
                .ToList();

            var refParts = new List<string>();
            if (downstreamViewpoints.Count > 0)
            {
                var tvRange = FormatIdRange(downstreamViewpoints.Select(tv => tv.Id));
                if (!string.IsNullOrEmpty(tvRange))
                {
                    refParts.Add(tvRange);
                }
            }

            if (downstreamTestSpecs.Count > 0)
            {
                var tsRange = FormatIdRange(downstreamTestSpecs.Select(ts => ts.Id));
                if (!string.IsNullOrEmpty(tsRange))
                {
                    refParts.Add(tsRange);
                }
            }

            if (evidenceItems.Count > 0)
            {
                baseDesc += $"\n- 境界・例外根拠: {string.Join(" / ", evidenceItems)}";
            }

            if (refParts.Count > 0)
            {
                baseDesc += $"\n[Trilogus: {string.Join(", ", refParts)}]";
            }
        }

        return new DistilledAcEvidence(baseDesc, tags);
    }
}
