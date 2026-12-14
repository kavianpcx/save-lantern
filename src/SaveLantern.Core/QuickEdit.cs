using System.Globalization;
using System.Numerics;

namespace SaveLantern.Core;

public static class QuickEdit
{
    // Exact integer arithmetic, even for counters beyond floating point precision.
    public static string Preview(string current, string command)
    {
        var parts = command.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || parts[1].Length > 128 || current.Length > 256 ||
            !BigInteger.TryParse(current, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number))
            throw new InvalidDataException("Select a whole number and try add 50, set 100 or multiply 2.");
        string digits = new(parts[1].Select(c => c is >= '۰' and <= '۹' ? (char)('0' + c - '۰') : c).ToArray());
        if (!digits.All(char.IsAsciiDigit) || !BigInteger.TryParse(digits, out var amount))
            throw new InvalidDataException("Enter a positive whole number or zero.");
        return (parts[0] switch
        {
            "add" or "+" or "اضافه" => number + amount,
            "subtract" or "-" or "کم" => number - amount,
            "multiply" or "*" or "ضرب" => number * amount,
            "set" or "=" or "تنظیم" => amount,
            _ => throw new InvalidDataException("Try add 50, subtract 10, set 100 or multiply 2.")
        }).ToString(CultureInfo.InvariantCulture);
    }
}
