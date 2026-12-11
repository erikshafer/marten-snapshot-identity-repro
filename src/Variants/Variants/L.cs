using Marten;

namespace SnapshotIdentityRepro.Variants;

public sealed class L : Variant<CreditL>
{
    public override string Setup => "As A, but LiveStreamAggregation<T>() in place of Snapshot<T>(Inline)";
    public override Reported Reported => Reported.ArgumentNullException;

    public override void Configure(StoreOptions options)
    {
        options.Schema.For<CreditL>().Identity(x => x.CustomerId);
        options.Projections.LiveStreamAggregation<CreditL>();
    }

    // Live aggregation stores no document, so the aggregate is built from the stream.
    // This call site (type argument plus a Guid argument) is also what lets the source generator
    // infer the identity and emit an evolver for CreditL, unlike A.
    public override async Task<object?> FetchAsync(IQuerySession query, Guid streamId)
        => await query.Events.AggregateStreamAsync<CreditL>(streamId);
}

public sealed record CreditL(Guid CustomerId, decimal Balance)
{
    public static CreditL Create(CreditIssued e) => new(e.CustomerId, e.Amount);
    public static CreditL Apply(CreditIssued e, CreditL c) => c with { Balance = c.Balance + e.Amount };
    public static CreditL Apply(CreditSpent e, CreditL c) => c with { Balance = c.Balance - e.Amount };
}
