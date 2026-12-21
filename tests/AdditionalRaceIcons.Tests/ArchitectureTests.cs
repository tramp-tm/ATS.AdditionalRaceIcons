using System;
using System.Collections.Generic;
using System.Reflection;
using AdditionalRaceIcons;
using UnityEngine;

internal static class ArchitectureTests
{
    internal static void Run()
    {
        var type = typeof(Plugin);
        const BindingFlags declared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic;
        var expectedStatic = new Dictionary<string, Type>
        {
            { "IconFiles", typeof(Dictionary<(string Race, bool IsMale), string>) },
            { "Sprites", typeof(Dictionary<(string Race, bool IsMale), Sprite>) },
            { "_hasOwner", typeof(bool) },
            { "_isActive", typeof(bool) }
        };
        foreach (var field in type.GetFields(declared | BindingFlags.Static | BindingFlags.Instance))
        {
            if (!field.IsPrivate)
                throw new Exception("Plugin state must not be externally mutable: " + field.Name);
            if (field.IsStatic)
            {
                if (!expectedStatic.TryGetValue(field.Name, out var expected) || field.FieldType != expected)
                    throw new Exception("New global state requires a lifetime review: " + field.Name);
                expectedStatic.Remove(field.Name);
            }
            if (field.FieldType.IsGenericType && !field.IsInitOnly)
                throw new Exception("Resource/rule collections must be readonly references: " + field.Name);
        }
        if (expectedStatic.Count != 0)
            throw new Exception("Review the global-state contract after changing plugin fields");
        if (type.GetProperties(declared | BindingFlags.Static | BindingFlags.Instance).Length != 0)
            throw new Exception("Do not expose a singleton or cached game state through properties");
        foreach (var method in type.GetMethods(declared | BindingFlags.Static | BindingFlags.Instance))
            if (!method.IsPrivate)
                throw new Exception("Plugin implementation methods must remain private: " + method.Name);
        Console.WriteLine("PASS: private implementation, readonly collections and bounded global state without settlement references");
    }
}
