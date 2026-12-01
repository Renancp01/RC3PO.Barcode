using System.Globalization;
using System.Text;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Validation;

namespace RC3PO.Barcode.Payloads;

/// <summary>
/// FEBRABAN boleto: converts between the digitable line ("linha digitável") and the 44-digit barcode, verifying every
/// check digit. Bank boletos ("cobrança") have a 47-digit line; collection/utility boletos ("arrecadação", barcode
/// starting with 8) have a 48-digit line. Encode <see cref="Barcode"/> as Interleaved 2 of 5.
/// </summary>
public sealed class BoletoPayload
{
    private const int BarcodeLength = 44;
    private const int BankLineLength = 47;
    private const int CollectionLineLength = 48;

    private static readonly DateTime FactorBase = new(1997, 10, 7);

    private BoletoPayload(string barcode, string digitableLine)
    {
        Barcode = barcode;
        DigitableLineDigits = digitableLine;
    }

    /// <summary>The 44 digits encoded in the bars.</summary>
    public string Barcode { get; }

    /// <summary>The digitable line, digits only (47 for bank boletos, 48 for collection).</summary>
    public string DigitableLineDigits { get; }

    /// <summary>
    /// The digitable line as printed: "AAABC.CCCCX DDDDD.DDDDDY EEEEE.EEEEEZ K UUUUVVVVVVVVVV" for bank boletos,
    /// four "NNNNNNNNNNN-D" blocks for collection.
    /// </summary>
    public string DigitableLine => IsCollection ? FormatCollectionLine(DigitableLineDigits) : FormatBankLine(DigitableLineDigits);

    /// <summary>True for arrecadação (utility bills, taxes): barcode starting with 8.</summary>
    public bool IsCollection => Barcode[0] == '8';

    /// <summary>Issuing bank code (e.g. "001"); null for collection boletos.</summary>
    public string? BankCode => IsCollection ? null : Barcode.Substring(0, 3);

    /// <summary>
    /// Amount in BRL. 0 on a bank boleto means the payer fills it in. Null on a collection boleto with value id 7 or 9,
    /// where the field holds a reference quantity, not money, and on a FEBRABAN "Situação 2" slip (bank 988, currency 0),
    /// where it holds the ISPB of the receiving institution.
    /// </summary>
    public decimal? Amount
    {
        get
        {
            if (!IsCollection) return IsSituation2(Barcode) ? null : ParseCents(Barcode.Substring(9, 10));
            return Barcode[2] is '6' or '8' ? ParseCents(Barcode.Substring(4, 11)) : null;
        }
    }

    /// <summary>
    /// Due date of a bank boleto, resolved against today with the market window (see <see cref="GetDueDate"/>).
    /// Null for collection boletos, for factor 0000 (no due date), for factors 0001-0999 and for factors that fall in
    /// the 500-day safety range, which banks refuse to accept.
    /// </summary>
    public DateTime? DueDate
    {
        get
        {
            if (IsCollection) return null;
            var factor = int.Parse(Barcode.Substring(5, 4), CultureInfo.InvariantCulture);
            return factor < 1000 ? null : GetDueDate(factor, DateTime.Today);
        }
    }

    /// <summary>Parses a digitable line; dots, spaces and dashes are ignored.</summary>
    /// <param name="digitableLine">The 47-digit (bank) or 48-digit (collection) digitable line.</param>
    /// <returns>The boleto, with every check digit verified.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="digitableLine"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException">The line has other characters or lengths, or a check digit is wrong.</exception>
    public static BoletoPayload FromDigitableLine(string digitableLine)
    {
        var line = DigitsOnly(digitableLine, nameof(digitableLine));
        if (line.Length == BankLineLength) return FromBankLine(line);
        if (line.Length == CollectionLineLength) return FromCollectionLine(line);
        throw new InvalidBarcodeException(
            $"Boleto digitable line must have {BankLineLength} (bank) or {CollectionLineLength} (collection) digits, got {line.Length}.");
    }

    /// <summary>Parses the 44-digit barcode; dots, spaces and dashes are ignored.</summary>
    /// <param name="barcode">The 44-digit barcode.</param>
    /// <returns>The boleto, with every check digit verified.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="barcode"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException">The barcode has other characters or lengths, or a check digit is wrong.</exception>
    public static BoletoPayload FromBarcode(string barcode)
    {
        var digits = DigitsOnly(barcode, nameof(barcode));
        if (digits.Length != BarcodeLength)
            throw new InvalidBarcodeException($"Boleto barcode must have {BarcodeLength} digits, got {digits.Length}.");

        if (digits[0] == '8')
        {
            var mod10 = CollectionUsesMod10(digits);
            CheckCollectionGeneralDigit(digits, mod10);
            var line = new StringBuilder(CollectionLineLength);
            for (var block = 0; block < 4; block++)
            {
                var part = digits.Substring(block * 11, 11);
                line.Append(part).Append((char)('0' + CollectionDigit(part.AsSpan(), mod10)));
            }

            return new BoletoPayload(digits, line.ToString());
        }

        CheckBankGeneralDigit(digits);
        CheckBankCurrency(digits);
        var free = digits.Substring(19);
        var field1 = digits.Substring(0, 4) + free.Substring(0, 5);
        var field2 = free.Substring(5, 10);
        var field3 = free.Substring(15, 10);
        var bankLine = field1 + Mod10(field1) + field2 + Mod10(field2) + field3 + Mod10(field3) + digits[4] + digits.Substring(5, 14);
        return new BoletoPayload(digits, bankLine);
    }

    /// <summary>
    /// FEBRABAN due-date factor: days since 1997-10-07. Factor 9999 was 2025-02-21; from 2025-02-22 the factor restarts
    /// at 1000 and keeps counting, so it repeats every 9000 days.
    /// </summary>
    /// <param name="dueDate">The due date; only the date part is used.</param>
    /// <returns>The factor, from 1000 to 9999.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dueDate"/> is before 2000-07-03.</exception>
    public static int GetDueDateFactor(DateTime dueDate)
    {
        var days = (dueDate.Date - FactorBase).Days;
        if (days < 1000)
            throw new ArgumentOutOfRangeException(nameof(dueDate), dueDate, "Due dates before 2000-07-03 (factor 1000) cannot be represented.");
        return (days - 1000) % 9000 + 1000;
    }

    /// <summary>
    /// Resolves a factor (1000-9999) to a date with the window the banks apply (ABBC/FEBRABAN "Manual Operacional do
    /// Fator de Vencimento da Cobrança Bancária", 2012): relative to <paramref name="referenceDate"/> (usually today),
    /// a factor is read as at most <see cref="DueDateWindowPastDays"/> days past due or at most
    /// <see cref="DueDateWindowFutureDays"/> days ahead. The remaining 500 factors of the 9000-day cycle are a safety
    /// range the market refuses; for them this returns null.
    /// </summary>
    /// <param name="factor">The due-date factor, from 1000 to 9999.</param>
    /// <param name="referenceDate">The date the factor is resolved against, usually today; only the date part is used.</param>
    /// <returns>The due date, or null when the factor falls in the safety range.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="factor"/> is outside 1000-9999.</exception>
    public static DateTime? GetDueDate(int factor, DateTime referenceDate)
    {
        if (factor is < 1000 or > 9999)
            throw new ArgumentOutOfRangeException(nameof(factor), factor, "Due-date factor must be between 1000 and 9999.");

        var first = FactorBase.AddDays(factor);
        var reference = referenceDate.Date;
        var cycles = Math.Max(0, (int)Math.Ceiling(((reference - first).Days - DueDateWindowPastDays) / 9000.0));
        var due = first.AddDays(cycles * 9000);
        return (due - reference).Days <= DueDateWindowFutureDays ? due : null;
    }

    /// <summary>Days past due a factor is still read in its current cycle (ABBC range "vencidos").</summary>
    public const int DueDateWindowPastDays = 3000;

    /// <summary>Days ahead a factor is read as a future due date (ABBC range "a vencer"); beyond it is the safety range.</summary>
    public const int DueDateWindowFutureDays = 5500;

    private static BoletoPayload FromBankLine(string line)
    {
        // Fields 1-3 carry their own Mod 10 check digit at positions 10, 21 and 32.
        CheckFieldDigit(line, 0, 9, 1);
        CheckFieldDigit(line, 10, 10, 2);
        CheckFieldDigit(line, 21, 10, 3);

        var barcode = line.Substring(0, 4) + line[32] + line.Substring(33, 14) + line.Substring(4, 5) + line.Substring(10, 10) + line.Substring(21, 10);
        CheckBankGeneralDigit(barcode);
        CheckBankCurrency(barcode);
        return new BoletoPayload(barcode, line);
    }

    private static BoletoPayload FromCollectionLine(string line)
    {
        if (line[0] != '8') throw new InvalidBarcodeException("Collection boleto digitable line must start with 8.");

        var mod10 = CollectionUsesMod10(line);
        var barcode = new StringBuilder(BarcodeLength);
        for (var block = 0; block < 4; block++)
        {
            var part = line.Substring(block * 12, 11);
            var expected = CollectionDigit(part.AsSpan(), mod10);
            var actual = line[block * 12 + 11] - '0';
            if (actual != expected)
                throw new InvalidBarcodeException($"Boleto block {block + 1} check digit should be {expected}, got {actual}.");
            barcode.Append(part);
        }

        var digits = barcode.ToString();
        CheckCollectionGeneralDigit(digits, mod10);
        return new BoletoPayload(digits, line);
    }

    private static void CheckFieldDigit(string line, int start, int length, int field)
    {
        var expected = ChecksumCalculator.Mod10Febraban(line.AsSpan(start, length));
        var actual = line[start + length] - '0';
        if (actual != expected)
            throw new InvalidBarcodeException($"Boleto field {field} check digit should be {expected}, got {actual}.");
    }

    private static void CheckBankGeneralDigit(string barcode)
    {
        var expected = ChecksumCalculator.Mod11Febraban((barcode.Substring(0, 4) + barcode.Substring(5)).AsSpan());
        var actual = barcode[4] - '0';
        if (actual != expected)
            throw new InvalidBarcodeException($"Boleto general check digit (position 5) should be {expected}, got {actual}.");
    }

    // Currency code (position 4) is 9 for the real (BCB Carta-Circular 2.926/2000). The one exception is the FEBRABAN
    // "Situação 2" slip: bank 988, currency 0, factor 0000, and "00" + the 8-digit ISPB in the amount field.
    private static void CheckBankCurrency(string barcode)
    {
        if (barcode[3] == '9' || IsSituation2(barcode)) return;
        throw new InvalidBarcodeException(barcode[3] == '0'
            ? "Boleto currency code 0 is only valid on a FEBRABAN Situação 2 slip (bank 988, factor 0000, amount field 00 + ISPB)."
            : $"Boleto currency code (position 4) must be 9 (real), got '{barcode[3]}'.");
    }

    private static bool IsSituation2(string barcode) =>
        barcode[3] == '0' && barcode.StartsWith("988", StringComparison.Ordinal) &&
        string.CompareOrdinal(barcode, 5, "000000", 0, 6) == 0; // factor 0000 and the zeros padding the ISPB

    private static void CheckCollectionGeneralDigit(string barcode, bool mod10)
    {
        var expected = CollectionDigit((barcode.Substring(0, 3) + barcode.Substring(4)).AsSpan(), mod10);
        var actual = barcode[3] - '0';
        if (actual != expected)
            throw new InvalidBarcodeException($"Boleto general check digit (position 4) should be {expected}, got {actual}.");
    }

    private static bool CollectionUsesMod10(string digits) => digits[2] switch
    {
        '6' or '7' => true,
        '8' or '9' => false,
        _ => throw new InvalidBarcodeException($"Collection boleto value identifier (3rd digit) must be 6, 7, 8 or 9, got '{digits[2]}'."),
    };

    // Arrecadação Modulo 11: remainder 0 or 1 gives 0, remainder 10 gives 1 (unlike the bank boleto rule).
    private static int CollectionDigit(ReadOnlySpan<char> digits, bool mod10)
    {
        if (mod10) return ChecksumCalculator.Mod10Febraban(digits);
        var remainder = ChecksumCalculator.Mod11Remainder(digits);
        return remainder < 2 ? 0 : 11 - remainder;
    }

    private static char Mod10(string digits) => (char)('0' + ChecksumCalculator.Mod10Febraban(digits.AsSpan()));

    private static decimal ParseCents(string digits) => long.Parse(digits, CultureInfo.InvariantCulture) / 100m;

    private static string DigitsOnly(string input, string paramName)
    {
        if (input is null) throw new ArgumentNullException(paramName);

        var sb = new StringBuilder(input.Length);
        foreach (var c in input)
        {
            if (c is >= '0' and <= '9') sb.Append(c);
            else if (c is not ('.' or '-' or ' ')) throw new InvalidBarcodeException($"Boleto accepts digits, dots, dashes and spaces only; found '{c}'.");
        }

        return sb.ToString();
    }

    private static string FormatBankLine(string d) =>
        $"{d.Substring(0, 5)}.{d.Substring(5, 5)} {d.Substring(10, 5)}.{d.Substring(15, 6)} {d.Substring(21, 5)}.{d.Substring(26, 6)} {d[32]} {d.Substring(33)}";

    private static string FormatCollectionLine(string d) =>
        $"{d.Substring(0, 11)}-{d[11]} {d.Substring(12, 11)}-{d[23]} {d.Substring(24, 11)}-{d[35]} {d.Substring(36, 11)}-{d[47]}";
}
