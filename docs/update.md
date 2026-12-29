# Update to a new version

The app, the bridge and the Remote Script are updated **together**. An old one may not work with a new one.

## 1. Get the files (Mac, zsh)

Stop the bridge (Ctrl+C) and quit Live. On GitHub open the repo and choose **Code > Download ZIP**.
Then, with your own Unity project's folder in the third line:

```zsh
cd ~/Downloads
rm -rf LiveVR-main && unzip -q LiveVR-main.zip
UNITY_PROJECT="/path/to/your/Unity project"
cp -R LiveVR-main/unity/Assets/LiveVR/ "$UNITY_PROJECT/Assets/LiveVR/"
cp -R LiveVR-main/remote_script/LiveVR/ ~/Music/Ableton/"User Library/Remote Scripts/LiveVR/"
cd LiveVR-main/bridge
python3 -m venv .venv && source .venv/bin/activate && pip install -r requirements.txt
python -m livevr_bridge
```

- **`rm -rf` deletes the old `LiveVR-main` folder**, with the latency logs in its `bridge/logs`. Copy
  them out first if you want to keep them.
- **Don't delete `Assets/LiveVR` in your Unity project.** `cp -R` overwrites the scripts but keeps
  Unity's `.meta` files, which connect your scene to them.
- A ZIP from the **Releases** page unzips to a folder with the version in its name. Use that name
  instead of `LiveVR-main`.

The bridge's first line shows its version. Leave it running, and open Live, so that it loads the new script.

## 2. Build

1. Switch to Unity and wait for it to compile. The Console should have no red errors.
2. Open your LiveVR scene. There is nothing to add to it: new panels come with the scripts.
3. **File > Build Profiles > Build And Run**.

Your pairing, panel places, saved layouts and settings stay. What changed is in the
[changelog](../CHANGELOG.md).
