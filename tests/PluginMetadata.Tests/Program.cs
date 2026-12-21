using System;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

// Read metadata without loading or executing game/plugin assemblies.
internal static class Program
{
    private static void Main(string[] args)
    {
        if (args[0] == "unity-null-types")
        {
            UnityNullMetadataTests.Run(args[1]);
            return;
        }
        if (args[0] == "patch-signatures")
        {
            PatchSignatureTests.Run(args[1], args[2]);
            return;
        }
        if (args[0] == "harmony-discovery")
        {
            HarmonyDiscoveryTests.Run(args[1], args[2]);
            return;
        }
        using var stream = File.OpenRead(args[0]);
        using var pe = new PEReader(stream);
        var reader = pe.GetMetadataReader();
        var assembly = reader.GetAssemblyDefinition();
        Console.WriteLine("Assembly " + reader.GetString(assembly.Name) + " " + assembly.Version);
        foreach (var handle in assembly.GetCustomAttributes())
        {
            var attribute = reader.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference) continue;
            var constructor = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
            if (constructor.Parent.Kind != HandleKind.TypeReference) continue;
            var type = reader.GetTypeReference((TypeReferenceHandle)constructor.Parent);
            if (reader.GetString(type.Namespace) != "System.Reflection") continue;
            var name = reader.GetString(type.Name);
            if (name != "AssemblyFileVersionAttribute" && name != "AssemblyInformationalVersionAttribute") continue;
            var blob = reader.GetBlobReader(attribute.Value);
            if (blob.ReadUInt16() != 1) throw new Exception("Invalid attribute prolog");
            Console.WriteLine(name + " " + blob.ReadSerializedString());
        }
        foreach (var handle in reader.TypeDefinitions)
        {
            var type = reader.GetTypeDefinition(handle);
            foreach (var attributeHandle in type.GetCustomAttributes())
            {
                var attribute = reader.GetCustomAttribute(attributeHandle);
                if (attribute.Constructor.Kind != HandleKind.MemberReference) continue;
                var constructor = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
                if (constructor.Parent.Kind != HandleKind.TypeReference) continue;
                var attributeType = reader.GetTypeReference((TypeReferenceHandle)constructor.Parent);
                if (reader.GetString(attributeType.Namespace) != "BepInEx") continue;
                var name = reader.GetString(attributeType.Name);
                if (name != "BepInPlugin" && name != "BepInDependency") continue;
                var blob = reader.GetBlobReader(attribute.Value);
                if (blob.ReadUInt16() != 1) throw new Exception("Invalid attribute prolog");
                Console.Write(reader.GetString(type.Name) + " " + name + " " + blob.ReadSerializedString());
                if (name == "BepInPlugin")
                    Console.Write(" " + blob.ReadSerializedString() + " " + blob.ReadSerializedString());
                else
                {
                    var signature = reader.GetBlobReader(constructor.Signature);
                    signature.ReadSignatureHeader();
                    if (signature.ReadCompressedInteger() != 2 ||
                        signature.ReadSignatureTypeCode() != SignatureTypeCode.Void ||
                        signature.ReadSignatureTypeCode() != SignatureTypeCode.String ||
                        signature.ReadSignatureTypeCode() != SignatureTypeCode.String)
                        throw new Exception("Dependency must use the GUID/minimum-version constructor (hard dependency)");
                    Console.Write(" " + blob.ReadSerializedString());
                    if (blob.ReadUInt16() != 0)
                        throw new Exception("Unexpected dependency attribute overrides");
                }
                Console.WriteLine();
            }
        }
    }
}
