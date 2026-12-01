namespace RunBase.Application.Clients;

public enum ClientError
{
    None,
    NotFound,
    EmailAlreadyExists,
    BillingDateRequired,
    HasOrders
}
