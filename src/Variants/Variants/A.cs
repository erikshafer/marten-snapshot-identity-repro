using JasperFx.Events.Projections;
using Marten;

namespace SnapshotIdentityRepro.Variants;

public sealed class A : Variant<CreditA>
{
    public override string Setup => "No Id member, Schema.For<T>().Identity(x => x.CustomerId), then Snapshot<T>(Inline)";
    public override Reported Reported => Reported.ArgumentNullException;

    public override void Configure(StoreOptions options)
    {
        options.Schema.For<CreditA>().Identity(x => x.CustomerId);
        options.Projections.Snapshot<CreditA>(SnapshotLifecycle.Inline);
    }
}

public sealed record CreditA(Guid CustomerId, decimal Balance)
{
    public static CreditA Create(CreditIssued e) => new(e.CustomerId, e.Amount);
    public static CreditA Apply(CreditIssued e, CreditA c) => c with { Balance = c.Balance + e.Amount };
    public static CreditA Apply(CreditSpent e, CreditA c) => c with { Balance = c.Balance - e.Amount };
}
