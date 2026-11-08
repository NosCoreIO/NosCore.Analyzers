using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using VerifyCS = NosCore.Analyzers.Test.CSharpAnalyzerVerifier<
    NosCore.Analyzers.Analyzers.PacketWireFormattingAnalyzer>;

namespace NosCore.Analyzers.Tests
{
    [TestClass]
    public class PacketWireFormattingAnalyzerTests
    {
        private const string Source = @"
using NosCore.Packets.Attributes;

namespace NosCore.Packets.Attributes
{{
    public class PacketIndexAttribute : System.Attribute {{ public PacketIndexAttribute(int index) {{ }} }}
}}

public class MlinfoPacket
{{
    public string Header {{ get; set; }}
    [PacketIndex(0)] public string Names {{ get; set; }}
    [PacketIndex(1)] public string Message {{ get; set; }}
}}

public class Holder
{{
    public string Names {{ get; set; }}
}}

public class Program
{{
    public object Build(string text, int a, int b, int[] values)
    {{
        var target = new {0} {{ {1} = {2} }};
        return target;
    }}
}}";

        private const int Line = 25;

        private static int Column(string packet, string property) => 26 + packet.Length + $" {{ {property} = ".Length;

        [DataTestMethod]
        [DataRow("text.Replace('^', ' ')")]
        [DataRow("text.Replace(\".\", \"|\")")]
        [DataRow("string.Join(\"|\", values)")]
        [DataRow("string.Join('.', values)")]
        [DataRow("string.Join(' ', values)")]
        [DataRow("$\"{a}.{b}\"")]
        [DataRow("$\"{a}|{b}|{text}\"")]
        [DataRow("$\"{text}^\"")]
        [DataRow("a + \".\" + b")]
        public async Task HandBuiltWireFormatOnPacketIsReported(string value)
        {
            var column = Column("MlinfoPacket", "Names");
            var expected = VerifyCS.Diagnostic().WithSpan(Line, column, Line, column + value.Length).WithArguments("Names", Reason(value));
            await VerifyCS.VerifyAnalyzerAsync(string.Format(Source, "MlinfoPacket", "Names", value), expected);
        }

        [DataTestMethod]
        [DataRow("MlinfoPacket", "Names", "text")]
        [DataRow("MlinfoPacket", "Names", "text.Replace('a', 'b')")]
        [DataRow("MlinfoPacket", "Names", "text.Replace(' ', '^')")]
        [DataRow("MlinfoPacket", "Names", "string.Join(\", \", values)")]
        [DataRow("MlinfoPacket", "Names", "$\"{a} points earned.\"")]
        [DataRow("MlinfoPacket", "Names", "\"a.b\"")]
        [DataRow("MlinfoPacket", "Header", "$\"{a}.{b}\"")]
        [DataRow("MlinfoPacket", "Message", "$\"{text} {a}\"")]
        [DataRow("MlinfoPacket", "Message", "string.Join(\" \", values)")]
        [DataRow("Holder", "Names", "string.Join(\"|\", values)")]
        public async Task OtherAssignmentsAreNotReported(string type, string property, string value)
        {
            await VerifyCS.VerifyAnalyzerAsync(string.Format(Source, type, property, value));
        }

        private static string Reason(string value) =>
            value.Contains("Replace") ? "a separator replaced by hand"
            : value.Contains("Join") ? "values joined with a packet separator"
            : value.StartsWith("$") ? "an interpolated string with a packet separator"
            : "a concatenation with a packet separator";
    }
}
