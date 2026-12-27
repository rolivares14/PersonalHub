namespace PersonalHub.Core.Finance;

/// <summary>Units bought or sold. Units and price are always positive.</summary>
public sealed record HoldingTrade(Guid Id, Guid HoldingId, DateOnly Date, decimal Units, decimal Price) : IRecord
{
    public bool IsSale { get; init; }
    public decimal Fees { get; init; }

    /// <summary>True for a purchase of units that were already in the holding when it was added.</summary>
    public bool WasCounted { get; init; }

    /// <summary>The transfer that moved the money, if it was recorded.</summary>
    public Guid? TransactionId { get; init; }

    /// <summary>What was paid, or received for a sale, with fees.</summary>
    public decimal Total => Math.Round((Units * Price) + (IsSale ? -Fees : Fees), 2, MidpointRounding.AwayFromZero);

    public string Kind => IsSale ? "Sold" : "Bought";

    /// <summary>How much this changed the number of units owned.</summary>
    public decimal Change => WasCounted ? 0 : IsSale ? -Units : Units;

    public override string ToString() => $"{Kind} {Units:0.########} on {Date:MMM d, yyyy}";
}

/// <summary>What one unit was worth on a day. There is at most one for each day.</summary>
public sealed record HoldingPrice(Guid Id, Guid HoldingId, DateOnly Date, decimal Price) : IRecord
{
    public override string ToString() => $"{Date:MMM d, yyyy}, {Price:C2}";
}

/// <summary>A holding with what it cost. Cost is null while the purchases of some units are not recorded.</summary>
public sealed record HoldingLine(Holding Holding, decimal? Cost)
{
    public decimal? Gain => Holding.Value - Cost;

    public override string ToString() => Holding.Name;
}
