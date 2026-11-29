using System.Linq;
using Microsoft.CodeAnalysis;

namespace NosCore.Analyzers.Analyzers
{
    internal static class PacketPropertyHelper
    {
        public const string PacketIndexMetadataName = "NosCore.Packets.Attributes.PacketIndexAttribute";

        public static bool IsSerialized(IPropertySymbol property, INamedTypeSymbol packetIndex)
        {
            for (var current = property; current != null; current = current.OverriddenProperty)
            {
                if (current.GetAttributes().Any(a => SymbolEqualityComparer.Default.Equals(a.AttributeClass, packetIndex)))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
