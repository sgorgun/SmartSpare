using SmartSpare.ApiContracts.Fleet;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Fleet.Domain.Maintenance;
using SmartSpare.Modules.Fleet.Features.ServiceWorks;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain;

/// <summary>Service works (STAGE_7_PLAN 3.5, PR 7m1): the record's rules, the kit replacement, the write mapping and the kit CSV column.</summary>
public sealed class ServiceWorkTests
{
    private static readonly KitLine[] Kit = [new(1203, 1), new(1210, 30)];

    [Fact]
    public void A_work_is_created_with_a_normalised_code_a_trimmed_name_and_its_kit()
    {
        var work = ServiceWork.Create(" eng-oil ", " Engine oil change ", 2.5m, 4, null, Kit).Value;

        work.Code.ShouldBe("ENG-OIL");
        work.Name.ShouldBe("Engine oil change");
        (work.NormHours, work.ModelId, work.BrandId).ShouldBe((2.5m, (int?)4, (short?)null));
        work.Parts.Select(p => (p.PartId, p.Quantity)).ShouldBe([(1203L, 1m), (1210L, 30m)]);
    }

    [Theory]
    [InlineData("E")]
    [InlineData("ENG OIL")]
    [InlineData("ENGINE-OIL-AND-FILTERS")]
    [InlineData(null)]
    public void The_code_has_2_to_20_capitals_digits_or_hyphens(string? code) =>
        ServiceWork.Create(code, "Engine oil change", 1, null, null, []).Error.ShouldBe(ServiceWork.InvalidCode);

    [Fact]
    public void The_name_is_required_and_has_at_most_120_characters()
    {
        ServiceWork.Create("ENG-OIL", " ", 1, null, null, []).IsFailure.ShouldBeTrue();
        ServiceWork.Create("ENG-OIL", new string('x', 121), 1, null, null, []).IsFailure.ShouldBeTrue();
        ServiceWork.Create("ENG-OIL", new string('x', 120), 1, null, null, []).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1000")]
    [InlineData("1.255")]
    public void Norm_hours_are_above_0_at_most_999_99_with_two_decimals(string hours) =>
        ServiceWork.Create("ENG-OIL", "Engine oil change", decimal.Parse(hours, System.Globalization.CultureInfo.InvariantCulture), null, null, [])
            .Error.ShouldBe(ServiceWork.InvalidNormHours);

    [Fact]
    public void Norm_hours_may_reach_999_99() =>
        ServiceWork.Create("OVERHAUL", "Engine overhaul", 999.99m, null, null, []).IsSuccess.ShouldBeTrue();

    [Fact]
    public void A_work_applies_to_a_model_or_a_brand_never_both_and_zero_means_none()
    {
        ServiceWork.Create("ENG-OIL", "Engine oil change", 1, 4, 2, []).Error.ShouldBe(ServiceWork.ModelOrBrand);
        var any = ServiceWork.Create("INSP", "Inspection", 1, 0, 0, []).Value;
        (any.ModelId, any.BrandId).ShouldBe(((int?)null, (short?)null), "any machine");
    }

    [Fact]
    public void A_kit_line_needs_a_part_and_a_positive_quantity_with_three_decimals()
    {
        ServiceWork.Create("ENG-OIL", "Engine oil change", 1, null, null, [new KitLine(0, 1)]).Error.ShouldBe(ServiceWork.InvalidKitLine);
        ServiceWork.Create("ENG-OIL", "Engine oil change", 1, null, null, [new KitLine(1203, 0)]).Error.ShouldBe(ServiceWork.InvalidKitLine);
        ServiceWork.Create("ENG-OIL", "Engine oil change", 1, null, null, [new KitLine(1203, 1.2345m)]).Error.ShouldBe(ServiceWork.InvalidKitLine);
        ServiceWork.Create("ENG-OIL", "Engine oil change", 1, null, null, [new KitLine(1203, 0.125m)]).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void A_part_appears_once_and_a_kit_has_at_most_50_lines()
    {
        ServiceWork.Create("ENG-OIL", "Engine oil change", 1, null, null, [new KitLine(1203, 1), new KitLine(1203, 2)]).Error.ShouldBe(ServiceWork.DuplicateKitPart);
        ServiceWork.Create("BIG", "Big kit", 1, null, null, Enumerable.Range(1, 51).Select(i => new KitLine(i, 1))).Error.ShouldBe(ServiceWork.KitTooLong);
        ServiceWork.Create("BIG", "Big kit", 1, null, null, Enumerable.Range(1, 50).Select(i => new KitLine(i, 1))).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void An_update_changes_quantities_in_place_drops_and_adds_parts_and_says_whether_anything_changed()
    {
        var work = ServiceWork.Create("ENG-OIL", "Engine oil change", 2.5m, 4, null, Kit).Value;
        var kept = work.Parts.Single(p => p.PartId == 1203);

        work.Update("Engine oil change", 2.5m, 4, null, Kit).Value.ShouldBeFalse("nothing changed");
        work.Update("Engine oil change", 2.5m, 4, null, [new KitLine(1203, 2), new KitLine(1300, 4)]).Value.ShouldBeTrue();

        work.Parts.Select(p => (p.PartId, p.Quantity)).ShouldBe([(1203L, 2m), (1300L, 4m)]);
        work.Parts.Single(p => p.PartId == 1203).ShouldBeSameAs(kept, "a part that stays keeps its row");
    }

    [Fact]
    public void An_update_of_the_header_alone_is_a_change_and_keeps_the_code()
    {
        var work = ServiceWork.Create("ENG-OIL", "Engine oil change", 2.5m, 4, null, Kit).Value;

        work.Update("Engine oil and filter change", 3m, null, 2, Kit).Value.ShouldBeTrue();

        (work.Code, work.Name, work.NormHours, work.ModelId, work.BrandId).ShouldBe(("ENG-OIL", "Engine oil and filter change", 3m, (int?)null, (short?)2));
    }

    [Fact]
    public void A_new_work_needs_no_review() =>
        ServiceWork.Create("ENG-OIL", "Engine oil change", 2.5m, null, null, Kit).Value.NormHoursReview.ShouldBeFalse();

    [Fact]
    public void Saving_a_work_marked_for_review_confirms_its_norm_hours_even_unchanged()
    {
        var work = ServiceWork.Create("PLAN-7", "Annual inspection", 1, 4, null, Kit).Value;
        MarkForReview(work);

        work.Update("Annual inspection", 1, 4, null, Kit).Value.ShouldBeTrue("confirming is a change while the mark is set");
        work.NormHoursReview.ShouldBeFalse();
        work.Update("Annual inspection", 1, 4, null, Kit).Value.ShouldBeFalse("nothing left to confirm");
    }

    [Fact]
    public void A_refused_save_keeps_the_review_mark()
    {
        var work = ServiceWork.Create("PLAN-7", "Annual inspection", 1, 4, null, Kit).Value;
        MarkForReview(work);

        work.Update("Annual inspection", 0, 4, null, Kit).IsFailure.ShouldBeTrue();

        work.NormHoursReview.ShouldBeTrue();
    }

    [Fact]
    public void An_invalid_update_changes_nothing()
    {
        var work = ServiceWork.Create("ENG-OIL", "Engine oil change", 2.5m, 4, null, Kit).Value;

        work.Update("Renamed", 0, 4, null, []).Error.ShouldBe(ServiceWork.InvalidNormHours);

        (work.Name, work.Parts.Count).ShouldBe(("Engine oil change", 2));
    }

    [Fact]
    public void The_catalogue_maps_a_write_to_the_record_and_its_kit()
    {
        var definition = ServiceWorkCatalog.Definition;
        var write = new ServiceWorkWrite("eng-oil", "Engine oil change", 2.5m, null, 2, [new ServiceWorkPartDto(1203, 1)]);

        var work = definition.Create(write).Value;
        (work.Code, work.BrandId, work.Parts.Single().PartId).ShouldBe(("ENG-OIL", (short?)2, 1203L));
        definition.Update(work, write with { Kit = [] }).Value.ShouldBeTrue();
        work.Parts.ShouldBeEmpty();
        definition.NormaliseCode("eng-oil").Value.ShouldBe("ENG-OIL");
        definition.Validator.Validate(definition.WriteExample).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void The_validator_refuses_model_and_brand_together_and_a_repeated_part()
    {
        var validator = new ServiceWorkWriteValidator();
        var ok = new ServiceWorkWrite("ENG-OIL", "Engine oil change", 2.5m, 4, null, [new ServiceWorkPartDto(1203, 1)]);

        validator.Validate(ok).IsValid.ShouldBeTrue();
        validator.Validate(ok with { BrandId = 2 }).Errors.ShouldContain(e => e.ErrorMessage.Contains("not both"));
        validator.Validate(ok with { Kit = [new ServiceWorkPartDto(1203, 1), new ServiceWorkPartDto(1203, 2)] }).Errors.ShouldContain(e => e.ErrorMessage.Contains("only once"));
        validator.Validate(ok with { NormHours = 1.255m }).IsValid.ShouldBeFalse();
        validator.Validate(ok with { Kit = [new ServiceWorkPartDto(1203, 0)] }).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void The_kit_column_reads_brand_and_oem_number_with_a_quantity()
    {
        var ids = new Dictionary<string, long> { ["CLAAS/0011534571"] = 1203, ["CLAAS/0001970050"] = 1210 };
        var errors = new List<(string Code, string Message)>();

        var kit = ServiceWorkKitCsv.Parse("CLAAS/0011534571*1; CLAAS/0001970050*30,5;", key => ids.TryGetValue(key, out var id) ? id : null, (c, m) => errors.Add((c, m)));

        kit.ShouldBe([new ServiceWorkPartDto(1203, 1), new ServiceWorkPartDto(1210, 30.5m)]);
        errors.ShouldBeEmpty();
        ServiceWorkKitCsv.Format(kit, id => ids.Single(p => p.Value == id).Key).ShouldBe("CLAAS/0011534571*1; CLAAS/0001970050*30.5");
    }

    [Fact]
    public void A_malformed_entry_or_an_unknown_part_is_named_and_left_out()
    {
        var errors = new List<(string Code, string Message)>();

        var kit = ServiceWorkKitCsv.Parse("CLAAS/0011534571; JD/RE999*2; *3", _ => null, (c, m) => errors.Add((c, m)));

        kit.ShouldBeEmpty();
        errors.Select(e => e.Code).ShouldBe(["INVALID", "UNKNOWN_REF", "INVALID"]);
        errors[1].Message.ShouldContain("JD/RE999");
        ServiceWorkKitCsv.Parse("  ", _ => 1, (_, _) => throw new InvalidOperationException()).ShouldBeEmpty();
    }

    [Fact]
    public void The_part_key_is_the_brand_code_then_the_oem_number() =>
        ServiceWorkKitCsv.PartKey("JD", "RE900001").ShouldBe("JD/RE900001");

    [Fact]
    public void The_record_is_a_master_record() => typeof(ServiceWork).IsAssignableTo(typeof(MasterRecord<int>)).ShouldBeTrue();

    [Fact]
    public void The_example_row_has_a_value_for_every_column()
    {
        var csv = ServiceWorkCatalog.Definition.Csv.ShouldNotBeNull();
        csv.ExampleRow.Count.ShouldBe(csv.Columns.Count);
        csv.Columns[0].ShouldBe("code");
        typeof(CatalogCsv<ServiceWorkDto, ServiceWorkWrite>).ShouldNotBeNull();
    }

    /// <summary>Only the 7m2 data migration sets the mark; EF loads it through the private setter, as here.</summary>
    private static void MarkForReview(ServiceWork work) =>
        typeof(ServiceWork).GetProperty(nameof(ServiceWork.NormHoursReview))!.SetValue(work, true);

    [Fact]
    public void A_rename_to_an_empty_name_is_refused_and_keeps_the_work()
    {
        var work = ServiceWork.Create("ENG-OIL", "Engine oil change", 2.5m, 4, null, Kit).Value;

        work.Update(" ", 2.5m, 4, null, Kit).IsFailure.ShouldBeTrue();
        work.Name.ShouldBe("Engine oil change");
    }
}
