using System.Collections.Generic;
using System.Linq;
using Mono.Cecil;
using Xunit;

namespace SeaPowerKeel.Tests.Parts;

// The stub gets the class Keel and calls Boot, which loads the contract's DLL. Whatever the runtime loads until then must not need that
// DLL: Unity's Mono does not look for it next to Keel, and no mod started (test VM, 2026-12-28).
public class BootTests
{
    private const string Contract = "SeaPowerKeel.Contract";

    private readonly HashSet<string> seen = new();
    private readonly List<string> needContract = new();

    [Fact]
    public void Nothing_needs_the_contract_before_Boot_has_loaded_it()
    {
        using ModuleDefinition module = ModuleDefinition.ReadModule(typeof(Keel).Assembly.Location);
        TypeDefinition keel = module.GetType(typeof(Keel).FullName);
        MethodDefinition boot = keel.Methods.Single(m => m.Name == nameof(Keel.Boot));

        Load(keel, "Keel");
        foreach (object operand in boot.Body.Instructions.Select(i => i.Operand).Concat(boot.Body.Variables.Select(v => v.VariableType)))
        {
            if (operand is MemberReference member)
                Load(member as TypeReference ?? member.DeclaringType, "Boot");
        }

        Assert.Contains(typeof(PluginEntry).FullName, seen);
        Assert.Empty(needContract);
    }

    // A type is loaded with its base, its interfaces and the types of its fields.
    private void Load(TypeReference type, string from)
    {
        if (type is GenericInstanceType generic)
        {
            foreach (TypeReference argument in generic.GenericArguments)
                Load(argument, from);
        }
        type = type?.GetElementType();
        if (type?.Scope.Name == Contract)
            needContract.Add($"{from} > {type.Name}");
        if (type is not TypeDefinition own || !seen.Add(own.FullName))
            return;
        string path = $"{from} > {own.Name}";
        Load(own.BaseType, path);
        foreach (InterfaceImplementation i in own.Interfaces)
            Load(i.InterfaceType, path);
        foreach (FieldDefinition field in own.Fields)
            Load(field.FieldType, path);
    }
}
