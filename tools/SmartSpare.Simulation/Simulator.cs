namespace SmartSpare.Simulation;

/// <summary>
/// The course of the simulated days (protocol, section 7): arrivals, on Mondays the rules' decision, then the day's demand from
/// the hub's own stock. The same demand and starting stock for every variant; only the rules differ.
/// </summary>
internal sealed class Simulator
{
    /// <summary>A transfer arrives the next day.</summary>
    private const int TransferDays = 1;

    private readonly Dataset data;
    private readonly Variant variant;
    private readonly IReplenishmentRules rules;
    private readonly StockView stock;
    private readonly Measures measures;
    private readonly RunChecks checks = new();
    private readonly Dictionary<int, List<Order>> arrivals = [];
    private readonly Queue<(int Day, int Quantity)>[] waiting;
    private readonly int[] lastServedDay;
    private readonly long[] moved;

    public Simulator(Dataset data, Variant variant, IReplenishmentRules rules)
    {
        ArgumentNullException.ThrowIfNull(data);
        this.data = data;
        this.variant = variant;
        this.rules = rules;
        var count = data.Positions.Count;
        stock = new StockView(count);
        waiting = [.. Enumerable.Range(0, count).Select(_ => new Queue<(int, int)>())];
        lastServedDay = [.. Enumerable.Repeat(int.MinValue, count)];
        moved = new long[count];
        for (var i = 0; i < count; i++)
        {
            stock.OnHand[i] = data.Positions[i].OpeningStock;
        }

        // The history before the start is the dataset's: all of it was served.
        foreach (var line in data.Demand.TakeWhile(d => d.Day < 7 * Timeline.StartWeek))
        {
            stock.Record(line.Position, line.Day / 7, line.Quantity);
            lastServedDay[line.Position] = line.Day;
        }

        measures = new Measures(data, StillAt(7 * Timeline.StartWeek));
    }

    /// <summary>Called with every Monday's decision, for the test that no decision knows the future.</summary>
    public Action<int, IReadOnlyList<Order>>? OnDecision { get; init; }

    /// <summary>Runs the weeks from the start to <paramref name="untilWeek"/> (excluded; all of them by default).</summary>
    public SimulationOutcome Run(int untilWeek = Timeline.Weeks, Action<int>? progress = null)
    {
        var next = data.Demand.TakeWhile(d => d.Day < 7 * Timeline.StartWeek).Count();
        for (var day = 7 * Timeline.StartWeek; day < 7 * untilWeek; day++)
        {
            Receive(day);
            if (day % 7 == 0)
            {
                stock.Week = day / 7;
                var orders = rules.Decide(stock);
                OnDecision?.Invoke(stock.Week, orders);
                Place(orders, day);
                checks.Decisions++;
                progress?.Invoke(stock.Week);
            }

            for (; next < data.Demand.Count && data.Demand[next].Day == day; next++)
            {
                Serve(data.Demand[next]);
            }

            if (day % 7 == 6)
            {
                measures.Sunday(Timeline.Date(day), stock.OnHand, StillAt(day + 1));
            }
        }

        Verify();
        return new SimulationOutcome(measures, checks, rules.Record);
    }

    private void Receive(int day)
    {
        if (!arrivals.Remove(day, out var due))
        {
            return;
        }

        foreach (var order in due)
        {
            stock.Incoming[order.To] -= order.Quantity;
            stock.OnHand[order.To] += order.Quantity;
            moved[order.To] += order.Quantity;
            checks.Arrivals++;
            while (waiting[order.To].TryPeek(out var first) && stock.OnHand[order.To] > 0)
            {
                var served = Math.Min(first.Quantity, stock.OnHand[order.To]);
                waiting[order.To].Dequeue();
                if (served < first.Quantity)
                {
                    // The rest keeps its place at the head of the queue.
                    var rest = waiting[order.To].ToArray();
                    waiting[order.To].Clear();
                    waiting[order.To].Enqueue((first.Day, first.Quantity - served));
                    Array.ForEach(rest, waiting[order.To].Enqueue);
                }

                stock.Waiting[order.To] -= served;
                Issue(order.To, day, served);
                if (!variant.FullDemandSeen)
                {
                    stock.Record(order.To, day / 7, served);
                }
            }
        }
    }

    private void Place(IReadOnlyList<Order> orders, int day)
    {
        foreach (var order in orders)
        {
            var part = data.Parts[data.Positions[order.To].Part];
            if (order.Quantity <= 0)
            {
                throw new InvalidOperationException($"An order of {order.Quantity} units on day {day}.");
            }

            if (order.From is { } from)
            {
                if (data.Positions[from].Part != data.Positions[order.To].Part || stock.OnHand[from] < order.Quantity)
                {
                    throw new InvalidOperationException($"A transfer of {order.Quantity} units on day {day} that its donor does not have.");
                }

                stock.OnHand[from] -= order.Quantity;
                moved[from] -= order.Quantity;
                checks.Transfers++;
            }
            else
            {
                if (order.Quantity < part.Moq || order.Quantity % part.PackSize != 0)
                {
                    throw new InvalidOperationException($"A purchase of {order.Quantity} units on day {day} below the minimum order or not in whole packs.");
                }

                checks.Purchases++;
            }

            stock.Incoming[order.To] += order.Quantity;
            var arrival = day + (order.From is null ? part.LeadDays : TransferDays);
            if (!arrivals.TryGetValue(arrival, out var due))
            {
                arrivals[arrival] = due = [];
            }

            due.Add(order);
            checks.Orders++;
            measures.Ordered(Timeline.Date(day), part, order);
        }
    }

    private void Serve(DemandLine line)
    {
        var served = Math.Min(line.Quantity, stock.OnHand[line.Position]);
        if (served > 0)
        {
            Issue(line.Position, line.Day, served);
        }

        stock.Record(line.Position, line.Day / 7, variant.FullDemandSeen ? line.Quantity : served);
        if (variant.Backorders && served < line.Quantity)
        {
            waiting[line.Position].Enqueue((line.Day, line.Quantity - served));
            stock.Waiting[line.Position] += line.Quantity - served;
        }

        checks.Requested += line.Quantity;
        measures.Demand(Timeline.Date(line.Day), data.Parts[data.Positions[line.Position].Part].Unit, line.Quantity, served);
    }

    private void Issue(int position, int day, int quantity)
    {
        stock.OnHand[position] -= quantity;
        moved[position] -= quantity;
        lastServedDay[position] = day;
    }

    /// <summary>Positions without served demand in the 12 months before <paramref name="day"/>, the rule of the live KPI-05.</summary>
    private bool[] StillAt(int day)
    {
        var since = Timeline.Date(day).AddMonths(-12).DayNumber - Timeline.HistoryStart.DayNumber;
        return [.. lastServedDay.Select(d => d < since)];
    }

    /// <summary>The balances: what is on hand is the opening stock plus all movements, and nothing under way was lost.</summary>
    private void Verify()
    {
        var underWay = new int[data.Positions.Count];
        foreach (var order in arrivals.Values.SelectMany(o => o))
        {
            underWay[order.To] += order.Quantity;
        }

        for (var i = 0; i < data.Positions.Count; i++)
        {
            if (stock.OnHand[i] < 0 || stock.OnHand[i] != data.Positions[i].OpeningStock + moved[i])
            {
                throw new InvalidOperationException($"Position {i}: the stock on hand does not follow from its movements.");
            }

            if (stock.Incoming[i] != underWay[i] || stock.Waiting[i] != waiting[i].Sum(w => w.Quantity))
            {
                throw new InvalidOperationException($"Position {i}: the units under way or waited for do not add up.");
            }
        }

        checks.BalancesVerified = data.Positions.Count;
    }
}

/// <summary>What a run did, for the correctness checks: none of these figures shows how good the rules are.</summary>
internal sealed class RunChecks
{
    public int Decisions { get; set; }

    public int Orders { get; set; }

    public int Purchases { get; set; }

    public int Transfers { get; set; }

    public int Arrivals { get; set; }

    /// <summary>All units requested from the start on: the same for every variant on the same dataset.</summary>
    public long Requested { get; set; }

    public int BalancesVerified { get; set; }
}

internal sealed record SimulationOutcome(Measures Measures, RunChecks Checks, RuleRecord Rules);
