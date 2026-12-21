using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

internal static class PatchSignatureTests
{
    internal static void Run(string gamePath, string pluginPath)
    {
        using var gameStream = File.OpenRead(gamePath);
        using var gamePe = new PEReader(gameStream);
        using var pluginStream = File.OpenRead(pluginPath);
        using var pluginPe = new PEReader(pluginStream);
        var game = gamePe.GetMetadataReader();
        var plugin = pluginPe.GetMetadataReader();
        var provider = new TypeNames();
        var targets = new[]
        {
            (Type: "Eremite.Characters.Villagers.Villager", Method: "GetRoundIcon", Result: "UnityEngine.Sprite", Patch: "Villager_GetRoundIcon_Postfix"),
            (Type: "Eremite.Characters.UI.VillagerPanel", Method: "SetUpMainPanel", Result: "Void", Patch: "VillagerPanel_SetUpMainPanel_Postfix"),
            (Type: "Eremite.Buildings.UI.HouseResidentButton", Method: "SetUpIcon", Result: "Void", Patch: "HouseResidentButton_SetUpIcon_Postfix")
        };
        var pluginType = FindType(plugin, "AdditionalRaceIcons.Plugin");
        var patchedMethods = 0;
        foreach (var handle in pluginType.GetMethods())
        {
            var method = plugin.GetMethodDefinition(handle);
            foreach (var attrHandle in method.GetCustomAttributes())
            {
                var attr = plugin.GetCustomAttribute(attrHandle);
                var name = AttributeName(plugin, attr);
                if (name == "HarmonyLib.HarmonyPrefix" || name == "HarmonyLib.HarmonyTranspiler" || name == "HarmonyLib.HarmonyFinalizer")
                    throw new Exception("Unexpected patch type: " + name);
                if (name == "HarmonyLib.HarmonyPatch") patchedMethods++;
            }
        }
        Require(patchedMethods == targets.Length, "Unexpected number of patch targets");
        foreach (var target in targets)
        {
            var type = FindType(game, target.Type);
            var methods = type.GetMethods().Select(game.GetMethodDefinition)
                .Where(m => game.GetString(m.Name) == target.Method).ToArray();
            Require(methods.Length == 1, "Missing/overloaded target requires review: " + target.Type + "." + target.Method);
            var original = methods.Single();
            var signature = original.DecodeSignature(provider, null);
            Console.WriteLine("TARGET: " + signature.ReturnType + " " + target.Type + "." + target.Method + "(" + string.Join(", ", signature.ParameterTypes) + ")");
            Require((original.Attributes & MethodAttributes.Static) == 0 && signature.GenericParameterCount == 0
                && signature.ParameterTypes.Length == 0 && signature.ReturnType == target.Result,
                "Game signature changed: " + target.Method);
            var patch = pluginType.GetMethods().Select(plugin.GetMethodDefinition)
                .Single(m => plugin.GetString(m.Name) == target.Patch);
            var patchSignature = patch.DecodeSignature(provider, null);
            var expected = target.Result == "Void" ? new[] { target.Type } : new[] { target.Type, "UnityEngine.Sprite&" };
            Require((patch.Attributes & MethodAttributes.Static) != 0 && patchSignature.ReturnType == "Void"
                && patchSignature.GenericParameterCount == 0 && patchSignature.ParameterTypes.SequenceEqual(expected),
                "Postfix signature mismatch: " + target.Patch);
            var parameters = patch.GetParameters().Select(plugin.GetParameter).Where(p => p.SequenceNumber > 0)
                .OrderBy(p => p.SequenceNumber).Select(p => plugin.GetString(p.Name)).ToArray();
            Require(parameters.SequenceEqual(target.Result == "Void" ? new[] { "__instance" } : new[] { "__instance", "__result" }),
                "Harmony injection names changed: " + target.Patch);
            var attributes = patch.GetCustomAttributes().Select(plugin.GetCustomAttribute).ToArray();
            Require(attributes.Count(a => AttributeName(plugin, a) == "HarmonyLib.HarmonyPostfix") == 1,
                "Expected exactly one Postfix: " + target.Patch);
            var annotation = attributes.Single(a => AttributeName(plugin, a) == "HarmonyLib.HarmonyPatch");
            var blob = plugin.GetBlobReader(annotation.Value);
            Require(blob.ReadUInt16() == 1, "Invalid attribute blob");
            var declaredType = blob.ReadSerializedString().Split(",")[0];
            Require(declaredType == target.Type && blob.ReadSerializedString() == target.Method && blob.ReadUInt16() == 0
                && blob.RemainingBytes == 0, "Harmony target annotation changed: " + target.Patch);
            Console.WriteLine("PASS: exact target, instance/return types and static void Postfix injection: " + target.Patch);
        }
    }

    private static TypeDefinition FindType(MetadataReader reader, string name) => reader.TypeDefinitions
        .Select(reader.GetTypeDefinition).Single(t => reader.GetString(t.Namespace) + "." + reader.GetString(t.Name) == name);

    private static string AttributeName(MetadataReader reader, CustomAttribute attribute)
    {
        if (attribute.Constructor.Kind != HandleKind.MemberReference) return "";
        var constructor = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
        if (constructor.Parent.Kind != HandleKind.TypeReference) return "";
        var type = reader.GetTypeReference((TypeReferenceHandle)constructor.Parent);
        return reader.GetString(type.Namespace) + "." + reader.GetString(type.Name);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private sealed class TypeNames : ISignatureTypeProvider<string, object>
    {
        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + string.Join(",", Enumerable.Repeat("", shape.Rank)) + "]";
        public string GetByReferenceType(string elementType) => elementType + "&";
        public string GetFunctionPointerType(MethodSignature<string> signature) => "function-pointer";
        public string GetGenericInstantiation(string type, ImmutableArray<string> arguments) => type + "<" + string.Join(",", arguments) + ">";
        public string GetGenericMethodParameter(object context, int index) => "!!" + index;
        public string GetGenericTypeParameter(object context, int index) => "!" + index;
        public string GetModifiedType(string modifier, string type, bool required) => type;
        public string GetPinnedType(string type) => type;
        public string GetPointerType(string type) => type + "*";
        public string GetPrimitiveType(PrimitiveTypeCode code) => code.ToString();
        public string GetSZArrayType(string type) => type + "[]";
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeDefinition(handle);
            return reader.GetString(type.Namespace) + "." + reader.GetString(type.Name);
        }
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
        {
            var type = reader.GetTypeReference(handle);
            return reader.GetString(type.Namespace) + "." + reader.GetString(type.Name);
        }
        public string GetTypeFromSpecification(MetadataReader reader, object context, TypeSpecificationHandle handle, byte rawTypeKind)
            => reader.GetTypeSpecification(handle).DecodeSignature(this, context);
    }
}
