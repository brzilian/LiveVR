# Phase 0 setup and test steps

You need: a Mac with Ableton Live 12, a Meta Quest 3 in developer mode, both on the
same home Wi-Fi (5 GHz or 6 GHz), and Unity 6.7 or newer on the Mac. Work through the parts
in order; each one ends with a check, so a problem shows up where it starts.

Ports used: UDP 9000 (notes), 9002 (discovery), 9010 (Live script in), 9011 (Live script out to the headset).

---

## 1. Mac: IAC MIDI bus

1. Open **Audio MIDI Setup** (Applications > Utilities).
2. **Window > Show MIDI Studio**, double-click **IAC Driver**.
3. Tick **Device is online**. Keep the default port, **Bus 1**. Click Apply.

## 2. Mac: the bridge

Needs Python 3.9 or newer (`python3 --version`; the one from Xcode's command line tools is fine).

```bash
cd LiveVR/bridge
python3 -m venv .venv
source .venv/bin/activate
pip install -r requirements.txt
python -m livevr_bridge
```

You should see `MIDI out: IAC Driver Bus 1` and the Mac's IP address. Leave it
running in its own Terminal window. When macOS asks whether Python may accept
incoming network connections, click **Allow**.

Useful options: `--port "Bus 2"` picks another port, `--virtual` makes its own
virtual MIDI port instead of using IAC, `-v` prints every note. Ctrl+C prints a
latency summary. Each run logs every note to `bridge/logs/latency-*.csv`.

## 3. Live: the Remote Script and a drum track

1. Copy the folder `remote_script/LiveVR` into
   `~/Music/Ableton/User Library/Remote Scripts/` (create the folder if needed), so
   you have `.../Remote Scripts/LiveVR/__init__.py`. Copy, don't move: the test tools
   use the repo copy too. From the repo folder:
   `mkdir -p ~/Music/Ableton/User\ Library/Remote\ Scripts && cp -R remote_script/LiveVR ~/Music/Ableton/User\ Library/Remote\ Scripts/`
2. Restart Live. Open **Settings > Link, Tempo & MIDI**:
   - In an empty Control Surface slot pick **LiveVR**, with Input and Output **None**.
     The status bar should say *LiveVR: listening for the headset on UDP 9010*.
   - Under **MIDI Ports**, set **Track** to **On** for the **IAC Driver (Bus 1)** input.
     Leave **Remote** off.
3. **Settings > Audio**: set the buffer size to **128 samples** (or the lowest that
   doesn't crackle) and note the **Overall Latency** value. You'll need it for the report.
4. Make a MIDI track with a **Drum Rack** (any kit), set **MIDI From** to
   *IAC Driver (Bus 1)*, and **arm** it. The pads play notes 36 to 39 (C1 to D#1),
   the bottom row of a Drum Rack.
5. Put a few clips in the first four tracks and four scenes, so the clip window has something to show.
6. If macOS asks whether Live may find devices on your local network, click **Allow**.
   Without it Live can't send clip states to the headset. (Check later under System
   Settings > Privacy & Security > Local Network.)

## 4. Check the Mac side without the headset

In a second Terminal, from the repo folder:

```bash
python3 tools/fake_headset.py --taps 50
```

You should hear the kick 50 times, and the script prints the round trip (well under
1 ms on the same Mac). If it says no bridge answered, add `--host 127.0.0.1` to skip
discovery, and check that Terminal is allowed under System Settings > Privacy &
Security > Local Network. Then:

```bash
python3 tools/osc_probe.py --fire 0 0
```

It should list the tracks and clips Live reports, launch the clip in track 1,
scene 1, and print the control round trip (up to about 100 ms, Live's display tick).
If nothing comes back, check that LiveVR is selected as a control surface and
look in `Remote Scripts/LiveVR/logs/livevr.log`.

Optional: run `fake_headset.py` from a second computer on the same Wi-Fi. That
measures the network leg alone, without the Quest.

## 5. Unity project

Checked against Meta's docs for the SDK v20x releases (Dec 2026). Meta moves these
menus between releases; if one is missing, search its name in Meta's Unity docs.

1. In Unity Hub, install **Unity 6.7 LTS** (6000.7) or newer, with **Android Build Support**
   (including OpenJDK and Android SDK & NDK).
2. Create a project from the **Universal 3D** template.
3. Install the **Meta XR All-in-One SDK** from the
   [Unity Asset Store](https://assetstore.unity.com/packages/package/265014)
   (Add to My Assets, then Package Manager > My Assets > Install). Then check
   **Window > Package Management > Package Manager > In Project**: it should list
   **Meta XR Core SDK** and **Meta XR Interaction SDK**. If the Console shows red
   compile errors, fix those first: Unity hides the Meta tools while scripts don't compile.
4. **File > Build Profiles**: switch the platform to **Android** (or Meta Quest).
5. **Edit > Project Settings > XR Plug-in Management**: install it if asked, then on
   the **Android** tab tick **OpenXR**. Then open **XR Plug-in Management > OpenXR**,
   stay on the Android tab, and under **OpenXR Feature Groups / Features** tick
   **Meta Quest Support** and **Hand Tracking Subsystem**. Without the second one
   the build fails with "Meta XR Hand Tracking Data Source requires the Hand Tracking
   Subsystem feature to be enabled". Finally open **XR Plug-in Management > Project
   Validation** and click **Fix All** until the Android list is clean.
6. Open the Meta tools window with **Window > Meta > Meta XR SDK**. (Recent SDKs
   moved these tools out of the top **Meta** menu, which now only has items such as
   Voice SDK and Audio. On Unity 6.3 or later you can pin the window to the toolbar:
   right-click the toolbar > **Meta XR SDK > SDK menu**.) In that window open
   **Project Setup Tool**, then click **Fix All** and **Apply All** until it is clean.
7. **Edit > Project Settings > Player > Android > Other Settings**: set
   **Internet Access** to **Require**. The app uses raw UDP sockets, and without
   this the Quest silently blocks them.
8. Copy `unity/Assets/LiveVR` into your project's `Assets/` folder. (Or symlink it
   with `ln -s "$PWD/unity/Assets/LiveVR" /path/to/Project/Assets/LiveVR` to keep editing
   the repo copy; Unity follows folder symlinks on macOS.)
9. In a new scene:
   - Delete the template's own **Main Camera**. The camera rig brings its own, and
     the spike uses whichever camera is tagged MainCamera to place the panel.
   - In the **Meta XR SDK** window, open **Building Blocks** and add **Camera Rig**
     and **Passthrough**. Don't add a player controller (`OVRPlayerController`):
     it has physics and, with no floor in the scene, falls forever when you press
     Play. The spike only needs the camera rig.
   - Add the hands: **GameObject > Interaction SDK > Add OVR Comprehensive
     Interaction Rig** (also on the Hierarchy right-click menu). In the wizard
     click **Fix All** if it asks for anything, then **Create**. The spike only
     needs the rig's hands (its `Hand` components); it does its own poke detection.
   - On the camera rig's **OVR Manager**, check that **Hand Tracking Support** is
     **Hands Only** or **Controllers and Hands**, and that Passthrough is enabled.
10. Create an empty GameObject named **LiveVR** and add the **SpikeRig** component.
    Leave **Mac Address** empty to find the bridge automatically, or type the Mac's
    IP if your router blocks broadcasts.
    Check that **Tile Material** shows **Lit** (it fills in by itself), then save the
    scene. Without it the pads render pink, and in one eye only, on the Quest.
11. **Window > TextMeshPro > Import TMP Essential Resources** (once per project). The
    readout uses TextMeshPro because the old TextMesh shows in one eye only on the Quest.
12. If `IsdkHandFingertips.cs` fails to compile after an SDK update, that is the
    only file that touches the Meta SDK. Delete it and drop a `TransformFingertips`
    component pointing at your hand's index-tip bones instead.

**Editor check (optional, no headset):** press Play in the Editor with the bridge
running. Clicking a pad with the mouse, or holding keys 1 to 4, should play the
drum in Live, and the readout above the pads should show the bridge and Live as
connected.

## 6. On the Quest

1. Connect the Quest by USB, allow USB debugging in the headset, then
   **File > Build Profiles > Build And Run**.
2. Put the headset on. After a second the panel appears about 40 cm in front of
   you, below eye level: four colored pads in front, a 4x4 grid of clip tiles
   behind, and the readout on top.
3. Wait for the readout to show `Bridge: <your Mac>` and `Live: 120.0 BPM`.
4. Poke a pad with your index finger: you should hear it from the Mac. Tap a clip
   tile: it should blink, then light up when Live starts it.
5. **Pinch and hold with your left hand** for about a second to move the panel so
   the pads sit level at your right index fingertip. Use this to rest the pads on
   a desk for the acoustic test in the latency plan.

**Pairing.** The bridge and the Live script only answer headsets that are paired. `SpikeRig` has no
screen for that: build the scene with **LiveVR App** once and [pair there](connection.md). The test rig
in the same Unity project then uses the same pairing. The Editor pairs separately from the Quest.

Then follow [the latency plan](phase0-latency-plan.md).

## Troubleshooting

| Symptom | Likely cause |
| --- | --- |
| Readout says "not paired yet" | Pair once with **LiveVR App**, see [Connection](connection.md). |
| Paired and connected, but Live shows nothing and the bridge plays notes | The Remote Script is older than the app. Copy it again and restart Live. |
| The panel never lets you type a code: "Update the bridge on this Mac first" | The bridge that answers is from before pairing. Stop it, copy the new `bridge/` folder and start that one. |
| Readout stays on "searching the network" | Router blocks broadcasts, or client isolation (guest network). Type the Mac's IP into SpikeRig's Mac Address, or on the connection screen in **LiveVR App**. Check Internet Access = Require. |
| Bridge connected but no sound | Live's IAC input doesn't have Track on, the drum track isn't armed or its MIDI From is wrong. `python -m livevr_bridge -v` shows whether notes arrive. |
| "Live: no reply from the LiveVR script" | LiveVR not chosen as a control surface, another app holds UDP 9010 (e.g. AbletonOSC uses 11000, so that's fine), or Live was denied Local Network access. |
| Stuck note | The bridge releases held notes after 1.5 s without packets, and when the app is paused. Report it if one stays stuck. |
| `OSError: [Errno 65] No route to host` from `fake_headset.py` | Older copy of the script: macOS refuses the 255.255.255.255 broadcast. Update, or pass `--host 127.0.0.1`. |
| Build fails: "OpenXR Build Failed" or "requires the Hand Tracking Subsystem feature" | Section 5, step 5: enable Meta Quest Support and Hand Tracking Subsystem under the Android OpenXR features, then Project Validation > Fix All. |
| The player or camera falls forever on Play | An `OVRPlayerController` is in the scene. Delete it and keep only the Camera Rig with the interaction rig under it. |
| Pads pink on the Quest, or a different grid in each eye | SpikeRig's Tile Material is empty, or the scene wasn't saved after it filled in. Set it to URP **Lit**, save, rebuild. |
| Pads don't react to your finger | Read the `Hands:` line on the readout. "not found" means there's no Interaction SDK rig in the scene; "not tracked" means hand tracking is off in the headset or in OVR Manager. |
| Bridge exits with "No MIDI output port matching 'IAC'" | The IAC Driver isn't online (step 1). |
