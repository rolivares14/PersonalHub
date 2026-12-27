namespace PersonalHub.Core.Finance;

/// <summary>An account that matched the bank's statement. Transactions are the ones found on that statement.</summary>
public sealed record StatementCheck(Guid Id, Guid AccountId, DateOnly Date, decimal Balance) : IRecord
{
    public IReadOnlyList<Guid> Transactions { get; init; } = [];
}

/// <summary>A transaction as one account sees it: negative when money left that account.</summary>
public sealed record StatementEntry(Transaction Transaction, decimal Amount)
{
    public override string ToString() => $"{Transaction.Date:MMM d}, {Transaction.Payee}, {Amount:C2}";
}
