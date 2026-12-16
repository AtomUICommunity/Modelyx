using System.Text;

namespace Modeling.Workbench.ViewModels;

/// <summary>在保留原字节的前提下显示 BPM 文件对象中的文本，编辑时沿用原有编码、BOM 和换行。</summary>
internal sealed class BpmEmbeddedText
{
    private readonly Encoding _encoding;
    private readonly string _newline;

    private BpmEmbeddedText(Encoding encoding, string text)
    {
        _encoding = encoding;
        _newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : text.Contains('\r') ? "\r" : "\n";
        Text = text.ReplaceLineEndings("\n");
    }

    /// <summary>供多行编辑框使用的文本。</summary>
    public string Text { get; }

    /// <summary>识别文本 BOM 或严格 UTF-8；无法解码或包含二进制控制字符时交由原样保存路径。</summary>
    public static BpmEmbeddedText? Read(string? hex)
    {
        try
        {
            var bytes = Convert.FromHexString(string.Concat((hex ?? "").Where(c => !char.IsWhiteSpace(c))));
            ReadOnlySpan<byte> data = bytes;
            Encoding encoding = data.StartsWith(Encoding.UTF8.Preamble) ? new UTF8Encoding(true, true)
                : data.StartsWith(Encoding.Unicode.Preamble) ? new UnicodeEncoding(false, true, true)
                : data.StartsWith(Encoding.BigEndianUnicode.Preamble) ? new UnicodeEncoding(true, true, true)
                : new UTF8Encoding(false, true);
            string text = encoding.GetString(data[encoding.Preamble.Length..]);
            return text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')) ? null : new BpmEmbeddedText(encoding, text);
        }
        catch (FormatException) { return null; }
        catch (DecoderFallbackException) { return null; }
    }

    /// <summary>仅在编辑过可读文本时调用，组装与原文件相同编码的字节。</summary>
    public string Encode(string text) => Convert.ToHexString([.. _encoding.Preamble, .. _encoding.GetBytes(text.ReplaceLineEndings(_newline))]);
}
