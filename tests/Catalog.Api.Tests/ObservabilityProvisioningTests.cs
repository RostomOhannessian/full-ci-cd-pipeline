using AwesomeAssertions;
using Catalog.Api.Tests.Support;
using Xunit;

namespace Catalog.Api.Tests;

/// <summary>
/// REQ-OBS-002 and REQ-CACHE-003: the dashboards and the alert rules that Compose provisions into Grafana are files of the repository, and they must be what the code exports (plan sections 8.4, 8.5, and 8.11, ADR-0044). The files
/// parse, every series that a query reads and every label that it names comes from the meters of the code or from a library whose export <c>TelemetryMetricsTests</c> prove, no placeholder is left, every gauge of the cache and of the outbox has
/// an alert rule, and the provider reads the folder that Compose mounts. The rules are proved to fail by fixtures that each break one of them. The queries themselves are evaluated by Grafana, and <c>dev compose check</c> asks it whether
/// each rule loaded and evaluates without an error. The class runs alone because it creates and disposes the meters of the catalog, which a metric stream that another host shares by name would lose (ADR-0043).
/// </summary>
[Collection(ExportedMetricsAlone.Name)]
public sealed class ObservabilityProvisioningTests
{
    private static readonly string Folder = Path.Combine(Repository.Root, "observability", "grafana");
    private static readonly IReadOnlySet<string> Series = MetricCatalog.AllSeries();

    private static IEnumerable<string> Files(string folder, string pattern) => Directory.EnumerateFiles(Path.Combine(Folder, folder), pattern).Order(StringComparer.Ordinal);

    private static string AlertsText => File.ReadAllText(Path.Combine(Folder, "provisioning", "catalog-alerts.yaml"));

    private static string Dashboard(string uid, string panels, string editable = "false") =>
        $$"""
        {"uid":"{{uid}}","title":"A dashboard","schemaVersion":39,"editable":{{editable}},"templating":{"list":[{"name":"service"}]},"panels":[{{panels}}]}
        """;

    private static string Panel(int id, string expression, string legend = "", int x = 0, int y = 0, string datasource = "prometheus")
    {
        var escaped = expression.Replace("\"", "\\\"", StringComparison.Ordinal);

        return $$"""
        {"id":{{id}},"type":"timeseries","title":"Panel {{id}}","datasource":{"type":"{{datasource}}","uid":"{{datasource}}"},"gridPos":{"h":4,"w":12,"x":{{x}},"y":{{y}}},"targets":[{"refId":"A","expr":"{{escaped}}","legendFormat":"{{legend}}"}]}
        """;
    }

    private static string Rule(string uid = "a-rule", string expression = "max(catalog_outbox_backlog)", string condition = "C", string severity = "warning", string summary = "Something is wrong.") =>
        $$"""
        apiVersion: 1
        groups:
          - orgId: 1
            name: group
            folder: Catalog
            interval: 30s
            rules:
              - uid: {{uid}}
                title: Title of {{uid}}
                condition: {{condition}}
                data:
                  - refId: A
                    relativeTimeRange: { from: 300, to: 0 }
                    datasourceUid: prometheus
                    model: { refId: A, expr: '{{expression}}', instant: true }
                  - refId: C
                    datasourceUid: __expr__
                    model: { refId: C, type: threshold, expression: A }
                noDataState: OK
                execErrState: Error
                for: 1m
                labels: { severity: {{severity}} }
                annotations:
                  summary: {{summary}}
                  description: A description.
        """;

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    public void Every_dashboard_parses_and_reads_only_series_and_labels_that_the_code_exports()
    {
        var files = Files("dashboards", "*.json").ToList();

        files.Should().HaveCountGreaterThanOrEqualTo(2, "the catalog has a dashboard of the API and a dashboard of the cache and the outbox");

        foreach (var file in files)
        {
            ProvisioningRules.CheckDashboard(Path.GetFileName(file), File.ReadAllText(file), Series).Should().BeEmpty($"{Path.GetFileName(file)} must be a valid dashboard of the series that the code exports");
        }
    }

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    [Trait("Requirement", "REQ-CACHE-003")]
    public void The_alert_rules_parse_and_read_only_series_and_labels_that_the_code_exports()
    {
        ProvisioningRules.CheckAlerts("catalog-alerts.yaml", AlertsText, Series).Should().BeEmpty();
        ProvisioningRules.AlertExpressions(AlertsText).Should().HaveCountGreaterThanOrEqualTo(7);
    }

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    [Trait("Requirement", "REQ-CACHE-003")]
    public void Every_gauge_of_the_cache_and_of_the_outbox_has_an_alert_rule_and_so_has_an_incomplete_removal()
    {
        var expressions = ProvisioningRules.AlertExpressions(AlertsText);
        var gauges = MetricCatalog.FromCode().Where(definition => definition.Kind == MetricKind.Gauge && definition.Meter is "Catalog.Cache" or "Catalog.Outbox").ToList();

        gauges.Should().HaveCountGreaterThanOrEqualTo(6, "the cache has two gauges and the outbox has four");

        foreach (var gauge in gauges)
        {
            expressions.Should().Contain(expression => PromQl.SeriesNames(expression).Contains(gauge.PrometheusName), $"{gauge.Name} is a gauge that reports a state that a person must hear about");
        }

        expressions.Should().Contain(expression => expression.Contains("catalog_cache_invalidations_total{outcome=\"incomplete\"}", StringComparison.Ordinal), "a removal that did not reach every node is the third alert of the cache (plan section 8.5)");
    }

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    public void The_dashboard_provider_reads_the_folder_that_compose_mounts_and_refuses_edits_in_the_editor()
    {
        using var provider = System.Text.Json.JsonDocument.Parse(ProvisioningRules.YamlToJson(File.ReadAllText(Path.Combine(Folder, "provisioning", "catalog-dashboards.yaml"))));
        var entry = provider.RootElement.GetProperty("providers")[0];
        var path = entry.GetProperty("options").GetProperty("path").GetString();
        var compose = File.ReadAllText(Path.Combine(Repository.Root, "compose.yaml"));

        entry.GetProperty("allowUiUpdates").GetString().Should().Be("false", "a dashboard is changed in its file and in a pull request");
        entry.GetProperty("disableDeletion").GetString().Should().Be("true");
        compose.Should().Contain($"./observability/grafana/dashboards:{path}:ro", "Compose mounts the folder of the dashboards read-only where the provider reads it");
        compose.Should().Contain("./observability/grafana/provisioning/catalog-alerts.yaml:/otel-lgtm/grafana/conf/provisioning/alerting/catalog-alerts.yaml:ro");
        compose.Should().Contain("./observability/grafana/provisioning/catalog-dashboards.yaml:/otel-lgtm/grafana/conf/provisioning/dashboards/catalog.yaml:ro");
    }

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    public void No_provisioned_file_holds_a_placeholder()
    {
        var files = Directory.EnumerateFiles(Folder, "*", SearchOption.AllDirectories).ToList();

        files.Should().HaveCountGreaterThanOrEqualTo(4);

        foreach (var file in files)
        {
            ProvisioningRules.Placeholders(Path.GetFileName(file), File.ReadAllText(file)).Should().BeEmpty();
        }
    }

    [Theory]
    [Trait("Requirement", "REQ-OBS-002")]
    [InlineData("catalog.outbox.oldest_pending_age", "s", "Gauge", "catalog_outbox_oldest_pending_age_seconds")]
    [InlineData("catalog.outbox.backlog", "{message}", "Gauge", "catalog_outbox_backlog")]
    [InlineData("catalog.cache.requests", "{request}", "Counter", "catalog_cache_requests_total")]
    [InlineData("dotnet.process.memory.working_set", "By", "UpDownCounter", "dotnet_process_memory_working_set_bytes")]
    [InlineData("dotnet.gc.collections", "{collection}", "Counter", "dotnet_gc_collections_total")]
    public void A_name_is_translated_as_the_prometheus_of_the_otel_lgtm_image_stores_it(string name, string unit, string kind, string expected) =>
        new MetricDefinition("meter", name, unit, Enum.Parse<MetricKind>(kind)).PrometheusName.Should().Be(expected);

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    public void A_histogram_is_read_through_its_bucket_sum_and_count_series()
    {
        new MetricDefinition("meter", "catalog.usecase.duration", "s", MetricKind.Histogram).Series.Should().Equal("catalog_usecase_duration_seconds_bucket", "catalog_usecase_duration_seconds_sum", "catalog_usecase_duration_seconds_count");
    }

    [Theory]
    [Trait("Requirement", "REQ-OBS-002")]
    [InlineData("sum by (le, use_case)(rate(catalog_usecase_duration_seconds_bucket{service_name=\"$service\"}[$__rate_interval]))", "catalog_usecase_duration_seconds_bucket")]
    [InlineData("histogram_quantile(0.95, sum by (le)(rate(a_seconds_bucket[5m])))", "a_seconds_bucket")]
    [InlineData("sum(a_total{outcome=\"x\"}) - (sum(a_total{outcome=\"x\"} offset 5m) or vector(0))", "a_total")]
    public void The_series_of_an_expression_are_found_without_its_functions_labels_ranges_and_strings(string expression, string expected) => PromQl.SeriesNames(expression).Should().Equal(expected);

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    public void The_labels_of_an_expression_are_the_ones_that_it_groups_by_and_filters_on()
    {
        PromQl.LabelNames("sum by (le, handler)(rate(a_bucket{service_name=\"$service\",outcome!=\"ok\",code=~\"5..\"}[5m]))").Should().BeEquivalentTo(["le", "handler", "service_name", "outcome", "code"]);
        PromQl.LegendLabels("{{handler}} and {{ outcome }}").Should().Equal("handler", "outcome");
    }

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    public void A_correct_fixture_gives_no_problem_so_that_each_violation_below_is_the_fault_of_its_own_change()
    {
        ProvisioningRules.CheckDashboard("a-dashboard.json", Dashboard("a-dashboard", Panel(1, "sum by (outcome)(rate(catalog_usecase_duration_seconds_count[5m]))", "{{outcome}}")), Series).Should().BeEmpty();
        ProvisioningRules.CheckAlerts("alerts.yaml", Rule(), Series).Should().BeEmpty();
    }

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    public void A_dashboard_that_reads_a_series_that_the_code_does_not_export_is_refused()
    {
        ProvisioningRules.CheckDashboard("a-dashboard.json", Dashboard("a-dashboard", Panel(1, "max(catalog_cache_shared_dwon)")), Series).Should().ContainSingle().Which.Should().Contain("catalog_cache_shared_dwon");
    }

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    public void A_dashboard_that_groups_by_a_label_that_no_series_has_is_refused()
    {
        ProvisioningRules.CheckDashboard("a-dashboard.json", Dashboard("a-dashboard", Panel(1, "sum by (dotnet_gc_heap_generation)(rate(dotnet_gc_collections_total[5m]))")), Series).Should().ContainSingle().Which.Should().Contain("dotnet_gc_heap_generation");
        ProvisioningRules.CheckDashboard("a-dashboard.json", Dashboard("a-dashboard", Panel(1, "max(catalog_outbox_backlog)", "{{pod}}")), Series).Should().ContainSingle().Which.Should().Contain("'pod'");
    }

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    public void A_dashboard_with_an_unresolved_variable_an_unknown_data_source_or_overlapping_panels_is_refused()
    {
        ProvisioningRules.CheckDashboard("a-dashboard.json", Dashboard("a-dashboard", Panel(1, "max(catalog_outbox_backlog{pod=\"$pod\"})")), Series).Should().Contain(problem => problem.Contains("'$pod'", StringComparison.Ordinal));
        ProvisioningRules.CheckDashboard("a-dashboard.json", Dashboard("a-dashboard", Panel(1, "max(catalog_outbox_backlog)", datasource: "DS_PROMETHEUS")), Series).Should().Contain(problem => problem.Contains("data source", StringComparison.Ordinal));
        ProvisioningRules.CheckDashboard("a-dashboard.json", Dashboard("a-dashboard", Panel(1, "max(catalog_outbox_backlog)") + "," + Panel(2, "max(catalog_outbox_backlog)", x: 6)), Series).Should().ContainSingle().Which.Should().Contain("overlap");
    }

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    public void A_dashboard_that_the_editor_may_change_or_whose_file_is_not_its_uid_is_refused()
    {
        ProvisioningRules.CheckDashboard("a-dashboard.json", Dashboard("a-dashboard", Panel(1, "max(catalog_outbox_backlog)"), editable: "true"), Series).Should().ContainSingle().Which.Should().Contain("editable");
        ProvisioningRules.CheckDashboard("other.json", Dashboard("a-dashboard", Panel(1, "max(catalog_outbox_backlog)")), Series).Should().ContainSingle().Which.Should().Contain("named after its uid");
    }

    [Fact]
    [Trait("Requirement", "REQ-OBS-002")]
    public void A_placeholder_of_an_export_or_a_to_do_is_found()
    {
        ProvisioningRules.Placeholders("a.json", "{ \"datasource\": \"${DS_PROMETHEUS}\" }").Should().ContainSingle();
        ProvisioningRules.Placeholders("a.yaml", "summary: TODO write it").Should().ContainSingle();
        ProvisioningRules.Placeholders("a.yaml", "summary: Set <your threshold> here").Should().ContainSingle();
    }

    [Fact]
    [Trait("Requirement", "REQ-CACHE-003")]
    public void An_alert_rule_that_reads_a_series_that_the_code_does_not_export_is_refused()
    {
        ProvisioningRules.CheckAlerts("alerts.yaml", Rule(expression: "max(catalog_outbox_backlogg)"), Series).Should().ContainSingle().Which.Should().Contain("catalog_outbox_backlogg");
    }

    [Fact]
    [Trait("Requirement", "REQ-CACHE-003")]
    public void An_alert_rule_without_a_summary_a_known_severity_or_a_condition_that_exists_is_refused()
    {
        ProvisioningRules.CheckAlerts("alerts.yaml", Rule(summary: "''"), Series).Should().ContainSingle().Which.Should().Contain("summary");
        ProvisioningRules.CheckAlerts("alerts.yaml", Rule(severity: "page"), Series).Should().ContainSingle().Which.Should().Contain("severity");
        ProvisioningRules.CheckAlerts("alerts.yaml", Rule(condition: "Z"), Series).Should().ContainSingle().Which.Should().Contain("condition");
    }

    [Fact]
    [Trait("Requirement", "REQ-CACHE-003")]
    public void An_alert_file_that_is_not_yaml_is_refused()
    {
        ProvisioningRules.CheckAlerts("alerts.yaml", "groups: [unclosed", Series).Should().ContainSingle().Which.Should().Contain("not valid YAML");
    }
}
