using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using LiveVR.Interaction;
using LiveVR.UI;
using UnityEngine;

namespace LiveVR.Panels
{
    /// <summary>
    /// Saves how the panels of a workspace are arranged and brings an arrangement back: where they
    /// are, which ones the dock hides, the mixer's pin, whether the transport bar is open, and the
    /// dock's own place. Perform and Produce have three layouts each. Which button does what is up
    /// to <see cref="LayoutBook"/>.
    ///
    /// What the user sees goes on being remembered as before, saved as a layout or not.
    /// </summary>
    public sealed class PanelLayouts
    {
        /// <summary>Saving this far from the last front, the user sits elsewhere and hasn't recentered, meters.</summary>
        const float SameSeat = 0.75f;

        readonly Func<IEnumerable<GlassPanel>> _panels;
        readonly Func<DockPanel> _dock;
        readonly LayoutBook[] _books = new LayoutBook[2];
        WorkspaceKind _workspace;
        bool _ready;
        int _recenters = PanelPlacement.Recenters;
        int _undoTurn = -1;       // the undo that also takes back something here
        PanelLayout _shownBefore; // for that undo: what the dock hid and what was open; null if that didn't change

        /// <summary>What the user sees now; null while panels are still finding their places.</summary>
        public PanelLayout Now { get; private set; }
        public LayoutBook Book => _books[(int)_workspace] ??= ReadBook(_workspace);

        public PanelLayouts(Func<IEnumerable<GlassPanel>> panels, Func<DockPanel> dock)
        {
            _panels = panels;
            _dock = dock;
        }

        /// <summary>Call every frame.</summary>
        /// <param name="workspace">The one whose panels are up.</param>
        /// <param name="ready">They aren't being swapped for another workspace's.</param>
        public void Step(WorkspaceKind workspace, bool ready)
        {
            if (_workspace != workspace) Book.Saving = false;
            _workspace = workspace;
            _ready = ready && _panels().All(p => p.Placement != null && p.Placement.IsPlaced);
            if (!_ready) Now = null;
            if (!_ready || _recenters == PanelPlacement.Recenters) return;
            _recenters = PanelPlacement.Recenters;
            Look();
            Book.Recentered(Now);
            Write();
            _undoTurn = PanelPlacement.UndoTurn;
            _shownBefore = null;
        }

        /// <summary>Brings <see cref="Now"/> up to date.</summary>
        public void Look() => Now = _ready ? Capture(PanelPlacement.Front ?? Guess()) : null;

        public void PressSave()
        {
            Book.Saving = !Book.Saving;
        }

        public void Press(int i)
        {
            if (!_ready) return;
            var book = Book;
            if (book.Saving || book[i] == null) SettleFront();
            else if (PanelPlacement.Front == null) PanelPlacement.SetFront(Guess());
            Look();
            var before = Now;
            var did = book.Press(i, before, out bool lost);
            if (did == LayoutBook.Did.Nothing)
            {
                Write();
                return;
            }
            if (lost) PanelPlacement.OfferUndo(places: did == LayoutBook.Did.Load);
            else PanelPlacement.ForgetUndo();
            _undoTurn = lost ? PanelPlacement.UndoTurn : -1;
            _shownBefore = did == LayoutBook.Did.Load ? before : null;
            if (did == LayoutBook.Did.Load) Arrange(book[i], move: () => MoveTo(book[i]));
            Write();
            Look();
        }

        /// <summary>Takes back the last recenter, or the last press that lost something.</summary>
        public void Undo()
        {
            bool mine = _undoTurn == PanelPlacement.UndoTurn;
            if (mine && _shownBefore != null) Arrange(_shownBefore, move: PanelPlacement.Undo);
            else PanelPlacement.Undo();
            if (mine)
            {
                Book.Undo();
                Write();
            }
            _undoTurn = -1;
            _shownBefore = null;
            Look();
        }

        // -- The panels --------------------------------------------------------

        static string IdOf(GlassPanel p) => p.Placement.panelId;

        PanelLayout Capture(Front front)
        {
            var layout = new PanelLayout();
            foreach (var p in _panels())
            {
                var here = p.Placement.Here;
                var (at, turn) = front.FromRoom(Num(here.position), Num(here.rotation));
                layout.Spots.Add(new PanelSpot { Id = IdOf(p), At = at, Turn = turn, Width = p.Placement.size.x, Depth = p.Glass.transform.localScale.z, Shown = p.Shown, Open = p.Opened });
            }
            return layout;
        }

        /// <summary>
        /// Panels that go into the dock leave from where they are, and those that come out grow into
        /// their new place. So first hide, then move, then show.
        /// </summary>
        void Arrange(PanelLayout to, Action move)
        {
            var spots = new Dictionary<GlassPanel, PanelSpot>();
            foreach (var p in _panels())
                foreach (var s in to.Spots)
                    if (s.Id == IdOf(p)) spots[p] = s;
            var dock = _dock();
            if (dock != null) foreach (var (p, s) in spots.Select(q => (q.Key, q.Value))) if (!s.Shown) dock.Show(p, false);
            move();
            foreach (var (p, s) in spots.Select(q => (q.Key, q.Value))) p.SetOpened(s.Open);
            if (dock != null) foreach (var (p, s) in spots.Select(q => (q.Key, q.Value))) if (s.Shown) dock.Show(p, true);
        }

        void MoveTo(PanelLayout to)
        {
            var front = PanelPlacement.Front.Value;
            foreach (var p in _panels())
                foreach (var s in to.Spots)
                {
                    if (s.Id != IdOf(p) || p.Placement.IsGrabbed) continue;
                    var (at, turn) = front.ToRoom(s.AtFor(p.Placement.size.x), s.Turn);
                    p.Placement.GoTo(new Pose(new Vector3(at.X, at.Y, at.Z), new Quaternion(turn.X, turn.Y, turn.Z, turn.W)));
                }
        }

        // -- The front ---------------------------------------------------------

        static Front Guess(IEnumerable<GlassPanel> panels)
        {
            var head = Camera.main.transform;
            var ahead = head.forward;
            return Interaction.Front.Guess(Num(head.position), Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg,
                panels.Where(p => p.Shown).Select(p => Num(p.Placement.Here.position)));
        }

        Front Guess() => Guess(_panels());

        /// <summary>Before saving: someone who has carried their panels to another seat has a new front.</summary>
        void SettleFront()
        {
            var front = PanelPlacement.Front;
            if (front == null || front.Value.FloorDistance(Num(Camera.main.transform.position)) > SameSeat) PanelPlacement.SetFront(Guess());
        }

        static System.Numerics.Vector3 Num(Vector3 v) => new System.Numerics.Vector3(v.x, v.y, v.z);
        static System.Numerics.Quaternion Num(Quaternion q) => new System.Numerics.Quaternion(q.x, q.y, q.z, q.w);

        // -- Remembered --------------------------------------------------------

        static string Key(WorkspaceKind kind, string what) => $"LiveVR.Layout.{(kind == WorkspaceKind.Perform ? "perform" : "produce")}.{what}";

        static LayoutBook ReadBook(WorkspaceKind kind)
        {
            var book = new LayoutBook();
            for (int i = 0; i < LayoutBook.Count; i++) book.Load(i, PanelLayout.Parse(PlayerPrefs.GetString(Key(kind, (i + 1).ToString()), "")));
            if (int.TryParse(PlayerPrefs.GetString(Key(kind, "current"), ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out int current)) book.LoadCurrent(current - 1);
            return book;
        }

        void Write()
        {
            for (int i = 0; i < LayoutBook.Count; i++) PlayerPrefs.SetString(Key(_workspace, (i + 1).ToString()), Book[i]?.ToString() ?? "");
            PlayerPrefs.SetString(Key(_workspace, "current"), (Book.Current + 1).ToString(CultureInfo.InvariantCulture));
            PlayerPrefs.Save();
        }
    }
}
