using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Payloads;

namespace RC3PO.Barcode.Tests.Payloads;

public class WifiPayloadTests
{
    [Fact]
    public void Wpa_Hidden()
    {
        Assert.Equal("WIFI:T:WPA;S:ssid;P:pass;H:true;;", new WifiPayload("ssid", "pass", hidden: true).ToString());
    }

    [Fact]
    public void Wep_Visible()
    {
        Assert.Equal("WIFI:T:WEP;S:Home;P:12345;;", new WifiPayload("Home", "12345", WifiAuthentication.Wep).ToString());
    }

    [Fact]
    public void NoPassword_OmitsPassword()
    {
        Assert.Equal("WIFI:T:nopass;S:Cafe;;", new WifiPayload("Cafe", "ignored", WifiAuthentication.NoPassword).ToString());
    }

    [Fact]
    public void EscapesSpecialCharacters()
    {
        Assert.Equal(@"WIFI:T:WPA;S:a\;b\,c;P:\\x\:y\""z;;", new WifiPayload("a;b,c", "\\x:y\"z").ToString());
    }

    [Fact]
    public void RejectsMissingPasswordOrSsid()
    {
        Assert.Throws<InvalidBarcodeException>(() => new WifiPayload("Home", null));
        Assert.Throws<InvalidBarcodeException>(() => new WifiPayload("", "pass"));
    }
}
