namespace Trilogus.Core.Prompts;

public enum SlashCommandKind
{
    Next,
    Story,
    Ac,
    Tv,
    Extract,
    Focus,
    Break,
    Help
}

public sealed record SlashCommandDefinition(
    string Command,
    string Usage,
    string Description,
    SlashCommandKind Kind,
    IReadOnlyList<string> Aliases);

public sealed record SlashCommandParseResult(
    bool IsSlashCommand,
    bool IsValid,
    SlashCommandKind? Kind = null,
    string? Argument = null,
    string? RawCommand = null,
    string? ErrorMessage = null);

public static class SlashCommandParser
{
    public static IReadOnlyList<SlashCommandDefinition> Definitions { get; } =
    [
        new("/next", "/next", "現フェーズを承認・完了し次フェーズへ進む", SlashCommandKind.Next, ["/done"]),
        new("/story", "/story", "フェーズを「体験・US」へ切替", SlashCommandKind.Story, []),
        new("/ac", "/ac", "フェーズを「AC合意」へ切替", SlashCommandKind.Ac, []),
        new("/tv", "/tv", "フェーズを「TV/TS検証」へ切替", SlashCommandKind.Tv, []),
        new("/extract", "/extract [指示]", "現フェーズでマップ抽出を実行", SlashCommandKind.Extract, ["/map"]),
        new("/focus", "/focus <ID|clear>", "対象ノードを指定または解除", SlashCommandKind.Focus, []),
        new("/break", "/break", "話題の区切りを挿入", SlashCommandKind.Break, []),
        new("/help", "/help", "コマンド一覧を表示", SlashCommandKind.Help, [])
    ];

    private static readonly Dictionary<string, SlashCommandDefinition> TokenMap = BuildTokenMap();

    public static SlashCommandParseResult Parse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return new SlashCommandParseResult(IsSlashCommand: false, IsValid: false);
        }

        var trimmed = input.Trim();
        if (!trimmed.StartsWith('/'))
        {
            return new SlashCommandParseResult(IsSlashCommand: false, IsValid: false);
        }

        var splitIndex = trimmed.IndexOfAny([' ', '\t', '\r', '\n']);
        var rawCommand = splitIndex >= 0 ? trimmed[..splitIndex] : trimmed;
        var argument = splitIndex >= 0 ? trimmed[(splitIndex + 1)..].Trim() : string.Empty;

        if (!TokenMap.TryGetValue(rawCommand, out var definition))
        {
            return new SlashCommandParseResult(
                IsSlashCommand: true,
                IsValid: false,
                RawCommand: rawCommand,
                ErrorMessage: $"未知のコマンドです: {rawCommand}（/help で一覧を確認できます）");
        }

        if (definition.Kind == SlashCommandKind.Focus && string.IsNullOrWhiteSpace(argument))
        {
            return new SlashCommandParseResult(
                IsSlashCommand: true,
                IsValid: false,
                Kind: definition.Kind,
                RawCommand: rawCommand,
                ErrorMessage: "使い方: /focus <ノードID> または /focus clear");
        }

        return new SlashCommandParseResult(
            IsSlashCommand: true,
            IsValid: true,
            Kind: definition.Kind,
            Argument: string.IsNullOrWhiteSpace(argument) ? null : argument,
            RawCommand: rawCommand);
    }

    public static IReadOnlyList<SlashCommandDefinition> GetSuggestions(string? input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return [];
        }

        var trimmedStart = input.TrimStart();
        if (!trimmedStart.StartsWith('/'))
        {
            return [];
        }

        // Hide suggestions once the user has moved past the command token into arguments or multiline text.
        if (trimmedStart.IndexOfAny([' ', '\t', '\r', '\n']) >= 0)
        {
            return [];
        }

        var matches = new List<SlashCommandDefinition>();
        foreach (var def in Definitions)
        {
            if (def.Command.StartsWith(trimmedStart, StringComparison.OrdinalIgnoreCase)
                || def.Aliases.Any(a => a.StartsWith(trimmedStart, StringComparison.OrdinalIgnoreCase)))
            {
                matches.Add(def);
            }
        }

        return matches;
    }

    public static string FormatHelpText()
    {
        var lines = new List<string> { "LOGUS スラッシュコマンド一覧:" };
        foreach (var def in Definitions)
        {
            var aliasNote = def.Aliases.Count > 0 ? $"（別名: {string.Join(", ", def.Aliases)}）" : string.Empty;
            lines.Add($"  {def.Usage} — {def.Description}{aliasNote}");
        }

        return string.Join('\n', lines);
    }

    private static Dictionary<string, SlashCommandDefinition> BuildTokenMap()
    {
        var map = new Dictionary<string, SlashCommandDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (var def in Definitions)
        {
            map[def.Command] = def;
            foreach (var alias in def.Aliases)
            {
                map[alias] = def;
            }
        }

        return map;
    }
}
