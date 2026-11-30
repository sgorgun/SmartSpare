namespace SmartSpare.SharedKernel.MasterData;

/// <summary>A catalogue record a document write chooses: what it is, its code and whether it is archived.</summary>
/// <param name="What">The record in words, e.g. "part" or "warehouse".</param>
/// <param name="Code">The business key shown to the user, e.g. the OEM part number or the hub code.</param>
/// <param name="IsArchived">Whether the record is archived.</param>
public readonly record struct ChosenReference(string What, string Code, bool IsArchived);

/// <summary>
/// The active-entry rule of documents (STAGE_7_PLAN 4.1, 14.9): a write that creates a document or changes a reference
/// on it may choose only active records; the first archived one is refused with SS500. Documents already open keep what
/// they reference, because the archive guards refuse to archive a record that open documents still use.
/// </summary>
public static class ActiveReferences
{
    /// <summary>Succeeds when every chosen record is active; otherwise SS500 naming the first archived one.</summary>
    public static Result Require(IEnumerable<ChosenReference> references)
    {
        ArgumentNullException.ThrowIfNull(references);
        foreach (var reference in references)
        {
            if (reference.IsArchived)
            {
                return CatalogErrors.ArchivedReference(reference.What, reference.Code);
            }
        }

        return Result.Success();
    }
}
