using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace SentoBar;

internal static class TimedLyricsDocument
{
    private static readonly TimeSpan MatchBudget=TimeSpan.FromMilliseconds(100);
    private static readonly Regex QrcLines=new(@"\[(\d{1,8}),(\d{1,8})\]([^\[]*)",RegexOptions.CultureInvariant,MatchBudget);
    private static readonly Regex QrcWordStamps=new(@"\((\d{1,8}),(\d{1,8})\)",RegexOptions.CultureInvariant,MatchBudget);

    internal static string ToLrc(string body)
    {
        if(body.Length>1024*1024)throw new InvalidDataException(Localization.Text("Lyrics document is too large."));
        if(!body.TrimStart().StartsWith("<",StringComparison.Ordinal))
        {
            if(LyricTiming.Parse(body).Length>0)return body;
            return QrcToLrc(body);
        }
        using var input=new StringReader(body);
        using var reader=XmlReader.Create(input,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=1024*1024});
        var xml=XDocument.Load(reader,LoadOptions.PreserveWhitespace);
        var qrc=xml.Descendants().Attributes("LyricContent").FirstOrDefault();
        if(qrc!=null)return QrcToLrc(qrc.Value);

        var result=new StringBuilder();
        var paragraphs=xml.Descendants().Where(e=>e.Name.LocalName=="p").Take(5000)
            .Select(paragraph=>(Paragraph:paragraph,Start:Time(paragraph.Attribute("begin")?.Value)))
            .Where(item=>item.Start.HasValue && !string.IsNullOrWhiteSpace(item.Paragraph.Value)).ToArray();
        for(int i=0;i<paragraphs.Length;i++)
        {
            var (paragraph,start)=paragraphs[i];
            result.Append('[').Append(Stamp(start!.Value)).Append(']');
            AppendTtmlNodes(result,paragraph,0);
            result.AppendLine();
            var end=Time(paragraph.Attribute("end")?.Value);
            if(end>start && (i+1==paragraphs.Length || paragraphs[i+1].Start-end>1))
                result.Append('[').Append(Stamp(end.Value)).AppendLine("]");
        }
        return result.ToString();
    }

    private static void AppendTtmlNodes(StringBuilder result,XElement element,int depth)
    {
        if(depth>32)throw new InvalidDataException(Localization.Text("Lyrics document is too deeply nested."));
        // The text between spans carries the source's word boundaries. Adjacent spans can be syllables in one word.
        foreach(var node in element.Nodes())
        {
            if(node is XText text)
            {
                result.Append(Whitespace(text.Value));
                continue;
            }
            if(node is not XElement child)continue;
            if(child.Name.LocalName=="br")
            {
                result.Append(' ');
                continue;
            }
            var begin=Time(child.Attribute("begin")?.Value);
            var end=Time(child.Attribute("end")?.Value);
            if(child.Name.LocalName=="span" && begin is double start && end is double finish && finish>=start && !child.Elements().Any())
            {
                AppendTimedPart(result,start,finish,Whitespace(child.Value));
                continue;
            }
            AppendTtmlNodes(result,child,depth+1);
        }
    }

    private static string QrcToLrc(string qrc)
    {
        var result=new StringBuilder();
        foreach(Match line in QrcLines.Matches(qrc).Cast<Match>().Take(5000))
        {
            double start=Milliseconds(line.Groups[1].Value);
            if(start>86400)continue;
            string content=line.Groups[3].Value;
            result.Append('[').Append(Stamp(start)).Append(']');
            int from=0;
            foreach(Match word in QrcWordStamps.Matches(content))
            {
                double wordStart=Milliseconds(word.Groups[1].Value);
                double wordEnd=wordStart+Milliseconds(word.Groups[2].Value);
                string text=Whitespace(content[from..word.Index]);
                if(wordEnd<=86400)AppendTimedPart(result,wordStart,wordEnd,text);
                else result.Append(text);
                from=word.Index+word.Length;
            }
            result.AppendLine(Whitespace(content[from..]));
        }
        return result.ToString();
    }

    private static string Whitespace(string value)=>Regex.Replace(value,@"\s+"," ",RegexOptions.CultureInvariant,MatchBudget);
    private static double Milliseconds(string value)=>double.Parse(value,CultureInfo.InvariantCulture)/1000;
    internal static string Stamp(double seconds)
    {
        long milliseconds=(long)Math.Round(seconds*1000);
        return (milliseconds/60000).ToString("00",CultureInfo.InvariantCulture)+":"+((milliseconds%60000)/1000d).ToString("00.000",CultureInfo.InvariantCulture);
    }

    // Both formats share the LRC lookup and caching pipeline. Keep explicit end times through that conversion.
    internal static void AppendTimedPart(StringBuilder result,double start,double end,string text) =>
        result.Append('<').Append(Stamp(start)).Append('>').Append(text).Append("</").Append(Stamp(end)).Append('>');

    private static double? Time(string? text)
    {
        if(string.IsNullOrWhiteSpace(text))return null;
        if(text.EndsWith("ms",StringComparison.Ordinal) && double.TryParse(text[..^2],NumberStyles.Float,CultureInfo.InvariantCulture,out var milliseconds))return double.IsFinite(milliseconds)&&milliseconds>=0 && milliseconds<=86400000?milliseconds/1000:null;
        if(text.EndsWith("s",StringComparison.Ordinal) && double.TryParse(text[..^1],NumberStyles.Float,CultureInfo.InvariantCulture,out var seconds))return double.IsFinite(seconds)&&seconds>=0 && seconds<=86400?seconds:null;
        var parts=text.Split(':');double value=0;
        foreach(string part in parts){if(!double.TryParse(part,NumberStyles.Float,CultureInfo.InvariantCulture,out var n) || !double.IsFinite(n) || n<0)return null;value=value*60+n;}
        return value<=86400?value:null;
    }
}
