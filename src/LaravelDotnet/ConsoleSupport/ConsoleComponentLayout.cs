using System.Text;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>The element layout rules used by Laravel's fixed console message views.</summary>
internal sealed class ConsoleComponentLayout(int terminalWidth)
{
    private static readonly Regex Styling=new(@"\<[\w=#/;,:.&,%?-]+\>|\x1b\[\d+m",RegexOptions.ECMAScript|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2));
    private static readonly Regex Space=new(@"\s+",RegexOptions.ECMAScript|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(2));
    internal sealed class Node
    {
        internal List<object> Children=[];
        internal bool First=true,Block,Flex,Full,Upper,Repeat;
        internal int? Width;
        internal int Max,L,R,T,B,PL,PR,PT,PB;
        internal string? Background,Foreground;
        internal List<Node> Parents=[];
    }
    internal static Node Element(params object[] children)=>new() {Children=children.ToList()};
    internal static string Text(string value)=>Space.Replace(value.Replace("\0","",StringComparison.Ordinal)," ").Trim(' ','\t','\r','\n','\0','\v');
    private static int Length(string text)=>checked((int)UnicodeTextWidth.Measure(Styling.Replace(text,"")));
    private static string Repeat(string value,int count)
    {
        if(count<0) throw new ArgumentException("str_repeat(): Argument #2 ($times) must be greater than or equal to 0");
        return string.Concat(Enumerable.Repeat(value,count));
    }
    internal string Render(Node node)
    {
        foreach(var child in node.Children.OfType<Node>())
        {
            child.Parents=[..node.Parents,node]; child.Background??=node.Background; child.Foreground??=node.Foreground;
        }
        if(node.Flex)
        {
            var elements=node.Children.OfType<Node>().ToArray();
            var total=elements.Sum(Measure);
            var flexed=elements.Where(child=>child.Repeat).ToArray();
            var width=Math.Max(0,ParentWidth(node.Parents.Append(node))-total+flexed.Sum(child=>Measure(child)-child.L-child.R));
            for(var index=0;index<flexed.Length;index++) flexed[index].Width=checked((int)(width/flexed.Length+(index==flexed.Length-1?width%flexed.Length:0)));
        }
        var content=string.Concat(node.Children.Select(child=>child is Node element?Render(element):(string)child));
        if(node.Repeat) content=Repeat(".",terminalWidth<0?terminalWidth:Math.Min(terminalWidth,node.Width??terminalWidth));
        if(node.Upper) content=Str.Upper(content);
        content=ApplyWidth(node,content);
        content=Regex.Replace(content,"\n",_=>Repeat(" ",node.R+node.PR)+"\n"+Repeat(" ",node.L+node.PL));
        content=Regex.Replace(content,@"\r[ \t]?","\n");
        var tag=(node.Background is null?"":"bg="+node.Background)+(node.Foreground is null?"":(node.Background is null?"":";")+"fg="+node.Foreground);
        var formatted=Repeat(" ",node.L)+(tag.Length==0?"":"<"+tag+">")+Repeat(" ",node.PL)+content+Repeat(" ",node.PR)+(tag.Length==0?"":"</>")+Repeat(" ",node.R);
        var empty=content.Length==0?formatted:formatted.Replace(content,Repeat(" ",Length(content)),StringComparison.Ordinal);
        return (node.Block||node.Flex)&&!node.First?"\n"+Finish():Finish();
        string Finish()=>Repeat("\n",node.T)+(node.PT>0?empty+"\n":"")+formatted+(node.PB>0?"\n"+empty:"")+Repeat("\n",node.B);
    }
    private long Measure(Node node)
    {
        if(node.Repeat && node.Width is null)
        {
            if(terminalWidth<0) _=Repeat(".",terminalWidth);
            return (long)terminalWidth+node.L+node.R;
        }
        return Length(Render(node));
    }
    private int ParentWidth(IEnumerable<Node> parents)
    {
        var width=terminalWidth;
        foreach(var parent in parents)
        {
            var value=parent.Full?width:parent.Width is >0?parent.Width.Value+parent.L+parent.R:width;
            width=parent.Max>0?Math.Min(parent.Max,value):value;
            width-=parent.L+parent.R+parent.PL+parent.PR;
        }
        return width;
    }
    private string ApplyWidth(Node node,string content)
    {
        if(!node.Full && node.Width is null) return content;
        if(!node.Full && node.Width==0) return "";
        var width=node.Full?ParentWidth(node.Parents)-node.L-node.R:node.Width!.Value;
        if(node.Max>0) width=Math.Min(node.Max,width);
        width-=node.PL+node.PR;
        var newlines=Regex.Matches(content,"\n+"); width=checked(width*(newlines.Count+1)+(newlines.Count==0?0:newlines[0].Length));
        var length=Length(content);
        if(length<=width)
        {
            var space=width-length;
            return node.Full?Repeat(" ",space/2)+content+Repeat(" ",(space+1)/2):content+Repeat(" ",space);
        }
        var matches=Styling.Matches(content); var plain=Styling.Replace(content,"");
        string trimmed;
        try {trimmed=UnicodeTextWidth.Prefix(plain,width).TrimEnd(' ','\t','\r','\n','\0','\v');}
        catch(ArgumentOutOfRangeException) {throw new ArgumentException("mb_strimwidth(): Argument #3 ($width) is out of range");}
        var bytes=Encoding.UTF8.GetBytes(trimmed).ToList();
        foreach(Match match in matches)
        {
            var offset=Encoding.UTF8.GetByteCount(content.AsSpan(0,match.Index)); bytes.InsertRange(Math.Min(offset,bytes.Count),Encoding.UTF8.GetBytes(match.Value));
        }
        return Encoding.UTF8.GetString(bytes.ToArray());
    }
}
