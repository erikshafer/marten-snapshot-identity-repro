using JasperFx.Events.Projections;
using Marten;

namespace SnapshotIdentityRepro.Variants;

public sealed class H : Variant<CreditH>
{
    public override string Setup => "As A, but the Snapshot<T, Guid>(Inline) overload";
    public override Reported Reported => Reported.InvalidProjectionException;

    public override void Configure(StoreOptions options)
    {
        options.Schema.For<CreditH>().Identity(x => x.CustomerId);
        options.Projections.Snapshot<CreditH, Guid>(SnapshotLifecycle.Inline);
    }
}

public sealed record CreditH(Guid CustomerId, decimal Balance)
{
    public static CreditH Create(CreditIssued e) => new(e.CustomerId, e.Amount);
    public static CreditH Apply(CreditIssued e, CreditH c) => c with { Balance = c.Balance + e.Amount };
    public static CreditH Apply(CreditSpent e, CreditH c) => c with { Balance = c.Balance - e.Amount };
}
