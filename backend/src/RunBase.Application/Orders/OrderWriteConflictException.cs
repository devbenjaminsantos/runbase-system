namespace RunBase.Application.Orders;

public sealed class OrderWriteConflictException(Exception? innerException = null)
    : Exception("The order or one of its references changed during the request.", innerException);
