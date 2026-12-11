using JasperFx.Events.Aggregation;
using JasperFx.Events.Projections;
using Marten;

namespace SnapshotIdentityRepro.Variants;

public sealed class J : Variant<CreditJ>
{
    public override string Setup => "As H, plus [AggregateIdentity(typeof(Guid))] on the record";
    public override Reported Reported => Reported.Passes;

    public override void Configure(StoreOptions options)
    {
        options.Schema.For<CreditJ>().Identity(x => x.CustomerId);
        options.Projections.Snapshot<CreditJ, Guid>(SnapshotLifecycle.Inline);
    }
}

[AggregateIdentity(typeof(Guid))]
public sealed record CreditJ(Guid CustomerId, decimal Balance)
{
    public static CreditJ Create(CreditIssued e) => new(e.CustomerId, e.Amount);
    public static CreditJ Apply(CreditIssued e, CreditJ c) => c with { Balance = c.Balance + e.Amount };
    public static CreditJ Apply(CreditSpent e, CreditJ c) => c with { Balance = c.Balance - e.Amount };
}
