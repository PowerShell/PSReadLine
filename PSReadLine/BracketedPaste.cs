// Copyright (c) Microsoft Corporation.
// Licensed under the 2-Clause BSD License.

using System;
using System.Diagnostics;
using System.Text;

namespace Microsoft.PowerShell
{
    // Handle DECSET 2004 framing before key translation. A paste may span many reads.
    internal sealed class BracketedPaste
    {
        internal const string Enable = "\x1b[?2004h";
        internal const string Disable = "\x1b[?2004l";
        private const string Start = "\x1b[200~";
        private const string End = "\x1b[201~";

        private readonly Action<ConsoleKeyInfo> _key;
        private readonly Action<string> _paste;
        private readonly ConsoleKeyInfo[] _prefix = new ConsoleKeyInfo[Start.Length];
        private readonly Stopwatch _timer = new Stopwatch();
        private int _matched;
        private StringBuilder _text;
        private ConsoleKeyInfo? _cancelKey;

        internal BracketedPaste(Action<ConsoleKeyInfo> key, Action<string> paste)
        {
            _key = key;
            _paste = paste;
        }

        // Only an opening marker or an isolated Ctrl+C needs a timeout.
        internal bool WaitingForInput => (_matched > 0 && _text == null) || _cancelKey.HasValue;

        internal bool CheckTimeout(long milliseconds)
        {
            if (_cancelKey.HasValue && _timer.ElapsedMilliseconds >= milliseconds)
            {
                var cancel = _cancelKey.Value;
                Reset();
                _key(cancel);
            }
            else if (_matched > 0 && _text == null && _timer.ElapsedMilliseconds >= milliseconds)
            {
                ReplayPrefix();
                return true;
            }

            return false;
        }

        internal void Reset()
        {
            _matched = 0;
            _text = null;
            _cancelKey = null;
        }

        internal void ProcessKey(ConsoleKeyInfo input, long escapeTimeout)
        {
            _cancelKey = null;
            char c = input.KeyChar;
            bool cancel = false;
            if (_text != null)
            {
                // A pause after a pasted control character alone must not
                // turn the next chunk of a paste into a series of commands.
                cancel = c == '\x03' && _timer.ElapsedMilliseconds >= escapeTimeout;
                _timer.Restart();
            }

            var marker = _text == null ? Start : End;
            if (_matched > 0 && c != marker[_matched])
            {
                ReplayPrefix();
            }

            if (c == marker[_matched])
            {
                _prefix[_matched++] = input;
                if (_matched == marker.Length)
                {
                    _matched = 0;
                    if (_text == null)
                    {
                        _text = new StringBuilder();
                        _timer.Restart();
                    }
                    else
                    {
                        // Terminals can send CR, LF or CRLF for a line break.
                        var text = _text.Replace("\r\n", "\n").Replace('\r', '\n').ToString();
                        _text = null;
                        _paste(text);
                    }
                }
                else if (_text == null)
                {
                    _timer.Restart();
                }
                return;
            }

            if (_text == null)
            {
                _key(input);
            }
            else if (cancel)
            {
                // Ctrl+C cancels only when isolated on both sides.
                _cancelKey = input;
            }
            else if (!char.IsControl(c) || c == '\r' || c == '\n' || c == '\t')
            {
                _text.Append(c);
            }
        }

        private void ReplayPrefix()
        {
            if (_text == null)
            {
                // Keep original modifiers and let the normal character map handle other VT keys.
                for (int i = 0; i < _matched; i++)
                {
                    _key(_prefix[i]);
                }
            }
            else
            {
                // Keep printable text from a partial closing marker, never a raw escape.
                _text.Append(End, 1, _matched - 1);
            }
            _matched = 0;
        }
    }
}
