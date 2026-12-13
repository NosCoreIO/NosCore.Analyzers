using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NosCore.Analyzers.Analyzers
{
    /// <summary>
    /// A minimal JSON reader: objects become dictionaries, arrays lists, strings strings, and numbers, booleans and
    /// null their text. The analyzer runs on netstandard2.0 inside the compiler, where System.Text.Json is not
    /// available.
    /// </summary>
    internal sealed class JsonReader
    {
        private readonly string _text;
        private int _position;

        private JsonReader(string text) => _text = text;

        public static bool TryParse(string text, out object? value)
        {
            var reader = new JsonReader(text);
            if (reader.TryReadValue(out value))
            {
                reader.SkipWhitespace();
                return reader._position == text.Length;
            }

            value = null;
            return false;
        }

        private bool TryReadValue(out object? value)
        {
            value = null;
            SkipWhitespace();
            if (_position >= _text.Length)
            {
                return false;
            }

            switch (_text[_position])
            {
                case '{':
                    return TryReadObject(out value);
                case '[':
                    return TryReadArray(out value);
                case '"':
                    var ok = TryReadString(out var text);
                    value = text;
                    return ok;
                default:
                    return TryReadLiteral(out value);
            }
        }

        private bool TryReadObject(out object? value)
        {
            value = null;
            var result = new Dictionary<string, object?>();
            _position++;
            SkipWhitespace();
            if (Peek('}'))
            {
                _position++;
                value = result;
                return true;
            }

            while (true)
            {
                SkipWhitespace();
                if (!Peek('"') || !TryReadString(out var key))
                {
                    return false;
                }

                SkipWhitespace();
                if (!Peek(':'))
                {
                    return false;
                }

                _position++;
                if (!TryReadValue(out var member))
                {
                    return false;
                }

                result[key] = member;
                SkipWhitespace();
                if (Peek(','))
                {
                    _position++;
                    continue;
                }

                if (Peek('}'))
                {
                    _position++;
                    value = result;
                    return true;
                }

                return false;
            }
        }

        private bool TryReadArray(out object? value)
        {
            value = null;
            var result = new List<object?>();
            _position++;
            SkipWhitespace();
            if (Peek(']'))
            {
                _position++;
                value = result;
                return true;
            }

            while (true)
            {
                if (!TryReadValue(out var item))
                {
                    return false;
                }

                result.Add(item);
                SkipWhitespace();
                if (Peek(','))
                {
                    _position++;
                    continue;
                }

                if (Peek(']'))
                {
                    _position++;
                    value = result;
                    return true;
                }

                return false;
            }
        }

        private bool TryReadString(out string value)
        {
            value = string.Empty;
            var builder = new StringBuilder();
            _position++;
            while (_position < _text.Length)
            {
                var c = _text[_position++];
                if (c == '"')
                {
                    value = builder.ToString();
                    return true;
                }

                if (c != '\\')
                {
                    builder.Append(c);
                    continue;
                }

                if (_position >= _text.Length)
                {
                    return false;
                }

                var escape = _text[_position++];
                switch (escape)
                {
                    case 'b': builder.Append('\b'); break;
                    case 'f': builder.Append('\f'); break;
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'u':
                        if (_position + 4 > _text.Length
                            || !int.TryParse(_text.Substring(_position, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                        {
                            return false;
                        }

                        builder.Append((char)code);
                        _position += 4;
                        break;
                    default:
                        builder.Append(escape);
                        break;
                }
            }

            return false;
        }

        private bool TryReadLiteral(out object? value)
        {
            var start = _position;
            while (_position < _text.Length && _text[_position] is not (',' or '}' or ']') && !char.IsWhiteSpace(_text[_position]))
            {
                _position++;
            }

            var literal = _text.Substring(start, _position - start);
            value = literal == "null" ? null : literal;
            return literal.Length > 0;
        }

        private bool Peek(char c) => _position < _text.Length && _text[_position] == c;

        private void SkipWhitespace()
        {
            while (_position < _text.Length && char.IsWhiteSpace(_text[_position]))
            {
                _position++;
            }
        }
    }
}
