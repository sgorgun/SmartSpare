using SmartSpare.ApiContracts.Fleet;
using SmartSpare.Modules.Fleet.Domain.Machines;
using SmartSpare.Modules.Fleet.Features.Machines;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain;

/// <summary>Machines as catalogue records (PR 7l2b; STAGE_7_PLAN 3.5; ADR 0025 amendment): registration and change rules.</summary>
public sealed class MachineRecordTests
{
    private static readonly MachineProfile Lexion = new(4, 7, 1, 3, 2022, new DateOnly(2022, 5, 1), " Combine #2 ", MachineStatus.Active);

    [Fact]
    public void A_machine_is_registered_with_its_vin_in_capitals_and_a_trimmed_label()
    {
        var machine = Machine.Create("lx901pnv2026", Lexion).Value;

        machine.Vin.ShouldBe("LX901PNV2026");
        machine.FleetLabel.ShouldBe("Combine #2");
        machine.Status.ShouldBe(MachineStatus.Active);
        machine.InService.ShouldBeTrue();
    }

    [Theory]
    [InlineData("LX9")]
    [InlineData("LX901-PNV")]
    [InlineData(null)]
    public void A_vin_has_8_to_20_letters_or_digits(string? vin) => Machine.Create(vin, Lexion).Error.ShouldBe(Machine.InvalidVin);

    [Fact]
    public void The_rules_of_a_registration()
    {
        Machine.Create("LX901PNV2026", Lexion with { ModelId = 0 }).Error.ShouldBe(Machine.InvalidReference);
        Machine.Create("LX901PNV2026", Lexion with { ManufactureYear = 1949 }).Error.ShouldBe(Machine.InvalidYear);
        Machine.Create("LX901PNV2026", Lexion with { CommissionedOn = new DateOnly(2021, 12, 31) }).Error.ShouldBe(Machine.InvalidCommissioning);
        Machine.Create("LX901PNV2026", Lexion with { Status = MachineStatus.Decommissioned }).Error.ShouldBe(Machine.InvalidStatus);
        Machine.Create("LX901PNV2026", Lexion with { FleetLabel = new string('x', 41) }).Error.ShouldBe(Machine.InvalidFleetLabel);
        Machine.Create("LX901PNV2026", Lexion with { FleetLabel = "   " }).Value.FleetLabel.ShouldBeNull();
    }

    [Fact]
    public void Update_reports_whether_anything_changed_and_sets_inactive()
    {
        var machine = Machine.Create("LX901PNV2026", Lexion).Value;

        machine.Update(Lexion).Value.ShouldBeFalse();
        machine.Update(Lexion with { Status = MachineStatus.Inactive }).Value.ShouldBeTrue();
        machine.Status.ShouldBe(MachineStatus.Inactive);
        machine.InService.ShouldBeTrue("an idle machine still takes readings and orders");
        machine.Update(Lexion with { HomeWarehouseId = 5, Status = MachineStatus.Inactive }).Value.ShouldBeTrue();
        machine.Update(Lexion with { ManufactureYear = 2100, CommissionedOn = null }).Value.ShouldBeTrue();
        machine.Update(Lexion with { CustomerId = 0 }).Error.ShouldBe(Machine.InvalidReference);
        machine.HomeWarehouseId.ShouldBe((short)3);
    }

    [Fact]
    public void A_decommissioned_machine_is_restored_before_it_is_changed()
    {
        var machine = Machine.Create("LX901PNV2026", Lexion).Value;
        machine.Archive(DateTimeOffset.UnixEpoch, null);

        machine.Update(Lexion with { HomeWarehouseId = 5 }).Error.ShouldBe(CatalogErrors.Archived("machine"));
    }

    [Theory]
    [InlineData("active", true)]
    [InlineData(" Inactive ", true)]
    [InlineData("decommissioned", false)]
    [InlineData(null, false)]
    public void A_user_sets_active_or_inactive(string? status, bool valid) => Machine.ParseStatus(status).IsSuccess.ShouldBe(valid);

    [Fact]
    public void The_catalogue_maps_the_api_write_and_publishes_the_hub()
    {
        var write = new MachineWrite("lx901pnv2026", 4, 7, 1, 3, 2022, null, MachineStatuses.Inactive, "JD-3");

        var machine = MachineCatalog.Definition.Create(write).Value;
        machine.Status.ShouldBe(MachineStatus.Inactive);
        MachineCatalog.Definition.Update(machine, write with { Status = MachineStatuses.Active }).Value.ShouldBeTrue();
        MachineCatalog.Definition.Create(write with { Status = "decommissioned" }).Error.ShouldBe(Machine.InvalidStatus);
        MachineCatalog.Definition.Update(machine, write with { Status = "broken" }).Error.ShouldBe(Machine.InvalidStatus);

        MachineCatalog.HubReference(machine).ShouldBe(new Contracts.HubReference(Contracts.HubReference.Machine, 0, 3, true));
        machine.Archive(DateTimeOffset.UnixEpoch, null);
        MachineCatalog.HubReference(machine).IsOpen.ShouldBeFalse("a decommissioned machine no longer holds its hub");
    }

    [Theory]
    [InlineData("LX901PNV2026", "active", (short)2022, "2022-05-01", true)]
    [InlineData("LX901PNV2026", "inactive", (short)2022, null, true)]
    [InlineData("LX9", "active", (short)2022, null, false)]
    [InlineData("LX901PNV2026", "decommissioned", (short)2022, null, false)]
    [InlineData("LX901PNV2026", "active", (short)2022, "2021-12-31", false)]
    public void The_api_validator_checks_the_write(string vin, string status, short year, string? commissioned, bool valid) =>
        new MachineWriteValidator().Validate(new MachineWrite(vin, 4, 7, 1, 3, year,
            commissioned is null ? null : DateOnly.Parse(commissioned, System.Globalization.CultureInfo.InvariantCulture), status, null)).IsValid.ShouldBe(valid);
}
