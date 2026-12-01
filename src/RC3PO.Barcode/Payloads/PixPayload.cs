using System.Globalization;
using System.Text;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Validation;

namespace RC3PO.Barcode.Payloads;

/// <summary>
/// Pix BR Code (Banco Central "Manual de Padrões para Iniciação do Pix", EMV QRCPS-MPM TLV). Encode it as a QR code.
/// <para>
/// Merchant name, city and description are normalized by stripping diacritics ("São Paulo" becomes "Sao Paulo")
/// and trimming; case is kept as given. The result must be printable ASCII, since EMV lengths count characters.
/// </para>
/// </summary>
public sealed class PixPayload
{
    private const string Gui = "br.gov.bcb.pix";
    private const string NoTxId = "***";
    private const int MaxNameLength = 25;
    private const int MaxCityLength = 15;
    private const int MaxTxIdLength = 25;
    private const int MaxKeyLength = 77;
    private const int MaxLocationLength = 99 - 4 - 14 - 4; // field 26 minus the GUI subfield and the URL header

    private readonly string _payload;

    private PixPayload(string? key, string? location, string merchantName, string merchantCity, decimal? amount,
        string txId, string? description, bool singleUse, string? payload)
    {
        Key = key;
        Location = location;
        MerchantName = merchantName;
        MerchantCity = merchantCity;
        Amount = amount;
        TxId = txId;
        Description = description;
        SingleUse = singleUse;
        _payload = payload ?? Build();
    }

    /// <summary>Pix key (CPF, CNPJ, e-mail, +55 phone or EVP); null for a dynamic Pix.</summary>
    public string? Key { get; }

    /// <summary>Payload location URL without scheme (field 26-25); null for a static Pix.</summary>
    public string? Location { get; }

    /// <summary>Receiver name (field 59), normalized to printable ASCII, 1 to 25 characters.</summary>
    public string MerchantName { get; }

    /// <summary>Receiver city (field 60), normalized to printable ASCII, 1 to 15 characters.</summary>
    public string MerchantCity { get; }

    /// <summary>Transaction amount in BRL; null lets the payer type it.</summary>
    public decimal? Amount { get; }

    /// <summary>Transaction id (field 62-05); "***" when none.</summary>
    public string TxId { get; }

    /// <summary>Free text shown to the payer (field 26-02, static Pix only).</summary>
    public string? Description { get; }

    /// <summary>Point of initiation method 12: the QR code must not be paid more than once.</summary>
    public bool SingleUse { get; }

    /// <summary>Static Pix: the key is embedded in the QR code.</summary>
    /// <param name="key">Pix key: CPF, CNPJ, e-mail, <c>+55</c> phone or random key (EVP UUID), 1 to 77 characters; check digits are verified.</param>
    /// <param name="merchantName">Receiver name (field 59), 1 to 25 printable ASCII characters after normalization.</param>
    /// <param name="merchantCity">Receiver city (field 60), 1 to 15 printable ASCII characters after normalization.</param>
    /// <param name="amount">Amount in BRL with at most 2 decimals and greater than zero; null lets the payer type it.</param>
    /// <param name="txId">Up to 25 letters/digits; null or "***" for none.</param>
    /// <param name="description">Free text shown to the payer (field 26-02); null or blank for none. Key and description together must fit in field 26.</param>
    /// <param name="singleUse">Sets point of initiation method 12, so the QR code can be paid only once.</param>
    /// <returns>The static Pix payload; <see cref="ToString"/> gives the BR Code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="key"/> or <paramref name="merchantName"/> or <paramref name="merchantCity"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException">A value is invalid or too long, or contains characters with no ASCII equivalent.</exception>
    public static PixPayload Static(string key, string merchantName, string merchantCity, decimal? amount = null,
        string? txId = null, string? description = null, bool singleUse = false)
    {
        if (key is null) throw new ArgumentNullException(nameof(key));
        ValidateKey(key);

        txId ??= NoTxId;
        if (txId != NoTxId)
        {
            if (txId.Length is 0 or > MaxTxIdLength)
                throw new InvalidBarcodeException($"Pix txid must have 1 to {MaxTxIdLength} characters, got {txId.Length}.");
            foreach (var c in txId)
            {
                if (!IsAsciiLetterOrDigit(c)) throw new InvalidBarcodeException($"Pix txid accepts letters and digits only; found '{c}'.");
            }
        }

        var desc = description is null ? null : Normalize(description, nameof(description));
        if (desc?.Length == 0) desc = null;
        // GUI, key and description share the 99-character field 26.
        var accountLength = 4 + Gui.Length + 4 + key.Length + (desc is null ? 0 : 4 + desc.Length);
        if (accountLength > 99)
            throw new InvalidBarcodeException($"Pix key plus description are too long: field 26 would have {accountLength} characters (max 99).");

        return new PixPayload(key, null, NormalizeName(merchantName), NormalizeCity(merchantCity), ValidateAmount(amount),
            txId, desc, singleUse, null);
    }

    /// <summary>Dynamic Pix: the payer's app fetches the charge from <paramref name="location"/> (PSP URL without "https://").</summary>
    /// <param name="location">PSP payload URL without the scheme, 1 to 77 printable ASCII characters without spaces.</param>
    /// <param name="merchantName">Receiver name (field 59), 1 to 25 printable ASCII characters after normalization.</param>
    /// <param name="merchantCity">Receiver city (field 60), 1 to 15 printable ASCII characters after normalization.</param>
    /// <param name="amount">Amount in BRL with at most 2 decimals and greater than zero; null lets the payer type it.</param>
    /// <param name="singleUse">Sets point of initiation method 12, so the QR code can be paid only once.</param>
    /// <returns>The dynamic Pix payload; <see cref="ToString"/> gives the BR Code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="location"/> or <paramref name="merchantName"/> or <paramref name="merchantCity"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException">A value is invalid or too long, or <paramref name="location"/> includes a scheme.</exception>
    public static PixPayload Dynamic(string location, string merchantName, string merchantCity, decimal? amount = null,
        bool singleUse = false)
    {
        if (location is null) throw new ArgumentNullException(nameof(location));
        if (location.IndexOf("://", StringComparison.Ordinal) >= 0)
            throw new InvalidBarcodeException("Pix location must not include the scheme (\"https://\" is implied).");
        if (location.Length is 0 or > MaxLocationLength)
            throw new InvalidBarcodeException($"Pix location must have 1 to {MaxLocationLength} characters, got {location.Length}.");
        foreach (var c in location)
        {
            if (c is < ' ' or > '~' or ' ') throw new InvalidBarcodeException($"Pix location contains invalid character '{c}'.");
        }

        return new PixPayload(null, location, NormalizeName(merchantName), NormalizeCity(merchantCity), ValidateAmount(amount),
            NoTxId, null, singleUse, null);
    }

    /// <summary>Parses a BR Code, checking the TLV structure, the Pix GUI and the CRC. <see cref="ToString"/> returns the input as is.</summary>
    /// <param name="payload">The BR Code string ("copia e cola"), CRC included.</param>
    /// <returns>The parsed Pix payload.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException">The payload is malformed, has a wrong CRC, or has no Pix account with a key or location.</exception>
    public static PixPayload Parse(string payload)
    {
        if (payload is null) throw new ArgumentNullException(nameof(payload));
        if (payload.Length < 8 || string.CompareOrdinal(payload, payload.Length - 8, "6304", 0, 4) != 0)
            throw new InvalidBarcodeException("Pix payload must end with the CRC field (6304 + 4 hex digits).");

        var expectedCrc = Crc(payload.Substring(0, payload.Length - 4));
        if (!string.Equals(expectedCrc, payload.Substring(payload.Length - 4), StringComparison.OrdinalIgnoreCase))
            throw new InvalidBarcodeException($"Pix CRC should be {expectedCrc}, got {payload.Substring(payload.Length - 4)}.");

        string? key = null, location = null, description = null, name = null, city = null, txId = null;
        decimal? amount = null;
        var singleUse = false;
        var hasPix = false;
        var hasCrc = false;
        var pos = 0;
        while (pos < payload.Length)
        {
            var start = pos;
            var (id, value) = ReadField(payload, ref pos);
            if (start == 0 && (id != 0 || value != "01")) throw new InvalidBarcodeException("Pix payload must start with 000201.");

            switch (id)
            {
                case 1:
                    singleUse = value == "12";
                    break;
                case >= 26 and <= 51 when !hasPix:
                    var sub = 0;
                    string? gui = null;
                    while (sub < value.Length)
                    {
                        var (subId, subValue) = ReadField(value, ref sub);
                        switch (subId)
                        {
                            case 0: gui = subValue; break;
                            case 1: key = subValue; break;
                            case 2: description = subValue; break;
                            case 25: location = subValue; break;
                        }
                    }

                    hasPix = string.Equals(gui, Gui, StringComparison.OrdinalIgnoreCase);
                    if (!hasPix) key = description = location = null;
                    break;
                case 54:
                    if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
                        throw new InvalidBarcodeException($"Pix amount '{value}' is invalid.");
                    amount = parsed;
                    break;
                case 63 when pos != payload.Length:
                    throw new InvalidBarcodeException("Pix CRC field (63) must be the last field.");
                case 63:
                    hasCrc = true;
                    break;
                case 59: name = value; break;
                case 60: city = value; break;
                case 62:
                    var add = 0;
                    while (add < value.Length)
                    {
                        var (addId, addValue) = ReadField(value, ref add);
                        if (addId == 5) txId = addValue;
                    }

                    break;
            }
        }

        // The trailing "6304" may sit inside another field's value; only a real field 63 counts.
        if (!hasCrc) throw new InvalidBarcodeException("Pix payload has no CRC field (63).");
        if (!hasPix || (key is null && location is null))
            throw new InvalidBarcodeException("Pix payload has no br.gov.bcb.pix account with a key or location.");
        if (name is null || city is null) throw new InvalidBarcodeException("Pix payload is missing merchant name (59) or city (60).");

        return new PixPayload(key, location, name, city, amount, txId ?? NoTxId, description, singleUse, payload);
    }

    /// <summary>Like <see cref="Parse"/>, returning false instead of throwing on malformed or tampered payloads.</summary>
    /// <param name="payload">The BR Code string ("copia e cola"), CRC included; may be null.</param>
    /// <param name="result">The parsed payload when this method returns true; otherwise null.</param>
    /// <returns>True when <paramref name="payload"/> is a valid Pix BR Code.</returns>
    public static bool TryParse(string? payload,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)]
        out PixPayload? result)
    {
        result = null;
        if (payload is null) return false;
        try
        {
            result = Parse(payload);
            return true;
        }
        catch (InvalidBarcodeException)
        {
            return false;
        }
    }

    /// <summary>The BR Code string ("copia e cola"), CRC included.</summary>
    public override string ToString() => _payload;

    private string Build()
    {
        var account = new StringBuilder();
        Append(account, 0, Gui);
        if (Location is null)
        {
            Append(account, 1, Key!);
            if (Description is not null) Append(account, 2, Description);
        }
        else
        {
            Append(account, 25, Location);
        }

        var sb = new StringBuilder(160);
        Append(sb, 0, "01");
        if (SingleUse) Append(sb, 1, "12");
        Append(sb, 26, account.ToString());
        Append(sb, 52, "0000");
        Append(sb, 53, "986");
        if (Amount is { } amount) Append(sb, 54, amount.ToString("0.00", CultureInfo.InvariantCulture));
        Append(sb, 58, "BR");
        Append(sb, 59, MerchantName);
        Append(sb, 60, MerchantCity);
        Append(sb, 62, "05" + TxId.Length.ToString("00", CultureInfo.InvariantCulture) + TxId);
        sb.Append("6304");
        var withoutCrc = sb.ToString();
        return withoutCrc + Crc(withoutCrc);
    }

    private static void Append(StringBuilder sb, int id, string value) =>
        sb.Append(id.ToString("00", CultureInfo.InvariantCulture))
            .Append(value.Length.ToString("00", CultureInfo.InvariantCulture))
            .Append(value);

    private static (int Id, string Value) ReadField(string s, ref int pos)
    {
        if (pos + 4 > s.Length) throw new InvalidBarcodeException($"Pix payload is truncated at position {pos}.");
        if (!TryTwoDigits(s, pos, out var id) || !TryTwoDigits(s, pos + 2, out var length))
            throw new InvalidBarcodeException($"Pix payload has a malformed field header at position {pos}.");
        if (pos + 4 + length > s.Length)
            throw new InvalidBarcodeException($"Pix field {id:00} at position {pos} declares {length} characters past the end.");

        var value = s.Substring(pos + 4, length);
        pos += 4 + length;
        return (id, value);
    }

    private static bool TryTwoDigits(string s, int pos, out int value)
    {
        var hi = s[pos] - '0';
        var lo = s[pos + 1] - '0';
        value = hi * 10 + lo;
        return (uint)hi <= 9 && (uint)lo <= 9;
    }

    private static string Crc(string payloadWithCrcHeader) =>
        ChecksumCalculator.Crc16Ccitt(Encoding.UTF8.GetBytes(payloadWithCrcHeader)).ToString("X4", CultureInfo.InvariantCulture);

    private static decimal? ValidateAmount(decimal? amount)
    {
        if (amount is not { } a) return null;
        if (a <= 0) throw new InvalidBarcodeException($"Pix amount must be greater than zero, got {a.ToString(CultureInfo.InvariantCulture)}.");
        // Rounding money silently would charge a different amount than the caller asked for.
        if (decimal.Round(a, 2) != a)
            throw new InvalidBarcodeException($"Pix amount must have at most 2 decimal places, got {a.ToString(CultureInfo.InvariantCulture)}.");
        if (a.ToString("0.00", CultureInfo.InvariantCulture).Length > 13)
            throw new InvalidBarcodeException("Pix amount must fit in 13 characters.");
        return a;
    }

    private static string NormalizeName(string name)
    {
        var normalized = Normalize(name, "merchantName");
        if (normalized.Length is 0 or > MaxNameLength)
            throw new InvalidBarcodeException($"Pix merchant name must have 1 to {MaxNameLength} characters, got {normalized.Length}.");
        return normalized;
    }

    private static string NormalizeCity(string city)
    {
        var normalized = Normalize(city, "merchantCity");
        if (normalized.Length is 0 or > MaxCityLength)
            throw new InvalidBarcodeException($"Pix merchant city must have 1 to {MaxCityLength} characters, got {normalized.Length}.");
        return normalized;
    }

    private static string Normalize(string text, string paramName)
    {
        if (text is null) throw new ArgumentNullException(paramName);

        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (c is < ' ' or > '~') throw new InvalidBarcodeException($"Pix {paramName} contains '{c}', which has no ASCII equivalent.");
            sb.Append(c);
        }

        return sb.ToString();
    }

    private static void ValidateKey(string key)
    {
        if (key.Length is 0 or > MaxKeyLength)
            throw new InvalidBarcodeException($"Pix key must have 1 to {MaxKeyLength} characters, got {key.Length}.");

        if (key[0] == '+')
        {
            if (!key.StartsWith("+55", StringComparison.Ordinal) || key.Length is not (13 or 14) || !AllDigits(key, 1))
                throw new InvalidBarcodeException($"Pix phone key must be +55 followed by area code and number (10 or 11 digits), got '{key}'.");
            return;
        }

        if (key.IndexOf('@') >= 0)
        {
            var at = key.IndexOf('@');
            if (at == 0 || at != key.LastIndexOf('@') || key.IndexOf('.', at) < at + 2 || key[key.Length - 1] == '.' || HasWhitespace(key))
                throw new InvalidBarcodeException($"Pix e-mail key '{key}' is not a valid address.");
            return;
        }

        if (key.Length == 36)
        {
            if (!Guid.TryParseExact(key, "D", out _)) throw new InvalidBarcodeException($"Pix random key (EVP) '{key}' is not a UUID.");
            return;
        }

        if (key.Length == 11 && AllDigits(key, 0))
        {
            if (!IsValidCpf(key)) throw new InvalidBarcodeException($"Pix CPF key '{key}' has invalid check digits.");
            return;
        }

        if (key.Length == 14)
        {
            if (!IsValidCnpj(key)) throw new InvalidBarcodeException($"Pix CNPJ key '{key}' has invalid check digits.");
            return;
        }

        throw new InvalidBarcodeException($"Pix key '{key}' is not a CPF, CNPJ, e-mail, +55 phone or EVP (UUID).");
    }

    private static bool IsValidCpf(string cpf)
    {
        if (AllSame(cpf)) return false;
        var span = cpf.AsSpan();
        return cpf[9] - '0' == CpfCnpjDigit(ChecksumCalculator.Mod11Remainder(span.Slice(0, 9), maxWeight: 10))
            && cpf[10] - '0' == CpfCnpjDigit(ChecksumCalculator.Mod11Remainder(span.Slice(0, 10), maxWeight: 11));
    }

    // Alphanumeric CNPJ (Receita Federal, issued from July 2026): the first 12 characters may be A-Z, valued as ASCII - 48.
    private static bool IsValidCnpj(string cnpj)
    {
        if (AllSame(cnpj) || !AllDigits(cnpj, 12)) return false;
        for (var i = 0; i < 12; i++)
        {
            if (!(cnpj[i] is >= '0' and <= '9' or >= 'A' and <= 'Z')) return false;
        }

        return cnpj[12] - '0' == CnpjDigit(cnpj, 12) && cnpj[13] - '0' == CnpjDigit(cnpj, 13);
    }

    private static int CnpjDigit(string cnpj, int length)
    {
        var sum = 0;
        var weight = 2;
        for (var i = length - 1; i >= 0; i--)
        {
            sum += (cnpj[i] - '0') * weight;
            weight = weight == 9 ? 2 : weight + 1;
        }

        return CpfCnpjDigit(sum % 11);
    }

    private static int CpfCnpjDigit(int remainder) => remainder < 2 ? 0 : 11 - remainder;

    private static bool AllDigits(string s, int start)
    {
        for (var i = start; i < s.Length; i++)
        {
            if (s[i] is < '0' or > '9') return false;
        }

        return true;
    }

    private static bool AllSame(string s)
    {
        for (var i = 1; i < s.Length; i++)
        {
            if (s[i] != s[0]) return false;
        }

        return true;
    }

    private static bool HasWhitespace(string s)
    {
        foreach (var c in s)
        {
            if (char.IsWhiteSpace(c)) return true;
        }

        return false;
    }

    private static bool IsAsciiLetterOrDigit(char c) => c is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z';
}
