# Tools

Run everything from the repo root. GitHub runs all the checks on every push
([ci.yml](../.github/workflows/ci.yml)).

## With the bridge and Live running

| Tool | What it does |
| --- | --- |
| `python3 tools/fake_headset.py` | Pretends to be the headset: plays a drum pad and prints the latency |
| `python3 tools/osc_probe.py` | Shows what the Remote Script sends, and can launch a clip. `--meters`, `--progress` and `--device` show more |
| `python3 tools/analyze_latency.py` | Sums up a latency log from the bridge |

## Checks without a headset

These need the .NET SDK, 8 or newer. All but the first run the app's real logic, not a copy of it. Start one with
`dotnet run --project tools/<name>`.

| Check | What it covers |
| --- | --- |
| `csharp-check` | Do all Unity scripts compile. Start it with `dotnet build tools/csharp-check/check.csproj` |
| `carry-check` | How a panel moves, tilts and turns with one or two hands |
| `connection-check` | Finding, pairing and dropping, against the real bridge (needs python3) |
| `device-check` | What the device panel shows and changes, and double taps on dials |
| `edit-check` | When duplicate, quantize and delete act |
| `hover-check` | When the compact mixer opens and closes, and which send its faders set |
| `layout-check` | What saved layouts keep, and what their buttons do |
| `pads-check` | Which note each pad plays, in every layout |
| `palm-check` | When the palm menu opens, closes and stands still |
| `reconnect-check` | Do the drum pads follow Live after a kit is loaded or another set is opened |
| `slider-check` | The press and drag of faders and dials |
| `steps-check` | What each sequencer step shows and changes |
| `transport-check` | Hold to stop, tempo buttons, tap tempo, launch quantization |
| `tap-sim` | Tap detection under a slow, noisy hand tracker. Add `check` to fail if the defaults got worse |
