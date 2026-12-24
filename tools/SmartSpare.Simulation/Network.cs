using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Domain.Recommendations;

namespace SmartSpare.Simulation;

/// <summary>
/// The reference data of the seed scripts that S1 uses: the hubs and routes of <c>db/sql/inventory/seed_warehouses.sql</c>, the
/// categories and the agricultural calendar of <c>db/sql/platform/seed_ref.sql</c>. <c>ReferenceDataTests</c> compares them with
/// the scripts.
/// </summary>
internal static class Network
{
    public static readonly IReadOnlyList<Hub> Hubs =
    [
        new(1, "VLN"), new(2, "KNS"), new(3, "KLP"), new(4, "SIA"), new(5, "PNV"), new(6, "MRJ"), new(7, "UTN"),
    ];

    /// <summary>Road kilometres between two hubs, both directions.</summary>
    public static readonly IReadOnlyList<(string A, string B, int Km)> Distances =
    [
        ("VLN", "KNS", 103), ("VLN", "KLP", 311), ("VLN", "SIA", 214), ("VLN", "PNV", 136), ("VLN", "MRJ", 140), ("VLN", "UTN", 96),
        ("KNS", "KLP", 212), ("KNS", "SIA", 142), ("KNS", "PNV", 110), ("KNS", "MRJ", 58), ("KNS", "UTN", 135),
        ("KLP", "SIA", 155), ("KLP", "PNV", 210), ("KLP", "MRJ", 250), ("KLP", "UTN", 330),
        ("SIA", "PNV", 80), ("SIA", "MRJ", 190), ("SIA", "UTN", 180),
        ("PNV", "MRJ", 165), ("PNV", "UTN", 100),
        ("MRJ", "UTN", 190),
    ];

    /// <summary>The 42 routes: 12 h of consolidation and 35 km/h; EUR 15 and EUR 1 per 7 km.</summary>
    public static readonly IReadOnlyList<TransferRoute> Routes =
    [
        .. Distances.SelectMany(d => new[] { (From: d.A, To: d.B, d.Km), (From: d.B, To: d.A, d.Km) })
            .Select(d => new TransferRoute(IdOf(d.From), IdOf(d.To),
                Math.Round(12 + (d.Km / 35m), 1, MidpointRounding.AwayFromZero), Math.Round(15 + (d.Km / 7m), 2, MidpointRounding.AwayFromZero)))
            .OrderBy(r => r.FromWarehouseId).ThenBy(r => r.ToWarehouseId),
    ];

    /// <summary>The leaf categories in the order of their ids, as the demo generator draws them.</summary>
    public static readonly IReadOnlyList<string> Categories =
    [
        "OIL_FILTER", "FUEL_FILTER", "HYD_FILTER", "AIR_FILTER", "CAB_FILTER", "ENGINE_OIL", "TRANS_OIL", "GREASE", "BELTS", "CHAINS", "BEARINGS",
        "KNIVES", "CHOPPER_BLADES", "RASP_BARS", "SHARES", "DISCS", "TINES", "COULTERS", "METERING", "HOSES", "SEALS", "LIGHTS", "SENSORS",
    ];

    public static AgroCalendar Calendar { get; } = new(Enumerable.Range(1, 53).Select(w => new AgroCalendarWeek(w, Phase(w), SeasonalWeight(w))));

    /// <summary>The seasonal weight of an ISO week.</summary>
    public static double SeasonalWeight(int isoWeek) => isoWeek switch
    {
        <= 5 => 0.70,
        <= 13 => 1.60,
        <= 19 => 1.20,
        <= 26 => 0.80,
        <= 39 => 1.80,
        <= 46 => 0.90,
        _ => 0.50,
    };

    public static string Phase(int isoWeek) => isoWeek switch
    {
        <= 5 => "WINTER_REPAIR",
        <= 13 => "PRE_SEASON",
        <= 19 => "SOWING",
        <= 26 => "CROP_CARE",
        <= 39 => "HARVEST",
        <= 46 => "AUTUMN_TILLAGE",
        _ => "WINTER_REPAIR",
    };

    private static short IdOf(string code) => Hubs.Single(h => h.Code == code).Id;
}
