using JasperFx.Events.Projections;
using Marten;
using Marten.Events.Aggregation;

namespace SnapshotIdentityRepro.Variants;

public sealed class F : Variant<CreditF>
{
    public override string Setup => "Schema.For<T>().Identity(x => x.CustomerId) plus a SingleStreamProjection<T, Guid> class, Projections.Add<>(Inline)";
    public override Reported Reported => Reported.Passes;

    public override void Configure(StoreOptions options)
    {
        options.Schema.For<CreditF>().Identity(x => x.CustomerId);
        options.Projections.Add<CreditFProjection>(ProjectionLifecycle.Inline);
    }
}

public sealed record CreditF(Guid CustomerId, decimal Balance);

// Not partial: the generator emits its dispatcher as a separate type.
public sealed class CreditFProjection : SingleStreamProjection<CreditF, Guid>
{
    public static CreditF Create(CreditIssued e) => new(e.CustomerId, e.Amount);
    public static CreditF Apply(CreditIssued e, CreditF c) => c with { Balance = c.Balance + e.Amount };
    public static CreditF Apply(CreditSpent e, CreditF c) => c with { Balance = c.Balance - e.Amount };
}
