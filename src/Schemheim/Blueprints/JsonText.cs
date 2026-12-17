using System;
using System.Globalization;
using System.Text;

namespace PlanBuild.Blueprints
{
    // Blueprint text fields hold either a JSON string literal or plain text written as is. SimpleJson
    // reads only the first value and matches null/true/false as prefixes, so `nullify the gate` read
    // as null and `"Odin" watches you` as Odin. This decodes a value only when all of it is one literal.
    internal static class JsonText
    {
        public static bool TryDecodeString(string text, out string value)
        {
            value = null;
            if (text == null || text.Length < 2 || text[0] != '"' || text[text.Length - 1] != '"') return false;
            var result = new StringBuilder(text.Length);
            for (int i = 1; i < text.Length - 1; i++)
            {
                char c = text[i];
                // SimpleJson writes control characters other than \b \f \n \r \t as they are, so a raw one
                // inside the literal is accepted; refusing it made such text gain quotes on every save.
                if (c == '"') return false;
                if (c != '\\') { result.Append(c); continue; }
                if (++i >= text.Length - 1) return false;
                switch (text[i])
                {
                    case '"': result.Append('"'); break;
                    case '\\': result.Append('\\'); break;
                    case '/': result.Append('/'); break;
                    case 'b': result.Append('\b'); break;
                    case 'f': result.Append('\f'); break;
                    case 'n': result.Append('\n'); break;
                    case 'r': result.Append('\r'); break;
                    case 't': result.Append('\t'); break;
                    case 'u':
                        if (i + 4 > text.Length - 2) return false;
                        if (!ushort.TryParse(text.Substring(i + 1, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var code)) return false;
                        result.Append((char)code);
                        i += 4;
                        break;
                    default: return false;
                }
            }
            value = result.ToString();
            return true;
        }

        // What a piece's info field reads back as: a whole JSON string literal decoded, the bare word null
        // as no text, anything else exactly as written.
        public static string ReadInfo(string text)
        {
            if (string.IsNullOrEmpty(text) || text == "\"\"" || text == "null") return null;
            return TryDecodeString(text, out var value) ? value : text;
        }
    }
}
