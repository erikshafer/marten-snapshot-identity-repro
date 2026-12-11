using JasperFx.Events.Projections;
using Marten;

namespace SnapshotIdentityRepro.Variants;

public sealed class I : Variant<CreditI>
{
    public override string Setup => "Record with a Guid Id member, Snapshot<T, Guid>(Inline)";
    public override Reported Reported => Reported.Passes;

    public override void Configure(StoreOptions options)
    {
        options.Projections.Snapshot<CreditI, Guid>(SnapshotLifecycle.Inline);
    }
}

public sealed record CreditI(Guid Id, decimal Balance)
{
    public static CreditI Create(CreditIssued e) => new(e.CustomerId, e.Amount);
    public static CreditI Apply(CreditIssued e, CreditI c) => c with { Balance = c.Balance + e.Amount };
    public static CreditI Apply(CreditSpent e, CreditI c) => c with { Balance = c.Balance - e.Amount };
}
