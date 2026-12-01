namespace RunBase.Application.Clients;

public sealed class ClientHasOrdersException(Exception innerException)
    : Exception("The client has orders and cannot be deleted.", innerException);
