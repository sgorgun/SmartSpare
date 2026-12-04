namespace SmartSpare.AppHost;

/// <summary>
/// MLflow 3.18.0, the experiment tracker of the forecasting trainings (STAGE_8_PLAN 15.2, ADR 0034 amendment 3), in both
/// topologies. Its runs, metrics and artefacts live in a volume (SQLite and files); the UI is linked from the dashboard. The
/// host, or the Forecasting service, gets its URL as <c>Forecasting__Tracking__MlflowUrl</c>; without it, a training records
/// nothing outside the database.
/// <para>
/// Local development only, never deployed: the server has no authentication, so it is reachable only through the AppHost's
/// localhost endpoint, never from a public network. Pinned at 3.18.0 (owner, 4 December 2026, STAGE_8_PLAN 15.22 D1): 3.15.0
/// fixed CVE-2026-64849 (GHSA-7gwp-5pfp-969j, an unauthenticated SSRF through the webhooks API of a default <c>mlflow server</c>).
/// </para>
/// </summary>
internal static class ExperimentTracking
{
    public const string EnvironmentVariable = "Forecasting__Tracking__MlflowUrl";

    public static EndpointReference Add(IDistributedApplicationBuilder builder) =>
        builder.AddContainer("mlflow", "ghcr.io/mlflow/mlflow", "v3.18.0")
            .WithVolume("smartspare-mlflow-data", "/mlflow")
            .WithArgs("mlflow", "server", "--host", "0.0.0.0", "--port", "5000",
                "--backend-store-uri", "sqlite:////mlflow/mlflow.db", "--artifacts-destination", "/mlflow/artifacts")
            .WithHttpEndpoint(targetPort: 5000, name: "http")
            .WithHttpHealthCheck("/health")
            .GetEndpoint("http");
}
