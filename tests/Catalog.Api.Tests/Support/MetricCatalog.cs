using System.Diagnostics.Metrics;
using System.Text.RegularExpressions;
using Catalog.CrossCutting.Caching;
using Catalog.CrossCutting.Telemetry;
using Catalog.Infrastructure.Credentials;
using Catalog.Infrastructure.Idempotency;
using Catalog.Infrastructure.Outbox;

namespace Catalog.Api.Tests.Support;

/// <summary>The kind of an instrument, which decides the suffix that Prometheus puts on its name.</summary>
internal enum MetricKind
{
    /// <summary>A sum that only grows, which Prometheus names with <c>_total</c>.</summary>
    Counter,

    /// <summary>A sum that can fall, which Prometheus stores as a gauge.</summary>
    UpDownCounter,

    /// <summary>A distribution, which Prometheus stores as the series <c>_bucket</c>, <c>_sum</c>, and <c>_count</c>.</summary>
    Histogram,

    /// <summary>A value that is read at a moment.</summary>
    Gauge,
}

/// <summary>One instrument as the code or a library defines it, and the name under which Prometheus stores it.</summary>
/// <param name="Meter">The name of the meter that owns it.</param>
/// <param name="Name">The name of the instrument.</param>
/// <param name="Unit">The unit of the instrument, in the notation of UCUM.</param>
/// <param name="Kind">The kind of the instrument.</param>
internal sealed record MetricDefinition(string Meter, string Name, string Unit, MetricKind Kind)
{
    private static readonly Regex NotAName = new("[^a-zA-Z0-9_]", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>
    /// Gets the name under which Prometheus stores the instrument, by the default translation of its OTLP endpoint: every character that is not a letter, a digit, or an underscore becomes an underscore, a unit of seconds
    /// or bytes is added as a word, a unit in braces is left out, and a counter ends in <c>_total</c> (checked 2026-11-30 against the Prometheus of the otel-lgtm 0.35.0 image, which stored every name that the code exports
    /// as this property says).
    /// </summary>
    public string PrometheusName
    {
        get
        {
            var name = NotAName.Replace(Name, "_");

            name += Unit switch
            {
                "" => string.Empty,
                "s" => "_seconds",
                "By" => "_bytes",
                _ when Unit.StartsWith('{') && Unit.EndsWith('}') => string.Empty,
                _ => throw new NotSupportedException($"The unit '{Unit}' of {Name} has no rule for the name in Prometheus. Add the rule after you check how Prometheus names it."),
            };

            return Kind == MetricKind.Counter && !name.EndsWith("_total", StringComparison.Ordinal) ? name + "_total" : name;
        }
    }

    /// <summary>Gets the names of the series that a query can read for the instrument.</summary>
    public IReadOnlyList<string> Series => Kind == MetricKind.Histogram ? [PrometheusName + "_bucket", PrometheusName + "_sum", PrometheusName + "_count"] : [PrometheusName];
}

/// <summary>
/// The instruments that the code defines and the instruments of the libraries that the dashboards and the alert rules read (REQ-OBS-002, ADR-0044). The instruments of the catalog are read from the real classes with a meter listener, so a
/// rename in the code fails the tests of the dashboards until the dashboards follow, and nobody keeps a second list by hand. The instruments of the libraries are a short list, and <c>TelemetryMetricsTests</c> prove that the real host
/// exports every one of them.
/// </summary>
internal static class MetricCatalog
{
    private static readonly HashSet<string> CatalogMeters = new(StringComparer.Ordinal)
    {
        UseCaseTelemetry.Name, OutboxMetrics.MeterName, CredentialMetrics.MeterName, CacheMetrics.MeterName, IdempotencyMetrics.MeterName,
    };

    /// <summary>Gets the instruments of the libraries that a dashboard reads.</summary>
    public static IReadOnlyList<MetricDefinition> Framework { get; } =
    [
        new("framework", "http.server.request.duration", "s", MetricKind.Histogram),
        new("framework", "aspnetcore.authentication.authenticate.duration", "s", MetricKind.Histogram),
        new("framework", "aspnetcore.authorization.attempts", "{request}", MetricKind.Counter),
        new("framework", "db.client.operation.duration", "s", MetricKind.Histogram),
        new("framework", "dotnet.process.memory.working_set", "By", MetricKind.UpDownCounter),
        new("framework", "dotnet.gc.collections", "{collection}", MetricKind.Counter),
        new("framework", "fusioncache.cache.hit", "{op}", MetricKind.Counter),
        new("framework", "fusioncache.cache.miss", "{op}", MetricKind.Counter),
    ];

    /// <summary>Reads every instrument of the catalog meters from new instances of the real classes.</summary>
    /// <returns>The instruments, once each.</returns>
    public static IReadOnlyList<MetricDefinition> FromCode()
    {
        List<MetricDefinition> found = [];

        using var useCases = new UseCaseTelemetry(TimeProvider.System);
        using var outbox = new OutboxMetrics();
        using var idempotency = new IdempotencyMetrics();
        using var cache = new CacheMetrics();
        using var credentials = new CredentialMetrics();
        using var listener = new MeterListener();

        listener.InstrumentPublished = (instrument, _) =>
        {
            if (CatalogMeters.Contains(instrument.Meter.Name))
            {
                lock (found)
                {
                    found.Add(new MetricDefinition(instrument.Meter.Name, instrument.Name, instrument.Unit ?? string.Empty, KindOf(instrument)));
                }
            }
        };

        // Starting the listener publishes the instruments that exist, which are the ones of the instances above.
        listener.Start();

        return [.. found.DistinctBy(definition => (definition.Meter, definition.Name))];
    }

    /// <summary>Gets every series that the code or a library exports.</summary>
    /// <returns>The names of the series in Prometheus.</returns>
    public static IReadOnlySet<string> AllSeries() => FromCode().Concat(Framework).SelectMany(definition => definition.Series).ToHashSet(StringComparer.Ordinal);

    private static MetricKind KindOf(Instrument instrument)
    {
        var type = instrument.GetType().Name;

        return type switch
        {
            _ when type.StartsWith("UpDownCounter", StringComparison.Ordinal) || type.StartsWith("ObservableUpDownCounter", StringComparison.Ordinal) => MetricKind.UpDownCounter,
            _ when type.StartsWith("Counter", StringComparison.Ordinal) || type.StartsWith("ObservableCounter", StringComparison.Ordinal) => MetricKind.Counter,
            _ when type.StartsWith("Histogram", StringComparison.Ordinal) => MetricKind.Histogram,
            _ when type.StartsWith("ObservableGauge", StringComparison.Ordinal) || type.StartsWith("Gauge", StringComparison.Ordinal) => MetricKind.Gauge,
            _ => throw new NotSupportedException($"The instrument {instrument.Name} is a {type}, which has no rule for its name in Prometheus."),
        };
    }
}
