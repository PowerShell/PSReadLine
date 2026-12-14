using System.Text;
using Microsoft.PowerShell;
using Xunit;

namespace Test
{
    public partial class ReadLine
    {
        // 'a', an emoji encoded as a surrogate pair, 'e' with a combining acute accent, and 'b'.
        private const string TextElements = "a\U0001F600e\u0301b";

        private static void AssertCursorOffsetIs(int expected)
        {
            PSConsoleReadLine.GetBufferState(out var unused, out int cursor);
            Assert.Equal(expected, cursor);
        }

        [Theory]
        [InlineData("abc", 0, 1)]
        [InlineData("abc", 2, 3)]
        [InlineData("abc", 3, 3)]                                               // Already at the end.
        [InlineData("a\U0001F600b", 1, 3)]                                     // Surrogate pair.
        [InlineData("e\u0301x", 0, 2)]                                          // Base character with a combining mark.
        [InlineData("\u2764\uFE0Fx", 0, 2)]                                     // Emoji with a variation selector.
        [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467!", 0, 8)]    // Emoji ZWJ sequence.
        [InlineData("\U0001F44D\U0001F3FD!", 0, 4)]                           // Emoji with a skin tone modifier.
        [InlineData("\U0001F1FA\U0001F1F8\U0001F1E9\U0001F1EA", 0, 4)]     // Two flags, each made of 2 regional indicators.
        [InlineData("\U0001F1FA\U0001F1F8\U0001F1E9\U0001F1EA", 4, 8)]
        [InlineData("\u1100\u1161\u11A8x", 0, 3)]                               // Hangul syllable made of conjoining jamo.
        [InlineData("\u4E2D\u6587", 0, 1)]                                      // CJK ideographs don't combine.
        [InlineData("a\u000Ab", 0, 1)]
        public void NextTextElement(string text, int position, int expected)
        {
            Assert.Equal(expected, new StringBuilder(text).NextTextElement(position));
        }

        [Theory]
        [InlineData("abc", 3, 2)]
        [InlineData("abc", 1, 0)]
        [InlineData("abc", 0, 0)]                                               // Already at the start.
        [InlineData("a\U0001F600b", 3, 1)]                                     // Surrogate pair.
        [InlineData("a\U0001F600b", 4, 3)]
        [InlineData("e\u0301x", 2, 0)]                                          // Base character with a combining mark.
        [InlineData("e\u0301x", 3, 2)]
        [InlineData("xe\u0301", 3, 1)]
        [InlineData("\u2764\uFE0Fx", 2, 0)]                                     // Emoji with a variation selector.
        [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467!", 8, 0)]    // Emoji ZWJ sequence.
        [InlineData("\U0001F468\u200D\U0001F469\u200D\U0001F467!", 9, 8)]
        [InlineData("\U0001F1FA\U0001F1F8\U0001F1E9\U0001F1EA", 8, 4)]     // Two flags, each made of 2 regional indicators.
        [InlineData("\U0001F1FA\U0001F1F8\U0001F1E9\U0001F1EA", 4, 0)]
        [InlineData("\u4E2D\u6587", 2, 1)]                                      // CJK ideographs don't combine.
        [InlineData("a\u000Ab", 2, 1)]
        public void PreviousTextElement(string text, int position, int expected)
        {
            Assert.Equal(expected, new StringBuilder(text).PreviousTextElement(position));
        }

        [Fact]
        public void LongTextElement()
        {
            // A text element that is longer than the window we look at without allocating a string.
            var buffer = new StringBuilder("xe").Append('\u0301', 100).Append('y');

            Assert.Equal(102, buffer.NextTextElement(1));
            Assert.Equal(1, buffer.PreviousTextElement(102));
            Assert.Equal(102, buffer.PreviousTextElement(103));
        }

        [SkippableFact]
        public void ForwardCharAndBackwardCharMoveByTextElement()
        {
            TestSetup(KeyMode.Cmd);

            Test(TextElements, Keys(
                CheckThat(() => PSConsoleReadLine.Insert(TextElements)),
                CheckThat(() => AssertCursorOffsetIs(6)),
                _.LeftArrow, CheckThat(() => AssertCursorOffsetIs(5)),
                _.LeftArrow, CheckThat(() => AssertCursorOffsetIs(3)),
                _.LeftArrow, CheckThat(() => AssertCursorOffsetIs(1)),
                _.LeftArrow, CheckThat(() => AssertCursorOffsetIs(0)),
                _.LeftArrow, CheckThat(() => AssertCursorOffsetIs(0)),
                _.RightArrow, CheckThat(() => AssertCursorOffsetIs(1)),
                _.RightArrow, CheckThat(() => AssertCursorOffsetIs(3)),
                _.RightArrow, CheckThat(() => AssertCursorOffsetIs(5)),
                _.RightArrow, CheckThat(() => AssertCursorOffsetIs(6))));
        }

        [SkippableFact]
        public void ForwardCharAndBackwardCharWithArgumentMoveByTextElement()
        {
            TestSetup(KeyMode.Emacs);

            Test(TextElements, Keys(
                CheckThat(() => PSConsoleReadLine.Insert(TextElements)),
                _.Alt_2, _.LeftArrow, CheckThat(() => AssertCursorOffsetIs(3)),
                _.Alt_2, _.LeftArrow, CheckThat(() => AssertCursorOffsetIs(0)),
                _.Alt_3, _.RightArrow, CheckThat(() => AssertCursorOffsetIs(5)),
                _.Alt_3, _.RightArrow, CheckThat(() => AssertCursorOffsetIs(6))));
        }

        [SkippableFact]
        public void BackwardDeleteCharDeletesTextElement()
        {
            TestSetup(KeyMode.Cmd);

            // Delete the 'e' together with its combining mark, and then the surrogate pair as a whole.
            Test("ab", Keys(
                CheckThat(() => PSConsoleReadLine.Insert(TextElements)),
                _.LeftArrow,
                _.Backspace, CheckThat(() => AssertLineIs("a\U0001F600b")),
                _.Backspace, CheckThat(() => AssertLineIs("ab")),
                CheckThat(() => AssertCursorOffsetIs(1))));

            // An emoji ZWJ sequence is deleted as a whole.
            Test("a", Keys(
                CheckThat(() => PSConsoleReadLine.Insert("a\U0001F468\u200D\U0001F469\u200D\U0001F467")),
                _.Backspace));

            // Undo brings back the whole text element.
            Test(TextElements, Keys(
                CheckThat(() => PSConsoleReadLine.Insert(TextElements)),
                _.LeftArrow, _.Backspace, _.Ctrl_z));
        }

        [SkippableFact]
        public void DeleteCharDeletesTextElement()
        {
            TestSetup(KeyMode.Cmd);

            Test("ab", Keys(
                CheckThat(() => PSConsoleReadLine.Insert(TextElements)),
                _.Home, _.RightArrow,
                _.Delete, CheckThat(() => AssertLineIs("ae\u0301b")),
                _.Delete, CheckThat(() => AssertLineIs("ab")),
                CheckThat(() => AssertCursorOffsetIs(1))));
        }

        [SkippableFact]
        public void SelectCharSelectsTextElement()
        {
            TestSetup(KeyMode.Cmd);

            // Typing replaces the selection, which is the whole text element.
            Test("a\U0001F600xb", Keys(
                CheckThat(() => PSConsoleReadLine.Insert(TextElements)),
                _.LeftArrow, _.Shift_LeftArrow, 'x'));

            Test("axe\u0301b", Keys(
                CheckThat(() => PSConsoleReadLine.Insert(TextElements)),
                _.Home, _.RightArrow, _.Shift_RightArrow, 'x'));
        }
    }
}
