using System.Text;

namespace DeltaTR.Telemetry.Simulators;

/// <summary>2026 SDK sessions may opt into UTF-8. Older sessions are ISO-8859-1.</summary>
internal static class IRacingSessionText
{
    internal static string Decode(byte[] bytes)
    {
        var end = Array.IndexOf(bytes, (byte)0);
        ReadOnlySpan<byte> span = bytes.AsSpan(0, end < 0 ? bytes.Length : end);
        // YAML markers are ASCII in both encodings. Inspect the declaration before decoding the full session.
        ReadOnlySpan<byte> whitespace = [9, 10, 11, 12, 13, 32, 0x85, 0xA0];
        var encoding = Encoding.Latin1;
        var inWeekend = false;
        foreach (var range in span.Split((byte)'\n'))
        {
            var text = span[range].TrimEnd((byte)'\r');
            if (text.SequenceEqual("WeekendInfo:"u8)) { inWeekend = true; continue; }
            if (!inWeekend) continue;
            if (!text.IsEmpty && !char.IsWhiteSpace((char)text[0])) break;
            var field = text.Trim(whitespace);
            if (!field.StartsWith("Encoding:"u8)) continue;
            var value = field["Encoding:"u8.Length..];
            int comment = value.IndexOf((byte)'#');
            if (comment >= 0) value = value[..comment];
            value = value.Trim(whitespace).Trim("\"'"u8);
            if (value.SequenceEqual("UTF8"u8) || value.SequenceEqual("UTF-8"u8)) encoding = Encoding.UTF8;
            break;
        }
        return encoding.GetString(span);
    }
}
