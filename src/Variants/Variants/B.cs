using JasperFx.Events.Projections;
using Marten;

namespace SnapshotIdentityRepro.Variants;

public sealed class B : Variant<CreditB>
{
    public override string Setup => "As A, plus a Guid Id member, no Schema.Identity";
    public override Reported Reported => Reported.Passes;

    public override void Configure(StoreOptions options)
    {
        options.Projections.Snapshot<CreditB>(SnapshotLifecycle.Inline);
    }
}

public sealed record CreditB(Guid Id, Guid CustomerId, decimal Balance)
{
    public static CreditB Create(CreditIssued e) => new(e.CustomerId, e.CustomerId, e.Amount);
    public static CreditB Apply(CreditIssued e, CreditB c) => c with { Balance = c.Balance + e.Amount };
    public static CreditB Apply(CreditSpent e, CreditB c) => c with { Balance = c.Balance - e.Amount };
}
