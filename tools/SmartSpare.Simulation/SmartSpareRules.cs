using System.Diagnostics;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Domain.LeadTimes;
using SmartSpare.Modules.Forecasting.Domain.Recommendations;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;

namespace SmartSpare.Simulation;

/// <summary>The supplier's terms of a part as the recommendations read them: one supplier per part, the price at unit cost.</summary>
internal static class Suppliers
{
    public static SupplierTerms TermsOf(SimulatedPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return new SupplierTerms(1, part.Moq, part.PackSize, part.UnitCost);
    }
}

/// <summary>
/// SmartSpare's rules: every Monday the production forecast run and recommendation engine on the 104 weeks before it, and every
/// 13 weeks the production training (protocol, section 7). Only the reading and storing of the data differs from production.
/// Every proposal is accepted as proposed.
/// </summary>
internal sealed class SmartSpareRules : IReplenishmentRules
{
    public const int TrainingEvery = 13;

    private const int HorizonWeeks = 12;

    private const double ReviewWeeks = 1;

    private readonly Dataset data;
    private readonly Variant variant;
    private readonly FastTreeSettings settings;
    private readonly BacktestDesign design = BacktestDesign.Weekly;
    private readonly Dictionary<long, LeadTime> leadTimes;
    private readonly Dictionary<long, SupplierTerms> suppliers;
    private readonly Dictionary<(short Hub, long Part), int> positionOf;
    private readonly IReadOnlyList<TransferRoute> routes;
    private RunServing? serving;
    private PolicyBacktest? training;
    private TrainedModel? model;

    public SmartSpareRules(Dataset data, Variant variant, FastTreeSettings? settings = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(variant);
        this.data = data;
        this.variant = variant;
        this.settings = settings ?? FastTreeSettings.Chosen;
        leadTimes = data.Parts.ToDictionary(p => p.Id, p => new LeadTime((short)p.LeadDays, LeadTimeSource.PrimarySupplier));
        suppliers = data.Parts.ToDictionary(p => p.Id, Suppliers.TermsOf);
        positionOf = Enumerable.Range(0, data.Positions.Count).ToDictionary(Key);
        routes = variant.Transfers ? Network.Routes : [];
    }

    public RuleRecord Record { get; } = new();

    public IReadOnlyList<Order> Decide(StockView stock)
    {
        ArgumentNullException.ThrowIfNull(stock);
        var window = new TrainingWindow(Timeline.Monday(stock.Week - Timeline.HistoryWeeks), Timeline.HistoryWeeks);
        var series = SeriesOf(stock);
        if ((stock.Week - Timeline.StartWeek) % TrainingEvery == 0)
        {
            Train(series, window);
        }

        var drivers = Plan(series, window);
        AddWaiting(drivers, stock);
        var positions = RecommendationEngine.Positions(drivers,
            Enumerable.Range(0, data.Positions.Count).ToDictionary(Key, i => new HubStock(stock.OnHand[i], stock.Incoming[i])));
        return [.. RecommendationEngine.Propose(positions, routes, suppliers).Select(ToOrder)];
    }

    /// <summary>
    /// The series of the window as production loads them: positions with demand, by hub and part. A week above the US08 limit is
    /// removed first, as if a planner confirmed every flag.
    /// </summary>
    private List<TrainingSeries> SeriesOf(StockView stock)
    {
        var series = new List<TrainingSeries>();
        for (var i = 0; i < data.Positions.Count; i++)
        {
            var (weekly, _) = ExceptionalDemand.Clean(stock.History(i, stock.Week - Timeline.HistoryWeeks, Timeline.HistoryWeeks).ToArray());
            if (!Array.Exists(weekly, q => q > 0))
            {
                continue;
            }

            var hub = Network.Hubs[data.Positions[i].Hub];
            var part = data.Parts[data.Positions[i].Part];
            series.Add(new TrainingSeries(hub.Id, part.Id, hub.Code, part.Brand, part.Category, weekly));
        }

        return series;
    }

    private void Train(List<TrainingSeries> series, TrainingWindow window)
    {
        var watch = Stopwatch.StartNew();
        model = null;
        training = variant.Forecast == ForecastPolicy.Benchmark
            ? BenchmarkTraining.Backtest(series, window, Network.Calendar, settings, design)
            : TrainingComputation.Backtest(series, window, Network.Calendar, settings, design);
        serving = variant.Forecast switch
        {
            ForecastPolicy.Benchmark => RunServing.FromTraining(training, _ => false),
            ForecastPolicy.Ungated => RunServing.FromTraining(training, _ => true),
            _ => RunServing.FromTraining(training),
        };
        Record.Trainings++;
        if (variant.Forecast == ForecastPolicy.Served)
        {
            var classes = training.Results.Select(r => r.Class).Distinct().ToList();
            Record.ClassesJudged += classes.Count;
            Record.ClassPasses += classes.Count(serving.Passed);
        }

        Record.TrainingSeconds += watch.Elapsed.TotalSeconds;
    }

    /// <summary>The forecast run: the class of every series now, its served method, the forecasts and the plan of every position.</summary>
    private Dictionary<(short WarehouseId, long PartId), Drivers> Plan(List<TrainingSeries> series, TrainingWindow window)
    {
        IReadOnlyList<IReadOnlyList<double>> values = [.. series.Select(s => (IReadOnlyList<double>)s.Weekly)];
        var classes = values.Select(v => DemandClassifier.Classify(v).Class ?? DemandClass.Intermittent).ToList();
        var served = series.Select((s, i) => serving!.For(s.WarehouseId, s.GroupId, classes[i])).ToList();
        var byModel = Enumerable.Range(0, series.Count).Where(i => MethodChoices.UsesModel(served[i].Method)).ToList();
        var predictions = byModel.Count == 0 ? [] : ModelInference.Predict(FinalModel().Content,
            ModelInference.Rows(series, values, classes, byModel, window, Network.Calendar, settings.Features), byModel);
        Record.Forecasts += series.Count;
        Record.ModelForecasts += byModel.Count;

        var inputs = new RunPlanningInputs(new Dictionary<(short WarehouseId, long PartId), double[]>(), new Dictionary<(short WarehouseId, long PartId), double>(),
            leadTimes, HorizonWeeks, variant.ServiceLevel, ReviewWeeks);
        return RunPlanner.PlanRun(series.Select((s, i) => new RunSeries(s.WarehouseId, s.GroupId, classes[i], served[i].Method,
                ForecastMethods.Served(served[i].Method, values[i], HorizonWeeks, predictions.GetValueOrDefault(i)), served[i].Sigma, served[i].Quantiles,
                [(s.GroupId, 1.0)])), inputs)
            .ToDictionary(p => (p.WarehouseId, p.Part.Plan.PartId), p => p.Part.Plan.Drivers);
    }

    /// <summary>The model that serves, trained only when a series is served by it: production trains it always, the result is the same.</summary>
    private TrainedModel FinalModel()
    {
        if (model is null)
        {
            var watch = Stopwatch.StartNew();
            model = TrainingComputation.FinalModel(training!);
            Record.TrainingSeconds += watch.Elapsed.TotalSeconds;
        }

        return model;
    }

    /// <summary>Units customers already wait for are certain demand of the review period (the backorder run).</summary>
    private void AddWaiting(Dictionary<(short WarehouseId, long PartId), Drivers> drivers, StockView stock)
    {
        for (var i = 0; i < data.Positions.Count; i++)
        {
            if (stock.Waiting[i] > 0)
            {
                var plan = drivers.GetValueOrDefault(Key(i)) ?? Drivers.None;
                drivers[Key(i)] = plan with { BaseDemand = plan.BaseDemand + stock.Waiting[i] };
            }
        }
    }

    private Order ToOrder(Proposal proposal)
    {
        var to = positionOf[(proposal.Position.WarehouseId, proposal.Position.PartId)];
        return new Order(to, (int)proposal.Quantity,
            proposal.DonorWarehouseId is { } donor ? positionOf[(donor, proposal.Position.PartId)] : null, proposal.Kind == ProposalKind.Transfer ? proposal.EstimatedCostEur ?? 0 : 0);
    }

    private (short Hub, long Part) Key(int position) => (Network.Hubs[data.Positions[position].Hub].Id, data.Parts[data.Positions[position].Part].Id);
}

/// <summary>
/// The benchmark forecast of KPI-02's second condition (protocol, section 8): at each training the best of the BA's five
/// benchmarks for each demand class by RMSSE on the validation origins, with the σ and quantiles of its own errors.
/// </summary>
internal static class BenchmarkTraining
{
    public static PolicyBacktest Backtest(
        IReadOnlyList<TrainingSeries> data, TrainingWindow window, AgroCalendar calendar, FastTreeSettings settings, BacktestDesign design)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(design);
        IReadOnlyList<IReadOnlyList<double>> values = [.. data.Select(s => (IReadOnlyList<double>)s.Weekly)];
        var results = values.Select((v, i) => new SeriesResult(data[i].WarehouseId, data[i].GroupId,
            DemandClassifier.Classify(v).Class ?? DemandClass.Intermittent, RollingOrigin.Run(v, design, PolicyGate.Benchmarks),
            DemandClassifier.ClassesAt(v, design.Origins))).ToList();
        var scores = BacktestSummary.ByClass(results, PolicyGate.Benchmarks);
        var overall = BacktestSummary.BestOnValidationOverall(scores, PolicyGate.Benchmarks) ?? ForecastMethodKind.Ses;
        var best = Enum.GetValues<DemandClass>().ToDictionary(c => c, c => BacktestSummary.BestOnValidation(scores, c, PolicyGate.Benchmarks) ?? overall);
        IReadOnlyList<ForecastMethodKind> methods = [.. results.Select(r => best[r.Class])];
        var uncertainty = ServingUncertainty.Compute(results, i => methods[i]);
        return new PolicyBacktest(data, window, calendar, settings, design, values, [], results, scores, new PolicyEvaluation([], [], methods), uncertainty, uncertainty,
            [], []);
    }
}
