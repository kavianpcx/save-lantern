using System.Text;

namespace SaveLantern.Core;

// LZ-String Base64 wire-compatible with pieroxy/lz-string 1.5.0 (MIT).
internal static class LzString
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    private const string Bad = "Malformed or unsupported RPG Maker MV LZ-String data.";
    private const int MaxDictionary = 1_000_000;

    public static string Encode(string input)
    {
        var literals = new Dictionary<char, int>();
        var fresh = new HashSet<int>();
        var words = new Dictionary<(int, char), int>();
        var dst = new StringBuilder();
        int size = 3, nbits = 2, enlarge = 2;
        int buffer = 0, filled = 0, previous = -1;
        char previousChar = default;

        int Alloc()
        {
            if (size >= MaxDictionary)
                throw new InvalidDataException("RPG Maker MV dictionary exceeds the supported complexity limit.");
            return size++;
        }
        void Bits(int value, int count)
        {
            for (var i = 0; i < count; i++)
            {
                buffer = (buffer << 1) | (value & 1);
                value >>= 1;
                if (++filled == 6)
                {
                    dst.Append(Alphabet[buffer]);
                    if (dst.Length > SaveDocument.Limit)
                        throw new InvalidDataException("Encoded save exceeds 8 MiB.");
                    buffer = filled = 0;
                }
            }
        }
        void Grow()
        {
            if (--enlarge == 0) { enlarge = 1 << nbits; nbits++; }
        }
        void Emit(int code, char first)
        {
            if (fresh.Remove(code))
            {
                bool wide = first > 255;
                Bits(wide ? 1 : 0, nbits);
                Bits(first, wide ? 16 : 8);
                Grow();
            }
            else Bits(code, nbits);
            Grow();
        }
        foreach (var ch in input)
        {
            if (!literals.TryGetValue(ch, out var standalone))
            {
                standalone = Alloc();
                literals[ch] = standalone;
                fresh.Add(standalone);
            }
            if (previous < 0 || !words.TryGetValue((previous, ch), out var combined))
            {
                if (previous >= 0)
                {
                    Emit(previous, previousChar);
                    words[(previous, ch)] = Alloc();
                }
                previous = standalone;
                previousChar = ch;
            }
            else previous = combined;
        }
        if (previous >= 0) Emit(previous, previousChar);
        Bits(2, nbits);
        Bits(0, 6 - filled);
        while ((dst.Length & 3) != 0) dst.Append('=');
        return dst.ToString();
    }

    public static string Decode(string input, int limit)
    {
        if (input.Length == 0 || (input.Length & 3) != 0)
            throw new InvalidDataException(Bad);
        int length = input.TrimEnd('=').Length;
        if (length == 0 || input.Length - length > 3)
            throw new InvalidDataException(Bad);
        for (int i = 0; i < length; i++)
            if (Alphabet.IndexOf(input[i]) < 0) throw new InvalidDataException(Bad);
        int pos = 0, filled = 0, buffer = 0;
        int Bits(int count)
        {
            int value = 0;
            for (int i = 0; i < count; i++)
            {
                if (filled == 0)
                {
                    if (pos >= length) throw new InvalidDataException(Bad);
                    buffer = Alphabet.IndexOf(input[pos++]);
                    filled = 6;
                }
                value |= ((buffer >> --filled) & 1) << i;
            }
            return value;
        }
        int first = Bits(2);
        if (first == 2) return "";
        if (first > 1) throw new InvalidDataException(Bad);
        var current = ((char)Bits(first == 0 ? 8 : 16)).ToString();
        var dict = new List<string> { "", "", "", current };
        var dst = new StringBuilder(current);
        int bits = 3, enlarge = 4;
        void Grow()
        {
            if (enlarge == 0) { enlarge = 1 << bits; bits++; }
        }
        void Add(string s)
        {
            if (dict.Count >= MaxDictionary)
                throw new InvalidDataException("RPG Maker MV dictionary exceeds the supported complexity limit.");
            dict.Add(s);
        }
        while (true)
        {
            int code = Bits(bits);
            if (code == 2) return dst.ToString();
            if (code == 0 || code == 1)
            {
                Add(((char)Bits(code == 0 ? 8 : 16)).ToString());
                code = dict.Count - 1;
                enlarge--;
            }
            Grow();
            string entry = code >= 3 && code < dict.Count
                ? dict[code]
                : code == dict.Count ? current + current[0] : throw new InvalidDataException(Bad);
            if (entry.Length > limit - dst.Length)
                throw new InvalidDataException("Decoded save exceeds 8 MiB.");
            dst.Append(entry);
            Add(current + entry[0]);
            enlarge--;
            current = entry;
            Grow();
        }
    }
}
