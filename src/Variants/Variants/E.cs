using JasperFx.Events.Projections;
using Marten;

namespace SnapshotIdentityRepro.Variants;

public sealed class E : Variant<CreditE>
{
    public override string Setup => "As A, but Snapshot<T>(Inline) registered before Schema.For<T>().Identity(...)";
    public override Reported Reported => Reported.ArgumentNullException;

    public override void Configure(StoreOptions options)
    {
        options.Projections.Snapshot<CreditE>(SnapshotLifecycle.Inline);
        options.Schema.For<CreditE>().Identity(x => x.CustomerId);
    }
}

public sealed record CreditE(Guid CustomerId, decimal Balance)
{
    public static CreditE Create(CreditIssued e) => new(e.CustomerId, e.Amount);
    public static CreditE Apply(CreditIssued e, CreditE c) => c with { Balance = c.Balance + e.Amount };
    public static CreditE Apply(CreditSpent e, CreditE c) => c with { Balance = c.Balance - e.Amount };
}
