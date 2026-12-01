using System.ComponentModel.DataAnnotations;
using RunBase.Domain.Orders;
using System.Text.Json.Serialization;

namespace RunBase.Application.Orders;

public sealed record CreateOrderRequest(
    [property: JsonRequired] Guid ClientId,
    [property: JsonRequired] Guid PlanId,
    [property: JsonRequired]
    OrderStatus Status,
    [property: JsonRequired]
    [property: Range(typeof(decimal), "0", "1000000")]
    decimal FinalAmount);
