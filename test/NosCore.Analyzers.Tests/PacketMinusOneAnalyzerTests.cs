using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using VerifyCS = NosCore.Analyzers.Test.CSharpAnalyzerVerifier<
    NosCore.Analyzers.Analyzers.PacketMinusOneAnalyzer>;

namespace NosCore.Analyzers.Tests
{
    [TestClass]
    public class PacketMinusOneAnalyzerTests
    {
        private const string Source = @"
using NosCore.Packets.Attributes;

namespace NosCore.Packets.Attributes
{{
    public class PacketIndexAttribute : System.Attribute {{ public PacketIndexAttribute(int index) {{ }} }}
}}

public class InfoPacket
{{
    [PacketIndex(0)] public long? VisualId {{ get; set; }}
    [PacketIndex(1)] public short? PositionX {{ get; set; }}
    [PacketIndex(2)] public sbyte Slot {{ get; set; }}
    public int Local {{ get; set; }}
}}

public class Program
{{
    public object Build(bool flag, short? x, long id)
    {{
        var target = new InfoPacket {{ {0} = {1} }};
        return target;
    }}
}}";

        private const int Line = 21;

        [DataTestMethod]
        [DataRow("VisualId", "-1", "-1")]
        [DataRow("PositionX", "-1", "-1")]
        [DataRow("PositionX", "x ?? -1", "-1")]
        [DataRow("VisualId", "flag ? id : -1", "-1")]
        public async Task MinusOneIsReported(string property, string value, string reported)
        {
            var column = 39 + property.Length + 3 + value.LastIndexOf(reported);
            var expected = VerifyCS.Diagnostic().WithSpan(Line, column, Line, column + reported.Length).WithArguments(property);
            await VerifyCS.VerifyAnalyzerAsync(string.Format(Source, property, value), expected);
        }

        [DataTestMethod]
        [DataRow("PositionX", "null")]
        [DataRow("PositionX", "x")]
        [DataRow("VisualId", "id - 1")]
        [DataRow("VisualId", "0")]
        [DataRow("Local", "-1")]
        [DataRow("Slot", "-1")]
        public async Task OtherValuesAreNotReported(string property, string value)
        {
            await VerifyCS.VerifyAnalyzerAsync(string.Format(Source, property, value));
        }
    }
}
