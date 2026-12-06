using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// "Try a series" through the single host (STAGE_8_PLAN 15.11, PR 8g2d): its own permission in the API and in the database,
/// validation in plain language, 409 before the first training, the 64 KB body limit and the rate limit. The forecast itself
/// is tested on a trained model in the module's integration tests (ForecastComputationTests).
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup2.Name)]
public sealed class TrySeriesApiTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private const string Path = "/api/v1/forecasting/predictions";

    private static readonly TestUser Planner = TestUser.Create("try.planner", [AppRoles.InventoryPlanner]);
    private static readonly TestUser Busy = TestUser.Create("try.busy", [AppRoles.InventoryPlanner]);
    private static readonly TestUser BrandManager = TestUser.Create("try.brand", [AppRoles.BrandManager]);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Trying_a_series_needs_its_permission_in_the_api_and_in_the_database()
    {
        using (var refused = await PostAsync(BrandManager, new PredictionRequest([1, 0, 2])))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a brand manager reads forecasts but does not try series");
        }

        using (var anonymous = await PostAsync(null, new PredictionRequest([1, 0, 2])))
        {
            anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        await using var connection = new NpgsqlConnection(database.ApiConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using (var session = new NpgsqlCommand(
            "SELECT set_config('app.user_id', @u, true), set_config('app.user_permissions', @p, true)", connection, transaction))
        {
            session.Parameters.AddWithValue("u", BrandManager.Id.ToString());
            session.Parameters.AddWithValue("p", string.Join(',', DefaultRoles.Bundles[AppRoles.BrandManager]));
            await session.ExecuteNonQueryAsync(Ct);
        }

        await using var record = new NpgsqlCommand("SELECT forecast.record_prediction_try(3, 'LUMPY', 'tsb', true)", connection, transaction);
        (await Should.ThrowAsync<PostgresException>(() => record.ExecuteScalarAsync(Ct))).SqlState.ShouldBe("SS301", "the endpoint's permission is checked by the database too");
    }

    [Fact]
    public async Task A_history_outside_the_limits_is_400_in_plain_language_and_before_the_first_training_a_valid_one_is_409()
    {
        using (var empty = await PostAsync(Planner, new PredictionRequest([0, 0, 0])))
        {
            empty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await empty.Content.ReadAsStringAsync(Ct)).ShouldContain("At least one week needs demand above zero");
        }

        using (var negative = await PostAsync(Planner, new PredictionRequest([2, -1])))
        {
            negative.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await negative.Content.ReadAsStringAsync(Ct)).ShouldContain("a negative quantity is not demand");
        }

        using (var tooLong = await PostAsync(Planner, new PredictionRequest([.. Enumerable.Repeat(1m, PredictionLimits.MaxWeeks + 1)])))
        {
            tooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await tooLong.Content.ReadAsStringAsync(Ct)).ShouldContain("1 to 260 weeks");
        }

        (await database.ScalarAsync<long>("SELECT count(*) FROM forecast.ml_model_version")).ShouldBe(0L, "this database has no training");
        using var untrained = await PostAsync(Planner, new PredictionRequest([1, 0, 2]));
        untrained.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var problem = await Problem.ReadAsync(untrained);
        problem.Code.ShouldBe("Forecasting.NoTraining");
        problem.Detail.ShouldNotBeNull().ShouldContain("Run the training");
    }

    [Fact]
    public async Task The_body_is_limited_to_64_KB_and_more_than_ten_calls_a_minute_are_429()
    {
        // The server enforces the endpoint's request size limit (413 above it); the test host does not, so its metadata is checked.
        var endpoint = _host.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Single(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == "TrySeries");
        endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>().ShouldNotBeNull().MaxRequestBodySize.ShouldBe(64 * 1024);

        // One client: in the single host the limiter runs before authentication, so it partitions by client address.
        using var browser = _host.NewBrowser();
        var statuses = new List<HttpStatusCode>();
        for (var call = 0; call < PredictionLimits.PermitsPerMinute + 1; call++)
        {
            using var response = await SendAsync(Busy, JsonContent.Create(new PredictionRequest([1, 0, 2])), browser);
            statuses.Add(response.StatusCode);
        }

        statuses.Take(PredictionLimits.PermitsPerMinute).ShouldAllBe(s => s != HttpStatusCode.TooManyRequests);
        statuses[^1].ShouldBe(HttpStatusCode.TooManyRequests, "the eleventh call within a minute");
    }

    private Task<HttpResponseMessage> PostAsync(TestUser? user, PredictionRequest body) =>
        SendAsync(user, JsonContent.Create(body));

    private async Task<HttpResponseMessage> SendAsync(TestUser? user, HttpContent content, Browser? shared = null)
    {
        using var own = shared is null ? _host.NewBrowser() : null;
        var browser = shared ?? own!;
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(Path, UriKind.Relative)) { Content = content };
        if (user is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        }

        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
