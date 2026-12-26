using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AiCad.Core
{
    /// <summary>Arabic text helpers: keyword matching that survives the way CAD stores Arabic
    /// (presentation forms, tatweel, diacritics, alef/ya/ta-marbuta variants, Arabic-Indic digits).</summary>
    public static class Arabic
    {
        private static readonly char[] Diacritics =
        {
            '\u064B', '\u064C', '\u064D', '\u064E', '\u064F', '\u0650', '\u0651', '\u0652',
            '\u0653', '\u0654', '\u0655', '\u0656', '\u0657', '\u0658', '\u0670', '\u0640'
        };

        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string n;
            try { n = s.Normalize(NormalizationForm.FormKC); }
            catch (Exception) { n = s; }
            var sb = new StringBuilder(n.Length);
            foreach (char ch in n)
            {
                if (Array.IndexOf(Diacritics, ch) >= 0) continue;
                char c = ch;
                if (c >= '\u0660' && c <= '\u0669') c = (char)('0' + (c - '\u0660'));
                else if (c >= '\u06F0' && c <= '\u06F9') c = (char)('0' + (c - '\u06F0'));
                switch (c)
                {
                    case '\u0623': case '\u0625': case '\u0622': case '\u0671': c = '\u0627'; break; // alef
                    case '\u0649': c = '\u064A'; break;   // alef maqsura -> ya
                    case '\u0626': c = '\u064A'; break;   // ya hamza
                    case '\u0624': c = '\u0648'; break;   // waw hamza
                    case '\u0629': c = '\u0647'; break;   // ta marbuta -> ha
                    case '\u06A9': c = '\u0643'; break;   // persian kaf
                    case '\u06CC': c = '\u064A'; break;   // farsi yeh
                    case '\u00A0': c = ' '; break;
                }
                sb.Append(c);
            }
            return sb.ToString();
        }

        /// <summary>Normalized, lower-cased, whitespace-free form used for keyword matching.</summary>
        public static string Compact(string s)
        {
            string n = Normalize(s);
            var sb = new StringBuilder(n.Length);
            foreach (char c in n)
            {
                if (char.IsWhiteSpace(c)) continue;
                if (c == '\u061F' || c == '?' || c == ':' || c == '\u060C' || c == '.' || c == '-') continue;
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /// <summary>Keyword match that also tries the reversed string, because drawings exported
        /// from some CAD/RTL stacks store Arabic in visual (reversed) order.</summary>
        public static bool ContainsAny(string text, params string[] keys)
        {
            string c = Compact(text);
            string r = Compact(Reverse(text));
            foreach (var k in keys)
            {
                string kk = Compact(k);
                if (c.IndexOf(kk, StringComparison.Ordinal) >= 0) return true;
                if (r.IndexOf(kk, StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        public static string Reverse(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var a = s.ToCharArray();
            Array.Reverse(a);
            return new string(a);
        }

        /// <summary>Visual-order copy for CAD text that must read right-to-left in a viewer that
        /// does not apply bidi itself (AutoCAD SHX/TrueType styles vary). Latin and digit runs are
        /// kept in their original order.</summary>
        public static string ToVisual(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var chars = s.ToCharArray();
            Array.Reverse(chars);
            var sb = new StringBuilder(chars.Length);
            int i = 0;
            while (i < chars.Length)
            {
                char c = chars[i];
                if (IsLatinOrDigit(c))
                {
                    int j = i;
                    while (j < chars.Length && IsLatinOrDigit(chars[j])) j++;
                    for (int k = j - 1; k >= i; k--) sb.Append(chars[k]);
                    i = j;
                }
                else { sb.Append(c); i++; }
            }
            return sb.ToString();
        }

        private static bool IsLatinOrDigit(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')
                   || c == '#' || c == '.' || c == '+' || c == '%' || c == '/' || c == '(' || c == ')';
        }
    }
}
