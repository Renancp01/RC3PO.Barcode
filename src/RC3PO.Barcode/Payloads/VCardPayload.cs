using System.Text;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Payloads;

/// <summary>
/// vCard 3.0 contact (RFC 2426) for QR codes. Text values are escaped, lines end with CRLF and are folded at 75 octets.
/// Empty properties are left out.
/// </summary>
public sealed class VCardPayload
{
    private const int MaxLineOctets = 75;

    /// <summary>Given name (vCard <c>N</c> and <c>FN</c>).</summary>
    public string? FirstName { get; set; }

    /// <summary>Family name (vCard <c>N</c> and <c>FN</c>).</summary>
    public string? LastName { get; set; }

    /// <summary>Company or organization (vCard <c>ORG</c>); used as the formatted name when no first or last name is set.</summary>
    public string? Organization { get; set; }

    /// <summary>Job title (vCard <c>TITLE</c>).</summary>
    public string? Title { get; set; }

    // shortcut: one phone, e-mail and address, no TYPE parameters; add lists with types when callers need several.
    /// <summary>Telephone number (vCard <c>TEL</c>), written as given; must not contain line breaks.</summary>
    public string? Phone { get; set; }

    /// <summary>E-mail address (vCard <c>EMAIL</c>), written as given; must not contain line breaks.</summary>
    public string? Email { get; set; }

    /// <summary>Web address (vCard <c>URL</c>), written as given; must not contain line breaks.</summary>
    public string? Url { get; set; }

    /// <summary>Street address (street part of vCard <c>ADR</c>).</summary>
    public string? Street { get; set; }

    /// <summary>City (locality part of vCard <c>ADR</c>).</summary>
    public string? City { get; set; }

    /// <summary>State or region (vCard <c>ADR</c>).</summary>
    public string? Region { get; set; }

    /// <summary>Postal code (vCard <c>ADR</c>).</summary>
    public string? PostalCode { get; set; }

    /// <summary>Country name (vCard <c>ADR</c>).</summary>
    public string? Country { get; set; }

    /// <summary>Free-text note (vCard <c>NOTE</c>).</summary>
    public string? Note { get; set; }

    /// <summary>The vCard 3.0 text to encode as a QR code.</summary>
    /// <exception cref="InvalidBarcodeException">No first name, last name or organization is set, or <see cref="Phone"/>, <see cref="Email"/> or <see cref="Url"/> contains a line break.</exception>
    public override string ToString()
    {
        var formattedName = (FirstName + " " + LastName).Trim();
        if (formattedName.Length == 0) formattedName = Organization?.Trim() ?? "";
        if (formattedName.Length == 0) throw new InvalidBarcodeException("vCard requires a first name, last name or organization (FN is mandatory).");

        var sb = new StringBuilder();
        AppendLine(sb, "BEGIN:VCARD");
        AppendLine(sb, "VERSION:3.0");
        AppendLine(sb, "N:" + Text(LastName) + ";" + Text(FirstName) + ";;;");
        AppendLine(sb, "FN:" + Text(formattedName));
        AppendText(sb, "ORG", Organization);
        AppendText(sb, "TITLE", Title);
        AppendRaw(sb, "TEL", Phone);
        AppendRaw(sb, "EMAIL", Email);
        AppendRaw(sb, "URL", Url);
        if (!IsEmpty(Street) || !IsEmpty(City) || !IsEmpty(Region) || !IsEmpty(PostalCode) || !IsEmpty(Country))
        {
            AppendLine(sb, "ADR:;;" + Text(Street) + ";" + Text(City) + ";" + Text(Region) + ";" + Text(PostalCode) + ";" + Text(Country));
        }

        AppendText(sb, "NOTE", Note);
        AppendLine(sb, "END:VCARD");
        return sb.ToString();
    }

    private static void AppendText(StringBuilder sb, string name, string? value)
    {
        if (!IsEmpty(value)) AppendLine(sb, name + ":" + Text(value));
    }

    // TEL, EMAIL and URL are not text-typed in RFC 2426, so they are not escaped; a line break would inject properties.
    private static void AppendRaw(StringBuilder sb, string name, string? value)
    {
        if (IsEmpty(value)) return;
        if (value!.IndexOf('\r') >= 0 || value.IndexOf('\n') >= 0)
            throw new InvalidBarcodeException($"vCard {name} must not contain line breaks.");
        AppendLine(sb, name + ":" + value);
    }

    private static string Text(string? value)
    {
        if (IsEmpty(value)) return "";

        var sb = new StringBuilder(value!.Length);
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            switch (c)
            {
                case '\\' or ',' or ';':
                    sb.Append('\\').Append(c);
                    break;
                case '\r':
                    if (i + 1 < value.Length && value[i + 1] == '\n') i++;
                    sb.Append("\\n");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        return sb.ToString();
    }

    // Folds at 75 octets of UTF-8 without splitting a character; continuation lines start with a space, which counts.
    private static void AppendLine(StringBuilder sb, string line)
    {
        var octets = 0;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            var isPair = char.IsHighSurrogate(c) && i + 1 < line.Length && char.IsLowSurrogate(line[i + 1]);
            var size = isPair ? 4 : c < 0x80 ? 1 : c < 0x800 ? 2 : 3;
            if (octets + size > MaxLineOctets)
            {
                sb.Append("\r\n ");
                octets = 1;
            }

            sb.Append(c);
            if (isPair) sb.Append(line[++i]);
            octets += size;
        }

        sb.Append("\r\n");
    }

    private static bool IsEmpty(string? value) => string.IsNullOrEmpty(value);
}
