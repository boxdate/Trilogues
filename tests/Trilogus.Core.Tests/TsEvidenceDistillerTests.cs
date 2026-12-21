using Trilogus.Core.Bridge;
using Trilogus.Core.Domain;

namespace Trilogus.Core.Tests;

public sealed class TsEvidenceDistillerTests
{
    [Theory]
    [InlineData(new[] { "TS-001" }, "TS-001")]
    [InlineData(new[] { "TV-001", "TV-002" }, "TV-001, TV-002")]
    [InlineData(new[] { "TS-001", "TS-002", "TS-003" }, "TS-001..003")]
    [InlineData(new[] { "TS-003", "TS-001", "TS-002", "TS-002" }, "TS-001..003")]
    [InlineData(new[] { "TS-001", "TS-003", "TS-004" }, "TS-001, TS-003, TS-004")]
    [InlineData(new[] { "TV-001", "TS-002", "TS-003" }, "TS-002, TS-003, TV-001")]
    public void FormatIdRange_FormatsCompactlyOrAsCommaList(string[] input, string expected)
    {
        var actual = TsEvidenceDistiller.FormatIdRange(input);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Distill_AggregatesTagsWithoutDuplicates_CapsAtSixItems_AndIsFullyIdempotent()
    {
        var ac = new TrilogusNode
        {
            Id = "AC-001",
            Kind = TrilogusNodeKind.AchievementCriterion,
            Title = "翌日ゴミ表示",
            Description = "前日20時までに翌日のゴミ種類が正確に表示される。",
            ViewpointTags = ["Core", "Boundary"],
            Status = TrilogusNodeStatus.Accepted
        };

        var tvs = new List<TrilogusNode>
        {
            new() { Id = "TV-001", Kind = TrilogusNodeKind.TestViewpoint, Title = "観点1", ViewpointTags = ["Boundary", "Exception"] },
            new() { Id = "TV-002", Kind = TrilogusNodeKind.TestViewpoint, Title = "観点2", ViewpointTags = ["Flow"] }
        };

        var tss = Enumerable.Range(1, 7).Select(i => new TrilogusNode
        {
            Id = $"TS-{i:D3}",
            Kind = TrilogusNodeKind.TestSpec,
            Title = $"仕様タイトル{i}",
            ViewpointTags = i % 2 == 0 ? ["Exception"] : ["Security"]
        }).ToList();

        // 1st run
        var first = TsEvidenceDistiller.Distill(ac, tvs, tss, stampTsEvidence: true);

        Assert.Equal(["Core", "Boundary", "Exception", "Flow", "Security"], first.ViewpointTags);
        Assert.Contains("- 境界・例外根拠: 仕様タイトル1 / 仕様タイトル2 / 仕様タイトル3 / 仕様タイトル4 / 仕様タイトル5 / 仕様タイトル6", first.Description);
        Assert.DoesNotContain("仕様タイトル7", first.Description);
        Assert.EndsWith("[Trilogus: TV-001, TV-002, TS-001..007]", first.Description);

        // 2nd run feeding stamped description back in -> strictly idempotent
        var acStamped = new TrilogusNode
        {
            Id = ac.Id,
            Kind = ac.Kind,
            Title = ac.Title,
            Description = first.Description,
            ViewpointTags = first.ViewpointTags,
            Status = ac.Status
        };

        var second = TsEvidenceDistiller.Distill(acStamped, tvs, tss, stampTsEvidence: true);

        Assert.Equal(first.Description, second.Description);
        Assert.Equal(first.ViewpointTags, second.ViewpointTags);
        Assert.Equal(1, CountOccurrences(second.Description, "[Trilogus:"));
        Assert.Equal(1, CountOccurrences(second.Description, "- 境界・例外根拠:"));
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
