using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.Modules.Identity.Infrastructure.Monitoring;

namespace SmartSpare.Modules.Identity;

/// <summary>The authorization panel's counts (7v): rights refreshed by cause, and session checks by result.</summary>
public sealed class IdentityMetricsTests
{
    [Fact]
    public void Rights_refreshes_count_accounts_by_cause_and_session_checks_by_result()
    {
        var metrics = new IdentityMetrics(new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());
        var counted = new List<(string Name, long Value, string Tag)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == IdentityMetrics.MeterName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((i, v, tags, _) => counted.Add((i.Name, v, $"{tags[0].Key}={tags[0].Value}")));
        listener.Start();

        metrics.RightsRefreshed("position");
        metrics.RightsRefreshed("assignment", 3);
        metrics.RightsRefreshed("assignment", 0);
        metrics.SessionChecked(valid: true);
        metrics.SessionChecked(valid: false);

        counted.ShouldBe(
        [
            ("smartspare.identity.rights_refreshed", 1, "cause=position"),
            ("smartspare.identity.rights_refreshed", 3, "cause=assignment"),
            ("smartspare.identity.session_checks", 1, "result=valid"),
            ("smartspare.identity.session_checks", 1, "result=ended"),
        ], "an event that changed no account counts nothing");
    }
}
