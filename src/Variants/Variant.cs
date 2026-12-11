using Marten;

namespace SnapshotIdentityRepro;

/// <summary>What JasperFx/marten#6275 reports for a variant, on Marten 10.0.0 and 9.64.0.</summary>
public enum Reported
{
    Passes,
    ArgumentNullException,
    InvalidProjectionException
}

/// <summary>
/// One row of the matrix in JasperFx/marten#6275. The class name is the row's letter.
/// Each variant has its own document type, so no variant's registration can affect another's.
/// Every variant appends the same stream (CreditIssued 50, CreditSpent 20) and passes
/// when it reads back a document with Balance = 30.
/// </summary>
public abstract class Variant
{
    public string Letter => GetType().Name;

    /// <summary>The setup, in the words of the issue's table.</summary>
    public abstract string Setup { get; }

    public abstract Reported Reported { get; }

    /// <summary>True when the projection is async, so the daemon has to run before the document exists.</summary>
    public virtual bool UsesAsyncDaemon => false;

    /// <summary>The registration under test. A failing variant throws here.</summary>
    public abstract void Configure(StoreOptions options);

    /// <summary>The aggregate (document) type under test.</summary>
    public abstract Type Aggregate { get; }

    /// <summary>Reads the aggregate back after the events are appended.</summary>
    public abstract Task<object?> FetchAsync(IQuerySession query, Guid streamId);
}

public abstract class Variant<T> : Variant where T : notnull
{
    public override Type Aggregate => typeof(T);

    public override async Task<object?> FetchAsync(IQuerySession query, Guid streamId)
        => await query.LoadAsync<T>(streamId);
}

public sealed record CreditIssued(Guid CustomerId, decimal Amount);
public sealed record CreditSpent(Guid CustomerId, decimal Amount);
