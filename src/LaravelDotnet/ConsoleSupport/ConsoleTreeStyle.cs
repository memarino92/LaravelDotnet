namespace LaravelDotnet.ConsoleSupport;

/// <summary>Immutable tree branch and continuation prefixes.</summary>
public sealed class ConsoleTreeStyle
{
    public ConsoleTreeStyle(string prefixEndHasNext, string prefixEndLast, string prefixLeft, string prefixMidHasNext, string prefixMidLast, string prefixRight)
    {
        PrefixEndHasNext = prefixEndHasNext ?? throw new ArgumentNullException(nameof(prefixEndHasNext));
        PrefixEndLast = prefixEndLast ?? throw new ArgumentNullException(nameof(prefixEndLast));
        PrefixLeft = prefixLeft ?? throw new ArgumentNullException(nameof(prefixLeft));
        PrefixMidHasNext = prefixMidHasNext ?? throw new ArgumentNullException(nameof(prefixMidHasNext));
        PrefixMidLast = prefixMidLast ?? throw new ArgumentNullException(nameof(prefixMidLast));
        PrefixRight = prefixRight ?? throw new ArgumentNullException(nameof(prefixRight));
    }
    public string PrefixEndHasNext { get; }
    public string PrefixEndLast { get; }
    public string PrefixLeft { get; }
    public string PrefixMidHasNext { get; }
    public string PrefixMidLast { get; }
    public string PrefixRight { get; }
    public static ConsoleTreeStyle Default() => new("├── ", "└── ", "", "│   ", "    ", "");
    public static ConsoleTreeStyle Box() => new("┃╸ ", "┗╸ ", "", "┃  ", "   ", "");
    public static ConsoleTreeStyle BoxDouble() => new("╠═ ", "╚═ ", "", "║  ", "   ", "");
    public static ConsoleTreeStyle Compact() => new("├ ", "└ ", "", "│ ", "  ", "");
    public static ConsoleTreeStyle Light() => new("|-- ", "`-- ", "", "|   ", "    ", "");
    public static ConsoleTreeStyle Minimal() => new(". ", ". ", "", ". ", "  ", "");
    public static ConsoleTreeStyle Rounded() => new("├─ ", "╰─ ", "", "│  ", "   ", "");
}
