using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.SharedKernel;

/// <summary>
/// The active-entry rule of documents (STAGE_7_PLAN 4.1): the first archived record a write chooses is refused with SS500
/// in the words of <c>util.raise_archived_reference</c> (T03 asserts the same sentences on the database side).
/// </summary>
public sealed class ActiveReferencesTests
{
    [Fact]
    public void Active_records_pass() =>
        ActiveReferences.Require([new("warehouse", "KLP", false), new("part", "AL38025", false)]).IsSuccess.ShouldBeTrue();

    [Fact]
    public void No_records_pass() => ActiveReferences.Require([]).IsSuccess.ShouldBeTrue();

    [Fact]
    public void The_first_archived_record_is_named()
    {
        var result = ActiveReferences.Require(
            [new("warehouse", "KLP", false), new("part", "AL38025", true), new("adjustment reason", "LOST", true)]);

        result.Error.Code.ShouldBe("SS500");
        result.Error.Type.ShouldBe(ErrorType.BusinessRule);
        result.Error.Description.ShouldBe("The part AL38025 is archived and cannot be chosen.");
    }

    [Fact]
    public void The_sentence_matches_the_database_twin() =>
        CatalogErrors.ArchivedReference("adjustment reason", "T03_ARCHIVED").Description
            .ShouldBe("The adjustment reason T03_ARCHIVED is archived and cannot be chosen.");
}
