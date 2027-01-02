namespace LaravelDotnet.ConsoleSupport;

public sealed class ConsoleTableStyle
{
    private string paddingCharacter = " ", horizontalOutside = "-", horizontalInside = "-", verticalOutside = "|", verticalInside = "|";
    private string[] crossings = Enumerable.Repeat("+", 12).ToArray();
    private ConsoleTablePadding padding = ConsoleTablePadding.Right;
    private string headerTitle = "<fg=black;bg=white;options=bold> %s </>", footerTitle = "<fg=black;bg=white;options=bold> %s </>";
    private string cellHeader = "<info>%s</info>", cellRow = "%s", cellContent = " %s ", border = "%s";
    public string PaddingCharacter
    {
        get => paddingCharacter;
        set { ArgumentNullException.ThrowIfNull(value); if(value.Length == 0) throw new InvalidOperationException("The padding char must not be empty."); paddingCharacter = value; }
    }
    public ConsoleTablePadding Padding
    {
        get => padding;
        set { if(!Enum.IsDefined(value)) throw new ArgumentException("Invalid padding type. Expected one of (STR_PAD_LEFT, STR_PAD_RIGHT, STR_PAD_BOTH)."); padding = value; }
    }
    public string HeaderTitleFormat { get => headerTitle; set => headerTitle = value ?? throw new ArgumentNullException(nameof(value)); }
    public string FooterTitleFormat { get => footerTitle; set => footerTitle = value ?? throw new ArgumentNullException(nameof(value)); }
    public string CellHeaderFormat { get => cellHeader; set => cellHeader = value ?? throw new ArgumentNullException(nameof(value)); }
    public string CellRowFormat { get => cellRow; set => cellRow = value ?? throw new ArgumentNullException(nameof(value)); }
    public string CellRowContentFormat { get => cellContent; set => cellContent = value ?? throw new ArgumentNullException(nameof(value)); }
    public string BorderFormat { get => border; set => border = value ?? throw new ArgumentNullException(nameof(value)); }
    public bool DisplayOutsideBorder { get; set; } = true;
    public IReadOnlyList<string> BorderCharacters => Array.AsReadOnly(new[] { horizontalOutside, verticalOutside, horizontalInside, verticalInside });
    public IReadOnlyList<string> CrossingCharacters => Array.AsReadOnly((string[])crossings.Clone());
    public string CrossingCharacter => crossings[0];
    public ConsoleTableStyle SetPaddingCharacter(string value) { PaddingCharacter = value; return this; }
    public ConsoleTableStyle SetPadding(ConsoleTablePadding value) { Padding = value; return this; }
    public ConsoleTableStyle SetHorizontalBorderCharacters(string outside, string? inside = null)
    {
        ArgumentNullException.ThrowIfNull(outside); horizontalOutside = outside; horizontalInside = inside ?? outside; return this;
    }
    public ConsoleTableStyle SetVerticalBorderCharacters(string outside, string? inside = null)
    {
        ArgumentNullException.ThrowIfNull(outside); verticalOutside = outside; verticalInside = inside ?? outside; return this;
    }
    public ConsoleTableStyle SetCrossingCharacters(string cross, string topLeft, string topMiddle, string topRight, string middleRight,
        string bottomRight, string bottomMiddle, string bottomLeft, string middleLeft, string? topLeftBottom = null, string? topMiddleBottom = null, string? topRightBottom = null)
    {
        string[] values = [cross, topLeft, topMiddle, topRight, middleRight, bottomRight, bottomMiddle, bottomLeft, middleLeft,
            topLeftBottom ?? middleLeft, topMiddleBottom ?? cross, topRightBottom ?? middleRight];
        if(values.Any(value => value is null)) throw new ArgumentNullException(nameof(cross)); crossings = values; return this;
    }
    public ConsoleTableStyle SetDefaultCrossingCharacter(string value) => SetCrossingCharacters(value, value, value, value, value, value, value, value, value);
    public ConsoleTableStyle Clone() { var clone = (ConsoleTableStyle)MemberwiseClone(); clone.crossings = (string[])crossings.Clone(); return clone; }
}
