namespace SmartSpare.Simulation;

/// <summary>
/// What a scenario's rules may see on a Monday, before the first sale: stock, open orders, waiting customers and the weeks
/// completed so far. Nothing here reaches into the week that starts now, and the rules get no access to the dataset's demand.
/// </summary>
internal sealed class StockView(int positions)
{
    private readonly double[][] history = [.. Enumerable.Range(0, positions).Select(_ => new double[Timeline.Weeks])];

    public int[] OnHand { get; } = new int[positions];

    /// <summary>Supplier orders and transfers under way to the position.</summary>
    public int[] Incoming { get; } = new int[positions];

    /// <summary>Units customers wait for (the backorder run only; otherwise 0).</summary>
    public int[] Waiting { get; } = new int[positions];

    /// <summary>The week that starts now; only weeks before it can be read.</summary>
    public int Week { get; set; }

    /// <summary>The planner's history of a position: <paramref name="weeks"/> complete weeks from <paramref name="first"/>.</summary>
    public ReadOnlySpan<double> History(int position, int first, int weeks)
    {
        if (first < 0 || weeks < 0 || first + weeks > Week)
        {
            throw new InvalidOperationException($"Weeks {first} to {first + weeks - 1} are not all completed before week {Week}.");
        }

        return history[position].AsSpan(first, weeks);
    }

    public void Record(int position, int week, int quantity) => history[position][week] += quantity;
}

/// <summary>An order placed on a Monday: a transfer from <see cref="From"/>, or a purchase when it is null.</summary>
internal sealed record Order(int To, int Quantity, int? From = null, decimal CostEur = 0);

/// <summary>The rules of a scenario: called once every Monday.</summary>
internal interface IReplenishmentRules
{
    IReadOnlyList<Order> Decide(StockView stock);

    /// <summary>What the run did besides its orders: trainings, gate verdicts and similar counts.</summary>
    RuleRecord Record { get; }
}

/// <summary>Counts for the report: trainings, classes that passed the gate, forecasts by the model and history lines removed by US08.</summary>
internal sealed class RuleRecord
{
    public int Trainings { get; set; }

    /// <summary>Class × training pairs whose served policy passed the gate.</summary>
    public int ClassPasses { get; set; }

    public int ClassesJudged { get; set; }

    public long ModelForecasts { get; set; }

    public long Forecasts { get; set; }

    public double TrainingSeconds { get; set; }

    public int Recalculations { get; set; }
}
