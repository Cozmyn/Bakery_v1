# Client Demo - Realistic Production Simulator and Demo Database

This demo environment is separate from production and is safe to reset. It creates a production-like bakery database with multiple bread SKUs, run history, AI baseline data, and a live simulator.

## What is seeded

The demo seed creates three realistic master-data products:

| Code | Product | Historical runs | Intended AI confidence |
|---|---|---:|---|
| `BRD-WHT-500` | Classic White Sandwich Bread 500 g | 18 | High |
| `BRD-RYE-750` | Wholegrain Rye Loaf 750 g | 8 | Medium |
| `BRD-BAG-350` | French Baguette 350 g | 3 | Low / inspection-only context |

The run history includes realistic measurements at P1, P2, VIS, and P3, plus line telemetry, packaging counters, box weights, short downtime events, AI run feature snapshots, and current benchmark rows.

## P1 / P2 / P3 dimensional logic

The simulator follows the physical process relationship requested for the demo:

- `P1` is dough measured before proofing.
- `P2` is after the proofer, therefore it is bigger than P1.
- `P3` is after bake/freezing, therefore it is slightly smaller than P2.

The demo uses accelerated downstream timing so P3 appears within minutes during a presentation. For a real-time production simulation, increase each product's `VisToP3Minutes` value.

## Where to change bread count on the line

Edit `.env.demo`:

```env
DEMOSIMULATOR__PIECESPERROW=6
DEMOSIMULATOR__LOOPDELAYSECONDS=3
```

- `DEMOSIMULATOR__PIECESPERROW` controls how many breads are counted per camera row.
- `DEMOSIMULATOR__LOOPDELAYSECONDS` controls how often a new row is generated.

After changing either value, restart the demo:

```bash
./scripts/demo/demo_down.sh
./scripts/demo/demo_up.sh
```

## Where to change average dimensions at P1 / P2 / P3

Edit `backend/appsettings.json`, section `DemoSimulator:Products`.

Example for the 500 g bread:

```json
{
  "Code": "BRD-WHT-500",
  "P1WidthMeanMm": 68,
  "P1LengthMeanMm": 154,
  "P1HeightMeanMm": 48,
  "P2WidthScale": 1.058,
  "P2LengthScale": 1.039,
  "P2HeightScale": 1.205,
  "P3ShrinkScale": 0.982
}
```

The simulator calculates P2 from P1 using the P2 scale factors, and calculates P3 from P2 using `P3ShrinkScale`.

To make alerts more visible, you can temporarily change:

```env
DEMOSIMULATOR__DIMENSIONDRIFTHEIGHTOFFSETMM=5
```

That lifts the generated P1/P2/P3 height trend enough to make quality deviations easier to see. Reset it to `0` for the realistic default.

## Controlled stop frequency

The simulator creates one controlled line stop every five minutes by default:

```env
DEMOSIMULATOR__STOPEVERYMINUTES=5
DEMOSIMULATOR__STOPDURATIONSECONDS=70
```

This is intentionally limited. Do not lower the interval for client demos unless you specifically want to demonstrate downtime alert behavior.

## Process-alert visibility

The simulator also creates short process-limit excursions for proofer, oven, cooler, freezer, line speed, and packaging metrics:

```env
DEMOSIMULATOR__PROCESSALERTEVERYMINUTES=3
DEMOSIMULATOR__PROCESSALERTDURATIONSECONDS=35
```

These are small, realistic deviations. They are useful for demonstrating alerts and AI Advisor deviations without making the line look unstable.

## AI Advisor demo behavior

The demo sets AI baseline thresholds so the three products behave differently:

```env
ADVISOR__MINBENCHMARKSAMPLECOUNT=3
ADVISOR__MINRUNSFORBASELINE=6
ADVISOR__MINBENCHMARKRUNSFORHIGHCONFIDENCE=12
```

Expected behavior:

- `BRD-WHT-500`: enough history for high-confidence benchmark context.
- `BRD-RYE-750`: enough history for medium-confidence recommendations.
- `BRD-BAG-350`: limited history, so the AI should be more cautious.

## Starting a live demo run

Default product:

```env
DEMO_SIM_PRODUCT_CODE=BRD-WHT-500
```

Start the stack and simulator:

```bash
./scripts/demo/demo_up.sh
```

Start or switch manually:

```bash
DEMO_SIM_PRODUCT_CODE=BRD-RYE-750 ./scripts/demo/start_demo_simulator.sh
```

If a simulator run is already active, stop it from the UI or call `/sim/stop` before starting another product.
