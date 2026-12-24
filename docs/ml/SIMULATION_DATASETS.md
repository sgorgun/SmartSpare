# The ten datasets of the inventory simulation

The datasets S1 of the seeds 2601 to 2610, fixed before the full run
([SIMULATION_PROTOCOL.md](SIMULATION_PROTOCOL.md), sections 4 to 6 and 11). The SHA-256 and the exact values of every dataset are in
[datasets.csv](../../tools/SmartSpare.Simulation/datasets.csv). A unit test generates all ten again and fails if one value or
hash differs.

The figures are calculated from the generated data only. No stock was simulated for them, so no fill rate is known.

| Property | Section 5 of the protocol (20 other seeds) | The ten datasets: mean | Lowest | Highest |
|---|---|---:|---:|---:|
| Turnover in February–March and July–September, share of 2024 | 52 % (52–53 %) | 52.2 % | 51.5 % | 52.8 % |
| Supplier lead time, mean of the parts | 38 days, from 21 to 56 | 38.4 days | 38.2 | 38.7 |
| Parts with a lead time under 30 days | 12 % | 12.5 % | 11.7 % | 13.5 % |
| Weeks without demand, without the stopped series | 73 % | 73.2 % | 72.7 % | 73.9 % |
| Non-moving stock by the demo's rule | 8 % | 8.0 % | 7.2 % | 8.5 % |
| Factor on the non-moving positions (section 6) | about 2.1 | 2.11 | 1.98 | 2.35 |
| Non-moving stock at the start | 15.5 % | 15.4 % | 15.3 % | 15.6 % |
| Stock value at the start | about EUR 10 M | EUR 10.2 M | EUR 9.3 M | EUR 10.8 M |
| Value of the non-moving stock whose part still sells at another hub | about 96 % | 96.9 % | 95.2 % | 98.3 % |
| Litres, share of all units requested | about half | 50.3 % | 47.8 % | 54.7 % |
| Litres, share of turnover | about 4 % | 4.1 % | 3.7 % | 4.7 % |
| Demand series (hub and part) | about 7,400 | 7,396 | 7,315 | 7,455 |
| Stopped series | 10 % drawn, showcase parts excepted | 9.3 % | 8.9 % | 9.5 % |

The non-moving share at the start is not exactly 15.5 %, because stock is rounded to whole units and oil to 20 litres.

The calculation: `dotnet run --project tools/SmartSpare.Simulation -c Release -- datasets`.
