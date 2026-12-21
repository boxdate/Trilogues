using System.Text.Json;
using Trilogus.Core.Bridge;
using Trilogus.Core.Domain;
using Trilogus.Core.Linting;
using Trilogus.Core.Presets;

namespace Trilogus.Core.Tests;

public sealed class OwnershipMergerAndGoldenTests
{
    [Fact]
    public void InitialExport_GarbagePreset_PassesGoldenContractV13WithZeroErrors()
    {
        var preset = BuiltInPresets.CreateGarbagePreset();
        var merged = OwnershipMerger.BuildOrMerge(preset.Workspace, preset.GlossaryDraft);
        var doc = merged.Document;

        var validator = new StandaloneReqPipelineValidator();
        var preflight = validator.Validate(doc);

        Assert.True(preflight.IsValid, string.Join("; ", preflight.Errors.Select(e => e.Message)));
        Assert.Empty(preflight.Errors);
        Assert.Equal("2.2", doc.SchemaVersion);
        Assert.Equal("ja", doc.Language);
        Assert.Equal("0.1.0", doc.DocumentVersion);
        Assert.Empty(doc.Requirements);
        Assert.Empty(doc.BehaviorCatalog);
        Assert.Empty(doc.EscapeRecords);
        Assert.All(doc.Journeys, j => Assert.Empty(j.Steps));
        Assert.All(doc.AchievementCriteria, ac => Assert.Empty(ac.LinkedCompositeIds));

        var ac1 = doc.AchievementCriteria.Single(a => a.Id == "AC-001");
        Assert.Contains("[Trilogus: TV-001, TV-002, TS-001..003]", ac1.Description);
        Assert.Equal(["Boundary", "Exception"], ac1.ViewpointTags);

        var json = JsonSerializer.Serialize(doc, ReqPipelineJsonOptions.Indented);
        Assert.DoesNotContain("\"$type\"", json, StringComparison.Ordinal);
        Assert.Contains("\"schemaVersion\": \"2.2\"", json, StringComparison.Ordinal);
        Assert.Contains("\"language\": \"ja\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void RoundTripMerge_PreservesReqPipelineOwnedDataAndBaseOnlyEntities100Percent()
    {
        var preset = BuiltInPresets.CreateGarbagePreset();
        var baseDoc = BuiltInPresets.CreateSampleBaseReqPipelineDocument();

        // Add base-only entities that do not exist in Trilogus
        baseDoc.Rationales.Add(new RationaleNode
        {
            Id = "RAT-099",
            Title = "ベース専用要望",
            Description = "ReqPipeline側で追加された要望"
        });
        baseDoc.Journeys.Add(new UserJourney
        {
            Id = "JRN-099",
            Title = "ベース専用ジャーニー",
            InitialStates = new Dictionary<string, string> { ["TERM-LC-002"] = "Unconfirmed" },
            Steps = [new JourneyStep { StepNumber = 1, Note = "ベース専用ステップ" }]
        });
        baseDoc.AchievementCriteria.Add(new AchievementCriterion
        {
            Id = "AC-099",
            RationaleId = "RAT-099",
            Title = "ベース専用AC",
            Description = "ReqPipeline側で追加されたAC",
            LinkedCompositeIds = ["REQ-001"],
            LinkedJourneyIds = ["JRN-099"],
            ManualVerificationNote = "ベース専用メモ"
        });
        baseDoc.EscapeRecords.Add(new FreeTextEscapeRecord
        {
            Id = "ESC-001",
            Text = "自由記述エスケープ",
            Reason = "一時退避"
        });

        // Draft includes one duplicate (by id), one duplicate (by canonicalName), and one brand-new term
        var draft = new GlossaryDraftPayload
        {
            NewGlossaryTerms =
            [
                new ApprovedGlossaryTerm
                {
                    Id = "TERM-LC-001",
                    CanonicalName = "RenamedShouldBeSkipped",
                    DisplayName = "上書きされてはいけない",
                    ConceptType = ReqPipelineConceptTypes.LifecycleState,
                    LogicalType = new GlossaryLogicalType { Kind = ReqPipelineLogicalTypeKinds.Enum, AllowedValues = ["A"] }
                },
                new ApprovedGlossaryTerm
                {
                    Id = "TERM-EVT-999",
                    CanonicalName = "AppOpened",
                    DisplayName = "重複canonicalNameはスキップ",
                    ConceptType = ReqPipelineConceptTypes.Event,
                    LogicalType = new GlossaryLogicalType { Kind = ReqPipelineLogicalTypeKinds.None, AllowedValues = [] }
                },
                new ApprovedGlossaryTerm
                {
                    Id = "TERM-EVT-004",
                    CanonicalName = "NotificationTapped",
                    DisplayName = "通知タップ",
                    ConceptType = ReqPipelineConceptTypes.Event,
                    LogicalType = new GlossaryLogicalType { Kind = ReqPipelineLogicalTypeKinds.None, AllowedValues = [] }
                }
            ],
            JourneyInitialStates = new Dictionary<string, Dictionary<string, string>>
            {
                ["JRN-001"] = new()
                {
                    // Base already has TERM-LC-002=Confirmed -> base wins; TERM-LC-001 already Unknown
                    ["TERM-LC-002"] = "Unconfirmed"
                }
            }
        };

        preset.Workspace.DocMeta.DocumentVersion = "0.2.0";

        var result = OwnershipMerger.BuildOrMerge(preset.Workspace, draft, baseDoc);
        var doc = result.Document;
        var meta = result.Metadata;

        Assert.True(meta.IsMergeMode);
        Assert.Equal("0.2.0", doc.DocumentVersion);

        // ReqPipeline owned collections preserved 100%
        Assert.Equal(2, doc.Requirements.Count);
        Assert.Single(doc.BehaviorCatalog);
        Assert.Single(doc.EscapeRecords);
        Assert.Equal("ESC-001", doc.EscapeRecords[0].Id);

        // Journeys[].steps preserved & existing initialStates key preserved
        var jrn1 = doc.Journeys.Single(j => j.Id == "JRN-001");
        Assert.Single(jrn1.Steps);
        Assert.Equal("REQ-001-1", jrn1.Steps[0].RequirementId);
        Assert.Equal("Confirmed", jrn1.InitialStates["TERM-LC-002"]);

        // AC-001 linkedCompositeIds & manualVerificationNote preserved while description updated with TS evidence
        var ac1 = doc.AchievementCriteria.Single(a => a.Id == "AC-001");
        Assert.Equal(["REQ-001"], ac1.LinkedCompositeIds);
        Assert.Equal("ReqPipeline側で追記した手動検証メモ（温存確認用）", ac1.ManualVerificationNote);
        Assert.Contains("[Trilogus: TV-001, TV-002, TS-001..003]", ac1.Description);

        // Existing glossary preserved without overwrite, new term appended
        Assert.Equal(8, doc.Glossary.Count);
        Assert.Equal("CollectionDisplayState", doc.Glossary.Single(g => g.Id == "TERM-LC-001").CanonicalName);
        Assert.Contains(doc.Glossary, g => g.Id == "TERM-EVT-004");
        Assert.Equal(2, meta.SkippedDuplicateGlossary.Count);
        Assert.Equal(["TERM-EVT-004"], meta.AddedGlossaryIds);

        // Base-only RAT, JRN, AC preserved safely
        Assert.Contains(doc.Rationales, r => r.Id == "RAT-099");
        Assert.Contains(doc.Journeys, j => j.Id == "JRN-099");
        Assert.Contains(doc.AchievementCriteria, a => a.Id == "AC-099");
        Assert.Equal(["RAT-099"], meta.OrphanBaseRationaleIds);
        Assert.Equal(["JRN-099"], meta.OrphanBaseJourneyIds);
        Assert.Equal(["AC-099"], meta.OrphanBaseAcIds);

        // Merged document passes Preflight with 0 errors
        var preflight = new StandaloneReqPipelineValidator().Validate(doc);
        Assert.True(preflight.IsValid, string.Join("; ", preflight.Errors.Select(e => e.Message)));
    }

    [Fact]
    public void RoundTripMerge_LosslesslyPreservesUnknownAndReqPipelineSpecificExtensionData()
    {
        const string baseJson = """
            {
              "schemaVersion": "2.2",
              "documentId": "DOC-GARBAGE-GUIDE-001",
              "documentVersion": "0.1.0",
              "title": "ゴミ出し案内アプリ",
              "language": "ja",
              "customRootField": { "pipelineRevision": 42, "tags": ["z3-verified"] },
              "rationales": [
                {
                  "id": "RAT-001",
                  "title": "要望",
                  "description": "説明",
                  "customRatMeta": "keep-rat"
                }
              ],
              "glossary": [
                {
                  "id": "TERM-LC-001",
                  "canonicalName": "CollectionDisplayState",
                  "displayName": "収集表示状態",
                  "conceptType": "LifecycleState",
                  "aliases": [],
                  "logicalType": {
                    "kind": "Enum",
                    "allowedValues": ["Unknown", "Resolved"],
                    "customLogicalHint": "enum-hint"
                  },
                  "ownerTeam": "spec-team"
                }
              ],
              "behaviorCatalog": [],
              "requirements": [
                {
                  "id": "REQ-001",
                  "nodeKind": "Composite",
                  "title": "複合要求",
                  "childIds": ["REQ-001-1"],
                  "preconditions": [
                    { "termId": "TERM-LC-001", "op": "EQ", "value": "Unknown" }
                  ],
                  "behavior": {
                    "timing": { "maxMs": 500, "mode": "within" }
                  }
                },
                {
                  "id": "REQ-001-1",
                  "nodeKind": "Atomic",
                  "parentId": "REQ-001",
                  "title": "原子要求",
                  "z3AssertionTag": "ASM-001"
                }
              ],
              "escapeRecords": [],
              "journeys": [
                {
                  "id": "JRN-001",
                  "title": "前夜確認",
                  "initialStates": { "TERM-LC-001": "Unknown" },
                  "customJourneyFlag": true,
                  "steps": [
                    {
                      "stepNumber": 1,
                      "requirementId": "REQ-001-1",
                      "expectedPostState": { "TERM-LC-001": "Resolved" }
                    }
                  ]
                }
              ],
              "achievementCriteria": [
                {
                  "id": "AC-001",
                  "rationaleId": "RAT-001",
                  "title": "AC1",
                  "description": "desc",
                  "linkedCompositeIds": ["REQ-001"],
                  "linkedJourneyIds": ["JRN-001"],
                  "viewpointTags": ["Boundary"],
                  "customAcPriority": "P0"
                }
              ]
            }
            """;

        var baseDoc = JsonSerializer.Deserialize<KnowledgeGraphDocument>(baseJson, ReqPipelineJsonOptions.Default);
        Assert.NotNull(baseDoc);

        var preset = BuiltInPresets.CreateGarbagePreset();
        preset.Workspace.DocMeta.DocumentVersion = "0.2.0";

        var merged = OwnershipMerger.BuildOrMerge(preset.Workspace, glossaryDraft: null, baseDocument: baseDoc);
        var serialized = JsonSerializer.Serialize(merged.Document, ReqPipelineJsonOptions.Indented);

        using var parsed = JsonDocument.Parse(serialized);
        var root = parsed.RootElement;

        // Root extension data
        Assert.Equal(42, root.GetProperty("customRootField").GetProperty("pipelineRevision").GetInt32());

        // Rationale extension data
        var rat1 = root.GetProperty("rationales")[0];
        Assert.Equal("keep-rat", rat1.GetProperty("customRatMeta").GetString());

        // Glossary & LogicalType extension data
        var term1 = root.GetProperty("glossary")[0];
        Assert.Equal("spec-team", term1.GetProperty("ownerTeam").GetString());
        Assert.Equal("enum-hint", term1.GetProperty("logicalType").GetProperty("customLogicalHint").GetString());

        // Requirements extension data (preconditions, behavior.timing, z3AssertionTag)
        var req1 = root.GetProperty("requirements")[0];
        Assert.Equal("EQ", req1.GetProperty("preconditions")[0].GetProperty("op").GetString());
        Assert.Equal(500, req1.GetProperty("behavior").GetProperty("timing").GetProperty("maxMs").GetInt32());
        Assert.Equal("ASM-001", root.GetProperty("requirements")[1].GetProperty("z3AssertionTag").GetString());

        // Journey & JourneyStep extension data
        var jrn1 = root.GetProperty("journeys")[0];
        Assert.True(jrn1.GetProperty("customJourneyFlag").GetBoolean());
        Assert.Equal("Resolved", jrn1.GetProperty("steps")[0].GetProperty("expectedPostState").GetProperty("TERM-LC-001").GetString());

        // AC extension data
        var ac1 = root.GetProperty("achievementCriteria")[0];
        Assert.Equal("P0", ac1.GetProperty("customAcPriority").GetString());
    }

    [Fact]
    public void BumpMinorVersion_AndMerger_PreventDoubleBumpAndStripLeadingV()
    {
        Assert.Equal("0.2.0", OwnershipMerger.BumpMinorVersion("0.1.0"));
        Assert.Equal("1.3.0", OwnershipMerger.BumpMinorVersion("v1.2.4"));
        Assert.Equal("0.2.0", OwnershipMerger.BumpMinorVersion("invalid"));

        var preset = BuiltInPresets.CreateGarbagePreset();
        var baseDoc = BuiltInPresets.CreateSampleBaseReqPipelineDocument(); // version "0.1.0"

        // Case 1: Caller already bumped to "0.2.0" -> must NOT double-bump to "0.3.0"
        preset.Workspace.DocMeta.DocumentVersion = "0.2.0";
        var r1 = OwnershipMerger.BuildOrMerge(preset.Workspace, null, baseDoc);
        Assert.Equal("0.2.0", r1.Document.DocumentVersion);

        // Case 2: Caller passed "v0.2.0" -> strips leading 'v', does NOT double-bump
        preset.Workspace.DocMeta.DocumentVersion = "v0.2.0";
        var r2 = OwnershipMerger.BuildOrMerge(preset.Workspace, null, baseDoc);
        Assert.Equal("0.2.0", r2.Document.DocumentVersion);

        // Case 3: Caller passed empty version with baseDoc -> auto-bumps minor from base
        preset.Workspace.DocMeta.DocumentVersion = "";
        var r3 = OwnershipMerger.BuildOrMerge(preset.Workspace, null, baseDoc);
        Assert.Equal("0.2.0", r3.Document.DocumentVersion);

        // Case 4: Same version as base with default options (AutoBumpMinorVersionWhenUnchanged = false) -> respected as-is
        preset.Workspace.DocMeta.DocumentVersion = "0.1.0";
        var r4 = OwnershipMerger.BuildOrMerge(preset.Workspace, null, baseDoc, new OwnershipMergeOptions { AutoBumpMinorVersionWhenUnchanged = false });
        Assert.Equal("0.1.0", r4.Document.DocumentVersion);

        // Case 5: Same version as base with AutoBumpMinorVersionWhenUnchanged = true -> auto-bumps to "0.2.0"
        var r5 = OwnershipMerger.BuildOrMerge(preset.Workspace, null, baseDoc, new OwnershipMergeOptions { AutoBumpMinorVersionWhenUnchanged = true });
        Assert.Equal("0.2.0", r5.Document.DocumentVersion);
    }

    [Fact]
    public void RoundTripMerge_HandlesDuplicateIdsInBaseDocumentWithoutThrowing()
    {
        var preset = BuiltInPresets.CreateGarbagePreset();
        var baseDoc = BuiltInPresets.CreateSampleBaseReqPipelineDocument();

        // Inject duplicate IDs across Rationales, Journeys, and AchievementCriteria (plus an empty ID)
        baseDoc.Rationales.Add(new RationaleNode { Id = "RAT-001", Title = "重複RAT", Description = "重複" });
        baseDoc.Rationales.Add(new RationaleNode { Id = "", Title = "空RAT", Description = "空" });
        baseDoc.Journeys.Add(new UserJourney { Id = "JRN-001", Title = "重複JRN" });
        baseDoc.AchievementCriteria.Add(new AchievementCriterion
        {
            Id = "AC-001",
            RationaleId = "RAT-001",
            Title = "重複AC"
        });

        var result = OwnershipMerger.BuildOrMerge(preset.Workspace, glossaryDraft: null, baseDocument: baseDoc);

        Assert.NotNull(result.Document);
        Assert.True(result.Metadata.IsMergeMode);
        Assert.Contains(result.Document.AchievementCriteria, a => a.Id == "AC-001" && a.LinkedCompositeIds.Contains("REQ-001"));
    }
}
