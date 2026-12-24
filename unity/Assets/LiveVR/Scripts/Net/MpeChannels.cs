using System.Collections.Generic;

namespace LiveVR.Net
{
    /// <summary>
    /// Gives each sounding note a MIDI channel of its own, so each can have its own pitch bend
    /// (MPE, lower zone: channels 2 to 16; channel 1 is for the whole instrument).
    ///
    /// The channel that has been free the longest goes first: a bend also moves whatever still
    /// rings out on its channel.
    /// </summary>
    public sealed class MpeChannels
    {
        const int First = 1, Count = 15; // counted from 0, as in the MIDI bytes
        readonly LinkedList<int> _free = new LinkedList<int>();

        public MpeChannels()
        {
            for (int i = 0; i < Count; i++) _free.AddLast(First + i);
        }

        /// <summary>A channel for a new note, or -1 if all 15 are sounding.</summary>
        public int Take()
        {
            if (_free.Count == 0) return -1;
            int channel = _free.First.Value;
            _free.RemoveFirst();
            return channel;
        }

        /// <summary>The note on this channel has ended.</summary>
        public void Release(int channel) => _free.AddLast(channel);
    }
}
