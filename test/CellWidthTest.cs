using System.Text;
using Microsoft.PowerShell;
using Xunit;

namespace Test
{
    public partial class ReadLine
    {
        [Theory]
        [InlineData("abc", 3)]
        [InlineData("\u4E2D\u6587", 4)]            // CJK ideographs.
        [InlineData("\u2728", 2)]                  // U+2728 SPARKLES, a wide emoji in the BMP.
        [InlineData("\u274C ", 3)]                 // U+274C CROSS MARK followed by a space.
        [InlineData("\u231A\u2B50\u26A1", 6)]      // More emoji in the BMP that are presented as emoji by default.
        [InlineData("\u2764", 1)]                  // U+2764 HEAVY BLACK HEART is presented as text by default.
        [InlineData("\U0001F600", 2)]              // Emoji encoded as a surrogate pair.
        [InlineData("\U00020000", 2)]              // CJK ideograph outside of the BMP.
        [InlineData("\U000F015A", 1)]              // Private use character outside of the BMP.
        [InlineData("\U0001D400", 1)]              // U+1D400 MATHEMATICAL BOLD CAPITAL A, narrow and outside of the BMP.
        [InlineData("a\U0001D400b\U0001F600c", 6)]
        [InlineData("\u304B\u3099", 4)]            // Hiragana KA followed by the wide combining voiced sound mark.
        [InlineData("e\u0301", 2)]                 // A combining mark still takes a cell.
        [InlineData("\u2764\uFE0F", 2)]            // ... and so does a variation selector after a narrow character.
        [InlineData("\u2B50\uFE0F", 2)]            // A variation selector after a wide character takes no extra cell.
        [InlineData("\u2B50\uFE0Fx\uFE0F", 4)]
        [InlineData("\u0003", 2)]                  // Control character rendered as ^C.
        [InlineData("\x1b[91m\u2728a\x1b[0m", 3)]  // Escape sequences take no cell.
        public void LengthInBufferCells_String(string text, int expectedCells)
        {
            Assert.Equal(expectedCells, PSConsoleReadLine.LengthInBufferCells(text));

            // The 'StringBuilder' overload must agree, including when the text doesn't start at index 0.
            var sb = new StringBuilder("ab").Append(text);
            Assert.Equal(expectedCells, PSConsoleReadLine.LengthInBufferCells(sb, 2, sb.Length));
        }

        [Theory]
        [InlineData("a\u2728", 0, 1, 1)]
        [InlineData("a\u2728", 1, 1, 2)]
        [InlineData("a\U0001F600b", 1, 2, 2)]      // A surrogate pair is measured as a whole ...
        [InlineData("a\U0001F600b", 2, 1, 1)]      // ... unless we start in the middle of it.
        [InlineData("a\U000F015Ab", 1, 2, 1)]
        [InlineData("a\U000F015Ab", 3, 1, 1)]
        [InlineData("\u2B50\uFE0Fb", 0, 2, 2)]        // A wide character is measured together with its variation selector.
        [InlineData("\u2764\uFE0Fb", 0, 1, 1)]
        [InlineData("\U0001F600\uFE0Fb", 0, 3, 2)]
        public void LengthInBufferCells_CharacterAtIndex(string text, int index, int expectedCharCount, int expectedCells)
        {
            int cells = PSConsoleReadLine.LengthInBufferCells(text, index, text.Length, out int charCount);
            Assert.Equal(expectedCells, cells);
            Assert.Equal(expectedCharCount, charCount);

            cells = PSConsoleReadLine.LengthInBufferCells(new StringBuilder(text), index, text.Length, out charCount);
            Assert.Equal(expectedCells, cells);
            Assert.Equal(expectedCharCount, charCount);
        }

        [Fact]
        public void LengthInBufferCells_SplitSurrogatePair()
        {
            string text = "\U0001F600";

            // The end of the text to look at is in the middle of the surrogate pair.
            Assert.Equal(1, PSConsoleReadLine.LengthInBufferCells(text, 0, 1, out int charCount));
            Assert.Equal(1, charCount);
            Assert.Equal(1, PSConsoleReadLine.LengthInBufferCells(text, 0, 1));
            Assert.Equal(1, PSConsoleReadLine.LengthInBufferCells(text, 1, 2));
        }

        [SkippableTheory]
        [InlineData("\u2728", 2)]
        [InlineData("\u274C", 2)]
        [InlineData("\u2B50\uFE0F", 2)]
        [InlineData("\U0001F600", 2)]
        [InlineData("\U000F015A", 1)]
        [InlineData("\U0001D400", 1)]
        public void CursorIsPlacedAfterCharacter(string text, int expectedCells)
        {
            TestSetup(KeyMode.Cmd);

            Test(text + "   ", Keys(
                CheckThat(() => PSConsoleReadLine.Insert(text)),
                CheckThat(() => AssertCursorLeftTopIs(expectedCells, 0)),
                "   ",
                CheckThat(() => AssertCursorLeftTopIs(expectedCells + 3, 0))));
        }

        [SkippableFact]
        public void WideCharacterWrapsToNextLine()
        {
            TestSetup(KeyMode.Cmd);

            // Only one cell is left on the line, so the 2-cell character moves to the next line as a whole.
            string text = new string('a', _console.BufferWidth - 1) + "\u2728";
            Test(text, Keys(
                CheckThat(() => PSConsoleReadLine.Insert(text)),
                CheckThat(() => AssertCursorLeftTopIs(2, 1)),
                _.End));

            // The 2-cell character fills up the line, so the cursor moves to the start of the next line.
            text = new string('a', _console.BufferWidth - 2) + "\u2728";
            Test(text, Keys(
                CheckThat(() => PSConsoleReadLine.Insert(text)),
                CheckThat(() => AssertCursorLeftTopIs(0, 1)),
                _.End));
        }

        [Theory]
        [InlineData("aaaaaaaaa\u2728", 2, 2)]         // A wide character that doesn't fit in the last cell of the line.
        [InlineData("aaaaaaaa\u2728b", 2, 1)]         // A wide character that fills up the line.
        [InlineData("aaaaaaaaa\U000F015A", 1, 10)]    // A narrow character outside of the BMP that fills up the line.
        [InlineData("aaaaaaaaa\U0001F600", 2, 2)]     // A wide character outside of the BMP.
        public void PhysicalLineCountOfWideCharacters(string line, int expectedLineCount, int expectedLengthOfLastLine)
        {
            var lineData = new RenderedLineData(line, isFirstLogicalLine: false);

            Assert.Equal(expectedLineCount, lineData.PhysicalLineCount(bufferWidth: 10, initialX: 0, out int lengthOfLastLine));
            Assert.Equal(expectedLengthOfLastLine, lengthOfLastLine);
        }
    }
}
