using System.Globalization;

namespace MonitorMux;

/// <summary>VCP 0x60 input codes as typed and shown: one non-zero byte, in hex.</summary>
public static class InputCode
{
    public static string Format(int value) => "0x" + value.ToString("X2");

    public static bool TryParse(string text, out uint value)
    {
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            text = text[2..];
        return uint.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value)
            && value is > 0 and <= 0xFF;
    }
}
