using System.Text.RegularExpressions;

namespace Trilogus.Core.Prompts;

public enum ForumSpeakerKind
{
    Unknown,
    Cicero,
    Cato,
    PoAsk
}

public enum ForumSpeakerSummary
{
    Both,
    CiceroOnly,
    CatoOnly
}

public sealed record ForumSpeechBlock(
    ForumSpeakerKind Speaker,
    string RawHeader,
    string Body);

public sealed record ParsedForumSpeech(
    bool IsStructured,
    ForumSpeakerSummary SpeakerSummary,
    string DisplaySpeakerLabel,
    IReadOnlyList<ForumSpeechBlock> Blocks);

public static class ForumSpeechParser
{
    private static readonly Regex MarkerRegex = new(
        @"【\s*(?:(キケロ(?:\s*[\(（]\s*Dev\s*[\)）])?|Cicero(?:\s*[\(（]\s*Dev\s*[\)）])?|Dev)|(カトー(?:\s*[\(（]\s*QA\s*[\)）])?|Cato(?:\s*[\(（]\s*QA\s*[\)）])?|QA)|(POへ|議長へ|議長[\(（]PO[\)）]へ))\s*】",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static ParsedForumSpeech Parse(string? text)
    {
        var input = text ?? string.Empty;
        var matches = MarkerRegex.Matches(input);

        if (matches.Count == 0)
        {
            var singleBlock = new List<ForumSpeechBlock>();
            if (!string.IsNullOrEmpty(input))
            {
                singleBlock.Add(new ForumSpeechBlock(ForumSpeakerKind.Unknown, string.Empty, input.Trim()));
            }

            return new ParsedForumSpeech(
                IsStructured: false,
                SpeakerSummary: ForumSpeakerSummary.Both,
                DisplaySpeakerLabel: GetDisplayLabel(ForumSpeakerSummary.Both),
                Blocks: singleBlock);
        }

        var blocks = new List<ForumSpeechBlock>();
        var hasCicero = false;
        var hasCato = false;

        var lead = input[..matches[0].Index].Trim();
        if (!string.IsNullOrEmpty(lead))
        {
            blocks.Add(new ForumSpeechBlock(ForumSpeakerKind.Unknown, string.Empty, lead));
        }

        for (var i = 0; i < matches.Count; i++)
        {
            var match = matches[i];
            var speaker = ForumSpeakerKind.Cicero;
            if (match.Groups[2].Success)
            {
                speaker = ForumSpeakerKind.Cato;
                hasCato = true;
            }
            else if (match.Groups[3].Success)
            {
                speaker = ForumSpeakerKind.PoAsk;
            }
            else
            {
                hasCicero = true;
            }

            var contentStart = match.Index + match.Length;
            var contentEnd = i + 1 < matches.Count ? matches[i + 1].Index : input.Length;
            var body = input[contentStart..contentEnd].Trim();

            blocks.Add(new ForumSpeechBlock(speaker, match.Value, body));
        }

        var summary = (hasCicero, hasCato) switch
        {
            (true, true) => ForumSpeakerSummary.Both,
            (true, false) => ForumSpeakerSummary.CiceroOnly,
            (false, true) => ForumSpeakerSummary.CatoOnly,
            _ => ForumSpeakerSummary.Both
        };

        return new ParsedForumSpeech(
            IsStructured: true,
            SpeakerSummary: summary,
            DisplaySpeakerLabel: GetDisplayLabel(summary),
            Blocks: blocks);
    }

    public static ForumSpeakerSummary DetectSpeakerSummary(string? text) =>
        Parse(text).SpeakerSummary;

    public static string GetDisplayLabel(ForumSpeakerSummary summary) => summary switch
    {
        ForumSpeakerSummary.CiceroOnly => "📜 キケロ（Dev）",
        ForumSpeakerSummary.CatoOnly => "⚖️ カトー（QA）",
        _ => "🏛️ Logus（キケロ ＆ カトー）"
    };
}
