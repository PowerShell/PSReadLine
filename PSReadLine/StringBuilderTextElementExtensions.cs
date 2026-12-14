/********************************************************************++
Copyright (c) Microsoft Corporation.  All rights reserved.
--********************************************************************/

using System;
using System.Globalization;
using System.Text;

namespace Microsoft.PowerShell
{
    internal static class StringBuilderTextElementExtensions
    {
        /// <summary>
        /// No character below U+0300 (the first combining mark) joins with its neighbor to form a text element.
        /// This keeps the ASCII and Latin-1 text off the slower path.
        /// </summary>
        private const char FirstCombiningMark = '\u0300';

        /// <summary>
        /// The number of characters we look at without allocating a string.
        /// It's large enough for practically every text element.
        /// </summary>
        private const int WindowSize = 32;

        /// <summary>
        /// Returns the position right after the text element (grapheme cluster) that starts at the
        /// specified position, such as a surrogate pair, a base character with its combining marks,
        /// or an emoji sequence.
        /// </summary>
        /// <param name="buffer"></param>
        /// <param name="i">The position where the text element starts.</param>
        /// <returns>The position of the next text element, or the length of the buffer.</returns>
        public static int NextTextElement(this StringBuilder buffer, int i)
        {
            int length = buffer.Length;
            if (i >= length)
            {
                return length;
            }

            if (buffer[i] < FirstCombiningMark && (i + 1 == length || buffer[i + 1] < FirstCombiningMark))
            {
                return i + 1;
            }

            Span<char> window = stackalloc char[WindowSize];
            int count = Math.Min(length - i, WindowSize);
            buffer.CopyTo(i, window, count);

            int elementLength = StringInfo.GetNextTextElementLength(window.Slice(0, count));
            if (elementLength == count && i + count < length)
            {
                // The text element may continue beyond the window.
                elementLength = StringInfo.GetNextTextElementLength(buffer.ToString(i, length - i));
            }

            return i + elementLength;
        }

        /// <summary>
        /// Returns the position where the text element (grapheme cluster) that precedes the specified position starts.
        /// </summary>
        /// <param name="buffer"></param>
        /// <param name="i">The position right after the text element.</param>
        /// <returns>The position of the previous text element, or 0.</returns>
        public static int PreviousTextElement(this StringBuilder buffer, int i)
        {
            if (i <= 0)
            {
                return 0;
            }

            // Text elements can only be enumerated forward. So, we go back to a position that
            // is known to be the start of a text element, and then walk forward from there.
            int start = i - 1;
            while (start > 0 && !(buffer[start] < FirstCombiningMark && buffer[start - 1] < FirstCombiningMark))
            {
                start--;
            }

            if (start == i - 1)
            {
                return start;
            }

            int count = i - start;
            Span<char> window = count <= WindowSize ? stackalloc char[WindowSize] : new char[count];
            buffer.CopyTo(start, window, count);
            ReadOnlySpan<char> text = window.Slice(0, count);

            int previous = 0;
            for (int offset = 0; offset < count;)
            {
                previous = offset;
                offset += StringInfo.GetNextTextElementLength(text.Slice(offset));
            }

            return start + previous;
        }
    }
}
