namespace RC3PO.Barcode.Validation;

/// <summary>Check digits and CRCs used by the symbologies and payloads. Inputs exclude the check digit itself.</summary>
public static class ChecksumCalculator
{
    /// <summary>
    /// GS1 Modulo 10 check digit (EAN-8, EAN-13, UPC-A, ITF-14, GTIN), computed over the digits without the check digit.
    /// Not the FEBRABAN Modulo 10 used by boletos.
    /// </summary>
    /// <param name="digits">The ASCII digits, without the check digit.</param>
    /// <returns>The check digit, 0-9.</returns>
    /// <exception cref="ArgumentException"><paramref name="digits"/> contains a character that is not a digit.</exception>
    public static int Gs1CheckDigit(ReadOnlySpan<char> digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var d = Digit(digits, digits.Length - 1 - i);
            sum += (i & 1) == 0 ? d * 3 : d;
        }

        return (10 - sum % 10) % 10;
    }

    /// <summary>
    /// FEBRABAN Modulo 10 (boleto digitable-line fields): weights 2,1,2,1... from the right, the digits of each
    /// product are summed (e.g. 16 counts as 1+6).
    /// </summary>
    /// <param name="digits">The ASCII digits of the field, without the check digit.</param>
    /// <returns>The check digit, 0-9.</returns>
    /// <exception cref="ArgumentException"><paramref name="digits"/> contains a character that is not a digit.</exception>
    public static int Mod10Febraban(ReadOnlySpan<char> digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var product = Digit(digits, digits.Length - 1 - i) * ((i & 1) == 0 ? 2 : 1);
            sum += product > 9 ? product - 9 : product;
        }

        return (10 - sum % 10) % 10;
    }

    /// <summary>
    /// Modulo 11 weighted sum remainder: weights 2..<paramref name="maxWeight"/> cycling from the right.
    /// Callers map the remainder to a check digit, since each standard does it differently.
    /// </summary>
    /// <param name="digits">The ASCII digits, without the check digit.</param>
    /// <param name="maxWeight">Highest weight before the cycle restarts at 2; at least 2.</param>
    /// <returns>The remainder of the weighted sum divided by 11, 0-10.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxWeight"/> is less than 2.</exception>
    /// <exception cref="ArgumentException"><paramref name="digits"/> contains a character that is not a digit.</exception>
    public static int Mod11Remainder(ReadOnlySpan<char> digits, int maxWeight = 9)
    {
        if (maxWeight < 2) throw new ArgumentOutOfRangeException(nameof(maxWeight), maxWeight, "Max weight must be at least 2.");

        var sum = 0;
        var weight = 2;
        for (var i = digits.Length - 1; i >= 0; i--)
        {
            sum += Digit(digits, i) * weight;
            weight = weight == maxWeight ? 2 : weight + 1;
        }

        return sum % 11;
    }

    /// <summary>
    /// FEBRABAN Modulo 11 general check digit of a bank boleto barcode: 11 - remainder, where 0, 10 and 11 become 1.
    /// </summary>
    /// <param name="digits">The ASCII digits of the barcode, without the general check digit.</param>
    /// <returns>The check digit, 1-9.</returns>
    /// <exception cref="ArgumentException"><paramref name="digits"/> contains a character that is not a digit.</exception>
    public static int Mod11Febraban(ReadOnlySpan<char> digits)
    {
        var dv = 11 - Mod11Remainder(digits);
        return dv is 0 or 10 or 11 ? 1 : dv;
    }

    /// <summary>
    /// Code 128 Modulo 103 check value. <paramref name="values"/> starts with the start code (weight 1), followed by
    /// the data symbol values (weights 1, 2, 3...).
    /// </summary>
    /// <param name="values">The start code value followed by the data symbol values.</param>
    /// <returns>The check symbol value, 0-102.</returns>
    /// <exception cref="ArgumentException"><paramref name="values"/> is empty.</exception>
    public static int Mod103(ReadOnlySpan<int> values)
    {
        if (values.IsEmpty) throw new ArgumentException("At least the start code is required.", nameof(values));

        var sum = values[0];
        for (var i = 1; i < values.Length; i++)
        {
            sum += values[i] * i;
        }

        return sum % 103;
    }

    /// <summary>CRC-16/CCITT-FALSE (polynomial 0x1021, initial 0xFFFF, no reflection), as required by Pix (EMV QRCPS).</summary>
    /// <param name="data">The bytes to checksum.</param>
    /// <returns>The 16-bit CRC.</returns>
    public static ushort Crc16Ccitt(ReadOnlySpan<byte> data)
    {
        var crc = 0xFFFF;
        foreach (var b in data)
        {
            crc ^= b << 8;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 0x8000) != 0 ? (crc << 1) ^ 0x1021 : crc << 1;
            }
        }

        return (ushort)crc;
    }

    private static int Digit(ReadOnlySpan<char> digits, int index)
    {
        var d = digits[index] - '0';
        if ((uint)d > 9) throw new ArgumentException($"Non-digit character '{digits[index]}' at position {index}.", nameof(digits));
        return d;
    }
}
