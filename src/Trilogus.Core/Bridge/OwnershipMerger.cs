using System.Globalization;
using System.Text.Json;
using Trilogus.Core.Domain;

namespace Trilogus.Core.Bridge;

public sealed class OwnershipMergeOptions
{
    public bool StampTsEvidence { get; init; } = true;
    public bool AutoBumpMinorVersionWhenUnchanged { get; init; } = false;
}

public sealed class MergeMetadata
{
    public bool IsMergeMode { get; init; }
    public List<string> AddedAcIds { get; init; } = [];
    public List<string> UpdatedAcIds { get; init; } = [];
    public List<string> OrphanBaseAcIds { get; init; } = [];
    public List<string> OrphanBaseJourneyIds { get; init; } = [];
    public List<string> OrphanBaseRationaleIds { get; init; } = [];
    public List<string> AddedGlossaryIds { get; init; } = [];
    public List<string> SkippedDuplicateGlossary { get; init; } = [];
    public int PreservedRequirementsCount { get; init; }
    public int PreservedBehaviorsCount { get; init; }
    public int PreservedEscapeRecordsCount { get; init; }
    public int PreservedJourneyStepCount { get; init; }
    public int PreservedCompositeLinkCount { get; init; }
}

public sealed record OwnershipMergeResult(
    KnowledgeGraphDocument Document,
    MergeMetadata Metadata);

public static class OwnershipMerger
{
    public static string StripLeadingV(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return string.Empty;
        }

        var trimmed = version.Trim();
        return trimmed.StartsWith("v", StringComparison.OrdinalIgnoreCase)
            ? trimmed[1..].Trim()
            : trimmed;
    }

    public static string BumpMinorVersion(string? version)
    {
        var clean = StripLeadingV(version);
        if (string.IsNullOrEmpty(clean))
        {
            clean = "0.1.0";
        }

        var parts = clean.Split('.');
        if (parts.Length == 3
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor)
            && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            return $"{major.ToString(CultureInfo.InvariantCulture)}.{(minor + 1).ToString(CultureInfo.InvariantCulture)}.0";
        }

        return "0.2.0";
    }

    public static OwnershipMergeResult BuildOrMerge(
        TrilogusWorkspaceDocument workspace,
        GlossaryDraftPayload? glossaryDraft = null,
        KnowledgeGraphDocument? baseDocument = null,
        OwnershipMergeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);

        return BuildOrMerge(
            workspace.Nodes,
            workspace.Edges,
            workspace.DocMeta,
            glossaryDraft,
            baseDocument,
            options);
    }

    public static OwnershipMergeResult BuildOrMerge(
        IEnumerable<TrilogusNode> nodes,
        IEnumerable<TrilogusEdge> edges,
        TrilogusDocumentMeta? docMeta,
        GlossaryDraftPayload? glossaryDraft = null,
        KnowledgeGraphDocument? baseDocument = null,
        OwnershipMergeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);

        var opt = options ?? new OwnershipMergeOptions();
        var meta = docMeta ?? new TrilogusDocumentMeta();

        var acceptedNodes = nodes.Where(n => n.Status == TrilogusNodeStatus.Accepted).ToList();
        var acceptedEdges = edges.Where(e => e.Status == TrilogusNodeStatus.Accepted).ToList();
        var nodeMap = ToSafeDictionary(acceptedNodes, n => n.Id);

        // --- 1) Rationales (Trilogus owned; base-only RAT preserved safely) ---
        var baseRatMap = ToSafeDictionary(baseDocument?.Rationales, r => r.Id);

        var mergedRationales = new List<RationaleNode>();
        var seenRatIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var wish in acceptedNodes.Where(n => n.Kind == TrilogusNodeKind.Wish))
        {
            seenRatIds.Add(wish.Id);
            baseRatMap.TryGetValue(wish.Id, out var baseRat);

            mergedRationales.Add(new RationaleNode
            {
                Id = wish.Id,
                Title = wish.Title,
                Description = string.IsNullOrWhiteSpace(wish.Description)
                    ? $"Trilogus {wish.Id} 由来。"
                    : wish.Description,
                Stakeholder = !string.IsNullOrWhiteSpace(wish.Stakeholder)
                    ? wish.Stakeholder
                    : baseRat?.Stakeholder,
                ExtensionData = CloneExtensionData(baseRat?.ExtensionData)
            });
        }

        var orphanBaseRationales = new List<string>();
        foreach (var baseRat in baseDocument?.Rationales ?? [])
        {
            if (seenRatIds.Add(baseRat.Id))
            {
                orphanBaseRationales.Add(baseRat.Id);
                mergedRationales.Add(DeepClone(baseRat));
            }
        }

        var defaultRatId = mergedRationales.Count > 0 ? mergedRationales[0].Id : string.Empty;

        // --- 2) Glossary (ReqPipeline priority: preserve existing 100%, append only new) ---
        var mergedGlossary = (baseDocument?.Glossary ?? [])
            .Select(DeepClone)
            .ToList();

        var existingTermIds = new HashSet<string>(mergedGlossary.Select(g => g.Id), StringComparer.Ordinal);
        var existingCanonicalNames = new HashSet<string>(mergedGlossary.Select(g => g.CanonicalName), StringComparer.Ordinal);
        var addedGlossaryIds = new List<string>();
        var skippedDupGlossary = new List<string>();

        foreach (var term in glossaryDraft?.NewGlossaryTerms ?? [])
        {
            if (term is null || string.IsNullOrWhiteSpace(term.Id) || string.IsNullOrWhiteSpace(term.CanonicalName))
            {
                continue;
            }

            if (existingTermIds.Contains(term.Id) || existingCanonicalNames.Contains(term.CanonicalName))
            {
                skippedDupGlossary.Add($"{term.Id} ({term.CanonicalName})");
                continue;
            }

            existingTermIds.Add(term.Id);
            existingCanonicalNames.Add(term.CanonicalName);
            mergedGlossary.Add(DeepClone(term));
            addedGlossaryIds.Add(term.Id);
        }

        // --- 3) Journeys (Hybrid: Trilogus updates title/desc/appends initialStates; ReqPipeline owns steps[]) ---
        var draftInitStates = glossaryDraft?.JourneyInitialStates ?? new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        var baseJourneysMap = ToSafeDictionary(baseDocument?.Journeys, j => j.Id);

        var mergedJourneys = new List<UserJourney>();
        var seenJourneyIds = new HashSet<string>(StringComparer.Ordinal);
        var preservedStepCount = 0;

        foreach (var jNode in acceptedNodes.Where(n => n.Kind == TrilogusNodeKind.JourneyStep))
        {
            seenJourneyIds.Add(jNode.Id);
            baseJourneysMap.TryGetValue(jNode.Id, out var baseJ);

            var mergedInit = new Dictionary<string, string>(StringComparer.Ordinal);
            if (draftInitStates.TryGetValue(jNode.Id, out var draftInit) && draftInit is not null)
            {
                foreach (var kv in draftInit)
                {
                    mergedInit[kv.Key] = kv.Value;
                }
            }

            // Existing ReqPipeline initialStates keys take precedence
            if (baseJ?.InitialStates is not null)
            {
                foreach (var kv in baseJ.InitialStates)
                {
                    mergedInit[kv.Key] = kv.Value;
                }
            }

            var preservedSteps = (baseJ?.Steps ?? []).Select(DeepClone).ToList();
            preservedStepCount += preservedSteps.Count;

            var description = !string.IsNullOrWhiteSpace(jNode.Description)
                ? jNode.Description
                : baseJ?.Description;

            mergedJourneys.Add(new UserJourney
            {
                Id = jNode.Id,
                Title = jNode.Title,
                Description = description,
                InitialStates = mergedInit,
                Steps = preservedSteps,
                ExtensionData = CloneExtensionData(baseJ?.ExtensionData)
            });
        }

        var orphanBaseJourneys = new List<string>();
        foreach (var baseJ in baseDocument?.Journeys ?? [])
        {
            if (seenJourneyIds.Add(baseJ.Id))
            {
                orphanBaseJourneys.Add(baseJ.Id);
                var cloned = DeepClone(baseJ);
                preservedStepCount += cloned.Steps.Count;
                mergedJourneys.Add(cloned);
            }
        }

        // --- 4) Achievement Criteria (Hybrid + TS distillation; ReqPipeline owns linkedCompositeIds & manualVerificationNote) ---
        var baseAcMap = ToSafeDictionary(baseDocument?.AchievementCriteria, a => a.Id);

        var mergedAcs = new List<AchievementCriterion>();
        var seenAcIds = new HashSet<string>(StringComparer.Ordinal);
        var preservedCompositeLinkCount = 0;
        var addedAcIds = new List<string>();
        var updatedAcIds = new List<string>();

        foreach (var acNode in acceptedNodes.Where(n => n.Kind == TrilogusNodeKind.AchievementCriterion))
        {
            seenAcIds.Add(acNode.Id);
            baseAcMap.TryGetValue(acNode.Id, out var baseAc);

            var upRats = FindUpstreamByKind(acNode.Id, TrilogusNodeKind.Wish, acceptedEdges, nodeMap);
            var upJrns = FindUpstreamByKind(acNode.Id, TrilogusNodeKind.JourneyStep, acceptedEdges, nodeMap);

            var rationaleId = upRats.Count > 0
                ? upRats[0].Id
                : !string.IsNullOrWhiteSpace(baseAc?.RationaleId)
                    ? baseAc.RationaleId
                    : defaultRatId;

            var linkedJourneyIds = upJrns.Count > 0
                ? upJrns.Select(j => j.Id).Distinct(StringComparer.Ordinal).ToList()
                : baseAc?.LinkedJourneyIds is not null
                    ? [.. baseAc.LinkedJourneyIds]
                    : [];

            var downTvs = FindDownstreamByKind(acNode.Id, TrilogusNodeKind.TestViewpoint, acceptedEdges, nodeMap);
            var downTs = FindDownstreamByKind(acNode.Id, TrilogusNodeKind.TestSpec, acceptedEdges, nodeMap);

            var distilled = TsEvidenceDistiller.Distill(acNode, downTvs, downTs, opt.StampTsEvidence);

            var linkedCompositeIds = baseAc?.LinkedCompositeIds is not null
                ? [.. baseAc.LinkedCompositeIds]
                : new List<string>();
            preservedCompositeLinkCount += linkedCompositeIds.Count;

            mergedAcs.Add(new AchievementCriterion
            {
                Id = acNode.Id,
                RationaleId = rationaleId,
                Title = acNode.Title,
                Description = distilled.Description,
                LinkedCompositeIds = linkedCompositeIds,
                LinkedJourneyIds = linkedJourneyIds,
                ViewpointTags = distilled.ViewpointTags,
                ManualVerificationNote = baseAc?.ManualVerificationNote,
                ExtensionData = CloneExtensionData(baseAc?.ExtensionData)
            });

            if (baseAc is not null)
            {
                updatedAcIds.Add(acNode.Id);
            }
            else
            {
                addedAcIds.Add(acNode.Id);
            }
        }

        var orphanBaseAcs = new List<string>();
        foreach (var baseAc in baseDocument?.AchievementCriteria ?? [])
        {
            if (seenAcIds.Add(baseAc.Id))
            {
                orphanBaseAcs.Add(baseAc.Id);
                var cloned = DeepClone(baseAc);
                preservedCompositeLinkCount += cloned.LinkedCompositeIds.Count;
                mergedAcs.Add(cloned);
            }
        }

        // --- 5) Document Version resolution (prevent double-bump) ---
        var resolvedVersion = ResolveDocumentVersion(meta.DocumentVersion, baseDocument, opt.AutoBumpMinorVersionWhenUnchanged);

        // --- 6) Assemble KnowledgeGraphDocument (ReqPipeline owned collections preserved 100%) ---
        var preservedRequirements = (baseDocument?.Requirements ?? []).Select(DeepClone).ToList();
        var preservedBehaviors = (baseDocument?.BehaviorCatalog ?? []).Select(DeepClone).ToList();
        var preservedEscapes = (baseDocument?.EscapeRecords ?? []).Select(DeepClone).ToList();

        var language = baseDocument is not null && (baseDocument.Language is "ja" or "en")
            ? baseDocument.Language
            : "ja";

        var document = new KnowledgeGraphDocument
        {
            SchemaVersion = string.IsNullOrWhiteSpace(meta.SchemaVersion) ? "2.2" : meta.SchemaVersion.Trim(),
            DocumentId = string.IsNullOrWhiteSpace(meta.DocumentId) ? "DOC-TRILOGUS-001" : meta.DocumentId.Trim(),
            DocumentVersion = resolvedVersion,
            Title = string.IsNullOrWhiteSpace(meta.Title) ? "Trilogus Export" : meta.Title.Trim(),
            Description = !string.IsNullOrWhiteSpace(baseDocument?.Description)
                ? baseDocument.Description
                : "Trilogus（WDD）から引き継いだ初期仕様スケルトン（AC止め＋TS根拠刻印＋Glossaryスケルトン）。",
            Language = language,
            Rationales = mergedRationales,
            Glossary = mergedGlossary,
            BehaviorCatalog = preservedBehaviors,
            Requirements = preservedRequirements,
            EscapeRecords = preservedEscapes,
            Journeys = mergedJourneys,
            AchievementCriteria = mergedAcs,
            ExtensionData = CloneExtensionData(baseDocument?.ExtensionData)
        };

        var mergeMeta = new MergeMetadata
        {
            IsMergeMode = baseDocument is not null,
            AddedAcIds = addedAcIds,
            UpdatedAcIds = updatedAcIds,
            OrphanBaseAcIds = orphanBaseAcs,
            OrphanBaseJourneyIds = orphanBaseJourneys,
            OrphanBaseRationaleIds = orphanBaseRationales,
            AddedGlossaryIds = addedGlossaryIds,
            SkippedDuplicateGlossary = skippedDupGlossary,
            PreservedRequirementsCount = preservedRequirements.Count,
            PreservedBehaviorsCount = preservedBehaviors.Count,
            PreservedEscapeRecordsCount = preservedEscapes.Count,
            PreservedJourneyStepCount = preservedStepCount,
            PreservedCompositeLinkCount = preservedCompositeLinkCount
        };

        return new OwnershipMergeResult(document, mergeMeta);
    }

    private static string ResolveDocumentVersion(
        string? requestedVersion,
        KnowledgeGraphDocument? baseDocument,
        bool autoBumpWhenUnchanged)
    {
        var cleanRequested = StripLeadingV(requestedVersion);

        if (baseDocument is null)
        {
            return string.IsNullOrEmpty(cleanRequested) ? "0.1.0" : cleanRequested;
        }

        if (string.IsNullOrEmpty(cleanRequested))
        {
            return BumpMinorVersion(baseDocument.DocumentVersion);
        }

        var cleanBase = StripLeadingV(baseDocument.DocumentVersion);
        if (autoBumpWhenUnchanged && string.Equals(cleanRequested, cleanBase, StringComparison.Ordinal))
        {
            return BumpMinorVersion(baseDocument.DocumentVersion);
        }

        return cleanRequested;
    }

    private static List<TrilogusNode> FindUpstreamByKind(
        string startId,
        TrilogusNodeKind targetKind,
        IReadOnlyList<TrilogusEdge> acceptedEdges,
        IReadOnlyDictionary<string, TrilogusNode> nodeMap)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal) { startId };
        var queue = new Queue<string>();
        queue.Enqueue(startId);
        var found = new List<TrilogusNode>();

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            foreach (var edge in acceptedEdges)
            {
                if (string.Equals(edge.Target, cur, StringComparison.Ordinal) && visited.Add(edge.Source))
                {
                    if (nodeMap.TryGetValue(edge.Source, out var node))
                    {
                        if (node.Kind == targetKind)
                        {
                            found.Add(node);
                        }

                        queue.Enqueue(edge.Source);
                    }
                }
            }
        }

        return found;
    }

    private static List<TrilogusNode> FindDownstreamByKind(
        string startId,
        TrilogusNodeKind targetKind,
        IReadOnlyList<TrilogusEdge> acceptedEdges,
        IReadOnlyDictionary<string, TrilogusNode> nodeMap)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal) { startId };
        var queue = new Queue<string>();
        queue.Enqueue(startId);
        var found = new List<TrilogusNode>();

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            foreach (var edge in acceptedEdges)
            {
                if (string.Equals(edge.Source, cur, StringComparison.Ordinal) && visited.Add(edge.Target))
                {
                    if (nodeMap.TryGetValue(edge.Target, out var node))
                    {
                        if (node.Kind == targetKind)
                        {
                            found.Add(node);
                        }

                        queue.Enqueue(edge.Target);
                    }
                }
            }
        }

        return found;
    }

    private static Dictionary<string, T> ToSafeDictionary<T>(
        IEnumerable<T>? items,
        Func<T, string?> idSelector)
    {
        if (items is null)
        {
            return new Dictionary<string, T>(StringComparer.Ordinal);
        }

        return items
            .Where(item => item is not null && !string.IsNullOrWhiteSpace(idSelector(item)))
            .GroupBy(item => idSelector(item)!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
    }

    private static T DeepClone<T>(T source)
    {
        var json = JsonSerializer.Serialize(source, ReqPipelineJsonOptions.Default);
        return JsonSerializer.Deserialize<T>(json, ReqPipelineJsonOptions.Default)!;
    }

    private static Dictionary<string, JsonElement>? CloneExtensionData(Dictionary<string, JsonElement>? source)
    {
        if (source is null || source.Count == 0)
        {
            return null;
        }

        var copy = new Dictionary<string, JsonElement>(source.Count, StringComparer.Ordinal);
        foreach (var kv in source)
        {
            copy[kv.Key] = kv.Value.Clone();
        }

        return copy;
    }
}
