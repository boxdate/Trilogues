using System.Globalization;
using System.Text.RegularExpressions;

namespace Trilogus.Core.Domain;

public static class StableIdAllocator
{
    public static string AllocateNextAcceptedId(IEnumerable<TrilogusNode> nodes, TrilogusNodeKind kind)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        var prefix = SixLaneRules.GetPrefix(kind);
        var pattern = new Regex($"^{Regex.Escape(prefix)}-(\\d+)$", RegexOptions.CultureInvariant);

        var maxNum = 0;
        foreach (var node in nodes)
        {
            if (node.Status != TrilogusNodeStatus.Accepted || string.IsNullOrEmpty(node.Id))
            {
                continue;
            }

            var match = pattern.Match(node.Id);
            if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var num))
            {
                if (num > maxNum)
                {
                    maxNum = num;
                }
            }
        }

        return $"{prefix}-{(maxNum + 1).ToString("D3", CultureInfo.InvariantCulture)}";
    }
}
