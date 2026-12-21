namespace DBDPerkBot.Utils;

/// <summary>Розбирає старі текстові команди виду "!name args".</summary>
public static class CommandParser
{
    public static bool TryParse(string? content, out string command, out string args)
    {
        command = string.Empty;
        args = string.Empty;

        if (string.IsNullOrWhiteSpace(content))
            return false;

        content = content.Trim();
        if (content.Length < 2 || content[0] != '!')
            return false;

        var rest = content[1..];
        var space = rest.IndexOfAny(new[] { ' ', '\t', '\n' });

        command = (space >= 0 ? rest[..space] : rest).Trim().ToLowerInvariant();
        args = space >= 0 ? rest[(space + 1)..].Trim() : string.Empty;
        return command.Length > 0;
    }
}
