using System;
using System.Collections.Generic;

namespace LiveVR.Net
{
    public enum DeviceKind { Device = 0, Rack = 1, PlugIn = 2, EmptyRack = 3 }
    public enum DeviceRow { Track = 0, Chain = 1, Drum = 2 }
    public enum ControlKind { None = 0, Range = 1, Switch = 2, List = 3 }

    /// <summary>
    /// What the device panel shows: the row of devices around the one selected in Live, and one set
    /// of up to eight of its controls. See the messages in remote_script/LiveVR/surface.py. Pure logic with
    /// no Unity calls, so tools/device-check can run it.
    ///
    /// Live answers about a tenth of a second after a press. A press on a switch, a choice or a set
    /// shows at once, and what Live reports counts again a moment later.
    /// </summary>
    public sealed class DeviceModel
    {
        public const int PerSet = 8, ChoicesPerPage = 14;
        const float TrustSeconds = 0.5f, AgainAfter = 0.1f, AskEvery = 0.3f;

        public struct Chip
        {
            public string Name;     // null: not reported yet
            public DeviceKind Kind;
            public bool On;
        }

        public struct Control
        {
            public int Set, Param;
            public ControlKind Kind;
            public float Value;     // 0..1, or the number of the choice
            public string Text, Name;
            public bool Locked;     // a macro holds it
            public bool NoEffect;   // it can be turned, but nothing changes now
            public bool Automated;
            public int Choices;
        }

        // The row.
        public int RowId { get; private set; }
        public DeviceRow Row { get; private set; }
        public string RowName { get; private set; } = "";
        public int Number { get; private set; }
        public int Count { get; private set; }
        public int Rgb { get; private set; } = -1;
        public Chip[] Chips { get; private set; } = new Chip[0];
        public int Selected { get; private set; } = -1;
        /// <summary>The rack around the row, or "" on a track.</summary>
        public string Rack { get; private set; } = "";
        public bool Inside => Row != DeviceRow.Track;

        // The device.
        public int Id { get; private set; }
        public string Name { get; private set; } = "";
        public DeviceKind Kind { get; private set; }
        public bool HasSwitch { get; private set; }
        /// <summary>Off also while the rack around it is.</summary>
        public bool Active { get; private set; }
        public string[] Sets { get; private set; } = new string[0];
        /// <summary>The set to show. Live may not have sent its controls yet.</summary>
        public int Set { get; private set; }

        // The open list.
        public int ListSlot { get; private set; } = -1;
        public int ListPage { get; private set; }
        public int ListPages => ListSlot < 0 ? 0 : (_names.Length + ChoicesPerPage - 1) / ChoicesPerPage;

        /// <summary>When Live last reported the row.</summary>
        public float LastReport { get; private set; } = -100f;
        /// <summary>Set by the owner: sends a message to the script.</summary>
        public Action<string, object[]> Send = (address, args) => { };

        const string To = "/livevr/device/";
        readonly Control[] _controls = new Control[PerSet];
        string[] _names = new string[0];
        int _liveSet;
        bool _on;
        float _now, _nextSet, _nextNames;

        struct Press { public float Value, Until; }
        const int OnSwitch = -1;
        readonly Dictionary<int, Press> _pressed = new Dictionary<int, Press>(); // by parameter
        readonly List<(float at, string what, object[] args)> _again = new List<(float, string, object[])>();

        /// <summary>Another Mac, or Live started again: its numbers begin from 1.</summary>
        public void Forget()
        {
            RowId = Id = 0;
            Row = DeviceRow.Track;
            RowName = Rack = Name = "";
            Number = Count = 0;
            Rgb = Selected = -1;
            Chips = new Chip[0];
            Sets = new string[0];
            LastReport = -100f;
            ForgetControls();
        }

        void ForgetControls()
        {
            Array.Clear(_controls, 0, PerSet);
            _pressed.Clear();
            _again.Clear();
            Set = _liveSet = 0;
            CloseList();
        }

        /// <summary>The control in a place of the shown set. Kind None: there is none, or it isn't here yet.</summary>
        public Control At(int slot)
        {
            var c = _controls[slot];
            if (c.Set != Set || c.Name == null) return default;
            if (c.Kind != ControlKind.Range && _pressed.TryGetValue(c.Param, out var p) && _now < p.Until) c.Value = p.Value;
            return c;
        }

        /// <summary>The device's own switch.</summary>
        public bool On => _pressed.TryGetValue(OnSwitch, out var p) && _now < p.Until ? p.Value > 0f : _on;

        /// <summary>A name in the open list, or null until Live has sent it.</summary>
        public string Choice(int i) => i >= 0 && i < _names.Length ? _names[i] : null;
        public int ChoiceCount => _names.Length;

        // -- Messages from the script -----------------------------------------

        /// <summary>One of the messages that start with /livevr/device/. <paramref name="what"/> is the rest.</summary>
        public void Handle(string what, List<object> a, float now)
        {
            _now = now;
            int id = Osc.Int(a, 0);
            switch (what)
            {
                case "place":
                    LastReport = now;
                    int n = Math.Max(0, Osc.Int(a, 6));
                    if (id != RowId || n != Chips.Length) Chips = new Chip[n];
                    RowId = id;
                    Row = (DeviceRow)Osc.Int(a, 1);
                    RowName = Osc.Str(a, 2);
                    Number = Osc.Int(a, 3);
                    Count = Osc.Int(a, 4);
                    Rgb = Osc.Int(a, 5, -1);
                    Selected = Osc.Int(a, 7, -1);
                    Rack = Osc.Str(a, 8);
                    break;
                case "chip":
                    int i = Osc.Int(a, 1);
                    if (id != RowId || i < 0 || i >= Chips.Length) break;
                    Chips[i] = new Chip { Name = Osc.Str(a, 2), Kind = (DeviceKind)Osc.Int(a, 3), On = Osc.Int(a, 4) != 0 };
                    break;
                case "shown":
                    if (id != Id)
                    {
                        ForgetControls();
                        Set = Osc.Int(a, 6);
                    }
                    Id = id;
                    Name = Osc.Str(a, 1);
                    Kind = (DeviceKind)Osc.Int(a, 2);
                    HasSwitch = Osc.Int(a, 3) != 0;
                    _on = Osc.Int(a, 4) != 0;
                    Active = Osc.Int(a, 5) != 0;
                    _liveSet = Osc.Int(a, 6);
                    int sets = Math.Max(0, Osc.Int(a, 7));
                    if (sets != Sets.Length) Sets = new string[sets];
                    break;
                case "sets":
                    if (id != Id) break;
                    for (int k = 2, s = Osc.Int(a, 1); k < a.Count; k++, s++) if (s >= 0 && s < Sets.Length) Sets[s] = Osc.Str(a, k);
                    break;
                case "control":
                {
                    int slot = Osc.Int(a, 2), state = Osc.Int(a, 8);
                    if (id != Id || slot < 0 || slot >= PerSet) break;
                    _controls[slot] = new Control
                    {
                        Set = Osc.Int(a, 1), Param = Osc.Int(a, 3), Kind = (ControlKind)Osc.Int(a, 4), Value = Osc.Float(a, 5),
                        Text = Osc.Str(a, 6), Name = Osc.Str(a, 7), Choices = Osc.Int(a, 9),
                        Locked = (state & 1) != 0, NoEffect = (state & 2) != 0, Automated = (state & 4) != 0,
                    };
                    if (slot == ListSlot && (_controls[slot].Kind != ControlKind.List || _controls[slot].Choices != _names.Length)) CloseList();
                    break;
                }
                case "choices":
                    if (id != Id || ListSlot < 0 || Osc.Int(a, 1) != _controls[ListSlot].Param) break;
                    for (int k = 3, c = Osc.Int(a, 2); k < a.Count; k++, c++) if (c >= 0 && c < _names.Length) _names[c] = Osc.Str(a, k);
                    break;
            }
        }

        /// <summary>Asks again for what hasn't come. Call it every frame.</summary>
        public void Update(float now)
        {
            _now = now;
            for (int i = _again.Count - 1; i >= 0; i--)
            {
                var (at, what, args) = _again[i];
                if (now < at) continue;
                _again.RemoveAt(i);
                Send(To + what, args);
            }
            if (Set != _liveSet && now >= _nextSet)
            {
                _nextSet = now + AskEvery;
                Send(To + "set", new object[] { Id, Set });
            }
            if (ListSlot >= 0 && now >= _nextNames && MissingNames())
            {
                _nextNames = now + AskEvery;
                Send(To + "choices", new object[] { Id, _controls[ListSlot].Param, ListPage * ChoicesPerPage });
            }
        }

        bool MissingNames()
        {
            for (int i = ListPage * ChoicesPerPage; i < Math.Min(_names.Length, (ListPage + 1) * ChoicesPerPage); i++) if (_names[i] == null) return true;
            return false;
        }

        // -- What the panel's buttons do ----------------------------------------

        /// <summary>The next (1) or previous (-1) track, or chain inside a rack.</summary>
        public void Step(int step) => Send(To + "step", new object[] { step });
        /// <summary>Selects a device in the row; the selected rack opens.</summary>
        public void Select(int device) => Send(To + "select", new object[] { RowId, device });
        public void BackToRack() => Select(-1);

        public void ShowSet(int set)
        {
            if (set < 0 || set >= Sets.Length || set == Set) return;
            Set = set;
            CloseList();
            _nextSet = 0f; // sent in Update
        }

        /// <summary>Turns a range, 0..1. The script ignores it if Live shows another device by now.</summary>
        public void Turn(int id, int param, float value) => Send(To + "value", new object[] { id, param, value });

        public void ToDefault(int param) => SendTwice("default", Id, param);

        public void Flip(int slot)
        {
            var c = At(slot);
            if (c.Kind == ControlKind.Switch && !c.Locked) Pick(c.Param, c.Value > 0.5f ? 0f : 1f);
        }

        public void SetOn(bool on)
        {
            _pressed[OnSwitch] = new Press { Value = on ? 1f : 0f, Until = _now + TrustSeconds };
            SendTwice("on", Id, on ? 1 : 0);
        }

        public void OpenList(int slot)
        {
            var c = At(slot);
            if (c.Kind != ControlKind.List || c.Locked || c.Choices < 1) return;
            ListSlot = slot;
            _names = new string[c.Choices];
            ListPage = Math.Max(0, Math.Min(ListPages - 1, (int)c.Value / ChoicesPerPage));
            _nextNames = 0f;
        }

        public void NextPage()
        {
            if (ListSlot < 0) return;
            ListPage = (ListPage + 1) % ListPages;
            _nextNames = 0f;
        }

        public void Choose(int choice)
        {
            if (ListSlot >= 0 && choice >= 0 && choice < _names.Length) Pick(_controls[ListSlot].Param, choice);
        }

        public void CloseList()
        {
            ListSlot = -1;
            ListPage = 0;
            _names = new string[0];
        }

        void Pick(int param, float value)
        {
            _pressed[param] = new Press { Value = value, Until = _now + TrustSeconds };
            SendTwice("value", Id, param, value);
        }

        /// <summary>UDP may drop one. Doing the same twice changes nothing.</summary>
        void SendTwice(string what, params object[] args)
        {
            // A newer press on the same control must not be undone by an older one's second message.
            _again.RemoveAll(m => m.what == what && (what == "on" || Equals(m.args[1], args[1])));
            Send(To + what, args);
            _again.Add((_now + AgainAfter, what, args));
        }
    }
}
