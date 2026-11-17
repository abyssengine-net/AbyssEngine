using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Abyss.SourceGenerators;

/// <summary>
/// JSON read into dictionaries, lists, strings, numbers as doubles, booleans and null: what the
/// file is, without System.Text.Json, which a compiler may not have.
/// </summary>
internal sealed class MiniJson
{
    private readonly string _text;
    private int _at;

    private MiniJson(string text) => _text = text;

    /// <summary>The value <paramref name="text"/> is: a dictionary, a list, a string, a double, a bool or null.</summary>
    /// <exception cref="FormatException">It is no JSON, saying why and on which line.</exception>
    internal static object? Read(string text) => new MiniJson(text).ReadDocument();

    private object? ReadDocument()
    {
        object? value = ReadValue(0);
        Space();
        return _at == _text.Length ? value : throw Refused("there is more after its end");
    }

    private object? ReadValue(int depth)
    {
        if (depth > 64)
        {
            throw Refused("it is nested too deeply");
        }

        Space();
        if (_at >= _text.Length)
        {
            throw Refused("it ends early");
        }

        char c = _text[_at];
        switch (c)
        {
            case '{':
                return ReadObject(depth);
            case '[':
                return ReadArray(depth);
            case '"':
                return ReadString();
            case 't':
                return Word("true", true);
            case 'f':
                return Word("false", false);
            case 'n':
                return Word("null", null);
            default:
                return c == '-' || char.IsDigit(c) ? ReadNumber() : throw Refused($"it has '{c}' where a value should be");
        }
    }

    private Dictionary<string, object?> ReadObject(int depth)
    {
        var found = new Dictionary<string, object?>(StringComparer.Ordinal);
        _at++;
        Space();
        if (Next('}'))
        {
            return found;
        }

        while (true)
        {
            Space();
            if (_at >= _text.Length || _text[_at] != '"')
            {
                throw Refused("a name in an object is not in quotes");
            }

            string name = ReadString();
            Space();
            if (!Next(':'))
            {
                throw Refused($"{name} has no ':' after it");
            }

            found[name] = ReadValue(depth + 1);
            Space();
            if (Next('}'))
            {
                return found;
            }

            if (!Next(','))
            {
                throw Refused("an object's members are not between commas");
            }
        }
    }

    private List<object?> ReadArray(int depth)
    {
        var found = new List<object?>();
        _at++;
        Space();
        if (Next(']'))
        {
            return found;
        }

        while (true)
        {
            found.Add(ReadValue(depth + 1));
            Space();
            if (Next(']'))
            {
                return found;
            }

            if (!Next(','))
            {
                throw Refused("an array's items are not between commas");
            }
        }
    }

    private string ReadString()
    {
        var built = new StringBuilder();
        _at++;
        while (_at < _text.Length)
        {
            char c = _text[_at++];
            if (c == '"')
            {
                return built.ToString();
            }

            if (c != '\\')
            {
                built.Append(c);
                continue;
            }

            if (_at >= _text.Length)
            {
                break;
            }

            char escaped = _text[_at++];
            switch (escaped)
            {
                case 'b': built.Append('\b'); break;
                case 'f': built.Append('\f'); break;
                case 'n': built.Append('\n'); break;
                case 'r': built.Append('\r'); break;
                case 't': built.Append('\t'); break;
                case 'u':
                    if (_at + 4 > _text.Length
                        || !int.TryParse(_text.Substring(_at, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int code))
                    {
                        throw Refused("a string has a \\u without four hexadecimal digits");
                    }

                    built.Append((char)code);
                    _at += 4;
                    break;
                default: built.Append(escaped); break;
            }
        }

        throw Refused("a string has no end");
    }

    private double ReadNumber()
    {
        int start = _at;
        while (_at < _text.Length && "+-0123456789.eE".IndexOf(_text[_at]) >= 0)
        {
            _at++;
        }

        return double.TryParse(_text.Substring(start, _at - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
            ? number
            : throw Refused("it has a number that is none");
    }

    private object? Word(string word, object? value)
    {
        if (string.CompareOrdinal(_text, _at, word, 0, word.Length) != 0)
        {
            throw Refused($"it has a word that is not {word}");
        }

        _at += word.Length;
        return value;
    }

    private bool Next(char c)
    {
        if (_at < _text.Length && _text[_at] == c)
        {
            _at++;
            return true;
        }

        return false;
    }

    private void Space()
    {
        while (_at < _text.Length && char.IsWhiteSpace(_text[_at]))
        {
            _at++;
        }
    }

    private FormatException Refused(string why)
    {
        int line = 1;
        for (int at = 0; at < Math.Min(_at, _text.Length); at++)
        {
            if (_text[at] == '\n')
            {
                line++;
            }
        }

        return new FormatException($"{why} (line {line})");
    }
}
