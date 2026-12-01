using System.Diagnostics.Metrics;

namespace SmartSpare.Modules.Identity.Infrastructure.Monitoring;

/// <summary>
/// The Identity module's metrics (STAGE_7_PLAN section 7, 7v): how often rights change and how the BFF's session checks
/// end, for the authorization panel of the business dashboard. ServiceDefaults exports the meter
/// (<c>ServiceDefaultsExtensions.IdentityMeter</c>).
/// </summary>
internal sealed class IdentityMetrics
{
    public const string MeterName = "SmartSpare.Identity";

    private readonly Counter<long> _rightsRefreshed;
    private readonly Counter<long> _sessionChecks;

    public IdentityMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        var meter = meterFactory.Create(MeterName);
        _rightsRefreshed = meter.CreateCounter<long>(
            "smartspare.identity.rights_refreshed",
            unit: "{account}",
            description: "Accounts whose rights changed (security stamp rotated, ADR 0026), by cause: position, leaving, restore or assignment.");
        _sessionChecks = meter.CreateCounter<long>(
            "smartspare.identity.session_checks",
            unit: "{check}",
            description: "Session checks of the BFF (ADR 0026 decision 4), by result: valid, or ended (rights changed, employee left, unknown).");
    }

    /// <summary>One or more accounts get new rights at their next session check.</summary>
    public void RightsRefreshed(string cause, long accounts = 1)
    {
        if (accounts > 0)
        {
            _rightsRefreshed.Add(accounts, new KeyValuePair<string, object?>("cause", cause));
        }
    }

    /// <summary>A session check ended valid, or ended the session.</summary>
    public void SessionChecked(bool valid) =>
        _sessionChecks.Add(1, new KeyValuePair<string, object?>("result", valid ? "valid" : "ended"));
}
