using JasperFx;
using JasperFx.Events.Projections;
using Marten;

namespace SnapshotIdentityRepro.Variants;

public sealed class D : Variant<CreditD>
{
    public override string Setup => "[Identity] (JasperFx.IdentityAttribute) on CustomerId, no Schema.Identity, Snapshot<T>(Inline)";
    public override Reported Reported => Reported.Passes;

    public override void Configure(StoreOptions options)
    {
        options.Projections.Snapshot<CreditD>(SnapshotLifecycle.Inline);
    }
}

public sealed record CreditD([property: Identity] Guid CustomerId, decimal Balance)
{
    public static CreditD Create(CreditIssued e) => new(e.CustomerId, e.Amount);
    public static CreditD Apply(CreditIssued e, CreditD c) => c with { Balance = c.Balance + e.Amount };
    public static CreditD Apply(CreditSpent e, CreditD c) => c with { Balance = c.Balance - e.Amount };
}
