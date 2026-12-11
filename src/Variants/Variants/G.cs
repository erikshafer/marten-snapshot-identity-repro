using JasperFx.Events.Projections;
using Marten;

namespace SnapshotIdentityRepro.Variants;

public sealed class G : Variant<CreditG>
{
    public override string Setup => "As A, but Snapshot<T>(SnapshotLifecycle.Async)";
    public override Reported Reported => Reported.ArgumentNullException;
    public override bool UsesAsyncDaemon => true;

    public override void Configure(StoreOptions options)
    {
        options.Schema.For<CreditG>().Identity(x => x.CustomerId);
        options.Projections.Snapshot<CreditG>(SnapshotLifecycle.Async);
    }
}

public sealed record CreditG(Guid CustomerId, decimal Balance)
{
    public static CreditG Create(CreditIssued e) => new(e.CustomerId, e.Amount);
    public static CreditG Apply(CreditIssued e, CreditG c) => c with { Balance = c.Balance + e.Amount };
    public static CreditG Apply(CreditSpent e, CreditG c) => c with { Balance = c.Balance - e.Amount };
}
