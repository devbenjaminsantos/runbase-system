using System.Text.Json.Serialization;
using RunBase.Domain.Orders;

namespace RunBase.Application.Orders;

public sealed record UpdateOrderStatusRequest(
    [property: JsonRequired] OrderStatus Status);
