# Connection (Phase 1)

The first time you open the app it shows one panel: choose your Mac, type the code from Terminal, done.
After that it connects by itself. When the connection drops, the panels say so, and when it lasts, a
panel names what is missing.

## Pairing

| Step | What happens |
| --- | --- |
| Looking | The app looks for Macs that run the bridge. After 8 s without one it shows three things to check, and keeps looking. |
| Choose | One row per Mac. The other panels stay away until you have paired once. |
| Code | The bridge prints six digits in Terminal. The sixth digit sends them; there is no OK button. After 5 wrong tries, or 10 minutes, there is a new code. |
| Done | Both links show **Connected**, and after 2 s the panel closes and your panels open. If Live or the bridge is still missing after 5 s, it says what to do; you can close it and go on. |

**Type the address** is for a network where the search finds nothing: type the address that the bridge
prints after "This Mac".

The bridge and the Live script ignore every device that isn't paired. This keeps others on your Wi-Fi out
of your set. It doesn't encrypt anything, so it is meant for a network you trust.

The panel always opens straight ahead at eye level, wherever the other panels are. It comes along with your
head until you have looked at it for 1.5 s or reach for it, and then stays put. You can move it by its handle.

## When it drops

| What | After | You see |
| --- | --- | --- |
| Everything | about 2 s | The panels dim and ignore touches. An amber banner says **Reconnecting**. Held notes are let go; Live plays on. |
| Only Live | about 3.5 s | The same, with **Waiting for Live**. |
| Only the bridge | about 2 s | Only the pads dim. Clips, mixer, macros and transport still work. |
| Any of them | about 5 s (Live alone 6.5 s) | A panel names what is missing and what to check. Close it and the banner stays; it keeps trying either way. |
| It is back | at once | The panel closes, and a green **Connected again** shows for 2 s. |

Amber means not connected. Red is only for recording.

**Settings > Connection > Details** shows both links, how fast they answer, and **Use another Mac**. Your
pairing stays until the new one works.

This also fixes a bug: when the bridge stopped while Live stayed open, clips and faders looked connected
but did nothing.

## On the Mac

- Pairings are in `~/Library/Application Support/LiveVR/paired.json`. The bridge writes it, the Live script reads it.
- `python -m livevr_bridge --forget` unpairs every headset. Restart the bridge and Live after it. The
  headset then asks to pair again.
- `tools/fake_headset.py` and `tools/osc_probe.py` pair themselves on the bridge's own Mac.

The times are first guesses. They are at the top of `Interaction/ConnectionWatch.cs` and
`Net/BridgeClient.cs`, and checked by `tools/connection-check` against the real bridge.

## Try it

The app, the bridge and the Live script change **together**. An old one doesn't work with a new one.

### 1. Get the files (Mac, zsh)

After the pull request is merged, stop the bridge (Ctrl+C) and quit Live. On GitHub open the repo and
choose **Code > Download ZIP**. If you started the bridge from `~/Downloads/LiveVR-main`, its Python setup
is in that folder, so this makes a new one:

```zsh
cd ~/Downloads
rm -rf LiveVR-main && unzip -q LiveVR-main.zip
UNITY_PROJECT="/Volumes/1Tb/Unity Projects/livevrtest"
cp -R LiveVR-main/unity/Assets/LiveVR/ "$UNITY_PROJECT/Assets/LiveVR/"
cp -R LiveVR-main/remote_script/LiveVR/ ~/Music/Ableton/"User Library/Remote Scripts/LiveVR/"
cd LiveVR-main/bridge
python3 -m venv .venv && source .venv/bin/activate && pip install -r requirements.txt
python -m livevr_bridge
```

That deletes the old `LiveVR-main` folder, with the latency logs in its `bridge/logs`. Copy them out first
if you want to keep them. The bridge should say **No headset is paired yet**. Leave it running, and open Live.

### 2. Unity

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Open the `LiveVR Perform` scene. There is nothing to add.
3. **File > Build Profiles > Build And Run**.

Pressing Play in the Editor pairs separately, with its own code.

### 3. In the headset

1. Only the connection panel shows, with your Mac on it. Press its row.
2. Type a wrong code once: the boxes turn amber. Then type the one in Terminal. Your panels open.
3. Quit the app and open it again: it connects without a code.
4. Hold a pad and stop the bridge with Ctrl+C. The pads dim, the clips still launch, and after about 5 s
   a panel says the bridge isn't answering. Start the bridge again: the panel closes by itself.
5. Quit Live. After a few seconds everything dims with **Waiting for Live**. Open it again.
6. Turn the headset's Wi-Fi off for 10 s and on again. It says **Lost**, then **Connected again**.
7. Open **Settings** from the palm menu, then **Connection > Details**.

Most useful to hear back: are the keys **easy to hit**, do the banner and the panel come **too early or too
late**, and does it ever say it lost the Mac **while the music is fine**?
