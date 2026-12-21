using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

internal static class UnityNullMetadataTests
{
    internal static void Run(string managedPath)
    {
        var readers = new Dictionary<string, PEReader>();
        MetadataReader Read(string assembly)
        {
            if (!readers.TryGetValue(assembly, out var pe))
            {
                pe = new PEReader(ImmutableBytes(Path.Combine(managedPath, assembly + ".dll")));
                readers.Add(assembly, pe);
            }
            return pe.GetMetadataReader();
        }
        try
        {
            var game = Read("Assembly-CSharp");
            foreach (var name in new[] { "Villager", "RaceModel", "VillagerState", "VillagerPanel", "HouseResidentButton" })
            {
                var type = game.TypeDefinitions.Select(game.GetTypeDefinition).Single(t => game.GetString(t.Name) == name);
                var reader = game;
                var chain = new List<string>();
                while (true)
                {
                    var fullName = reader.GetString(type.Namespace) + "." + reader.GetString(type.Name);
                    chain.Add(fullName);
                    if (fullName == "UnityEngine.Object" || fullName == "System.Object") break;
                    var parent = type.BaseType;
                    if (parent.Kind == HandleKind.TypeDefinition)
                    {
                        type = reader.GetTypeDefinition((TypeDefinitionHandle)parent);
                        continue;
                    }
                    if (parent.Kind != HandleKind.TypeReference) throw new Exception("Unexpected base type: " + fullName);
                    var reference = reader.GetTypeReference((TypeReferenceHandle)parent);
                    var parentName = reader.GetString(reference.Namespace) + "." + reader.GetString(reference.Name);
                    if (parentName == "System.Object") { chain.Add(parentName); break; }
                    var assembly = reader.GetString(reader.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope).Name);
                    reader = Read(assembly);
                    type = reader.TypeDefinitions.Select(reader.GetTypeDefinition)
                        .Single(t => reader.GetString(t.Namespace) + "." + reader.GetString(t.Name) == parentName);
                }
                var unityObject = chain.Last() == "UnityEngine.Object";
                if (unityObject != (name != "VillagerState")) throw new Exception("Null semantics require review: " + name);
                Console.WriteLine("PASS: " + string.Join(" -> ", chain));
            }
        }
        finally
        {
            foreach (var pe in readers.Values) pe.Dispose();
        }
    }

    private static System.Collections.Immutable.ImmutableArray<byte> ImmutableBytes(string path)
        => System.Collections.Immutable.ImmutableArray.CreateRange(File.ReadAllBytes(path));
}
