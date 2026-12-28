using System;
using System.Collections.Generic;

// The logic of the editing actions: pure C# with no Unity calls, so tools/edit-check can run it
// against made-up presses. Times are in seconds.
namespace LiveVR.Interaction
{
    public enum EditAction { None, Duplicate, Quantize, Delete }

    /// <summary>What Live answered. The numbers are those in remote_script/LiveVR/edits.py.</summary>
    public enum EditAnswer { Silence = -1, Refused = 0, Done = 1, Changed = 2, Nothing = 3 }

    /// <summary>
    /// A clip or a whole scene, by its place in the set (not in the window) and its name, so that
    /// Live can tell when something else is there by the time the message arrives.
    /// </summary>
    public readonly struct EditTarget : IEquatable<EditTarget>
    {
        public readonly int Track; // -1: the scene
        public readonly int Scene;
        public readonly string Name;

        public EditTarget(int track, int scene, string name)
        {
            Track = track;
            Scene = scene;
            Name = name ?? "";
        }

        public bool IsScene => Track < 0;
        public bool Equals(EditTarget o) => Track == o.Track && Scene == o.Scene && Name == o.Name;
        public override bool Equals(object o) => o is EditTarget t && Equals(t);
        public override int GetHashCode() => (Track * 397 ^ Scene) * 397 ^ (Name ?? "").GetHashCode();
    }

    /// <summary>
    /// Which action is lit, and what a press then does. An action works once: after it, presses
    /// launch clips again. Delete needs a hold, a longer one for a scene.
    /// </summary>
    public sealed class EditTool
    {
        public const float ClipHold = 0.5f, SceneHold = 1f;
        /// <summary>The action goes out when the hand has been away this long.</summary>
        public const float AwayFor = 10f;

        float _since, _nearAt;

        public EditAction Armed { get; private set; }
        /// <summary>What a finger holds to delete.</summary>
        public EditTarget? Held { get; private set; }
        /// <summary>0..1 of that hold.</summary>
        public float Fill { get; private set; }

        /// <summary>Lights an action. The one that is lit goes out.</summary>
        public void Toggle(EditAction action, float now)
        {
            bool off = Armed == action;
            Disarm();
            if (off) return;
            Armed = action;
            _nearAt = now;
        }

        public void Disarm()
        {
            Armed = EditAction.None;
            Held = null;
            Fill = 0f;
        }

        /// <summary>A finger pressed something the lit action can act on. True: do it now. For Delete the hold begins.</summary>
        public bool Press(EditTarget target, float now)
        {
            if (Armed == EditAction.None || Held != null) return false; // the other hand holds something already
            _nearAt = now;
            if (Armed != EditAction.Delete)
            {
                Disarm();
                return true;
            }
            Held = target;
            Fill = 0f;
            _since = now;
            return false;
        }

        /// <summary>The finger let go, or what it held is no longer there. True: that was too early, and nothing happens.</summary>
        public bool Release()
        {
            bool early = Held != null;
            Held = null;
            Fill = 0f;
            return early;
        }

        /// <summary>Call every frame. True once, when <paramref name="done"/> has been held long enough to delete.</summary>
        public bool Step(float now, bool handNear, out EditTarget done)
        {
            done = default;
            if (Armed == EditAction.None) return false;
            if (handNear || Held != null) _nearAt = now;
            else if (now - _nearAt >= AwayFor) Disarm();
            if (Held == null) return false;
            Fill = Math.Min(1f, (now - _since) / (Held.Value.IsScene ? SceneHold : ClipHold));
            if (Fill < 1f) return false;
            done = Held.Value;
            Disarm();
            return true;
        }
    }

    /// <summary>
    /// Questions to Live that need an answer. UDP may lose a message, so it asks again until it hears
    /// something; the script does each number only once, so that can't make two copies.
    /// </summary>
    public sealed class EditRequests
    {
        public const float AskAgainAfter = 0.35f, GiveUpAfter = 3f;

        sealed class Request
        {
            public int Number;
            public float AskAt, Until;
            public Action<int> Send;
            public Action<EditAnswer, int> Done;
        }

        readonly List<Request> _waiting = new List<Request>();
        int _last;

        /// <param name="first">Another one each time the app starts: the script still knows the last answers.</param>
        public EditRequests(int first) => _last = first;

        public void Ask(float now, Action<int> send, Action<EditAnswer, int> done)
        {
            _last = _last == int.MaxValue ? 1 : _last + 1;
            _waiting.Add(new Request { Number = _last, AskAt = now + AskAgainAfter, Until = now + GiveUpAfter, Send = send, Done = done });
            send(_last);
        }

        public void Answer(int number, int answer, int value)
        {
            int i = _waiting.FindIndex(r => r.Number == number);
            if (i < 0) return; // the answer to an earlier try
            var request = _waiting[i];
            _waiting.RemoveAt(i);
            request.Done(answer >= 0 && answer <= 3 ? (EditAnswer)answer : EditAnswer.Refused, value);
        }

        /// <summary>Call every frame.</summary>
        public void Step(float now)
        {
            for (int i = _waiting.Count - 1; i >= 0; i--)
            {
                var request = _waiting[i];
                if (now >= request.Until)
                {
                    _waiting.RemoveAt(i);
                    request.Done(EditAnswer.Silence, 0);
                }
                else if (now >= request.AskAt)
                {
                    request.AskAt = now + AskAgainAfter;
                    request.Send(request.Number);
                }
            }
        }
    }
}
