using System;
using Unity.Scripting.LifecycleManagement;

namespace LiveVR
{
    /// <summary>
    /// The two workspaces from the spec. Perform is for playing live: large targets and
    /// editing actions locked (delete, duplicate, quantize, clip length; WSP-2). Produce is
    /// for building tracks: denser panels and editing tools, such as the step sequencer.
    ///
    /// Panels read <see cref="EditingLocked"/> before offering an editing action, and the
    /// Remote Script refuses editing commands in Perform too, so a lock can't be skipped.
    /// The app starts in the one picked on the LiveVRApp component; the palm menu switches it.
    /// </summary>
    public enum WorkspaceKind { Perform, Produce }

    [AutoStaticsCleanup]
    public static partial class Workspace
    {
        static WorkspaceKind _current = WorkspaceKind.Perform;

        public static WorkspaceKind Current
        {
            get => _current;
            set
            {
                if (_current == value) return;
                _current = value;
                Changed?.Invoke(value);
            }
        }

        public static bool EditingLocked => _current == WorkspaceKind.Perform;
        public static string Id => _current == WorkspaceKind.Perform ? "perform" : "produce";

        public static event Action<WorkspaceKind> Changed;

        /// <summary>Spec sizes per workspace, meters.</summary>
        public struct Sizes
        {
            public float ClipW, ClipD, ClipGap, Button, LabelCap;
        }

        public static Sizes For(WorkspaceKind kind) => kind == WorkspaceKind.Perform
            ? new Sizes { ClipW = 0.036f, ClipD = 0.028f, ClipGap = 0.008f, Button = 0.018f, LabelCap = 0.005f }
            : new Sizes { ClipW = 0.028f, ClipD = 0.022f, ClipGap = 0.006f, Button = 0.016f, LabelCap = 0.004f };
    }
}
