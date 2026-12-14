/********************************************************************++
Copyright (c) Microsoft Corporation.  All rights reserved.
--********************************************************************/

using System;
using System.Text;
using Wcwidth;

namespace Microsoft.PowerShell
{
    public partial class PSConsoleReadLine
    {
        private void WriteBlankLines(int count)
        {
            _console.BlankRestOfLine();
            for (int i = 1; i < count; i++)
            {
                _console.Write("\n");
                _console.BlankRestOfLine();
            }
        }

        private void WriteBlankLines(int top, int count)
        {
            var savedCursorLeft = _console.CursorLeft;
            var savedCursorTop = _console.CursorTop;

            _console.SetCursorPosition(left: 0, top);
            WriteBlankLines(count);
            _console.SetCursorPosition(savedCursorLeft, savedCursorTop);
        }

        private void WriteBlankRestOfLine(int left, int top)
        {
            var savedCursorLeft = _console.CursorLeft;
            var savedCursorTop = _console.CursorTop;

            _console.SetCursorPosition(left, top);
            _console.BlankRestOfLine();
            _console.SetCursorPosition(savedCursorLeft, savedCursorTop);
        }

        private static string Spaces(int cnt)
        {
            return cnt < _spaces.Length
                ? (_spaces[cnt] ?? (_spaces[cnt] = new string(' ', cnt)))
                : new string(' ', cnt);
        }

        internal static int LengthInBufferCells(string str)
        {
            return LengthInBufferCells(str, 0, str.Length);
        }

        internal static int LengthInBufferCells(string str, int start, int end)
        {
            var sum = 0;
            for (var i = start; i < end; i++)
            {
                var c = str[i];
                if (c == 0x1b && (i+1) < end && str[i+1] == '[')
                {
                    // Simple escape sequence skipping
                    i += 2;
                    while (i < end && str[i] != 'm')
                        i++;

                    continue;
                }
                sum += LengthInBufferCells(str, i, end, out int charCount);
                i += charCount - 1;
            }
            return sum;
        }

        internal static int LengthInBufferCells(StringBuilder sb, int start, int end)
        {
            var sum = 0;
            for (var i = start; i < end; i++)
            {
                var c = sb[i];
                if (c == 0x1b && (i + 1) < end && sb[i + 1] == '[')
                {
                    // Simple escape sequence skipping
                    i += 2;
                    while (i < end && sb[i] != 'm')
                        i++;

                    continue;
                }
                sum += LengthInBufferCells(sb, i, end, out int charCount);
                i += charCount - 1;
            }
            return sum;
        }

        private const char EmojiVariationSelector = '\uFE0F';

        /// <summary>
        /// Get the number of buffer cells taken by the character that starts at <paramref name="index"/>.
        /// A surrogate pair is one character and is measured as a whole.
        /// </summary>
        /// <param name="str">The text.</param>
        /// <param name="index">The index where the character starts.</param>
        /// <param name="end">The exclusive end of the text to look at.</param>
        /// <param name="charCount">The number of UTF-16 code units that were measured.</param>
        internal static int LengthInBufferCells(string str, int index, int end, out int charCount)
        {
            char c = str[index];
            int cells;

            if (char.IsHighSurrogate(c) && index + 1 < end && char.IsLowSurrogate(str[index + 1]))
            {
                charCount = 2;
                cells = LengthInBufferCells(char.ConvertToUtf32(c, str[index + 1]));
            }
            else
            {
                charCount = 1;
                cells = LengthInBufferCells(c);
            }

            if (cells == 2 && c >= 256 && index + charCount < end && str[index + charCount] == EmojiVariationSelector)
            {
                // The variation selector-16 requests the emoji presentation for the character it follows,
                // which makes no difference to a character that is already wide. So, they are measured
                // together and the selector takes no extra cell.
                charCount++;
            }

            return cells;
        }

        /// <inheritdoc cref="LengthInBufferCells(string, int, int, out int)"/>
        internal static int LengthInBufferCells(StringBuilder sb, int index, int end, out int charCount)
        {
            char c = sb[index];
            int cells;

            if (char.IsHighSurrogate(c) && index + 1 < end && char.IsLowSurrogate(sb[index + 1]))
            {
                charCount = 2;
                cells = LengthInBufferCells(char.ConvertToUtf32(c, sb[index + 1]));
            }
            else
            {
                charCount = 1;
                cells = LengthInBufferCells(c);
            }

            if (cells == 2 && c >= 256 && index + charCount < end && sb[index + charCount] == EmojiVariationSelector)
            {
                // The variation selector-16 requests the emoji presentation for the character it follows,
                // which makes no difference to a character that is already wide. So, they are measured
                // together and the selector takes no extra cell.
                charCount++;
            }

            return cells;
        }

        internal static int LengthInBufferCells(char c)
        {
            if (c < 256)
            {
                // We render ^C for Ctrl+C, so return 2 for control characters
                return Char.IsControl(c) ? 2 : 1;
            }

            if (char.IsSurrogate(c))
            {
                // A surrogate that is not part of a surrogate pair is rendered as the replacement character.
                return 1;
            }

            return LengthInBufferCells((int)c);
        }

        private static int LengthInBufferCells(int codePoint)
        {
            // 'Wcwidth' derives the width from the East Asian Width property of the Unicode Character Database:
            // 2 for the wide and fullwidth characters, which include the emoji that are presented as emoji by default.
            int width = UnicodeCalculator.GetWidth(codePoint);
            if (width == 2)
            {
                return 2;
            }

            if (width == 0 && IsWideCombiningMark(codePoint))
            {
                return 2;
            }

            // We don't combine characters yet, so a zero-width character such as a combining mark, a variation
            // selector or a zero-width joiner still takes 1 cell, which is how conhost lays out such characters.
            return 1;
        }

        /// <summary>
        /// Check for the few combining marks of the CJK scripts that are East Asian Wide.
        /// 'Wcwidth' reports them as zero-width, but a console that doesn't combine characters renders them in 2 cells.
        /// </summary>
        private static bool IsWideCombiningMark(int codePoint)
        {
            // U+302A..U+302F: ideographic and Hangul tone marks.
            // U+3099..U+309A: combining Katakana-Hiragana voiced and semi-voiced sound marks.
            return codePoint is (>= 0x302A and <= 0x302F) or 0x3099 or 0x309A;
        }

        private static string SubstringByCells(string text, int countOfCells)
        {
            return SubstringByCells(text, 0, countOfCells);
        }

        private static string SubstringByCells(string text, int start, int countOfCells)
        {
            int length = SubstringLengthByCells(text, start, countOfCells);
            return length == 0 ? string.Empty : text.Substring(start, length);
        }

        private static int SubstringLengthByCells(string text, int countOfCells)
        {
            return SubstringLengthByCells(text, 0, countOfCells);
        }

        private static int SubstringLengthByCells(string text, int start, int countOfCells)
        {
            int cellLength = 0;
            int charLength = 0;

            for (int i = start; i < text.Length; i = start + charLength)
            {
                cellLength += LengthInBufferCells(text, i, text.Length, out int charCount);

                if (cellLength > countOfCells)
                {
                    return charLength;
                }

                charLength += charCount;

                if (cellLength == countOfCells)
                {
                    return charLength;
                }
            }

            return charLength;
        }

        private static int SubstringLengthByCellsFromEnd(string text, int countOfCells)
        {
            return SubstringLengthByCellsFromEnd(text, text.Length - 1, countOfCells);
        }

        private static int SubstringLengthByCellsFromEnd(string text, int start, int countOfCells)
        {
            int cellLength = 0;
            int charLength = 0;

            for (int i = start; i >= 0; i--)
            {
                // Step back to the start of a surrogate pair, so that it's measured as a whole.
                int charStart = i > 0 && char.IsLowSurrogate(text[i]) && char.IsHighSurrogate(text[i - 1]) ? i - 1 : i;
                cellLength += LengthInBufferCells(text, charStart, i + 1, out int charCount);

                if (cellLength > countOfCells)
                {
                    return charLength;
                }

                charLength += charCount;
                i = charStart;

                if (cellLength == countOfCells)
                {
                    return charLength;
                }
            }

            return charLength;
        }

        private static (int newStart, int newEnd) TrimSubstringInPlace(string text, int start, int end)
        {
            int newStart = start;
            int newEnd = end;

            for (; newStart <= end; newStart++)
            {
                if (!char.IsWhiteSpace(text[newStart]))
                {
                    break;
                }
            }

            for (; newEnd > newStart; newEnd--)
            {
                if (!char.IsWhiteSpace(text[newEnd]))
                {
                    break;
                }
            }

            // Return the new start/end after triming, or (-1, -1) if the substring only consists of whitespaces.
            return newStart > newEnd ? (-1, -1) : (newStart, newEnd);
        }
    }
}
