using Sgt.BuildingBlocks;

namespace Sgt.Modules.FoodBeverage.Domain;

/// <summary>Aggregate'te olan bir adım; UnitOfWork bunu denetim olayına çevirir. Quantity yalnız stok adımlarında doludur.</summary>
public sealed record FbChange(Guid Id, string Kind, string Detail, AuditContext Audit, DateTimeOffset At, decimal Quantity = 0m);
