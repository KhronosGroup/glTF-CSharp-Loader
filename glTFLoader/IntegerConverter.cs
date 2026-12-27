using System;
using System.Buffers;
using System.Buffers.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace glTFLoader
{
    internal sealed class IntegerConverter<T> : JsonConverter<T>
    {
        private readonly Func<int, T> _fromInt;
        private readonly Func<T, int> _toInt;

        public IntegerConverter(Func<int, T> fromInt, Func<T, int> toInt)
        {
            _fromInt = fromInt;
            _toInt = toInt;
        }

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.Number) throw new JsonException();
            if (reader.TryGetInt32(out int value)) return _fromInt(value);

            return _fromInt(ParseInteger(reader.HasValueSequence ? reader.ValueSequence.ToArray() : reader.ValueSpan));
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            writer.WriteNumberValue(_toInt(value));
        }

        // glTF 2.0 section 2.7 permits decimal and exponent notation, but no
        // fractional part. Converting to floating point first can round one away.
        private static int ParseInteger(ReadOnlySpan<byte> number)
        {
            bool negative = number[0] == '-';
            if (negative) number = number.Slice(1);

            int e = number.IndexOfAny((byte)'e', (byte)'E');
            var digits = e < 0 ? number : number.Slice(0, e);
            int point = digits.IndexOf((byte)'.');
            long scale = point < 0 ? 0 : point + 1 - digits.Length;

            // Factor out trailing zeros before applying the exponent. Only a
            // non-negative scale can give an integer once those zeros are gone.
            int end = digits.Length;
            while (end > 0 && (digits[end - 1] == '0' || digits[end - 1] == '.'))
            {
                end--;
                if (digits[end] == '0') scale++;
            }
            if (end == 0) return 0;

            if (e >= 0)
            {
                if (!Utf8Parser.TryParse(number.Slice(e + 1), out int exponent, out _)) throw new JsonException();
                scale += exponent;
            }
            // A nonzero Int32 has at most ten decimal digits.
            if (scale < 0 || scale > 9) throw new JsonException();

            long value = 0;
            for (int i = 0; i < end; i++)
            {
                if (digits[i] == '.') continue;
                value = value * 10 + (digits[i] - '0');
                if (value > -(long)int.MinValue) throw new JsonException();
            }

            while (scale-- > 0) value *= 10;
            if (negative) value = -value;
            if (value < int.MinValue || value > int.MaxValue) throw new JsonException();
            return (int)value;
        }
    }
}
