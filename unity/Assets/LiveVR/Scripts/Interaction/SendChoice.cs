namespace LiveVR.Interaction
{
    /// <summary>
    /// What the mixer's faders set: volume, or one of the sends. Pure logic with no Unity calls,
    /// so tools/hover-check can run it.
    ///
    /// Live allows twelve return tracks and the panel has room for four buttons, so with more
    /// than four the buttons show a page at a time.
    /// </summary>
    public sealed class SendChoice
    {
        public const int Volume = -1, PerPage = 4;

        /// <summary><see cref="Volume"/>, or the send, counted from 0.</summary>
        public int Selected { get; private set; } = Volume;
        public bool OnSend => Selected >= 0;
        /// <summary>The send on the first button.</summary>
        public int First { get; private set; }
        /// <summary>Return tracks in the set; -1 until Live has said.</summary>
        public int Count { get; private set; } = -1;
        public bool Paged => Count > PerPage;

        /// <summary>True if the faders now stand for something else.</summary>
        public bool Choose(int send)
        {
            if (send < 0 || send >= Count) send = Volume;
            if (send == Selected) return false;
            Selected = send;
            return true;
        }

        /// <summary>Shows the next four sends, and goes round. The faders stay as they are.</summary>
        public void NextPage()
        {
            First += PerPage;
            if (First >= Count) First = 0;
        }

        /// <summary>
        /// Live's number of return tracks. With one fewer, the letters may now mean other returns,
        /// so the faders go back to volume. True if they did.
        /// </summary>
        public bool SetCount(int count)
        {
            bool fewer = count < Count;
            Count = count;
            if (First >= count) First = 0;
            return fewer && Choose(Volume);
        }

        /// <summary>A for the first send, as in Live.</summary>
        public static string Letter(int send) => ((char)('A' + send)).ToString();

        /// <summary>A return track's name without the letter Live puts in front: "A-Reverb" is "Reverb".</summary>
        public static string ShortName(string name, int send)
        {
            name = (name ?? "").Trim();
            string letter = Letter(send);
            if (name == letter) return "";
            if (name.Length > 1 && name.StartsWith(letter, System.StringComparison.Ordinal) && (name[1] == '-' || name[1] == ' '))
                return name.Substring(2).TrimStart('-', ' ');
            return name;
        }

        /// <summary>"A Reverb", with the letter once.</summary>
        public static string FullName(string name, int send) => (Letter(send) + " " + ShortName(name, send)).TrimEnd();
    }
}
