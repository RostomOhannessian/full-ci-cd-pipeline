namespace Catalog.Api.Tests.Support;

/// <summary>
/// The words that a label of an exported series may be named (REQ-OBS-002, ADR-0043). A label that is not in this list is a decision that a person must take, because a new label can multiply the series. The metric
/// tests check every exported series against it, and the provisioning tests check every label that a dashboard or an alert rule names against it, so a panel cannot filter on a label that no series has.
/// </summary>
internal static class MetricLabels
{
    /// <summary>Gets the labels as the code and the libraries name them, with dots.</summary>
    public static IReadOnlySet<string> Allowed { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "kind", "outcome", "use_case", "result", "degraded", "event_type", "handler", "level", "state",
        "http.request.method", "http.response.status_code", "http.route", "network.protocol.version", "url.scheme", "error.type",
        "aspnetcore.authentication.result", "aspnetcore.authentication.scheme", "aspnetcore.authorization.result", "aspnetcore.user.is_authenticated",
        "aspnetcore.rate_limiting.result", "aspnetcore.memory_pool.owner", "aspnetcore.routing.is_fallback", "aspnetcore.routing.match_status",
        "network.transport", "network.type", "network.peer.address", "server.address", "server.port", "http.connection.state", "dns.question.name",
        "db.namespace", "db.query.summary", "db.system.name", "db.response.status_code",
        "cpu.mode", "gc.heap.generation",
        "fusioncache.cache.name", "fusioncache.stale", "fusioncache.operation.background", "fusioncache.backplane.message_action",
    };

    /// <summary>Gets the labels that Prometheus adds to every series that arrives over OTLP, or that a query makes, and that no code names.</summary>
    public static IReadOnlySet<string> Added { get; } = new HashSet<string>(StringComparer.Ordinal) { "le", "service_name", "service_instance_id", "job", "instance" };

    /// <summary>Gets the name that Prometheus gives a label, in which every dot is an underscore.</summary>
    /// <param name="label">The label as the code names it.</param>
    public static string Prometheus(string label) => label.Replace('.', '_');
}
