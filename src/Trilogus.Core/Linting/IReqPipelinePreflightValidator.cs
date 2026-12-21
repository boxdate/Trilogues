using Trilogus.Core.Bridge;

namespace Trilogus.Core.Linting;

/// <summary>
/// ReqPipeline v2.3.1 プリフライト検証インターフェース。
/// 将来的に ReqPipeline.Core NuGet パッケージ実装へ無改造で差し替え可能な境界契約。
/// </summary>
public interface IReqPipelinePreflightValidator
{
    PreflightValidationResult Validate(KnowledgeGraphDocument document);
}
