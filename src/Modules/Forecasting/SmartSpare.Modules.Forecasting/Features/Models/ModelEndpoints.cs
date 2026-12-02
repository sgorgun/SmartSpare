using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Features.Models;

/// <summary>Pins or unpins a model version with the user's reason (ADR 0034 amendment 4).</summary>
internal sealed record SetModelPinnedCommand(int Id, bool Pinned, ModelPinChange Request) : ICommand;

internal sealed class SetModelPinnedCommandValidator : AbstractValidator<SetModelPinnedCommand>
{
    public SetModelPinnedCommandValidator() => RuleFor(c => c.Request).SetValidator(new ModelPinChangeValidator());
}

/// <summary>
/// Pins and unpins a model version: a pinned model keeps its file whatever the retention rule (ADR 0034 amendment 4).
/// <c>forecast.set_model_pinned</c> checks <c>Forecasting.Model.Manage</c> again in the database, and the audit trigger records
/// the change with the reason.
/// </summary>
internal sealed class SetModelPinnedHandler(ModelVersionStore store) : ICommandHandler<SetModelPinnedCommand>
{
    public async Task<Result> Handle(SetModelPinnedCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!await store.ExistsAsync(command.Id, cancellationToken).ConfigureAwait(false))
        {
            return ModelQueryHandler.NotFound;
        }

        await store.SetPinnedAsync(command.Id, command.Pinned, command.Request.Reason.Trim(), cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}

internal static class ModelEndpoints
{
    private const string Rules =
        " One version per demand class and training (ADR 0034); a version's RMSSE and MASE are the model's on the validation "
        + "origins 1-6, where promotion is decided; the test origins 7-8 are reported only (STAGE_8_PLAN 4.2, 15.15).";

    private static readonly ModelVersionSummary Example = new(12, "v3.3", "fasttree", "INTERMITTENT", "rejected", 0.643m, 0.712m,
        new DateTimeOffset(2026, 12, 6, 3, 2, 0, TimeSpan.Zero), null, false, "70a0def1d4c6b283806b5f033144a5ec5c55fee926efd719b45b59e6a0fc1b9d",
        5000, 0.2500m, false);

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/models", async (IQueryHandler<ListModelsQuery, IReadOnlyList<ModelVersionSummary>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListModelsQuery(), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Model.View)
            .WithName("ListModels")
            .WithSummary("Lists the forecasting model versions.")
            .WithDescription("The 200 newest versions, newest first, with their status, validation figures, model hash, pin, and the share of "
                             + "their class's series whose chosen method uses the model (alone or in the TSB + model mean); a class under 30 "
                             + "series is marked as a small sample." + Rules
                             + " Permission Forecasting.Model.View.")
            .Produces<IReadOnlyList<ModelVersionSummary>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new[] { Example });

        v1.MapGet("/models/{id:int}", async ([Description("Model version id.")] int id,
                IQueryHandler<GetModelQuery, ModelVersionDetails> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new GetModelQuery(id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Model.View)
            .WithName("GetModel")
            .WithSummary("Gets a model version with its backtest figures.")
            .WithDescription("The hyperparameters and seed, the training and test windows, the pin, every method's RMSSE, MASE and bias "
                             + "in the version's class on validation and test, how many series chose each method on validation, the "
                             + "reproducibility record (commit, training-data hash, seed) and the permutation importance of each feature." + Rules
                             + " Permission Forecasting.Model.View.")
            .Produces<ModelVersionDetails>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, new ModelVersionDetails(
                Example,
                """{"Trees":300,"Leaves":31,"MinExamplesPerLeaf":20,"LearningRate":0.05,"TweediePower":1.5,"Seed":2026}""",
                new DateOnly(2024, 12, 2), new DateOnly(2026, 9, 6), new DateOnly(2026, 9, 7), new DateOnly(2026, 11, 29), null, null,
                [new ModelBenchmark("tsb", "validation", 5152, 0.578m, 0.867m, -0.221m), new ModelBenchmark("tsb_fasttree", "validation", 5152, 0.596m, 1.022m, -0.022m)],
                [new ModelMethodChoice("tsb", 2000, 150, 0.4000m, false), new ModelMethodChoice("tsb_fasttree", 800, 0, 0.1600m, true)],
                new ModelReproducibility("1c7905715ac51ec91075a71303a1f24d2c7db14c", "5d41402abc4b2a76b9719d911017c592ae0f8e8c3f2a1b0c9d8e7f6a5b4c3d2e", 2026),
                [new ModelFeatureImportance("Mean13", 1, 0.4120m, 0.0110m), new ModelFeatureImportance("PeerMean13", 2, 0.0950m, 0.0040m)]))
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(ModelQueryHandler.NotFound));

        MapPin(v1, "pin", pinned: true, "Pins a model version.",
            "A pinned model keeps its file whatever the retention rule; the models behind the figures of ML_REPORT.md are pinned.");
        MapPin(v1, "unpin", pinned: false, "Unpins a model version.", "The retention rule applies to it again from the next training.");
    }

    private static void MapPin(IEndpointRouteBuilder v1, string action, bool pinned, string summary, string description) =>
        v1.MapPost($"/models/{{id:int}}/{action}", async ([Description("Model version id.")] int id, ModelPinChange request,
                ICommandHandler<SetModelPinnedCommand> handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new SetModelPinnedCommand(id, pinned, request), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.NoContent() : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Forecasting.Model.Manage)
            .WithName(pinned ? "PinModel" : "UnpinModel")
            .WithSummary(summary)
            .WithDescription(description + " Needs the user's reason (5 to 300 characters), which goes into the audit trail. "
                             + "Permission Forecasting.Model.Manage, checked again in the database (ADR 0034 amendment 4).")
            .Accepts<ModelPinChange>("application/json")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestExample(new ModelPinChange("Behind the figures of ML_REPORT.md section 7"))
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(ModelQueryHandler.NotFound));
}
