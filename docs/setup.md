# Setup

From nothing to playing Live from the headset. Work through the parts in order; most end with a
check, so a problem shows up where it starts. If you have LiveVR already, use
[Update to a new version](update.md) instead.

You need: a Mac with Ableton Live 12, a Meta Quest 3 in developer mode, both on the same home Wi-Fi
(5 GHz or 6 GHz), and Unity 6.7 or newer on the Mac.

Ports used: UDP 9000 (notes), 9002 (finding the Mac), 9010 (to the Live script), 9011 (back to the headset).

Get the files first: on GitHub open the repo, choose **Code > Download ZIP**, and unzip it in
`~/Downloads`. The commands below assume the folder is `~/Downloads/LiveVR-main`; a release's ZIP
has the version in its name instead.

## 1. Mac: IAC MIDI bus

1. Open **Audio MIDI Setup** (Applications > Utilities).
2. **Window > Show MIDI Studio**, double-click **IAC Driver**.
3. Tick **Device is online**. Keep the default port, **Bus 1**. Click Apply.

## 2. Mac: the bridge

Needs Python 3.9 or newer (`python3 --version`; the one from Xcode's command line tools is fine).

```zsh
cd ~/Downloads/LiveVR-main/bridge
python3 -m venv .venv && source .venv/bin/activate
pip install -r requirements.txt
python -m livevr_bridge
```

You should see the version, `MIDI out: IAC Driver Bus 1` and the Mac's IP address. Leave it
running in its own Terminal window whenever you use the app. When macOS asks whether Python may accept
incoming network connections, click **Allow**.

Later, start it with
`cd ~/Downloads/LiveVR-main/bridge && source .venv/bin/activate && python -m livevr_bridge`.

Useful options: `--port "Bus 2"` picks another port, `--virtual` makes its own
virtual MIDI port instead of using IAC, `-v` prints every note, `--forget` unpairs every headset.
Ctrl+C stops it and prints a latency summary. Each run logs every note to `bridge/logs/latency-*.csv`.

## 3. Live: the Remote Script and a drum track

1. Copy the script into Live's User Library. Copy, don't move: the test tools use the original too.

   ```zsh
   cd ~/Downloads/LiveVR-main
   mkdir -p ~/Music/Ableton/"User Library/Remote Scripts/LiveVR"
   cp -R remote_script/LiveVR/ ~/Music/Ableton/"User Library/Remote Scripts/LiveVR/"
   ```

2. Restart Live. Open **Settings > Link, Tempo & MIDI**:
   - In an empty Control Surface slot pick **LiveVR**, with Input and Output **None**.
     The status bar should say *LiveVR: listening for the headset on UDP 9010*.
   - Under **MIDI Ports**, for the **IAC Driver (Bus 1)** input, set **Track** to **On**.
     Leave **Remote** and **MPE** off.
3. **Settings > Audio**: set the buffer size to **128 samples**, or the lowest that doesn't crackle.
4. Make a MIDI track with a **Drum Rack** (any kit), set **MIDI From** to **All Ins** or
   *IAC Driver (Bus 1)*, and **arm** it. Put a few clips in the set, too.
5. If macOS asks whether Live may find devices on your local network, click **Allow**.
   Without it Live can't send anything to the headset. (Check later under System
   Settings > Privacy & Security > Local Network.)

## 4. Check the Mac side without the headset

With the bridge and Live running, in a second Terminal:

```zsh
cd ~/Downloads/LiveVR-main
python3 tools/fake_headset.py --taps 50
```

You should hear the kick 50 times, and the script prints the round trip (well under
1 ms on the same Mac). If it says no bridge answered, add `--host 127.0.0.1` to skip
the search, and check that Terminal is allowed under System Settings > Privacy &
Security > Local Network. Then:

```zsh
python3 tools/osc_probe.py --fire 0 0
```

It should list the tracks and clips Live reports, launch the clip in track 1,
scene 1, and print the control round trip (up to about 100 ms, Live's display tick).
If nothing comes back, check that LiveVR is selected as a control surface and
look in `~/Music/Ableton/User Library/Remote Scripts/LiveVR/logs/livevr.log`.

## 5. Unity project

Checked with Unity 6.7 and Meta XR SDK 210 (December 2026). Meta moves these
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
7. **Edit > Project Settings > Player**: set **Version** to `0.9.0`. Under **Android > Other
   Settings**, set **Internet Access** to **Require**. The app uses raw UDP sockets, and without
   this the Quest silently blocks them.
8. **Window > TextMeshPro > Import TMP Essential Resources** (once per project).
9. Copy the scripts in, with your own project's folder in the first line. Keep the quotes:

   ```zsh
   UNITY_PROJECT="/path/to/your/Unity project"
   mkdir -p "$UNITY_PROJECT/Assets/LiveVR"
   cp -R ~/Downloads/LiveVR-main/unity/Assets/LiveVR/ "$UNITY_PROJECT/Assets/LiveVR/"
   ```

   If `IsdkHandFingertips.cs` ever fails to compile after an SDK update, it is the only file that
   touches the Meta SDK, so that is where to look.

## 6. The scene

1. Make a new scene, for example `LiveVR Perform`, and delete the template's own **Main Camera**.
   The camera rig brings its own.
2. In the **Meta XR SDK** window, open **Building Blocks** and add **Camera Rig**
   and **Passthrough**. Don't add a player controller (`OVRPlayerController`):
   it has physics and, with no floor in the scene, falls forever when you press Play.
3. Add the hands: **GameObject > Interaction SDK > Add OVR Comprehensive
   Interaction Rig** (also on the Hierarchy right-click menu). In the wizard
   click **Fix All** if it asks for anything, then **Create**. LiveVR only uses the rig's hands
   (its `Hand` components); it does its own touch detection.
4. On the camera rig's **OVR Manager**, check that **Hand Tracking Support** is **Hands Only** or
   **Controllers and Hands**, that **Hand Tracking Frequency** (under **Quest Features**) is
   **High**, and that Passthrough is enabled.
5. **GameObject > Create Empty**, name it `LiveVR App`, then **Add Component > LiveVRApp**. That one
   component makes everything else when the app starts.
6. Check its Inspector: **Tile Material** shows `Lit` and **Glass Material** shows `LiveVR Glass`.
   Both fill in by themselves; Unity makes the glass in `Assets/LiveVR/Materials` a moment after you
   add the component. If Glass Material stays empty, make one: **Assets > Create > Material**,
   shader **Universal Render Pipeline/Unlit**, **Surface Type Transparent**, color `#101114` with
   alpha 191, and drag it in.
7. **File > Save**, and add the open scene in **File > Build Profiles**.

**Try it without the headset (optional).** With the bridge and Live running, press Play. The Editor
pairs with the bridge separately from the Quest, with its own code. Click tiles and drag faders with
the mouse, and press **M** in the Game view for the palm menu.

## 7. On the Quest

1. Connect the Quest by USB, allow USB debugging in the headset, then
   **File > Build Profiles > Build And Run**.
2. Put the headset on. One panel opens straight ahead: choose your Mac, then type the six digits the
   bridge prints in Terminal. You do this once. ([More about pairing](connection.md).)
3. Your panels open in front of you. Tap a clip: it blinks, then lights up when Live starts it.
4. Turn your left palm to your face to open the [palm menu](palm-menu.md), and pinch the bar below
   any panel to [move it](move-panels.md).

Each panel has its own page, listed in the [README](../README.md), with what every part does and a
list of things to check.

## Troubleshooting

| Symptom | Likely cause |
| --- | --- |
| The app keeps looking for your Mac | The bridge isn't running, the router blocks broadcasts, or it is a guest network. Press **Type the address** and enter the one the bridge prints. Check that Internet Access is set to Require (part 5, step 7). |
| "Update the bridge on this Mac first", or the panel never lets you type a code | The bridge that answers is an old one. Stop it and start the one from this version. |
| Paired and connected, but Live shows nothing and the pads play | The Remote Script is older than the app, LiveVR isn't chosen as a control surface, or Live was denied Local Network access. |
| Clips work but the pads make no sound | The bridge isn't running, Live's IAC input doesn't have Track on, the track isn't armed, or its MIDI From is wrong. `python -m livevr_bridge -v` shows whether notes arrive. |
| Stuck note | The bridge releases held notes after 1.5 s without packets, and when the app is paused. Report it if one stays stuck. |
| Bridge exits with "No MIDI output port matching 'IAC'" | The IAC Driver isn't online (part 1). |
| Build fails: "OpenXR Build Failed" or "requires the Hand Tracking Subsystem feature" | Part 5, step 5: enable Meta Quest Support and Hand Tracking Subsystem under the Android OpenXR features, then Project Validation > Fix All. |
| The player or camera falls forever on Play | An `OVRPlayerController` is in the scene. Delete it and keep only the Camera Rig with the interaction rig under it. |
| Tiles are pink on the Quest, or look different in each eye | Tile Material is empty, or the scene wasn't saved after it filled in. Set it to URP **Lit**, save, rebuild. |
| Panels don't react to your fingers | Tick **LiveVRApp > Show Readout** and read its `Hands:` line. "not found" means there's no Interaction SDK rig in the scene; "not tracked" means hand tracking is off in the headset or in OVR Manager. |
| Presses feel hard to trigger | Lower **LiveVRApp > Press Depth Mm**; 0 is for a panel resting on a desk. |
| Faders and dials feel too fast or too slow | **LiveVRApp > Fader Slow Gain**: lower is calmer, 1 follows your finger exactly. |
| No click sound | Restart the Quest, then open **Settings** in the palm menu and choose **Soft**: the top of the panel says whether the click plays and how loud the headset is set. |
