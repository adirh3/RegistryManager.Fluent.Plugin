using System;
using System.Buffers.Binary;
using System.Globalization;
using System.Linq;
using Microsoft.Win32;

namespace RegistryManager.Fluent.Plugin;

internal static class RegistryValueFormatter
{
    public static string ToDisplayString(object? valueData, RegistryValueKind kind)
    {
        if (valueData is null)
            return "(null)";

        try
        {
            return kind switch
            {
                RegistryValueKind.Binary => FormatBinary(valueData as byte[]),
                RegistryValueKind.DWord => FormatDword(valueData),
                RegistryValueKind.QWord => FormatQword(valueData),
                RegistryValueKind.MultiString => FormatMultiString(valueData as string[]),
                RegistryValueKind.String => valueData.ToString() ?? string.Empty,
                RegistryValueKind.ExpandString => valueData.ToString() ?? string.Empty,
                RegistryValueKind.Unknown => valueData.ToString() ?? string.Empty,
                _ => valueData.ToString() ?? string.Empty
            };
        }
        catch
        {
            // Don't allow formatting failures to break the search hot-path.
            return valueData is byte[] bytes ? FormatBinary(bytes) : valueData.ToString() ?? string.Empty;
        }
    }

    public static string ToClipboardString(object? valueData, RegistryValueKind kind)
    {
        return ToDisplayString(valueData, kind);
    }

    public static string GetIconGlyph(RegistryValueKind kind)
    {
        return kind switch
        {
            RegistryValueKind.String => "\uE8A5", // Document/Text
            RegistryValueKind.ExpandString => "\uE71B", // Link
            RegistryValueKind.MultiString => "\uEA37", // List
            RegistryValueKind.DWord => "\uE8EF", // Calculator (numeric)
            RegistryValueKind.QWord => "\uE8EF", // Calculator (numeric)
            RegistryValueKind.Binary => "\uE943", // Code
            _ => "\uE946" // Info
        };
    }

    public static object ConvertClipboardText(string clipboardText, RegistryValueKind kind)
    {
        string text = clipboardText ?? string.Empty;
        return kind switch
        {
            RegistryValueKind.String => text,
            RegistryValueKind.ExpandString => text,
            RegistryValueKind.MultiString => ParseMultiString(text),
            RegistryValueKind.DWord => ParseDword(text),
            RegistryValueKind.QWord => ParseQword(text),
            RegistryValueKind.Binary => ParseBinary(text),
            RegistryValueKind.Unknown => text,
            _ => text
        };
    }

    private static string FormatBinary(byte[]? bytes)
    {
        if (bytes is null || bytes.Length == 0)
            return "(empty)";

        return string.Join(" ", bytes.Select(b => b.ToString("X2", CultureInfo.InvariantCulture)));
    }

    private static string FormatDword(object valueData)
    {
        int value = valueData switch
        {
            int intValue => intValue,
            uint uintValue => unchecked((int)uintValue),
            byte[] bytes when bytes.Length >= 4 => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(0, 4)),
            _ => Convert.ToInt32(valueData, CultureInfo.InvariantCulture)
        };
        return $"0x{value:X8} ({value})";
    }

    private static string FormatQword(object valueData)
    {
        long value = valueData switch
        {
            long longValue => longValue,
            ulong ulongValue => unchecked((long)ulongValue),
            byte[] bytes when bytes.Length >= 8 => BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(0, 8)),
            _ => Convert.ToInt64(valueData, CultureInfo.InvariantCulture)
        };
        return $"0x{value:X16} ({value})";
    }

    private static string FormatMultiString(string[]? values)
    {
        if (values is null || values.Length == 0)
            return "(empty)";

        return string.Join("; ", values.Where(v => !string.IsNullOrEmpty(v)));
    }

    private static int ParseDword(string text)
    {
        string input = text.Trim();
        if (input.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(input[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int hexValue))
        {
            return hexValue;
        }

        if (int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out int decimalValue))
            return decimalValue;

        return 0;
    }

    private static long ParseQword(string text)
    {
        string input = text.Trim();
        if (input.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            long.TryParse(input[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hexValue))
        {
            return hexValue;
        }

        if (long.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out long decimalValue))
            return decimalValue;

        return 0L;
    }

    private static string[] ParseMultiString(string text)
    {
        return text
            .Split(["\r\n", "\n", ";"], StringSplitOptions.RemoveEmptyEntries)
            .Select(v => v.Trim())
            .Where(v => v.Length > 0)
            .ToArray();
    }

    private static byte[] ParseBinary(string text)
    {
        string[] tokens = text
            .Split([' ', ',', ';', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

        var bytes = new byte[tokens.Length];
        for (int i = 0; i < tokens.Length; i++)
        {
            string token = tokens[i].Trim();
            if (token.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                token = token[2..];

            if (!byte.TryParse(token, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
                return [];
        }

        return bytes;
    }
}
