using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using VerifyCS = NosCore.Analyzers.Test.CSharpAnalyzerVerifier<
    NosCore.Analyzers.Analyzers.PacketBoolNumberAnalyzer>;

namespace NosCore.Analyzers.Tests
{
    [TestClass]
    public class PacketBoolNumberAnalyzerTests
    {
        private const string Source = @"
using NosCore.Packets.Attributes;

namespace NosCore.Packets.Attributes
{{
    public class PacketIndexAttribute : System.Attribute {{ public PacketIndexAttribute(int index) {{ }} }}
}}

public enum Side {{ Left, Right }}

public class InfoPacket
{{
    [PacketIndex(0)] public byte Status {{ get; set; }}
    [PacketIndex(1)] public int Count {{ get; set; }}
    [PacketIndex(2)] public bool Enabled {{ get; set; }}
    [PacketIndex(3)] public Side Side {{ get; set; }}
    public int Local {{ get; set; }}
}}

public class Program
{{
    public object Build(bool flag, int a)
    {{
        var target = new InfoPacket {{ {0} = {1} }};
        return target;
    }}
}}";

        private const int Line = 24;

        [DataTestMethod]
        [DataRow("Count", "flag ? 1 : 0")]
        [DataRow("Count", "flag ? 0 : 1")]
        [DataRow("Status", "(byte)(flag ? 1 : 0)")]
        [DataRow("Count", "System.Convert.ToInt32(flag)")]
        public async Task FlattenedBoolIsReported(string property, string value)
        {
            var column = 39 + property.Length + 3;
            var expected = VerifyCS.Diagnostic().WithSpan(Line, column, Line, column + value.Length).WithArguments(property);
            await VerifyCS.VerifyAnalyzerAsync(string.Format(Source, property, value), expected);
        }

        [DataTestMethod]
        [DataRow("Enabled", "flag")]
        [DataRow("Count", "flag ? a : 0")]
        [DataRow("Count", "flag ? 2 : 1")]
        [DataRow("Count", "System.Convert.ToInt32(a)")]
        [DataRow("Local", "flag ? 1 : 0")]
        [DataRow("Side", "flag ? Side.Right : Side.Left")]
        [DataRow("Count", "(int)(flag ? Side.Right : Side.Left)")]
        public async Task OtherValuesAreNotReported(string property, string value)
        {
            await VerifyCS.VerifyAnalyzerAsync(string.Format(Source, property, value));
        }
    }
}
