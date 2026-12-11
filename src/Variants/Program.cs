// Runs the variant matrix from JasperFx/marten#6275 and compares each result with what the issue reports.
//
//   dotnet run --project src/Variants                       every variant
//   dotnet run --project src/Variants -- A H L              only these
//   dotnet run --project src/Variants -- --trace            full stack traces
//   dotnet run --project src/Variants -- --expect-fixed     exit 1 unless every variant round-trips
//   dotnet run --project src/Variants -p:MartenVersion=9.64.0
//
// Exit code: 0 when every variant behaves as the issue reports (or, with --expect-fixed, when every
// variant passes), 1 otherwise.

using System.Reflection;
using System.Runtime.InteropServices;
using JasperFx.Events.Projections;
using Marten;
using Marten.Events;
using Npgsql;
using SnapshotIdentityRepro;

var trace = args.Contains("--trace");
var expectFixed = args.Contains("--expect-fixed");
var letters = args.Where(a => !a.StartsWith("--")).Select(a => a.ToUpperInvariant()).ToHashSet();

var connectionString = Environment.GetEnvironmentVariable("REPRO_PG")
    ?? "Host=localhost;Port=54329;Database=postgres;Username=postgres;Password=postgres";

var variants = typeof(Variant).Assembly.GetTypes()
    .Where(t => t.IsSubclassOf(typeof(Variant)) && !t.IsAbstract)
    .Select(t => (Variant)Activator.CreateInstance(t)!)
    .Where(v => letters.Count == 0 || letters.Contains(v.Letter))
    .OrderBy(v => v.Letter)
    .ToList();

var martenVersion = Version(typeof(DocumentStore).Assembly);
var eventsVersion = Version(typeof(SnapshotLifecycle).Assembly);

Console.WriteLine("JasperFx/marten#6275: Snapshot<T>() with identity from Schema.For<T>().Identity(...)");
Console.WriteLine();
Console.WriteLine($"Marten           {martenVersion}");
Console.WriteLine($"JasperFx.Events  {eventsVersion}");
Console.WriteLine($".NET             {RuntimeInformation.FrameworkDescription}");
Console.WriteLine($"OS               {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");
Console.WriteLine($"PostgreSQL       {await PostgresVersion(connectionString)}");
Console.WriteLine();

// The JasperFx.Events source generator marks each aggregate it emitted an evolver for with an
// assembly-level [GeneratedEvolver(typeof(Aggregate), ...)]. Read as data, so it works on any version.
var generatedEvolvers = typeof(Variant).Assembly.GetCustomAttributesData()
    .Where(a => a.AttributeType.Name == "GeneratedEvolverAttribute" && a.ConstructorArguments.Count > 0)
    .Select(a => a.ConstructorArguments[0].Value as Type)
    .OfType<Type>()
    .ToHashSet();

var schemaSuffix = new string(martenVersion.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray()).ToLowerInvariant();
var results = new List<(Variant Variant, Result Result)>();
foreach (var variant in variants)
{
    results.Add((variant, await Run(variant, $"repro_{variant.Letter.ToLowerInvariant()}_{schemaSuffix}")));
}

const string row = "{0,-3} {1,-27} {2,-27} {3,-13} {4,-8} {5}";
Console.WriteLine(row, "", "Reported in #6275", "Actual", "", "Evolver", "Setup");
foreach (var (variant, result) in results)
{
    Console.WriteLine(row,
        variant.Letter,
        Short(variant.Reported),
        result.Passed ? "Passes" : result.Exception!.GetType().Name,
        result.Matches(variant.Reported) ? "as reported" : "** CHANGED **",
        generatedEvolvers.Contains(variant.Aggregate) ? "yes" : "no",
        variant.Setup);
}

Console.WriteLine();
Console.WriteLine("Evolver: whether the JasperFx.Events source generator emitted an evolver for the aggregate type.");
Console.WriteLine();
foreach (var (variant, result) in results.Where(r => !r.Result.Passed))
{
    Console.WriteLine($"--- {variant.Letter}: {result.Summary}");
    Console.WriteLine(trace ? result.Exception!.ToString() : Excerpt(result.Exception!));
    Console.WriteLine();
}

var passed = results.Count(r => r.Result.Passed);
var asReported = results.Count(r => r.Result.Matches(r.Variant.Reported));
Console.WriteLine($"{passed} of {results.Count} variants round-trip the document. " +
                  $"{asReported} of {results.Count} behave as JasperFx/marten#6275 reports.");

return expectFixed
    ? (passed == results.Count ? 0 : 1)
    : (asReported == results.Count ? 0 : 1);

async Task<Result> Run(Variant variant, string schema)
{
    var phase = "registration";
    try
    {
        var options = new StoreOptions();
        options.Connection(connectionString);
        options.DatabaseSchemaName = schema;
        variant.Configure(options);

        phase = "store build";
        using var store = new DocumentStore(options);

        phase = "apply schema";
        await store.Storage.ApplyAllConfiguredChangesToDatabaseAsync();

        phase = "append events";
        var streamId = Guid.NewGuid();
        await using (var session = store.LightweightSession())
        {
            session.Events.StartStream(streamId, new CreditIssued(streamId, 50m), new CreditSpent(streamId, 20m));
            await session.SaveChangesAsync();
        }

        if (variant.UsesAsyncDaemon)
        {
            phase = "async daemon";
            using var daemon = await store.BuildProjectionDaemonAsync();
            await daemon.StartAllAsync();
            await store.WaitForNonStaleProjectionDataAsync(TimeSpan.FromSeconds(30));
            await daemon.StopAllAsync();
        }

        phase = "fetch";
        await using var query = store.QuerySession();
        var aggregate = await variant.FetchAsync(query, streamId);
        var balance = aggregate?.GetType().GetProperty("Balance")?.GetValue(aggregate) as decimal?;

        return balance == 30m
            ? Result.Pass(aggregate!)
            : Result.Fail(phase, new InvalidOperationException($"Expected Balance = 30, read back {aggregate?.ToString() ?? "null"}"));
    }
    catch (Exception e)
    {
        return Result.Fail(phase, e);
    }
}

static string Short(Reported reported) => reported.ToString();

static string Version(Assembly assembly)
{
    var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                        ?? assembly.GetName().Version?.ToString()
                        ?? "unknown";
    return informational.Split('+')[0];
}

static async Task<string> PostgresVersion(string connectionString)
{
    try
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(timeout.Token);
        await using var command = new NpgsqlCommand("show server_version", connection);
        return $"{await command.ExecuteScalarAsync(timeout.Token)} ({connection.Host}:{connection.Port})";
    }
    catch (Exception e)
    {
        return $"NOT REACHABLE ({e.GetType().Name}). Failing variants still fail the same way; " +
               "passing variants need it. Start it with: docker compose up -d --wait";
    }
}

// The exception, its first message line, and only the Marten and JasperFx frames.
static string Excerpt(Exception e)
{
    var message = e.Message.Split('\n')[0].Trim();
    if (message.Length > 420) message = message[..420] + " [...] (--trace for all of it)";
    var frames = (e.StackTrace ?? "").Split('\n')
        .Select(l => l.TrimEnd())
        .Where(l => l.Contains(" Marten.") || l.Contains(" JasperFx.") || l.Contains("System.RuntimeType.MakeGenericType"));
    return $"{e.GetType().FullName}: {message}\n{string.Join('\n', frames)}";
}

sealed record Result(bool Passed, string Phase, Exception? Exception, object? Aggregate)
{
    public static Result Pass(object aggregate) => new(true, "", null, aggregate);
    public static Result Fail(string phase, Exception e) => new(false, phase, e, null);

    public string Summary => Passed
        ? $"passes, read back {Aggregate}"
        : $"fails at {Phase} with {Exception!.GetType().Name}";

    public bool Matches(Reported reported) => reported switch
    {
        Reported.Passes => Passed,
        Reported.ArgumentNullException => !Passed && Phase == "registration" && Exception is ArgumentNullException,
        Reported.InvalidProjectionException => !Passed && Phase == "registration" && Exception is InvalidProjectionException,
        _ => false
    };
}
