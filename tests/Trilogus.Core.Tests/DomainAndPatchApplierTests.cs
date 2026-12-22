using Trilogus.Core.Domain;
using Trilogus.Core.Presets;

namespace Trilogus.Core.Tests;

public sealed class DomainAndPatchApplierTests
{
    [Fact]
    public void StableIdAllocator_AllocatesNextZeroPaddedId_IgnoringProposedNodes()
    {
        var nodes = new List<TrilogusNode>
        {
            new() { Id = "AC-001", Kind = TrilogusNodeKind.AchievementCriterion, Status = TrilogusNodeStatus.Accepted },
            new() { Id = "AC-002", Kind = TrilogusNodeKind.AchievementCriterion, Status = TrilogusNodeStatus.Accepted },
            new() { Id = "AC-099", Kind = TrilogusNodeKind.AchievementCriterion, Status = TrilogusNodeStatus.Proposed },
            new() { Id = "T-AC-1", Kind = TrilogusNodeKind.AchievementCriterion, Status = TrilogusNodeStatus.Proposed }
        };

        var nextAc = StableIdAllocator.AllocateNextAcceptedId(nodes, TrilogusNodeKind.AchievementCriterion);
        var nextRat = StableIdAllocator.AllocateNextAcceptedId(nodes, TrilogusNodeKind.Wish);

        Assert.Equal("AC-003", nextAc);
        Assert.Equal("RAT-001", nextRat);
    }

    [Fact]
    public void ApplyPatch_StripsCodeFences_DropsSystemRequirement_AndSkipsUnknownKind()
    {
        var workspace = BuiltInPresets.CreateGarbagePreset().Workspace;
        var raw = """
            ```json
            {
              "role": "qa_ai",
              "message": "テスト提案",
              "addNodes": [
                { "tempId": "T-REQ-1", "kind": "system_requirement", "title": "禁止されたREQ" },
                { "tempId": "T-UNK-1", "kind": "unknown_lane", "title": "未知レーン" },
                { "tempId": "T-TV-1", "kind": "test_viewpoint", "title": "停電時の表示確認", "viewpointTags": ["Exception"] }
              ],
              "addEdges": [
                { "source": "AC-001", "target": "T-TV-1", "relation": "verifies" },
                { "source": "AC-001", "target": "T-REQ-1", "relation": "realizes" }
              ]
            }
            ```
            """;

        var result = TrilogusPatchApplier.ApplyPatch(workspace, raw);

        Assert.True(result.Success);
        Assert.Equal("qa_ai", result.Role);
        Assert.Equal(1, result.DroppedSystemRequirementCount);
        Assert.Equal(1, result.SkippedUnknownKindCount);
        Assert.Equal(1, result.SkippedInvalidEdgeCount);
        Assert.Single(result.AddedNodeIds);
        Assert.Equal("T-TV-1", result.AddedNodeIds[0]);
        Assert.Single(result.AddedEdgeIds);
        Assert.DoesNotContain(workspace.Nodes, n => n.Id == "T-REQ-1");
        Assert.Contains(workspace.Nodes, n => n.Id == "T-TV-1" && n.Status == TrilogusNodeStatus.Proposed);
    }

    [Fact]
    public void ApplyPatch_RemapsCollidingTempIdsDeterministically_AndUpdatesPatchEdges()
    {
        var workspace = BuiltInPresets.CreateGarbagePreset().Workspace;

        // 1st patch adds T-TV-1 and T-TS-1
        var patch1 = """
            {
              "role": "qa_ai",
              "addNodes": [
                { "tempId": "T-TV-1", "kind": "test_viewpoint", "title": "観点1" },
                { "tempId": "T-TS-1", "kind": "test_spec", "title": "仕様1", "bdd": { "given": "G1", "when": "W1", "then": "T1" } }
              ],
              "addEdges": [
                { "source": "AC-001", "target": "T-TV-1", "relation": "verifies" },
                { "source": "T-TV-1", "target": "T-TS-1", "relation": "refines_test" }
              ]
            }
            """;
        var r1 = TrilogusPatchApplier.ApplyPatch(workspace, patch1);
        Assert.True(r1.Success);
        Assert.Empty(r1.RemappedTempIds);

        // 2nd patch collides on T-TV-1 and T-TS-1 -> deterministic -2 suffix
        var r2 = TrilogusPatchApplier.ApplyPatch(workspace, patch1);
        Assert.True(r2.Success);
        Assert.Equal("T-TV-1-2", r2.RemappedTempIds["T-TV-1"]);
        Assert.Equal("T-TS-1-2", r2.RemappedTempIds["T-TS-1"]);
        Assert.Contains(workspace.Edges, e => e.Source == "AC-001" && e.Target == "T-TV-1-2");
        Assert.Contains(workspace.Edges, e => e.Source == "T-TV-1-2" && e.Target == "T-TS-1-2");

        // 3rd patch collides again -> deterministic -3 suffix
        var r3 = TrilogusPatchApplier.ApplyPatch(workspace, patch1);
        Assert.True(r3.Success);
        Assert.Equal("T-TV-1-3", r3.RemappedTempIds["T-TV-1"]);
        Assert.Equal("T-TS-1-3", r3.RemappedTempIds["T-TS-1"]);
        Assert.Contains(workspace.Edges, e => e.Source == "T-TV-1-3" && e.Target == "T-TS-1-3");
    }

    [Fact]
    public void AcceptNode_RewritesIds_AndPromotesEdgeOnlyWhenBothEndsAccepted()
    {
        var workspace = BuiltInPresets.CreateGarbagePreset().Workspace;
        var patch = new TrilogusPatchPayload
        {
            AddNodes =
            [
                new TrilogusPatchNode { TempId = "T-TV-1", Kind = "test_viewpoint", Title = "新観点" },
                new TrilogusPatchNode
                {
                    TempId = "T-TS-1",
                    Kind = "test_spec",
                    Title = "新仕様",
                    Bdd = new BddSpec { Given = "G", When = "W", Then = "T" }
                }
            ],
            AddEdges =
            [
                new TrilogusPatchEdge { Source = "AC-001", Target = "T-TV-1", Relation = TrilogusRelations.Verifies },
                new TrilogusPatchEdge { Source = "T-TV-1", Target = "T-TS-1", Relation = TrilogusRelations.RefinesTest }
            ]
        };

        TrilogusPatchApplier.ApplyPatch(workspace, patch);

        // Accept T-TV-1 -> becomes TV-004; edge AC-001 -> TV-004 is promoted, TV-004 -> T-TS-1 stays proposed
        var res1 = TrilogusPatchApplier.AcceptNode(workspace, "T-TV-1");
        Assert.True(res1.Accepted);
        Assert.Equal("TV-004", res1.NewId);
        Assert.Equal(1, res1.PromotedEdgeCount);

        var edgeAcToTv = workspace.Edges.Single(e => e.Source == "AC-001" && e.Target == "TV-004");
        Assert.Equal(TrilogusNodeStatus.Accepted, edgeAcToTv.Status);

        var edgeTvToTs = workspace.Edges.Single(e => e.Source == "TV-004" && e.Target == "T-TS-1");
        Assert.Equal(TrilogusNodeStatus.Proposed, edgeTvToTs.Status);

        // Accept T-TS-1 -> becomes TS-005; edge TV-004 -> TS-005 is promoted
        var res2 = TrilogusPatchApplier.AcceptNode(workspace, "T-TS-1");
        Assert.True(res2.Accepted);
        Assert.Equal("TS-005", res2.NewId);
        Assert.Equal(1, res2.PromotedEdgeCount);
        Assert.Equal(TrilogusNodeStatus.Accepted, edgeTvToTs.Status);
        Assert.Equal("TS-005", edgeTvToTs.Target);
    }

    [Fact]
    public void RejectNode_RemovesNodeAndCascadesConnectedEdges()
    {
        var workspace = BuiltInPresets.CreateGarbagePreset().Workspace;
        var patch = new TrilogusPatchPayload
        {
            AddNodes =
            [
                new TrilogusPatchNode { TempId = "T-TV-9", Kind = "test_viewpoint", Title = "却下予定観点" },
                new TrilogusPatchNode
                {
                    TempId = "T-TS-9",
                    Kind = "test_spec",
                    Title = "関連仕様",
                    Bdd = new BddSpec { Given = "G", When = "W", Then = "T" }
                }
            ],
            AddEdges =
            [
                new TrilogusPatchEdge { Source = "AC-001", Target = "T-TV-9", Relation = TrilogusRelations.Verifies },
                new TrilogusPatchEdge { Source = "T-TV-9", Target = "T-TS-9", Relation = TrilogusRelations.RefinesTest }
            ]
        };

        TrilogusPatchApplier.ApplyPatch(workspace, patch);

        var reject = TrilogusPatchApplier.RejectNode(workspace, "T-TV-9");
        Assert.True(reject.Removed);
        Assert.Equal(2, reject.RemovedEdgeCount);
        Assert.DoesNotContain(workspace.Nodes, n => n.Id == "T-TV-9");
        Assert.DoesNotContain(workspace.Edges, e => e.Source == "T-TV-9" || e.Target == "T-TV-9");
    }

    [Fact]
    public void ApplyPatch_NormalizesHarmlessKindAliases_DropsForbiddenReqAliases_IgnoresNonTestSpecBdd_AndRecordsUnknownKinds()
    {
        var workspace = new TrilogusWorkspaceDocument();
        var raw = """
            {
              "role": "dev_ai",
              "message": "別名揺れと禁止レーンの検証",
              "addNodes": [
                { "tempId": "T-RAT-1", "kind": "rationale", "title": "要望" },
                { "tempId": "T-JRN-1", "kind": "journey", "title": "体験" },
                { "tempId": "T-US-1", "kind": "story", "title": "ストーリー" },
                {
                  "tempId": "T-AC-1",
                  "kind": "acceptance_criterion",
                  "title": "達成基準1",
                  "bdd": { "given": "不要G", "when": "不要W", "then": "不要T" }
                },
                { "tempId": "T-AC-2", "kind": "ac", "title": "達成基準2" },
                { "tempId": "T-TV-1", "kind": "viewpoint", "title": "観点1" },
                { "tempId": "T-TV-2", "kind": "tv", "title": "観点2" },
                {
                  "tempId": "T-TS-1",
                  "kind": "ts",
                  "title": "テスト仕様1",
                  "bdd": { "given": "G1", "when": "W1", "then": "T1" }
                },
                { "tempId": "T-REQ-1", "kind": "system_requirement", "title": "禁止1" },
                { "tempId": "T-REQ-2", "kind": "req", "title": "禁止2" },
                { "tempId": "T-REQ-3", "kind": "requirement", "title": "禁止3" },
                { "tempId": "T-UNK-1", "kind": "custom_lane", "title": "未知1" },
                { "tempId": "T-UNK-2", "kind": "mystery_kind", "title": "未知2" }
              ],
              "addEdges": []
            }
            """;

        var result = TrilogusPatchApplier.ApplyPatch(workspace, raw);

        Assert.True(result.Success);
        Assert.Equal(8, result.AddedNodeIds.Count);
        Assert.Equal(3, result.DroppedSystemRequirementCount);
        Assert.Equal(2, result.SkippedUnknownKindCount);
        Assert.Equal(["custom_lane", "mystery_kind"], result.SkippedUnknownKinds);

        Assert.Equal(TrilogusNodeKind.Wish, workspace.Nodes.Single(n => n.Id == "T-RAT-1").Kind);
        Assert.Equal(TrilogusNodeKind.JourneyStep, workspace.Nodes.Single(n => n.Id == "T-JRN-1").Kind);
        Assert.Equal(TrilogusNodeKind.UserStory, workspace.Nodes.Single(n => n.Id == "T-US-1").Kind);
        Assert.Equal(TrilogusNodeKind.AchievementCriterion, workspace.Nodes.Single(n => n.Id == "T-AC-1").Kind);
        Assert.Equal(TrilogusNodeKind.AchievementCriterion, workspace.Nodes.Single(n => n.Id == "T-AC-2").Kind);
        Assert.Equal(TrilogusNodeKind.TestViewpoint, workspace.Nodes.Single(n => n.Id == "T-TV-1").Kind);
        Assert.Equal(TrilogusNodeKind.TestViewpoint, workspace.Nodes.Single(n => n.Id == "T-TV-2").Kind);
        Assert.Equal(TrilogusNodeKind.TestSpec, workspace.Nodes.Single(n => n.Id == "T-TS-1").Kind);

        // Non-test_spec nodes must ignore extraneous bdd; test_spec preserves it.
        Assert.Null(workspace.Nodes.Single(n => n.Id == "T-AC-1").Bdd);
        var tsBdd = workspace.Nodes.Single(n => n.Id == "T-TS-1").Bdd;
        Assert.NotNull(tsBdd);
        Assert.Equal("G1", tsBdd.Given);
        Assert.Equal("W1", tsBdd.When);
        Assert.Equal("T1", tsBdd.Then);
    }
}
