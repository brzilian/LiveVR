# Latency test rig

**SpikeRig** is a small scene for measuring how fast a tap reaches Live: four drum pads, a 4 x 4 clip
window and a live latency readout. The app doesn't use it. It is kept for when latency comes back on
the table, so that new numbers can be compared with the [first ones](archive/).

## Set it up

1. Have LiveVR working first ([setup](setup.md)), and pair the headset once with **LiveVRApp**. The rig
   has no pairing screen, but uses the same pairing in the same Unity project.
2. Make a copy of your LiveVR scene and turn off the **LiveVR App** object in it. Both use the same
   network ports.
3. Create an empty GameObject and add the **SpikeRig** component. Check that **Tile Material** shows
   **Lit**, then save the scene. In **File > Build Profiles**, tick only this scene.
4. In Live, arm a Drum Rack track. The pads play notes 36 to 39 (C1 to D#1), the bottom row of the rack.
5. Build And Run. The panel opens about 40 cm in front of you, with the readout on top.
6. **Pinch and hold with your left hand** for about a second to bring the pads level to your right
   index fingertip, for example onto a desk.

Set **Press Depth Mm** to 0 when the pads rest on a desk. In the Editor, keys 1 to 4 play the pads.

## Measure

- The bridge logs every note to `bridge/logs/latency-*.csv`.
  `python3 tools/analyze_latency.py` sums up the newest one.
- `python3 tools/fake_headset.py` measures the bridge without a headset. From a second computer on the
  same Wi-Fi it measures the network alone.
- `dotnet run --project tools/tap-sim` tries the tap detection settings on made-up finger motion.
- **LiveVRApp > Show Readout** puts the same readout under a panel in the app itself.

The tests to run, step by step, and what the settings do are in the
[latency plan](archive/phase0-latency-plan.md) and the [tap detection tests](archive/phase1-tap-spike.md).
