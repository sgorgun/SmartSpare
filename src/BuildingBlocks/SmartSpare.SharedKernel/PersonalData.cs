namespace SmartSpare.SharedKernel;

/// <summary>
/// The one masking rule of the system (product owner, 29 November 2026; STAGE_7_PLAN 14.7): a person's name is shown as
/// initials, every word one letter and a full stop ("Jonas Petraitis" → "J. P."), never the full first name; e-mail and
/// phone are fully hidden. The same rule as <c>util.mask_name</c>, <c>util.mask_email</c> and <c>util.mask_phone</c> in
/// the database, so API responses, CSV exports, views and record history agree.
/// </summary>
public static class PersonalData
{
    /// <summary>Initials of <paramref name="name"/>, e.g. "J. P."; <see langword="null"/> for an empty name.</summary>
    public static string? MaskName(string? name)
    {
        var words = (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 ? null : string.Join(' ', words.Select(word => Initial(word) + "."));
    }

    /// <summary>The first character, a whole code point as <c>left(word, 1)</c> takes it.</summary>
    private static string Initial(string word) => char.ConvertFromUtf32(char.ConvertToUtf32(word, 0));
}
