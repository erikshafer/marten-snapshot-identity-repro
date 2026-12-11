using JasperFx.Events.Aggregation;
using JasperFx.Events.Projections;
using Marten;

namespace SnapshotIdentityRepro.Variants;

public sealed class K : Variant<CreditK>
{
    public override string Setup => "As A, plus [AggregateIdentity(typeof(Guid))] on the record";
    public override Reported Reported => Reported.ArgumentNullException;

    public override void Configure(StoreOptions options)
    {
        options.Schema.For<CreditK>().Identity(x => x.CustomerId);
        options.Projections.Snapshot<CreditK>(SnapshotLifecycle.Inline);
    }
}

[AggregateIdentity(typeof(Guid))]
public sealed record CreditK(Guid CustomerId, decimal Balance)
{
    public static CreditK Create(CreditIssued e) => new(e.CustomerId, e.Amount);
    public static CreditK Apply(CreditIssued e, CreditK c) => c with { Balance = c.Balance + e.Amount };
    public static CreditK Apply(CreditSpent e, CreditK c) => c with { Balance = c.Balance - e.Amount };
}
