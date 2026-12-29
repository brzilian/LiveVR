# Device panel (Produce)

Every control of the device selected in Live, eight at a time. In Produce it takes the place of the
[macros panel](macros.md), above the compact mixer. Perform keeps the macros panel. Spec: WSP-5.

```
 Device  Produce                                                    Live  120.0 BPM
 [<]   Bass    [>]  | [Wobble Rack] [EQ Eight] [Auto Filter] [Compressor]
    Track 2 of 4         Rack                                    Off
 Frequency  Resonance  Type       Slope     Drive     ...
 1.2 kHz    35 %       Low-pass   24 dB     4.8 dB    ...
 (dial)     (dial)     [1 of 5]   [   O]    (dial)    ...
 [Filter] [Envelope] [LFO] [Sidechain] [More]                          [On]

                       (==== move handle ====)
```

## What it does

| Part | Behavior |
| --- | --- |
| Track arrows | Select the previous or next track, in Live too, going round at the ends. Return tracks and the master are included. |
| Devices | The track's devices, up to five; with more, arrows move the row. Pressing one selects it in Live, and selecting one in Live shows it here. |
| Racks | Press a rack to see its macros. Press it **again** to go inside: the arrows then go through its chains, or a Drum Rack's drums. The first button goes back to the rack. |
| Dial | A range. **Press down with one finger and drag up or down**, as on the macros panel. **Two quick taps** put it back to its default. A tap doesn't move the value: a slow drag takes hold once the finger has been in for 0.2 s, a quick stroke after 12 mm. |
| Switch | Two choices. One press flips it. |
| List | Three or more choices. A press shows them **in place of the dials**. A choice applies at once, so you can compare; **Done** brings the dials back, and so do 10 seconds with your hand away. **More** shows the next 14. |
| Sets | The tabs at the bottom. Live's own named sets where the script can read them, then **More** for every control without one, so nothing is missing. Plug-ins are numbered: 1-8, 9-16 and so on. A rack has its macros. |
| On/Off | The device's own switch. When a device is off, or is in a rack that is off, its controls dim to 40% and still work. |
| Red dot | The control is automated. Turning it overrides the automation, as in Live, and the dot goes away. |
| Half as bright | The control has no effect now, such as an LFO rate while the LFO follows the song, or a macro that isn't mapped. You can still set it. |
| Padlock | A macro holds the control. Turn the macro instead. |
| Changing device mid-drag | The dial lets go, and nothing reaches the new device. |
| Place | Has its own remembered place, so the first time it opens above the compact mixer, even if you had moved the macros panel in Produce. |

**A plug-in with no controls.** Live gives a plug-in's controls to scripts only if it has 64 or fewer, or
if you choose them. On the Mac, press **Configure** on the plug-in in Live and move the controls you want.
They appear on the panel.

**Not here.** Adding, removing or moving devices, loading presets, and mapping macros.

**Different from the spec.** Dials keep the one-finger drag instead of pinch and twist, and two quick
taps replace the double pinch.

**With real Live.** Tried in Live 12 on 2026-12-29: the sets have their names, and one Undo takes back one
turn of a dial. Plug-ins show their choices as dials, not lists. The names come from files that Ableton
doesn't document; if a later Live moves them, devices get numbered sets and `livevr.log` says so.

## Try it

You need the new app **and** the new Remote Script. The bridge is unchanged.

### 1. Get the files (Mac, zsh)

On GitHub, open the repo and choose **Code > Download ZIP**. Then in Terminal:

```zsh
cd ~/Downloads
rm -rf LiveVR-main && unzip -q LiveVR-main.zip
UNITY_PROJECT="/Volumes/1Tb/Unity Projects/livevrtest"
cp -R LiveVR-main/unity/Assets/LiveVR/ "$UNITY_PROJECT/Assets/LiveVR/"
cp -R LiveVR-main/remote_script/LiveVR/ ~/Music/Ableton/User\ Library/Remote\ Scripts/LiveVR/
```

`rm -rf` removes the old `LiveVR-main` folder. If your bridge runs from there, set it up again as in
[the setup guide](setup.md#2-mac-the-bridge).

### 2. Live

1. Quit and reopen Live, so it loads the new script.
2. Use a set with a rack, an Auto Filter or another Live effect, and a plug-in.
3. Select the Auto Filter. With the app closed on the headset, check it from the Mac:

   ```zsh
   cd ~/Downloads/LiveVR-main && python3 tools/osc_probe.py --device --seconds 5 | grep device
   ```

   The `/livevr/device/sets` line shows whether the sets have names or numbers.

### 3. Unity

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. **File > Build Profiles > Build And Run**.

### 4. In the headset

1. Open the palm menu and press **Produce**. The device panel is above the mixer.
2. Select devices in Live and on the panel: each follows the other. Names and values match.
3. Drag a dial, then tap it twice quickly: it goes back to its default. Try it
   on several, near the edges too.
4. Turn one dial and press Undo in Live **once**. Does the whole turn go back?
5. Flip a switch. Open a list, try a few choices, press **Done**.
6. Go through the sets at the bottom, up to **More**.
7. Press a rack, then press it again. Step through its chains and go back.
8. Turn the device off and on.
9. Select the plug-in.

Most useful to hear back: do two quick taps reset a dial every time, do they ever happen when you didn't mean
them, and does a slow drag still take hold soon enough? If something doesn't work, the script's log is
`~/Music/Ableton/User Library/Remote Scripts/LiveVR/logs/livevr.log`.
