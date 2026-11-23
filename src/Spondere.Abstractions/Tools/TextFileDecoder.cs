using System.Text;

namespace Spondere.Abstractions.Tools;

/// <summary>
/// Decodes raw file bytes into text. Rejects binary content.
/// Detection order: BOM, then binary sniff, then strict UTF-8, then Latin-1 fallback.
/// </summary>
public static class TextFileDecoder
{
    private const int SampleSize = 8000;
    private const double MaxControlCharacterRatio = 0.30;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static bool TryDecodeTextFile(ReadOnlyMemory<byte> bytes, out string text, out string? error)
    {
        ReadOnlySpan<byte> span = bytes.Span;

        if (TryReadBomEncoding(span, out Encoding? bomEncoding, out int bomLength))
        {
            text = bomEncoding!.GetString(span[bomLength..]);
            error = null;
            return true;
        }

        ReadOnlySpan<byte> sample = span.Length > SampleSize ? span[..SampleSize] : span;
        if (IsBinaryContent(sample))
        {
            text = string.Empty;
            error = "file looks like binary content, not text";
            return false;
        }

        text = DetectTextEncoding(span).GetString(span);
        error = null;
        return true;
    }

    public static bool IsBinaryContent(ReadOnlySpan<byte> sample)
        => HasNullByte(sample) || HasTooManyControlCharacters(sample);

    public static bool HasNullByte(ReadOnlySpan<byte> sample)
        => sample.Contains((byte)0);

    public static bool HasTooManyControlCharacters(ReadOnlySpan<byte> sample)
    {
        if (sample.Length == 0)
            return false;

        int controlCount = 0;
        foreach (byte b in sample)
        {
            if (IsControlByte(b))
                controlCount++;
        }

        return controlCount > sample.Length * MaxControlCharacterRatio;
    }

    public static Encoding DetectTextEncoding(ReadOnlySpan<byte> bytes)
        => IsValidUtf8(bytes) ? StrictUtf8 : Encoding.Latin1;

    public static bool TryReadBomEncoding(ReadOnlySpan<byte> bytes, out Encoding? encoding, out int bomLength)
    {
        if (bytes.StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
        {
            encoding = StrictUtf8;
            bomLength = 3;
            return true;
        }

        if (bytes.StartsWith(new byte[] { 0xFF, 0xFE, 0x00, 0x00 }))
        {
            encoding = new UTF32Encoding(bigEndian: false, byteOrderMark: true);
            bomLength = 4;
            return true;
        }

        if (bytes.StartsWith(new byte[] { 0x00, 0x00, 0xFE, 0xFF }))
        {
            encoding = new UTF32Encoding(bigEndian: true, byteOrderMark: true);
            bomLength = 4;
            return true;
        }

        if (bytes.StartsWith(new byte[] { 0xFF, 0xFE }))
        {
            encoding = Encoding.Unicode;
            bomLength = 2;
            return true;
        }

        if (bytes.StartsWith(new byte[] { 0xFE, 0xFF }))
        {
            encoding = Encoding.BigEndianUnicode;
            bomLength = 2;
            return true;
        }

        encoding = null;
        bomLength = 0;
        return false;
    }

    public static bool IsValidUtf8(ReadOnlySpan<byte> bytes)
    {
        try
        {
            _ = StrictUtf8.GetString(bytes);
            return true;
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static bool IsControlByte(byte b)
        => (b < 0x20 && b != (byte)'\t' && b != (byte)'\n' && b != (byte)'\r' && b != 0x0C) || b == 0x7F;
}
