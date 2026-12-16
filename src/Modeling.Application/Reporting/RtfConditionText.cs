using System.Globalization;
using System.Text;

namespace Modeling.Application.Reporting;

/// <summary>将用例条件的 RTF 转成纯文本。复杂嵌入内容保留在原模型中，避免纯文本编辑覆盖图片或字段。</summary>
public static class RtfConditionText
{
    /// <summary>读取源文件 RTF 的段落、字符转义、Unicode 及 ANSI 字节。返回 false 表示可浏览但不适合用纯文本替换。</summary>
    public static bool TryRead(string? value, out string text)
    {
        string raw = value ?? "";
        if (!raw.AsSpan().TrimStart().StartsWith(@"{\rtf", StringComparison.OrdinalIgnoreCase))
        {
            text = raw.ReplaceLineEndings("\n");
            return true;
        }
        raw = raw.Trim();
        var output = new StringBuilder();
        var groups = new Stack<(bool Skip, int Fallback, int Page)>();
        (bool Skip, int Fallback, int Page) state = (false, 1, 1252);
        int fallback = 0;
        bool editable = true, finalParagraph = false;

        void Emit(char ch)
        {
            if (state.Skip) return;
            if (fallback > 0) { fallback--; return; }
            output.Append(ch);
            finalParagraph = false;
        }

        for (int i = 0; i < raw.Length;)
        {
            char token = raw[i++];
            if (token == '{') { groups.Push(state); continue; }
            if (token == '}')
            {
                if (groups.TryPop(out var parent)) state = parent; else editable = false;
                fallback = 0;
                continue;
            }
            if (token is '\r' or '\n') continue;
            if (token != '\\') { Emit(token); continue; }
            if (i == raw.Length) { editable = false; break; }
            char control = raw[i++];
            if (control == '\'')
            {
                // 相邻十六进制字节要一起解码，GBK 等编码的一个汉字可跨两个转义。
                var bytes = new List<byte>();
                while (true)
                {
                    if (i + 2 > raw.Length || !byte.TryParse(raw.AsSpan(i, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
                    { editable = false; break; }
                    if (!state.Skip) { if (fallback > 0) fallback--; else bytes.Add(b); }
                    i += 2;
                    if (i + 2 >= raw.Length || raw[i] != '\\' || raw[i + 1] != '\'') break;
                    i += 2;
                }
                if (bytes.Count > 0)
                {
                    var encoding = state.Page == 65001 ? Encoding.UTF8 : CodePagesEncodingProvider.Instance.GetEncoding(state.Page);
                    if (encoding == null) editable = false;
                    output.Append((encoding ?? Encoding.Latin1).GetString(bytes.ToArray()));
                    finalParagraph = false;
                }
                continue;
            }
            if (!char.IsAsciiLetter(control))
            {
                switch (control)
                {
                    case '*': state.Skip = true; break;
                    case '{': case '}': case '\\': Emit(control); break;
                    case '~': Emit('\u00A0'); break;
                    case '-': Emit('\u00AD'); break;
                    case '_': Emit('\u2011'); break;
                }
                continue;
            }
            int wordStart = i - 1;
            while (i < raw.Length && char.IsAsciiLetter(raw[i])) i++;
            string word = raw[wordStart..i];
            int numberStart = i;
            if (i < raw.Length && raw[i] == '-') i++;
            while (i < raw.Length && char.IsAsciiDigit(raw[i])) i++;
            bool numbered = int.TryParse(raw.AsSpan(numberStart, i - numberStart), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number);
            if (i < raw.Length && raw[i] == ' ') i++;
            if (word == "bin")
            {
                editable = false;
                if (!numbered || number < 0 || number > raw.Length - i) break;
                i += number;
                continue;
            }
            if (word is "pict" or "object" or "field" or "footnote" or "upr" or "trowd") editable = false;
            if (word is "fonttbl" or "colortbl" or "stylesheet" or "info" or "pict" or "object" or "fldinst"
                or "header" or "footer" or "filetbl" or "listtable" or "listoverridetable")
                state.Skip = true;
            if (state.Skip) continue;
            switch (word)
            {
                case "ansicpg" when numbered && number is > 0 and <= 65535: state.Page = number; break;
                case "uc" when numbered && number >= 0: state.Fallback = number; break;
                case "u" when numbered && number is >= short.MinValue and <= ushort.MaxValue:
                    output.Append(unchecked((char)number)); finalParagraph = false; fallback = state.Fallback; break;
                case "par": Emit('\n'); finalParagraph = true; break;
                case "line": Emit('\n'); break;
                case "tab": Emit('\t'); break;
                case "emdash": Emit('—'); break;
                case "endash": Emit('–'); break;
                case "lquote": Emit('‘'); break;
                case "rquote": Emit('’'); break;
                case "ldblquote": Emit('“'); break;
                case "rdblquote": Emit('”'); break;
                case "bullet": Emit('•'); break;
            }
        }
        // RichEdit 文件以 \par 终结最后一个段落，该终结符本身不是新的空行。
        if (finalParagraph && output.Length > 0 && output[^1] == '\n') output.Length--;
        text = output.ToString();
        return editable && groups.Count == 0;
    }

    /// <summary>仅在用户修改后生成 Unicode RTF，转义花括号、反斜杠、制表符及显式换行。</summary>
    public static string? Write(string? text)
    {
        string normalized = (text ?? "").ReplaceLineEndings("\n");
        if (normalized.Length == 0) return null;
        string body = ModelReportGenerator.EscapeRtf(normalized).Replace("\t", @"\tab ").Replace("\n", "\\par\n");
        return @"{\rtf1\ansi\ansicpg1252\uc1\pard " + body + @"\par}";
    }
}
