namespace CloneDeploy_Server.Backend.Services;

internal static class LinuxVersion
{
    // Keep epochs and distro revisions. Numeric runs can exceed machine integer limits.
    internal static int Compare(string a, string b, bool rpm = false)
    {
        static (string Epoch, string Version, string Release) Split(string text, bool rpm)
        {
            var colon = text.IndexOf(':');
            var epoch = colon < 0 ? "0" : text[..colon];
            var body = text[(colon + 1)..];
            var dash = body.LastIndexOf('-');
            return dash < 0 ? (epoch, body, rpm ? "" : "0") : (epoch, body[..dash], body[(dash + 1)..]);
        }
        var x = Split(a, rpm);
        var y = Split(b, rpm);
        var result = Part(x.Epoch, y.Epoch, rpm);
        if (result == 0) result = Part(x.Version, y.Version, rpm);
        return result == 0 ? Part(x.Release, y.Release, rpm) : result;
    }

    private static int Part(ReadOnlySpan<char> a, ReadOnlySpan<char> b, bool rpm)
    {
        static char Head(ReadOnlySpan<char> s) => s.IsEmpty ? '\0' : s[0];
        static int Order(char c) => c == '~' ? -1 : c == '\0' || char.IsAsciiDigit(c) ? 0 : char.IsAsciiLetter(c) ? c : c + 256;
        static bool Separator(char c) => c is not ('~' or '^') && !char.IsAsciiLetterOrDigit(c);
        while (!a.IsEmpty || !b.IsEmpty)
        {
            if (rpm)
            {
                while (!a.IsEmpty && Separator(a[0])) a = a[1..];
                while (!b.IsEmpty && Separator(b[0])) b = b[1..];
                var x = Head(a);
                var y = Head(b);
                if (x == '~' || y == '~')
                {
                    if (x != y) return x == '~' ? -1 : 1;
                }
                else if (a.IsEmpty || b.IsEmpty) return a.Length.CompareTo(b.Length);
                else if (x == '^' || y == '^')
                {
                    if (x != y) return x == '^' ? -1 : 1;
                }
                else if (char.IsAsciiDigit(x) != char.IsAsciiDigit(y)) return char.IsAsciiDigit(x) ? 1 : -1;
                else if (char.IsAsciiLetter(x))
                {
                    var i = 0;
                    var j = 0;
                    while (i < a.Length && char.IsAsciiLetter(a[i])) i++;
                    while (j < b.Length && char.IsAsciiLetter(b[j])) j++;
                    var cmp = a[..i].SequenceCompareTo(b[..j]);
                    if (cmp != 0) return cmp;
                    a = a[i..];
                    b = b[j..];
                    continue;
                }
                if (x is '~' or '^') { a = a[1..]; b = b[1..]; continue; }
            }
            else
            {
                while ((!a.IsEmpty && !char.IsAsciiDigit(a[0])) || (!b.IsEmpty && !char.IsAsciiDigit(b[0])))
                {
                    var diff = Order(Head(a)) - Order(Head(b));
                    if (diff != 0) return diff;
                    a = a[1..];
                    b = b[1..];
                }
            }
            a = a.TrimStart('0');
            b = b.TrimStart('0');
            var first = 0;
            while (char.IsAsciiDigit(Head(a)) && char.IsAsciiDigit(Head(b)))
            {
                if (first == 0) first = a[0] - b[0];
                a = a[1..];
                b = b[1..];
            }
            if (char.IsAsciiDigit(Head(a))) return 1;
            if (char.IsAsciiDigit(Head(b))) return -1;
            if (first != 0) return first;
        }
        return 0;
    }
}
