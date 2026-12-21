namespace Trilogus.Core.Bridge;

public sealed record LateralImpactLink(
    string TermId,
    string? CanonicalName,
    IReadOnlyList<string> AchievementCriterionIds);

public static class LateralImpactPreviewer
{
    public static IReadOnlyList<LateralImpactLink> Detect(KnowledgeGraphDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var termById = document.Glossary
            .Where(g => !string.IsNullOrWhiteSpace(g.Id))
            .GroupBy(g => g.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var journeyMap = document.Journeys
            .Where(j => !string.IsNullOrWhiteSpace(j.Id))
            .GroupBy(j => j.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var termToAcs = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var termToAcSet = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var ac in document.AchievementCriteria)
        {
            if (string.IsNullOrWhiteSpace(ac.Id) || ac.LinkedJourneyIds is null)
            {
                continue;
            }

            foreach (var jid in ac.LinkedJourneyIds)
            {
                if (!journeyMap.TryGetValue(jid, out var journey) || journey.InitialStates is null)
                {
                    continue;
                }

                foreach (var termId in journey.InitialStates.Keys)
                {
                    if (!termToAcSet.TryGetValue(termId, out var seen))
                    {
                        seen = new HashSet<string>(StringComparer.Ordinal);
                        termToAcSet[termId] = seen;
                        termToAcs[termId] = [];
                    }

                    if (seen.Add(ac.Id))
                    {
                        termToAcs[termId].Add(ac.Id);
                    }
                }
            }
        }

        var results = new List<LateralImpactLink>();
        foreach (var (termId, acList) in termToAcs)
        {
            if (acList.Count >= 2)
            {
                termById.TryGetValue(termId, out var term);
                results.Add(new LateralImpactLink(termId, term?.CanonicalName, acList));
            }
        }

        return results;
    }
}
