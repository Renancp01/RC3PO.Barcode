using System.Text;
using RC3PO.Barcode.Core;
using RC3PO.Barcode.Exceptions;
using RC3PO.Barcode.Payloads;
using RC3PO.Barcode.Tests.Support;
using RC3PO.Barcode.Validation;
using ZXing;

namespace RC3PO.Barcode.Tests;

/// <summary>
/// Properties over seeded random input: decode(encode(x)) == x per symbology, and the parsers that take untrusted
/// input reject anything malformed with <see cref="InvalidBarcodeException"/> only. A failure names the seed and input,
/// so it replays exactly.
/// shortcut: plain seeded Random instead of FsCheck (no shrinking) or SharpFuzz (no coverage guidance); upgrade if a
/// failure here is hard to minimise or the parsers grow.
/// </summary>
public class PropertyTests
{
    private const string Printable = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~";
    private const string Digits = "0123456789";

    // ---- encoders ---------------------------------------------------------------------------------------------------

    public static TheoryData<BarcodeType> AllTypes()
    {
        var data = new TheoryData<BarcodeType>();
        foreach (BarcodeType type in Enum.GetValues(typeof(BarcodeType))) data.Add(type);
        return data;
    }

    [Theory, MemberData(nameof(AllTypes))]
    public void AnyText_IsEncodedOrRejectedWithInvalidBarcodeException(BarcodeType type)
    {
        var random = new Random(1000 + (int)type);
        for (var i = 0; i < 300; i++)
        {
            var content = Junk(random);
            try
            {
                BarcodeBuilder.Create(content, type).ToSvg();
            }
            catch (InvalidBarcodeException)
            {
            }
            catch (Exception ex)
            {
                Assert.Fail($"{type}, input #{i} {Show(content)}: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    public static TheoryData<BarcodeType, string, int, int> RoundTripCases => new()
    {
        // type, alphabet, min length, max length
        { BarcodeType.Ean13, Digits, 12, 12 },
        { BarcodeType.Ean8, Digits, 7, 7 },
        { BarcodeType.UpcA, Digits, 11, 11 },
        { BarcodeType.Code128, Printable, 1, 40 },
        { BarcodeType.Code39, "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ -.$/+%", 1, 30 },
        { BarcodeType.Code93, Printable, 1, 30 },
        { BarcodeType.Codabar, "0123456789-$:/.+", 2, 30 }, // 1 character is rejected: no decoder reads it
        { BarcodeType.Itf14, Digits, 13, 13 },
        { BarcodeType.QrCode, Printable + "áéíóúãõçÁÉÇ€日本語😀", 1, 200 },
        { BarcodeType.DataMatrix, Printable, 1, 120 },
        { BarcodeType.Pdf417, Printable, 1, 120 },
        { BarcodeType.Aztec, Printable, 1, 120 },
    };

    [Theory, MemberData(nameof(RoundTripCases))]
    public void ValidText_DecodesToTheSameText(BarcodeType type, string alphabet, int minLength, int maxLength)
    {
        var random = new Random(2000 + (int)type);
        var format = Format(type);
        var twoD = type is BarcodeType.QrCode or BarcodeType.DataMatrix or BarcodeType.Pdf417 or BarcodeType.Aztec;
        for (var i = 0; i < 60; i++)
        {
            var content = Pick(random, alphabet, random.Next(minLength, maxLength + 1));
            var symbol = BarcodeBuilder.Create(content, type).Symbol;
            var expected = twoD ? content : symbol.Text;

            var decoded = ZXingDecoder.Decode(symbol.Matrix, format, quietZone: symbol.QuietZone);

            Assert.True(expected == decoded, $"{type}, input #{i} {Show(content)} decoded as {Show(decoded)}");
        }
    }

    [Fact]
    public void Interleaved2Of5_EvenDigits_DecodeToTheSameDigits()
    {
        var random = new Random(3000);
        for (var i = 0; i < 60; i++)
        {
            var content = Pick(random, Digits, 2 * random.Next(3, 10)); // ZXing reads 6..14 digits or longer
            var symbol = BarcodeBuilder.Create(content, BarcodeType.Interleaved2Of5).Symbol;
            Assert.Equal(content, ZXingDecoder.Decode(symbol.Matrix, BarcodeFormat.ITF, quietZone: symbol.QuietZone));
        }
    }

    // ---- Pix --------------------------------------------------------------------------------------------------------

    [Fact]
    public void Pix_AnyText_ParsesOrThrowsInvalidBarcodeException()
    {
        var random = new Random(4000);
        var valid = ValidPix(random, 50).Select(p => p.ToString()).ToArray();
        for (var i = 0; i < 5000; i++)
        {
            // mostly mutated real payloads, re-signed so the parser gets past the CRC check
            var input = random.Next(4) == 0 ? Junk(random) : Resign(Mutate(random, Unsigned(valid[random.Next(valid.Length)])));
            ParseOrReject(input, PixPayload.Parse, p =>
            {
                Assert.Equal(input, p.ToString());
                Assert.True(PixPayload.TryParse(input, out var again) && again.ToString() == input);
            }, $"Pix input #{i}");
            if (!PixPayload.TryParse(input, out _))
                Assert.Throws<InvalidBarcodeException>(() => PixPayload.Parse(input));
        }
    }

    [Fact]
    public void Pix_Generated_ParsesBackToTheSameFields()
    {
        foreach (var pix in ValidPix(new Random(4100), 500))
        {
            var parsed = PixPayload.Parse(pix.ToString());

            Assert.Equal(pix.Key, parsed.Key);
            Assert.Equal(pix.Location, parsed.Location);
            Assert.Equal(pix.MerchantName, parsed.MerchantName);
            Assert.Equal(pix.MerchantCity, parsed.MerchantCity);
            Assert.Equal(pix.Amount, parsed.Amount);
            Assert.Equal(pix.TxId, parsed.TxId);
            Assert.Equal(pix.Description, parsed.Description);
            Assert.Equal(pix.SingleUse, parsed.SingleUse);
        }
    }

    // ---- boleto -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Boleto_AnyText_ParsesOrThrowsInvalidBarcodeException()
    {
        var random = new Random(5000);
        for (var i = 0; i < 5000; i++)
        {
            var input = random.Next(3) switch
            {
                0 => Junk(random),
                1 => Pick(random, Digits + " .-", random.Next(40, 56)),
                _ => Pick(random, Digits, random.Next(2) == 0 ? 44 : random.Next(46, 49)),
            };
            ParseOrReject(input, BoletoPayload.FromDigitableLine, CheckBoleto, $"boleto line input #{i}");
            ParseOrReject(input, BoletoPayload.FromBarcode, CheckBoleto, $"boleto barcode input #{i}");
        }
    }

    [Fact]
    public void Boleto_ExactlyOneGeneralCheckDigitIsAccepted_AndBothFormsRoundTrip()
    {
        var random = new Random(5100);
        for (var i = 0; i < 1000; i++)
        {
            var collection = random.Next(2) == 0;
            var digits = Pick(random, Digits, 44).ToCharArray();
            if (!collection)
            {
                if (digits[0] == '8') digits[0] = '0'; // a leading 8 makes it a collection boleto
                digits[3] = '9'; // currency: real
            }
            if (collection)
            {
                digits[0] = '8';
                digits[2] = "6789"[random.Next(4)]; // value identifier: mod 10 (6, 7) or mod 11 (8, 9)
            }

            var checkAt = collection ? 3 : 4;
            var accepted = new List<BoletoPayload>();
            for (var d = '0'; d <= '9'; d++)
            {
                digits[checkAt] = d;
                try
                {
                    accepted.Add(BoletoPayload.FromBarcode(new string(digits)));
                }
                catch (InvalidBarcodeException)
                {
                }
            }

            Assert.True(accepted.Count == 1, $"{new string(digits)}: {accepted.Count} check digits accepted");
            CheckBoleto(accepted[0]);
        }
    }

    private static void CheckBoleto(BoletoPayload boleto)
    {
        _ = boleto.Amount;
        _ = boleto.BankCode;
        _ = boleto.DueDate;

        Assert.Equal(boleto.Barcode, BoletoPayload.FromDigitableLine(boleto.DigitableLine).Barcode);
        Assert.Equal(boleto.DigitableLineDigits, BoletoPayload.FromBarcode(boleto.Barcode).DigitableLineDigits);
    }

    // ---- helpers ----------------------------------------------------------------------------------------------------

    private static void ParseOrReject<T>(string input, Func<string, T> parse, Action<T> onSuccess, string label)
    {
        T parsed;
        try
        {
            parsed = parse(input);
        }
        catch (InvalidBarcodeException)
        {
            return;
        }
        catch (Exception ex)
        {
            Assert.Fail($"{label} {Show(input)}: {ex.GetType().Name}: {ex.Message}");
            return;
        }

        onSuccess(parsed);
    }

    private static IEnumerable<PixPayload> ValidPix(Random random, int count)
    {
        const string alnum = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789";
        string[] keys = ["123e4567-e12b-12d1-a456-426655440000", "12345678909", "11222333000181", "fulano@example.com", "+5561912345678"];
        for (var i = 0; i < count; i++)
        {
            var name = Pick(random, alnum + " ", random.Next(1, 26)).Trim();
            var city = Pick(random, alnum + " ", random.Next(1, 16)).Trim();
            if (name.Length == 0) name = "N";
            if (city.Length == 0) city = "C";
            decimal? amount = random.Next(3) == 0 ? null : random.Next(1, 100_000_000) / 100m;
            if (random.Next(2) == 0)
            {
                yield return PixPayload.Dynamic("pix.example.com/qr/v2/" + Pick(random, alnum, random.Next(1, 30)), name, city,
                    amount, singleUse: random.Next(2) == 0);
            }
            else
            {
                var txId = random.Next(2) == 0 ? null : Pick(random, alnum, random.Next(1, 26));
                var description = random.Next(2) == 0 ? null : Pick(random, alnum + " ", random.Next(1, 20)).Trim();
                yield return PixPayload.Static(keys[random.Next(keys.Length)], name, city, amount, txId,
                    string.IsNullOrEmpty(description) ? null : description, singleUse: random.Next(2) == 0);
            }
        }
    }

    private static string Unsigned(string payload) => payload.Substring(0, payload.Length - 8); // drops "6304" + CRC

    private static string Resign(string body)
    {
        var signed = body + "6304";
        return signed + ChecksumCalculator.Crc16Ccitt(Encoding.ASCII.GetBytes(signed)).ToString("X4");
    }

    private static string Mutate(Random random, string s)
    {
        var chars = new List<char>(s);
        for (var n = random.Next(1, 4); n > 0; n--)
        {
            var at = random.Next(chars.Count + 1);
            switch (random.Next(5))
            {
                case 0 when at < chars.Count: chars[at] = Printable[random.Next(Printable.Length)]; break;
                case 1 when at < chars.Count: chars[at] = Digits[random.Next(10)]; break; // lengths and ids are digits
                case 2 when at < chars.Count: chars.RemoveAt(at); break;
                case 3: chars.Insert(at, Printable[random.Next(Printable.Length)]); break;
                default: chars.RemoveRange(at, chars.Count - at); break; // truncate
            }
        }

        return new string(chars.ToArray());
    }

    /// <summary>Anything: empty, control characters, non-ASCII, lone surrogates, occasionally very long.</summary>
    private static string Junk(Random random)
    {
        var length = random.Next(10) == 0 ? random.Next(500, 5000) : random.Next(0, 60);
        var sb = new StringBuilder(length);
        for (var i = 0; i < length; i++)
        {
            sb.Append(random.Next(6) switch
            {
                0 => Digits[random.Next(10)],
                1 => (char)random.Next(0, 32),
                2 => (char)random.Next(0x80, 0x800),
                3 => (char)random.Next(0xD800, 0xE000), // lone surrogate halves
                _ => Printable[random.Next(Printable.Length)],
            });
        }

        return sb.ToString();
    }

    private static string Pick(Random random, string alphabet, int length)
    {
        // alphabet may hold surrogate pairs (emoji): pick whole text elements
        var elements = new List<string>();
        var e = System.Globalization.StringInfo.GetTextElementEnumerator(alphabet);
        while (e.MoveNext()) elements.Add(e.GetTextElement());

        var sb = new StringBuilder();
        for (var i = 0; i < length; i++) sb.Append(elements[random.Next(elements.Count)]);
        return sb.ToString();
    }

    private static string Show(string? s) => s is null ? "null" :
        "\"" + string.Concat(s.Take(80).Select(c => c is >= ' ' and <= '~' ? c.ToString() : $"\\u{(int)c:X4}")) +
        (s.Length > 80 ? $"\"… ({s.Length} chars)" : "\"");

    private static BarcodeFormat Format(BarcodeType type) => type switch
    {
        BarcodeType.Ean13 => BarcodeFormat.EAN_13,
        BarcodeType.Ean8 => BarcodeFormat.EAN_8,
        BarcodeType.UpcA => BarcodeFormat.UPC_A,
        BarcodeType.Code128 => BarcodeFormat.CODE_128,
        BarcodeType.Code39 => BarcodeFormat.CODE_39,
        BarcodeType.Code93 => BarcodeFormat.CODE_93,
        BarcodeType.Codabar => BarcodeFormat.CODABAR,
        BarcodeType.Itf14 => BarcodeFormat.ITF,
        BarcodeType.QrCode => BarcodeFormat.QR_CODE,
        BarcodeType.DataMatrix => BarcodeFormat.DATA_MATRIX,
        BarcodeType.Pdf417 => BarcodeFormat.PDF_417,
        BarcodeType.Aztec => BarcodeFormat.AZTEC,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}
