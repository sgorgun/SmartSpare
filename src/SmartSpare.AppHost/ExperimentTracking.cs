namespace SmartSpare.AppHost;

/// <summary>
/// MLflow 2.x, the experiment tracker of the forecasting trainings (STAGE_8_PLAN 15.2, ADR 0034 amendment 3), in both
/// topologies. Its runs, metrics and artefacts live in a volume (SQLite and files); the UI is linked from the dashboard. The
/// host, or the Forecasting service, gets its URL as <c>Forecasting__Tracking__MlflowUrl</c>; without it, a training records
/// nothing outside the database.
/// </summary>
internal static class ExperimentTracking
{
    public const string EnvironmentVariable = "Forecasting__Tracking__MlflowUrl";

    public static EndpointReference Add(IDistributedApplicationBuilder builder) =>
        builder.AddContainer("mlflow", "ghcr.io/mlflow/mlflow", "v2.22.4")
            .WithVolume("smartspare-mlflow-data", "/mlflow")
            .WithArgs("mlflow", "server", "--host", "0.0.0.0", "--port", "5000",
                "--backend-store-uri", "sqlite:////mlflow/mlflow.db", "--artifacts-destination", "/mlflow/artifacts")
            .WithHttpEndpoint(targetPort: 5000, name: "http")
            .WithHttpHealthCheck("/health")
            .GetEndpoint("http");
}
