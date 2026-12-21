using Trilogus.Core.Bridge;
using Trilogus.Core.Domain;
using Trilogus.Core.Linting;
using Trilogus.Core.Presets;

namespace Trilogus.Core.Tests;

public sealed class LintingAndQualityGateTests
{
    [Fact]
    public void CanvasLinter_PassesCleanPreset_AndDetectsAllFourViolationTypes()
    {
        var preset = BuiltInPresets.CreateGarbagePreset();
        Assert.Empty(CanvasLinter.Validate(preset.Workspace));

        var badWorkspace = new TrilogusWorkspaceDocument
        {
            Nodes =
            [
                new TrilogusNode { Id = "RAT-001", Kind = TrilogusNodeKind.Wish, Title = "W", Status = TrilogusNodeStatus.Accepted },
                new TrilogusNode { Id = "JRN-001", Kind = TrilogusNodeKind.JourneyStep, Title = "J", Status = TrilogusNodeStatus.Accepted },
                new TrilogusNode { Id = "AC-001", Kind = TrilogusNodeKind.AchievementCriterion, Title = "A", Status = TrilogusNodeStatus.Accepted },
                new TrilogusNode
                {
                    Id = "TS-001",
                    Kind = TrilogusNodeKind.TestSpec,
                    Title = "Missing BDD",
                    Bdd = new BddSpec { Given = "G", When = "", Then = "T" },
                    Status = TrilogusNodeStatus.Accepted
                }
            ],
            Edges =
            [
                new TrilogusEdge { Id = "E-1", Source = "RAT-001", Target = "MISSING", Relation = TrilogusRelations.Motivates },
                new TrilogusEdge { Id = "E-2", Source = "RAT-001", Target = "AC-001", Relation = TrilogusRelations.Motivates },
                new TrilogusEdge { Id = "E-3", Source = "RAT-001", Target = "JRN-001", Relation = "wrong_relation" }
            ]
        };

        var issues = CanvasLinter.Validate(badWorkspace);
        Assert.Contains(issues, i => i.Code == CanvasLinter.CodeBddMissing && i.TargetId == "TS-001");
        Assert.Contains(issues, i => i.Code == CanvasLinter.CodeOrphanEdge && i.TargetId == "E-1");
        Assert.Contains(issues, i => i.Code == CanvasLinter.CodeForbiddenTransition && i.TargetId == "E-2");
        Assert.Contains(issues, i => i.Code == CanvasLinter.CodeRelationMismatch && i.TargetId == "E-3");
    }

    [Fact]
    public void StandaloneReqPipelineValidator_DetectsAllContractErrorsAndWarnings()
    {
        var doc = new KnowledgeGraphDocument
        {
            SchemaVersion = "9.9",           // SCHEMA
            DocumentId = "DOC-BAD",
            DocumentVersion = "v0.1.0",      // META warning
            Title = "Bad Doc",
            Language = "fr",                 // SCHEMA
            Rationales =
            [
                new RationaleNode { Id = "RAT-001", Title = "要望", Description = "旧用語を含む" }
            ],
            Glossary =
            [
                new ApprovedGlossaryTerm
                {
                    Id = "TERM-LC-001",
                    CanonicalName = "1InvalidAscii", // LINT-009
                    DisplayName = "状態",
                    ConceptType = "InvalidConcept",  // SCHEMA
                    DeprecatedLabels = ["旧用語"],   // LINT-011 (hit in RAT-001)
                    LogicalType = new GlossaryLogicalType
                    {
                        Kind = ReqPipelineLogicalTypeKinds.Enum,
                        AllowedValues = ["Ok", "Ok", "不正値"], // LINT-009 (dup + non-ASCII)
                        ValueLabels = new Dictionary<string, string> { ["MissingKey"] = "不正キー" } // LINT-010
                    }
                },
                new ApprovedGlossaryTerm
                {
                    Id = "TERM-LC-001",              // LINT-009 dup id
                    CanonicalName = "ValidBool",
                    DisplayName = "フラグ",
                    ConceptType = ReqPipelineConceptTypes.StateVariable,
                    LogicalType = new GlossaryLogicalType
                    {
                        Kind = ReqPipelineLogicalTypeKinds.Boolean,
                        ValueLabels = new Dictionary<string, string> { ["yes"] = "はい" } // LINT-010
                    }
                },
                new ApprovedGlossaryTerm
                {
                    Id = "TERM-SV-002",
                    CanonicalName = "ValidEnum",
                    DisplayName = "有効Enum",
                    ConceptType = ReqPipelineConceptTypes.StateVariable,
                    LogicalType = new GlossaryLogicalType
                    {
                        Kind = ReqPipelineLogicalTypeKinds.Enum,
                        AllowedValues = ["Alpha", "Beta"]
                    }
                }
            ],
            Requirements =
            [
                new CanonicalRequirementNode
                {
                    Id = "REQ-COMP-EMPTY",
                    NodeKind = ReqPipelineNodeKinds.Composite, // LINT-004 (no children)
                    Title = "空の複合要求",
                    ChildIds = []
                },
                new CanonicalRequirementNode
                {
                    Id = "REQ-ATOMIC-1",
                    NodeKind = ReqPipelineNodeKinds.Atomic,
                    Title = "原子要求"
                }
            ],
            Journeys =
            [
                new UserJourney
                {
                    Id = "JRN-001",
                    Title = "体験",
                    InitialStates = new Dictionary<string, string>
                    {
                        ["TERM-UNKNOWN"] = "X",      // JRN-STATE unknown term
                        ["TERM-SV-002"] = "Gamma"    // JRN-STATE invalid enum value
                    }
                }
            ],
            AchievementCriteria =
            [
                new AchievementCriterion
                {
                    Id = "AC-001",
                    RationaleId = "RAT-MISSING",     // AC-ERR-001
                    Title = "",                      // AC-ERR-004 empty title
                    LinkedCompositeIds = ["REQ-ATOMIC-1"], // AC-ERR-002 not Composite
                    LinkedJourneyIds = ["JRN-MISSING"]     // AC-ERR-003
                },
                new AchievementCriterion
                {
                    Id = "AC-001",                   // AC-ERR-004 dup id
                    RationaleId = "RAT-001",
                    Title = "未実現・未紐付AC",
                    LinkedCompositeIds = [],         // AC-WARN-001
                    LinkedJourneyIds = []            // AC-WARN-002
                }
            ]
        };

        var validator = new StandaloneReqPipelineValidator();
        var result = validator.Validate(doc);

        var errorCodes = result.Errors.Select(e => e.Code).ToHashSet(StringComparer.Ordinal);
        var warningCodes = result.Warnings.Select(w => w.Code).ToHashSet(StringComparer.Ordinal);

        Assert.Contains("SCHEMA", errorCodes);
        Assert.Contains("LINT-004", errorCodes);
        Assert.Contains("LINT-009", errorCodes);
        Assert.Contains("LINT-010", errorCodes);
        Assert.Contains("LINT-011", errorCodes);
        Assert.Contains("AC-ERR-001", errorCodes);
        Assert.Contains("AC-ERR-002", errorCodes);
        Assert.Contains("AC-ERR-003", errorCodes);
        Assert.Contains("AC-ERR-004", errorCodes);
        Assert.Contains("JRN-STATE", errorCodes);

        Assert.Contains("META", warningCodes);
        Assert.Contains("AC-WARN-001", warningCodes);
        Assert.Contains("AC-WARN-002", warningCodes);

        // Verify LINT-013 on initial export (requirements empty)
        var initialDoc = OwnershipMerger.BuildOrMerge(
            BuiltInPresets.CreateGarbagePreset().Workspace,
            BuiltInPresets.CreateGarbageGlossaryDraft()).Document;
        var initialResult = validator.Validate(initialDoc);
        Assert.Contains(initialResult.Warnings, w => w.Code == "LINT-013");
    }

    [Fact]
    public void BridgeQualityGate_DetectsEventFsmInitPrefixWarnings_AndComputesFsmSummaryAndLateralImpact()
    {
        // 1) Clean garbage preset: 0 BRIDGE warnings, FSM initial state summary, and AC-001 <-> AC-002 lateral impact
        var preset = BuiltInPresets.CreateGarbagePreset();
        var cleanDoc = OwnershipMerger.BuildOrMerge(preset.Workspace, preset.GlossaryDraft).Document;

        var cleanGate = BridgeQualityGate.Evaluate(cleanDoc);
        Assert.Empty(cleanGate.Warnings);
        Assert.Equal(7, cleanGate.GlossaryStats.Total);
        Assert.Equal(3, cleanGate.GlossaryStats.Events);
        Assert.Equal(2, cleanGate.GlossaryStats.LifecycleStates);
        Assert.Equal(1, cleanGate.GlossaryStats.StateVariables);

        Assert.Contains(cleanGate.FsmInitialStates, s => s.TermId == "TERM-LC-001" && s.InitialState == "Unknown");
        Assert.Contains(cleanGate.FsmInitialStates, s => s.TermId == "TERM-LC-002" && s.InitialState == "Unconfirmed");

        var lateral = Assert.Single(cleanGate.LateralImpacts);
        Assert.Equal("TERM-LC-002", lateral.TermId);
        Assert.Equal("MunicipalitySelectionState", lateral.CanonicalName);
        Assert.Equal(["AC-001", "AC-002"], lateral.AchievementCriterionIds);

        // 2) Missing Event & LifecycleState
        var missingDoc = new KnowledgeGraphDocument
        {
            AchievementCriteria = [new AchievementCriterion { Id = "AC-001", Title = "A" }],
            Glossary = []
        };
        var missingGate = BridgeQualityGate.Evaluate(missingDoc);
        Assert.Contains(missingGate.Warnings, w => w.Code == BridgeQualityGate.CodeEventMissing);
        Assert.Contains(missingGate.Warnings, w => w.Code == BridgeQualityGate.CodeFsmMissing);

        // 3) Fewer events than ACs, non-initial first state, and prefix mismatch
        var flawedDoc = new KnowledgeGraphDocument
        {
            AchievementCriteria =
            [
                new AchievementCriterion { Id = "AC-001", Title = "A1" },
                new AchievementCriterion { Id = "AC-002", Title = "A2" }
            ],
            Glossary =
            [
                new ApprovedGlossaryTerm
                {
                    Id = "TERM-EVT-001",
                    CanonicalName = "Clicked",
                    ConceptType = ReqPipelineConceptTypes.Event
                },
                new ApprovedGlossaryTerm
                {
                    Id = "TERM-SV-001", // Prefix mismatch for LifecycleState
                    CanonicalName = "OrderState",
                    ConceptType = ReqPipelineConceptTypes.LifecycleState,
                    LogicalType = new GlossaryLogicalType
                    {
                        Kind = ReqPipelineLogicalTypeKinds.Enum,
                        AllowedValues = ["Resolved", "Unknown"] // Non-initial first!
                    }
                },
                new ApprovedGlossaryTerm
                {
                    Id = "TERM-LC-009", // Prefix mismatch for StateVariable
                    CanonicalName = "RegionRule",
                    ConceptType = ReqPipelineConceptTypes.StateVariable,
                    LogicalType = new GlossaryLogicalType
                    {
                        Kind = ReqPipelineLogicalTypeKinds.Enum,
                        AllowedValues = ["Normal"]
                    }
                }
            ]
        };

        var flawedGate = BridgeQualityGate.Evaluate(flawedDoc);
        Assert.Contains(flawedGate.Warnings, w => w.Code == BridgeQualityGate.CodeEventMissing);
        Assert.Contains(flawedGate.Warnings, w => w.Code == BridgeQualityGate.CodeNonInitialFirst && w.TargetId == "TERM-SV-001");
        Assert.Contains(flawedGate.Warnings, w => w.Code == BridgeQualityGate.CodePrefixMismatch && w.TargetId == "TERM-SV-001");
        Assert.Contains(flawedGate.Warnings, w => w.Code == BridgeQualityGate.CodePrefixMismatch && w.TargetId == "TERM-LC-009");
    }
}
