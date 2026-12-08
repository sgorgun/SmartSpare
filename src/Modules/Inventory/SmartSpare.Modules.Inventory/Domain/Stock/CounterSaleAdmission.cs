using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Inventory.Domain.Stock;

/// <summary>
/// Whether a counter sale may be recorded (STAGE_9_PLAN 4, #479), decided over what the handler loaded, in the order the
/// user should hear it: the own hub first (SS302), then a stocked position, then an active hub and part (SS500). The database
/// repeats each rule in <c>inventory.record_counter_sale</c> and refuses a sale larger than the stock (SS200).
/// </summary>
internal static class CounterSaleAdmission
{
    public static Result Check(bool mayWriteHub, bool stocked, ChosenReference warehouse, ChosenReference part)
    {
        if (!mayWriteHub)
        {
            return InventoryErrors.NotYourWarehouse;
        }

        if (!stocked)
        {
            return InventoryErrors.StockPositionNotFound;
        }

        return ActiveReferences.Require(new List<ChosenReference> { warehouse, part });
    }
}
