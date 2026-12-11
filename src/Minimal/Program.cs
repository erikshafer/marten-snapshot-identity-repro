// The smallest program that shows JasperFx/marten#6275.
//
// StoreCredit has no Id member. Its identity is CustomerId, set with Schema.For<T>().Identity(...).
// Registering it with Projections.Snapshot<T>() throws ArgumentNullException from Type.MakeGenericType,
// at the Snapshot<T>() call itself, before a DocumentStore exists. PostgreSQL is never reached.
//
//   dotnet run --project src/Minimal
//   dotnet run --project src/Minimal -p:MartenVersion=9.64.0

using JasperFx.Events.Projections;
using Marten;

var connectionString = Environment.GetEnvironmentVariable("REPRO_PG")
    ?? "Host=localhost;Port=54329;Database=postgres;Username=postgres;Password=postgres";

var options = new StoreOptions();
options.Connection(connectionString);
options.DatabaseSchemaName = "snapshot_identity_minimal";

options.Schema.For<StoreCredit>().Identity(x => x.CustomerId);
options.Projections.Snapshot<StoreCredit>(SnapshotLifecycle.Inline); // throws ArgumentNullException

using var store = new DocumentStore(options);
await store.Storage.ApplyAllConfiguredChangesToDatabaseAsync();

var customerId = Guid.NewGuid();
await using (var session = store.LightweightSession())
{
    session.Events.StartStream(customerId, new CreditIssued(customerId, 50m), new CreditSpent(customerId, 20m));
    await session.SaveChangesAsync();
}

await using var query = store.QuerySession();
Console.WriteLine(await query.LoadAsync<StoreCredit>(customerId)); // expected: StoreCredit { CustomerId = ..., Balance = 30 }

public sealed record CreditIssued(Guid CustomerId, decimal Amount);
public sealed record CreditSpent(Guid CustomerId, decimal Amount);

public sealed record StoreCredit(Guid CustomerId, decimal Balance)
{
    public static StoreCredit Create(CreditIssued e) => new(e.CustomerId, e.Amount);
    public static StoreCredit Apply(CreditIssued e, StoreCredit c) => c with { Balance = c.Balance + e.Amount };
    public static StoreCredit Apply(CreditSpent e, StoreCredit c) => c with { Balance = c.Balance - e.Amount };
}
