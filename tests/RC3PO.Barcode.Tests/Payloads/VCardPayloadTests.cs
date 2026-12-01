using System.Text;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Payloads;

namespace RC3PO.Barcode.Tests.Payloads;

public class VCardPayloadTests
{
    [Fact]
    public void FullCard()
    {
        var card = new VCardPayload
        {
            FirstName = "Maria",
            LastName = "Souza",
            Organization = "ACME Ltda",
            Title = "Engenheira",
            Phone = "+5511999990000",
            Email = "maria@example.com",
            Url = "https://example.com",
            Street = "Rua A, 10",
            City = "São Paulo",
            Region = "SP",
            PostalCode = "01000-000",
            Country = "Brasil",
            Note = "Linha 1\nLinha 2; fim",
        };

        Assert.Equal(
            "BEGIN:VCARD\r\n" +
            "VERSION:3.0\r\n" +
            "N:Souza;Maria;;;\r\n" +
            "FN:Maria Souza\r\n" +
            "ORG:ACME Ltda\r\n" +
            "TITLE:Engenheira\r\n" +
            "TEL:+5511999990000\r\n" +
            "EMAIL:maria@example.com\r\n" +
            "URL:https://example.com\r\n" +
            "ADR:;;Rua A\\, 10;São Paulo;SP;01000-000;Brasil\r\n" +
            "NOTE:Linha 1\\nLinha 2\\; fim\r\n" +
            "END:VCARD\r\n",
            card.ToString());
    }

    [Fact]
    public void MinimalCard_OmitsEmptyProperties()
    {
        Assert.Equal("BEGIN:VCARD\r\nVERSION:3.0\r\nN:;Ana;;;\r\nFN:Ana\r\nEND:VCARD\r\n", new VCardPayload { FirstName = "Ana" }.ToString());
    }

    [Fact]
    public void EscapesBackslashAndComma()
    {
        Assert.Contains("ORG:A\\\\B\\, C\r\n", new VCardPayload { Organization = "A\\B, C" }.ToString());
    }

    [Fact]
    public void FoldsAt75Octets()
    {
        var text = new VCardPayload { FirstName = "Ana", Note = new string('a', 100) }.ToString();

        Assert.Contains("NOTE:" + new string('a', 70) + "\r\n " + new string('a', 30) + "\r\n", text);
    }

    [Fact]
    public void FoldsMultiByteWithoutSplittingCharacters()
    {
        var text = new VCardPayload { FirstName = "Ana", Note = new string('é', 40) }.ToString();

        Assert.Contains("NOTE:" + new string('é', 35) + "\r\n " + new string('é', 5) + "\r\n", text);
        foreach (var line in text.Split(["\r\n"], StringSplitOptions.None))
        {
            Assert.True(Encoding.UTF8.GetByteCount(line) <= 75);
        }
    }

    [Fact]
    public void RejectsMissingNameAndLineBreakInjection()
    {
        Assert.Throws<InvalidBarcodeException>(() => new VCardPayload { Phone = "1" }.ToString());
        Assert.Throws<InvalidBarcodeException>(() => new VCardPayload { FirstName = "Ana", Email = "a@b.c\r\nNOTE:x" }.ToString());
    }
}
