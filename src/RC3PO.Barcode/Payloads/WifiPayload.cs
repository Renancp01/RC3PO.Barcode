using System.Text;
using RC3PO.Barcode.Exceptions;

namespace RC3PO.Barcode.Payloads;

/// <summary>Security type of a Wi-Fi network.</summary>
public enum WifiAuthentication
{
    /// <summary>WPA or WPA2 (<c>T:WPA</c>).</summary>
    Wpa,

    /// <summary>WEP (<c>T:WEP</c>).</summary>
    Wep,

    /// <summary>Open network without a password (<c>T:nopass</c>).</summary>
    NoPassword,
}

/// <summary>Wi-Fi network QR content (ZXing "WIFI:" format), e.g. <c>WIFI:T:WPA;S:ssid;P:pass;H:true;;</c>.</summary>
public sealed class WifiPayload
{
    /// <summary>Creates the payload of a Wi-Fi network.</summary>
    /// <param name="ssid">Network name; must not be empty.</param>
    /// <param name="password">Network password; required unless <paramref name="authentication"/> is <see cref="WifiAuthentication.NoPassword"/>, where it is ignored.</param>
    /// <param name="authentication">Security type of the network.</param>
    /// <param name="hidden">Whether the network does not broadcast its SSID.</param>
    /// <exception cref="ArgumentNullException"><paramref name="ssid"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidBarcodeException"><paramref name="ssid"/> is empty, or a password is required and <paramref name="password"/> is null or empty.</exception>
    public WifiPayload(string ssid, string? password, WifiAuthentication authentication = WifiAuthentication.Wpa, bool hidden = false)
    {
        if (ssid is null) throw new ArgumentNullException(nameof(ssid));
        if (ssid.Length == 0) throw new InvalidBarcodeException("Wi-Fi SSID must not be empty.");
        if (authentication != WifiAuthentication.NoPassword && string.IsNullOrEmpty(password))
            throw new InvalidBarcodeException($"Wi-Fi {authentication} network requires a password.");

        Ssid = ssid;
        Password = authentication == WifiAuthentication.NoPassword ? null : password;
        Authentication = authentication;
        Hidden = hidden;
    }

    /// <summary>Network name.</summary>
    public string Ssid { get; }

    /// <summary>Network password; null for <see cref="WifiAuthentication.NoPassword"/>.</summary>
    public string? Password { get; }

    /// <summary>Security type of the network.</summary>
    public WifiAuthentication Authentication { get; }

    /// <summary>Whether the network does not broadcast its SSID.</summary>
    public bool Hidden { get; }

    /// <summary>The <c>WIFI:</c> string to encode as a QR code; <c>\</c> <c>;</c> <c>,</c> <c>:</c> and <c>"</c> are backslash-escaped in the SSID and password.</summary>
    public override string ToString()
    {
        var sb = new StringBuilder("WIFI:T:");
        sb.Append(Authentication switch
        {
            WifiAuthentication.Wpa => "WPA",
            WifiAuthentication.Wep => "WEP",
            _ => "nopass",
        });
        sb.Append(";S:");
        Escape(sb, Ssid);
        sb.Append(';');
        if (Password is not null)
        {
            sb.Append("P:");
            Escape(sb, Password);
            sb.Append(';');
        }

        if (Hidden) sb.Append("H:true;");
        return sb.Append(';').ToString();
    }

    private static void Escape(StringBuilder sb, string value)
    {
        foreach (var c in value)
        {
            if (c is '\\' or ';' or ',' or ':' or '"') sb.Append('\\');
            sb.Append(c);
        }
    }
}
