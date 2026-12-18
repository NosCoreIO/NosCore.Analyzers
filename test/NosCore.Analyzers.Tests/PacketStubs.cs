namespace NosCore.Analyzers.Tests
{
    internal static class PacketStubs
    {
        // Braces are doubled: the tests run each source through string.Format.
        public const string PacketIndexAttribute = @"
using NosCore.Packets.Attributes;

namespace NosCore.Packets.Attributes
{{
    public class PacketIndexAttribute : System.Attribute {{ public PacketIndexAttribute(int index) {{ }} }}
}}
";
    }
}
