using System;
using System.Collections.Generic;
using System.Globalization;
using LiveVR.Input;
using LiveVR.Interaction;
using LiveVR.Net;
using LiveVR.UI;
using TMPro;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// The editing actions at the left edge of the clip launcher, for Produce only (spec WSP-2):
    ///
    ///   [Duplicate]   Press one, then a clip or a scene. It acts once; then clips launch again.
    ///   [Quantize ]   While it is lit, the grid and how far the notes move show below it.
    ///   [Delete   ]   Hold the clip for half a second, or the scene for a full one.
    ///   what happened, or what to do next
    ///   [Undo     ]   Live's own, as on the transport bar.
    ///
    /// The launcher asks it what each tile should look like, and hands it the presses.
    /// </summary>
    public sealed class EditColumn
    {
        /// <summary>What the launcher grows by, meters.</summary>
        public const float Room = 0.068f;

        const float Mm = 0.001f, LabelShare = 0.7f;           // cap height of a font size, as on the design
        const float X = 14f, W = 54f, KeyH = 28f, SmallW = 25f, SmallH = 22f, SmallPitch = 29f; // mm, from the panel's far left corner
        const float NearPanel = 0.10f;                        // a fingertip this close keeps the action lit
        const float FlashSeconds = 1.2f, SaySeconds = 8f;
        const string Prefix = "LiveVR.Edit.";

        static readonly float[] Grids = { 1f, 0.5f, 0.25f, 0.125f, 1f / 3f, 1f / 6f };
        static readonly string[] GridNames = { "1/4", "1/8", "1/16", "1/32", "1/8T", "1/16T" };
        static readonly int[] Amounts = { 50, 100 };

        readonly GlassPanel _panel;
        readonly LiveClient _live;
        readonly EditTool _tool = new EditTool();
        readonly PanelButton[] _keys = new PanelButton[3], _grids = new PanelButton[6], _amounts = new PanelButton[2];
        readonly PanelButton _undo;
        readonly TextMeshPro _message, _gridTitle, _amountTitle;
        readonly MeshRenderer _line;
        readonly Vector2 _corner; // the panel's far left corner

        int _grid = 2, _amount = 1;
        string _said = "";
        float _saidUntil, _flashUntil;
        int _flashTrack, _flashScene;
        string _clips = ""; // " and its 9 clips"

        /// <summary>Every button in the column, for the panel's list.</summary>
        public List<PokeTarget> Targets { get; } = new List<PokeTarget>();

        public EditColumn(GlassPanel panel, LiveClient live, Vector2 size)
        {
            _panel = panel;
            _live = live;
            _corner = new Vector2(-size.x / 2f, size.y / 2f);
            _grid = Read("Grid", _grid, Grids.Length);
            _amount = Read("Amount", _amount, Amounts.Length);

            _keys[0] = Key("Duplicate", 27f, ShapeMesh.DuplicateIcon(0.010f), () => Toggle(EditAction.Duplicate));
            _keys[1] = Key("Quantize", 61f, ShapeMesh.QuantizeIcon(0.010f), () => Toggle(EditAction.Quantize));
            _keys[2] = Key("Delete", 95f, ShapeMesh.BinIcon(0.010f), () => Toggle(EditAction.Delete));
            _undo = Key("Undo", 281f, ShapeMesh.UndoIcon(0.010f, false), () =>
            {
                _tool.Disarm();
                _live.Undo();
                Say("Undone");
            });

            _gridTitle = Text("Snap notes to", 130f, 10f, 6f, Look.TextDim);
            for (int i = 0; i < _grids.Length; i++)
            {
                int grid = i;
                _grids[i] = Small("Snap to ", GridNames[i], X + i % 2 * SmallPitch, 143f + i / 2 * 27f, () => Save("Grid", _grid = grid));
            }
            _amountTitle = Text("How far", 225f, 10f, 6f, Look.TextDim);
            for (int i = 0; i < _amounts.Length; i++)
            {
                int amount = i;
                _amounts[i] = Small("Move notes ", Amounts[i] + "%", X + i * SmallPitch, 238f, () => Save("Amount", _amount = amount));
            }
            _message = Text("", 130f, 138f, 6.4f, Look.Text);
            _message.alignment = TextAlignmentOptions.TopLeft;
            _message.textWrappingMode = TextWrappingModes.Normal;
            _line = Look.Shape(panel.transform, "Edit line", ShapeMesh.Box(0.0008f, 0.282f), Look.Outline);
            _line.transform.localPosition += At(75f, 27f, 0f, 282f, GlassTop);
            ShowOptions(false);
        }

        // -- Building. Places and sizes are in mm from the panel's far left corner, as in the design. --

        const float GlassTop = -0.012f; // the glass lies as deep as the clip tiles are thick

        Vector3 At(float x, float y, float w, float h, float height = 0f) =>
            new Vector3(_corner.x + (x + w / 2f) * Mm, height, _corner.y - (y + h / 2f) * Mm);

        TextMeshPro Text(string words, float y, float h, float size, Color color)
        {
            var t = Look.Label(_panel.transform, "Edit text", At(X, y, W, h, GlassTop), new Vector2(W * Mm, h * Mm), size * LabelShare * Mm, TextAlignmentOptions.Left, color);
            t.text = words;
            return t;
        }

        PanelButton Key(string name, float y, Mesh icon, Action press)
        {
            var b = PanelButton.Create(_panel.transform, name, At(X, y, W, KeyH), new Vector2(W * Mm, KeyH * Mm));
            b.WithIcon(icon, new Vector3(-0.0195f, 0, 0));
            b.WithLabel(7f * LabelShare * Mm, new Vector3(0.0125f, 0, 0), TextAlignmentOptions.Left);
            b.Text.text = name;
            b.Clicked += press;
            Targets.Add(b.Target);
            return b;
        }

        PanelButton Small(string what, string label, float x, float y, Action press)
        {
            var b = PanelButton.Create(_panel.transform, what + label, At(x, y, SmallW, SmallH), new Vector2(SmallW * Mm, SmallH * Mm));
            b.WithLabel(6.8f * LabelShare * Mm);
            b.Text.text = label;
            b.Clicked += press;
            Targets.Add(b.Target);
            return b;
        }

        static int Read(string key, int otherwise, int count) =>
            int.TryParse(PlayerPrefs.GetString(Prefix + key, ""), out int v) && v >= 0 && v < count ? v : otherwise;

        static void Save(string key, int value)
        {
            PlayerPrefs.SetString(Prefix + key, value.ToString(CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
        }

        // -- For the launcher ------------------------------------------------

        /// <summary>An action is lit: a press on a clip or a scene doesn't launch it.</summary>
        public bool Lit => _tool.Armed != EditAction.None;

        /// <summary>The lit action can act on this clip.</summary>
        public bool CanClip(int col, int row) => Lit && _live.Clips[col, row].State != LiveClient.ClipState.Empty
            && (_tool.Armed != EditAction.Quantize || _live.Tracks[col].Midi);

        /// <summary>The lit action can act on this whole scene. A set always keeps one.</summary>
        public bool CanScene(int row) => _live.Scenes[row].Exists
            && (_tool.Armed == EditAction.Duplicate || _tool.Armed == EditAction.Delete && _live.SceneCount > 1);

        public float ClipFill(int col, int row) => _tool.Held is EditTarget t && t.Track == _live.TrackOffset + col && t.Scene == _live.SceneOffset + row ? _tool.Fill : 0f;
        public float SceneFill(int row) => HoldsScene(row) ? _tool.Fill : 0f;
        /// <summary>This whole row is about to go.</summary>
        public bool HoldsScene(int row) => _tool.Held is EditTarget t && t.IsScene && t.Scene == _live.SceneOffset + row;

        /// <summary>It was just made or changed.</summary>
        public bool FlashesClip(int col, int row) => Flashes(_live.TrackOffset + col, row);
        public bool FlashesScene(int row) => Flashes(-1, row);
        bool Flashes(int track, int row) => Time.unscaledTime < _flashUntil && _flashTrack == track && _flashScene == _live.SceneOffset + row;

        /// <summary>A press on a clip. False: nothing is lit, so it launches.</summary>
        public bool TakesClip(int col, int row)
        {
            if (!Lit) return false;
            if (CanClip(col, row)) Press(ClipAt(col, row));
            return true;
        }

        public bool TakesScene(int row)
        {
            if (!Lit) return false;
            if (CanScene(row)) Press(SceneAt(row));
            return true;
        }

        /// <summary>A finger left the clip (or the scene: column -1).</summary>
        public void LetGo(int col, int row)
        {
            if (_tool.Held is EditTarget t && t.Scene == _live.SceneOffset + row && t.Track == (col < 0 ? -1 : _live.TrackOffset + col)) EndHold();
        }

        /// <summary>The panel goes away.</summary>
        public void Stop()
        {
            _tool.Disarm();
            _said = "";
        }

        public void Update(bool usable, float dim)
        {
            float now = Time.unscaledTime;
            if (!usable || _live.PickingClip) _tool.Disarm(); // Pick clip was pressed since: a press can mean only one thing
            if (_tool.Held is EditTarget held && !StillThere(held)) EndHold();
            if (_tool.Step(now, HandNear(), out var done)) Do(EditAction.Delete, done);

            var armed = _tool.Armed;
            for (int i = 0; i < _keys.Length; i++) Paint(_keys[i], usable, (int)armed == i + 1, dim);
            Paint(_undo, usable && _live.Transport.CanUndo, false, dim);
            bool options = armed == EditAction.Quantize;
            ShowOptions(options);
            for (int i = 0; i < _grids.Length; i++) Paint(_grids[i], usable, _grid == i, dim);
            for (int i = 0; i < _amounts.Length; i++) Paint(_amounts[i], usable, _amount == i, dim);
            _gridTitle.color = _amountTitle.color = Look.TextDim * dim;
            Look.SetColor(_line, Look.Outline * dim);

            string words = _tool.Held is EditTarget h ? "Keep holding" + (h.IsScene ? "\n\n" + Scene(h, true) + _clips : "")
                : now < _saidUntil ? _said
                : armed == EditAction.Duplicate ? "Press a clip or a scene"
                : armed == EditAction.Delete ? "Hold a clip or a scene" : "";
            if (_message.text != words) _message.text = words;
            _message.color = Look.Text * dim;
        }

        // -- What happens ----------------------------------------------------

        void Toggle(EditAction action)
        {
            _said = "";
            _saidUntil = 0f;
            _live.PickingClip = false;
            _tool.Toggle(action, Time.unscaledTime);
        }

        void Press(EditTarget target)
        {
            var action = _tool.Armed;
            _saidUntil = 0f;
            _clips = "";
            if (_tool.Press(target, Time.unscaledTime)) Do(action, target);
            else if (target.IsScene && _tool.Held is EditTarget held && held.Equals(target))
                _live.CountClips(target, (answer, clips) =>
                {
                    if (answer == EditAnswer.Done && _tool.Held is EditTarget t && t.Equals(target))
                        _clips = clips == 0 ? ", no clips" : clips == 1 ? " and its 1 clip" : " and its " + clips + " clips";
                });
        }

        void EndHold()
        {
            if (_tool.Release()) Say("Keep holding to delete", 2f);
        }

        void Do(EditAction action, EditTarget target)
        {
            string name = target.IsScene ? Scene(target, false) : Clip(target);
            switch (action)
            {
                case EditAction.Duplicate:
                    _live.Duplicate(target, (answer, scene) =>
                    {
                        if (answer == EditAnswer.Done) Flash(target.Track, scene);
                        Say(answer, target.IsScene ? "Copied " + name : "Copied " + name + " to scene " + (scene + 1), "");
                    });
                    break;
                case EditAction.Delete:
                    _live.Delete(target, (answer, _) => Say(answer, "Deleted " + name, "A set needs one scene"));
                    break;
                case EditAction.Quantize:
                    _live.Quantize(target, Grids[_grid], Amounts[_amount], (answer, _) =>
                    {
                        if (answer == EditAnswer.Done) Flash(target.Track, target.Scene);
                        Say(answer, "Quantized " + name, "Already on the grid");
                    });
                    break;
            }
        }

        void Say(EditAnswer answer, string done, string nothing) =>
            Say(answer == EditAnswer.Done ? done : answer == EditAnswer.Nothing ? nothing : Trouble(answer));

        /// <summary>Why nothing happened.</summary>
        public static string Trouble(EditAnswer answer) => answer == EditAnswer.Changed ? "It changed in Live. Try again"
            : answer == EditAnswer.Silence ? "No answer. Is the LiveVR script in Live up to date?" : "Live can't do that here";

        void Say(string words, float seconds = SaySeconds)
        {
            _said = words;
            _saidUntil = Time.unscaledTime + seconds;
        }

        void Flash(int track, int scene)
        {
            _flashTrack = track;
            _flashScene = scene;
            _flashUntil = Time.unscaledTime + FlashSeconds;
        }

        EditTarget ClipAt(int col, int row) => new EditTarget(_live.TrackOffset + col, _live.SceneOffset + row, _live.Clips[col, row].Name);
        EditTarget SceneAt(int row) => new EditTarget(-1, _live.SceneOffset + row, _live.Scenes[row].Name);

        /// <summary>The window still shows it, under the same name.</summary>
        bool StillThere(EditTarget t)
        {
            int row = t.Scene - _live.SceneOffset, col = t.Track - _live.TrackOffset;
            if (row < 0 || row >= _live.height) return false;
            if (t.IsScene) return CanScene(row) && SceneAt(row).Equals(t);
            return col >= 0 && col < _live.width && CanClip(col, row) && ClipAt(col, row).Equals(t);
        }

        static string Clip(EditTarget t) => t.Name == "" ? "the clip" : Plain(t.Name);
        static string Scene(EditTarget t, bool first) => (first ? "Scene " : "scene ") + (t.Name == "" ? (t.Scene + 1).ToString() : Plain(t.Name));
        static string Plain(string name) => "<noparse>" + name + "</noparse>"; // a name may look like a TextMeshPro tag

        bool HandNear()
        {
            foreach (var tip in Fingertips.Current) if (_panel.DistanceTo(tip.Position) < NearPanel) return true;
            return false;
        }

        // -- Drawing ---------------------------------------------------------

        void ShowOptions(bool on)
        {
            if (_message.gameObject.activeSelf == !on && _gridTitle.gameObject.activeSelf == on) return;
            _message.gameObject.SetActive(!on);
            _gridTitle.gameObject.SetActive(on);
            _amountTitle.gameObject.SetActive(on);
            foreach (var b in _grids) b.gameObject.SetActive(on);
            foreach (var b in _amounts) b.gameObject.SetActive(on);
        }

        static void Paint(PanelButton b, bool usable, bool on, float dim)
        {
            b.Target.interactable = usable;
            Color body = on ? Look.Cyan : Look.ButtonBody * (usable ? 1f : 0.7f);
            b.Target.baseColor = body * dim;
            b.Target.lit = on ? 0.7f : 0f;
            Color ink = (on ? Look.TextOn(body) : usable ? Look.Text : Look.Outline) * dim;
            b.SetIconColor(ink);
            b.Text.color = ink;
        }
    }
}
