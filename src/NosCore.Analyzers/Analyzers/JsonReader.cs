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
        private const int MaxDepth = 64;

        private readonly string _text;
        private int _position;
        private int _depth;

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
                case '[':
                    if (_depth >= MaxDepth)
                    {
                        return false;
                    }

                    _depth++;
                    var read = _text[_position] == '{' ? TryReadObject(out value) : TryReadArray(out value);
                    _depth--;
                    return read;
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
                    case '"': builder.Append('"'); break;
                    case '\\': builder.Append('\\'); break;
                    case '/': builder.Append('/'); break;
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
                        return false;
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
            return literal is "null" or "true" or "false" || IsNumber(literal);
        }

        private static bool IsNumber(string literal)
        {
            var i = 0;
            if (i < literal.Length && literal[i] == '-')
            {
                i++;
            }

            if (i < literal.Length && literal[i] == '0')
            {
                i++;
            }
            else if (!SkipDigits(literal, ref i))
            {
                return false;
            }

            if (i < literal.Length && literal[i] == '.')
            {
                i++;
                if (!SkipDigits(literal, ref i))
                {
                    return false;
                }
            }

            if (i < literal.Length && literal[i] is 'e' or 'E')
            {
                i++;
                if (i < literal.Length && literal[i] is '+' or '-')
                {
                    i++;
                }

                if (!SkipDigits(literal, ref i))
                {
                    return false;
                }
            }

            return i == literal.Length;
        }

        private static bool SkipDigits(string literal, ref int i)
        {
            var start = i;
            while (i < literal.Length && literal[i] is >= '0' and <= '9')
            {
                i++;
            }

            return i > start;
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
