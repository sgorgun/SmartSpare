// The purchase-order status moved into the domain in PR 7o1b (Domain/PurchaseOrders). The migrations generated before it
// name the enum without a namespace; this alias keeps them compiling unchanged (applied migrations are never edited).
global using PoStatus = SmartSpare.Modules.Procurement.Domain.PurchaseOrders.PoStatus;
