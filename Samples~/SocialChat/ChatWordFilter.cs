namespace Cuvara.UIToolkit.Samples.SocialChat
{
    using System;
    using System.Collections.Generic;
    using System.Text;

    /// <summary>
    /// Masks banned words with <see cref="ChatLimits.MaskChar"/>, keeping the text the same length.
    /// </summary>
    /// <remarks>
    /// <para>Case-insensitive substring match against a small local word list. Same length in and out
    /// means a filtered message never grows past <see cref="ChatLimits.MaxMessageLength"/>.</para>
    ///
    /// <para>This is the sample's stand-in. In a real game the authoritative filter runs on the
    /// server, and a client filter only masks text before it is shown.</para>
    /// </remarks>
    public sealed class ChatWordFilter
    {
        private readonly string[] words;

        public ChatWordFilter(IEnumerable<string> bannedWords)
        {
            var list = new List<string>();

            if (bannedWords != null)
            {
                foreach (var word in bannedWords)
                {
                    if (!string.IsNullOrWhiteSpace(word)) list.Add(word.Trim());
                }
            }

            this.words = list.ToArray();
        }

        /// <summary>Returns the text with every banned word masked, and whether anything was masked.</summary>
        public string Mask(string text, out bool changed)
        {
            changed = false;

            if (string.IsNullOrEmpty(text) || this.words.Length == 0) return text ?? string.Empty;

            StringBuilder builder = null;

            foreach (var word in this.words)
            {
                var from = 0;

                while (from < text.Length)
                {
                    var at = text.IndexOf(word, from, StringComparison.OrdinalIgnoreCase);
                    if (at < 0) break;

                    builder ??= new StringBuilder(text);
                    builder.Remove(at, word.Length).Insert(at, new string(ChatLimits.MaskChar, word.Length));

                    // Re-read from the builder so a later word sees the masks already written.
                    text    = builder.ToString();
                    changed = true;
                    from    = at + word.Length;
                }
            }

            return text;
        }
    }
}
