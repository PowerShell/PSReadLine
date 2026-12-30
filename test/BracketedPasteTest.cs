// Copyright (c) Microsoft Corporation.
// Licensed under the 2-Clause BSD License.

using System;
using System.Collections.Generic;
using Microsoft.PowerShell;
using Xunit;

namespace Test
{
    public class BracketedPasteTest
    {
        private const string Start = "\x1b[200~";
        private const string End = "\x1b[201~";
        private readonly List<ConsoleKeyInfo> _keys = new();
        private readonly List<string> _pastes = new();
        private readonly BracketedPaste _reader;

        public BracketedPasteTest()
        {
            _reader = new BracketedPaste(_keys.Add, _pastes.Add);
        }

        private void Send(string input, long timeout = 10000)
        {
            foreach (char c in input)
            {
                _reader.ProcessKey(new ConsoleKeyInfo(c, 0, false, false, false), timeout);
            }
        }

        [Theory]
        [InlineData("one\u0003two\rthree", "onetwo\nthree")]
        [InlineData("one\rtwo\r", "one\ntwo\n")]
        [InlineData("one\ntwo\n", "one\ntwo\n")]
        [InlineData("one\r\ntwo\r\n", "one\ntwo\n")]
        [InlineData("a\t中文 🚆", "a\t中文 🚆")]
        [InlineData("a\x1b[20xb\0\b", "a[20xb")]
        [InlineData("one[201~\rtwo", "one[201~\ntwo")]
        [InlineData("one\x1b[20", "one[20")]
        [InlineData("", "")]
        public void PasteProducesOneStringWithoutDispatchingKeys(string payload, string expected)
        {
            Send(Start + payload + "\x1b[20");
            _reader.CheckTimeout(0);
            Assert.Empty(_pastes);
            Send("1~");
            Assert.Equal(expected, Assert.Single(_pastes));
            Assert.Empty(_keys);
        }

        [Fact]
        public void AdjacentPastesRemainSeparateFromOrdinaryInput()
        {
            Send("a" + Start + "one" + End + Start + "two" + End + "b");
            Assert.Equal(new[] { "one", "two" }, _pastes);
            Assert.Collection(_keys, k => Assert.Equal('a', k.KeyChar), k => Assert.Equal('b', k.KeyChar));
        }

        [Fact]
        public void OpeningMarkerRequiresEscape()
        {
            Send("[200~text");
            Assert.Equal("[200~text".ToCharArray(), _keys.ConvertAll(k => k.KeyChar));
            Assert.Empty(_pastes);
        }

        [Fact]
        public void MismatchPreservesModifiersAndReplaysKeysInOrder()
        {
            var key = new ConsoleKeyInfo('X', ConsoleKey.X, shift: true, alt: true, control: false);
            Send("\x1b[20");
            _reader.ProcessKey(key, 10000);
            Assert.Equal("\x1b[20X".ToCharArray(), _keys.ConvertAll(k => k.KeyChar));
            Assert.Equal(key, _keys[4]);
            Assert.Empty(_pastes);
        }

        [Theory]
        [InlineData("\x1b")]
        [InlineData("\x1b[200")]
        public void IncompleteOpeningMarkerExpires(string prefix)
        {
            Send(prefix);
            Assert.True(_reader.WaitingForInput);
            _reader.CheckTimeout(0);
            Assert.False(_reader.WaitingForInput);
            Assert.Equal(prefix.ToCharArray(), _keys.ConvertAll(k => k.KeyChar));
        }

        [Fact]
        public void InterruptedPasteCanBeCancelled()
        {
            Send(Start + "not accepted\r");
            Send("\x03", timeout: 0);
            Assert.Empty(_keys);
            _reader.CheckTimeout(0);
            Assert.Equal('\x03', Assert.Single(_keys).KeyChar);
            Assert.Empty(_pastes);
            Send(Start + "next" + End);
            Assert.Equal("next", Assert.Single(_pastes));
        }

        [Fact]
        public void PauseAfterEmbeddedControlCDoesNotSubmitTheNextChunk()
        {
            Send(Start + "one\x03");
            _reader.CheckTimeout(0);
            Send("two\rthree" + End);
            Assert.Equal("onetwo\nthree", Assert.Single(_pastes));
            Assert.Empty(_keys);
        }

        [Fact]
        public void ControlCFollowedByMoreInputStaysInsideThePaste()
        {
            Send(Start + "one");
            Send("\x03", timeout: 0);
            Assert.True(_reader.WaitingForInput);
            Send("two\rthree" + End);
            Assert.Equal("onetwo\nthree", Assert.Single(_pastes));
            Assert.Empty(_keys);
        }

        [Fact]
        public void HostCancellationDiscardsPartialClosingMarker()
        {
            Send(Start + "one\r\x1b[20");
            _reader.Reset();
            Send("x" + Start + "two" + End);
            Assert.Equal('x', Assert.Single(_keys).KeyChar);
            Assert.Equal("two", Assert.Single(_pastes));
        }

        [Fact]
        public void TimedOutEscapeDoesNotStartASecondTimeout()
        {
            var map = new WindowsAnsiCharMap(10000);
            var reader = new BracketedPaste(map.ProcessKey, _pastes.Add);
            reader.ProcessKey(new ConsoleKeyInfo('\x1b', ConsoleKey.Escape, false, false, false), 10000);
            Assert.True(reader.CheckTimeout(0));
            Assert.True(map.FlushEscapeSequence());
            Assert.Equal(ConsoleKey.Escape, map.ReadKey().Key);
            Assert.False(map.KeyAvailable);
            Assert.False(map.InEscapeSequence);
        }

        [Fact]
        public void OtherEscapeSequencesStillUseTheWindowsAnsiMap()
        {
            var map = new WindowsAnsiCharMap(10000);
            var reader = new BracketedPaste(map.ProcessKey, _pastes.Add);
            foreach (char c in "\x1b[2~")
            {
                reader.ProcessKey(new ConsoleKeyInfo(c, 0, false, false, false), 10000);
            }
            Assert.True(map.KeyAvailable);
            Assert.Equal(ConsoleKey.Insert, map.ReadKey().Key);
            Assert.False(map.KeyAvailable);
        }
    }
}
