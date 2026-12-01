namespace RunBase.Domain;

public static class Money
{
    public static bool IsValid(decimal amount) =>
        amount is >= 0 and <= 1_000_000 && decimal.Round(amount, 2) == amount;
}
