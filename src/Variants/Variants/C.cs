using JasperFx.Events.Projections;
using Marten;

namespace SnapshotIdentityRepro.Variants;

public sealed class C : Variant<CreditC>
{
    public override string Setup => "Plain mutable class with instance Apply, Schema.For<T>().Identity(x => x.CustomerId), Snapshot<T>(Inline)";
    public override Reported Reported => Reported.ArgumentNullException;

    public override void Configure(StoreOptions options)
    {
        options.Schema.For<CreditC>().Identity(x => x.CustomerId);
        options.Projections.Snapshot<CreditC>(SnapshotLifecycle.Inline);
    }
}

public sealed class CreditC
{
    public Guid CustomerId { get; set; }
    public decimal Balance { get; set; }

    public static CreditC Create(CreditIssued e) => new() { CustomerId = e.CustomerId, Balance = e.Amount };
    public void Apply(CreditIssued e) => Balance += e.Amount;
    public void Apply(CreditSpent e) => Balance -= e.Amount;

    public override string ToString() => $"CreditC {{ CustomerId = {CustomerId}, Balance = {Balance} }}";
}
