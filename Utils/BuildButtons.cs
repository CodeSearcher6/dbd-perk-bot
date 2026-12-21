namespace DBDPerkBot.Utils;

/// <summary>
/// Кнопки під картинкою білда: "🔄 Ще раз" і "Не маю 1..4".
/// custom_id: ba:{власник}:{аргументи /build} та bm:{власник}:{номер перка}.
/// </summary>
public static class BuildButtons
{
    public const string AgainPrefix = "ba";
    public const string MissingPrefix = "bm";
    public const string SavePrefix = "bs";

    /// <param name="buildArgs">аргументи для DpsmCommand (порожньо, або "killer The Nurse"); null — без кнопки "Ще раз".</param>
    /// <param name="save">показати кнопку "💾 Зберегти".</param>
    public static MessageComponent Create(ulong ownerId, string? buildArgs, int perkCount, string lang, LocaleService loc, bool save = true)
    {
        var builder = new ComponentBuilder();
        if (buildArgs != null)
            builder.WithButton(loc.T(lang, "BtnAgain"), $"{AgainPrefix}:{ownerId}:{EncodeArgs(buildArgs)}", ButtonStyle.Primary, row: 0);
        if (save)
            builder.WithButton(loc.T(lang, "BtnSave"), $"{SavePrefix}:{ownerId}", ButtonStyle.Success, row: 1);

        for (int i = 1; i <= perkCount; i++)
            builder.WithButton(loc.T(lang, "BtnMissing", i), $"{MissingPrefix}:{ownerId}:{i}", ButtonStyle.Secondary, row: 0);

        return builder.Build();
    }

    // у custom_id не має бути пробілів (шаблон * у Discord.Net їх не ловить), а довжина ≤ 100
    public static string EncodeArgs(string args)
    {
        var encoded = string.IsNullOrWhiteSpace(args) ? "-" : args.Trim().Replace(' ', '_');
        return encoded.Length > 70 ? encoded[..70] : encoded;
    }

    public static string DecodeArgs(string encoded) => encoded == "-" ? "" : encoded.Replace('_', ' ');
}
