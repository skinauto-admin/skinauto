using SkinAuto.Client.Domain.Exceptions;
using SkinAuto.Client.Domain.Operators;
using SkinAuto.Client.Domain.Trading;
using System.Reflection;
using System.Reflection.Emit;

namespace SkinAuto.Client.Application.Tests.Domain;

// The multi-venue refactor's one layering rule: the core never references a venue, a venue may reference the core. Folders and
// namespaces state the rule; only this fixture enforces it, which is the price of folders over a project per venue.
public class DomainLayeringTests
{
    private const string VenueNamespace = "SkinAuto.Client.Domain.Venues";

    private const BindingFlags Members =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> Opcodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(OpCode))
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    [Test]
    public void CoreNeverReferencesAVenue()
    {
        var violations = typeof(OperatorId).Assembly.GetTypes()
            .Where(type => !IsVenue(type))
            .SelectMany(type => ReferencesOf(type).Where(IsVenue).Select(target => $"{type.FullName} -> {target.FullName}"))
            .Distinct();

        Assert.That(violations, Is.Empty);
    }

    // Venues/ holds no types until the Steam Market probes, so the rule above passes on an empty set today. This fails if the walk ever
    // stops seeing references, which would otherwise let the rule quietly go green forever.
    [Test]
    public void TheWalkSeesBothKindsOfReference()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ReferencesOf(typeof(SellItem)), Contains.Item(typeof(Currency)));
            Assert.That(ReferencesOf(typeof(OperatorConfig)), Contains.Item(typeof(DomainException)));
        }
    }

    private static bool IsVenue(Type type) =>
        type.Namespace?.StartsWith(VenueNamespace, StringComparison.Ordinal) == true;

    private static IReadOnlyCollection<Type> ReferencesOf(Type type) =>
        [.. Signatures(type).Concat(Bodies(type)).SelectMany(Unwrap).Distinct()];

    private static IEnumerable<Type> Signatures(Type type)
    {
        if (type.BaseType is { } baseType)
        {
            yield return baseType;
        }

        foreach (var contract in type.GetInterfaces())
        {
            yield return contract;
        }

        foreach (var field in type.GetFields(Members))
        {
            yield return field.FieldType;
        }

        foreach (var property in type.GetProperties(Members))
        {
            yield return property.PropertyType;
        }

        foreach (var method in Methods(type))
        {
            foreach (var parameter in method.GetParameters())
            {
                yield return parameter.ParameterType;
            }

            if (method is MethodInfo returning)
            {
                yield return returning.ReturnType;
            }
        }
    }

    private static IEnumerable<Type> Bodies(Type type) => Methods(type).SelectMany(Referenced);

    private static IEnumerable<MethodBase> Methods(Type type) =>
        type.GetMethods(Members).Cast<MethodBase>().Concat(type.GetConstructors(Members));

    // A static call or a thrown exception shows up nowhere in a signature, and a venue helper called from core would be
    // exactly that, so the check has to read method bodies.
    private static IEnumerable<Type> Referenced(MethodBase method)
    {
        if (method.GetMethodBody()?.GetILAsByteArray() is not { } il)
        {
            yield break;
        }

        var typeArguments = method.DeclaringType?.IsGenericType == true ? method.DeclaringType.GetGenericArguments() : null;
        var methodArguments = method.IsGenericMethodDefinition ? method.GetGenericArguments() : null;

        foreach (var token in Tokens(il))
        {
            MemberInfo? member;
            try
            {
                member = method.Module.ResolveMember(token, typeArguments, methodArguments);
            }
            catch (ArgumentException)
            {
                continue;
            }

            foreach (var referenced in Owners(member))
            {
                yield return referenced;
            }
        }
    }

    private static IEnumerable<Type> Owners(MemberInfo? member)
    {
        if (member?.DeclaringType is { } owner)
        {
            yield return owner;
        }

        switch (member)
        {
            case Type type:
                yield return type;
                break;
            case FieldInfo field:
                yield return field.FieldType;
                break;
            case MethodBase method:
                foreach (var parameter in method.GetParameters())
                {
                    yield return parameter.ParameterType;
                }

                if (method is MethodInfo returning)
                {
                    yield return returning.ReturnType;
                }

                break;
        }
    }

    private static IEnumerable<int> Tokens(byte[] il)
    {
        var i = 0;
        while (i < il.Length)
        {
            var code = (short)il[i++];
            if (code == 0xFE)
            {
                code = (short)(0xFE00 | il[i++]);
            }

            // An opcode we cannot size would desynchronise the walk and turn later bytes into nonsense tokens, so stop.
            if (!Opcodes.TryGetValue(code, out var opcode))
            {
                yield break;
            }

            switch (opcode.OperandType)
            {
                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineTok:
                case OperandType.InlineType:
                    yield return BitConverter.ToInt32(il, i);
                    i += 4;
                    break;
                case OperandType.InlineSwitch:
                    i += 4 + (4 * BitConverter.ToInt32(il, i));
                    break;
                default:
                    if (OperandSize(opcode.OperandType) is not { } size)
                    {
                        yield break;
                    }

                    i += size;
                    break;
            }
        }
    }

    private static int? OperandSize(OperandType operand) => operand switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineBrTarget or OperandType.InlineI or OperandType.InlineSig or OperandType.InlineString
            or OperandType.ShortInlineR => 4,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        _ => null,
    };

    private static IEnumerable<Type> Unwrap(Type type)
    {
        while (type.HasElementType)
        {
            type = type.GetElementType()!;
        }

        yield return type;

        foreach (var argument in type.IsGenericType ? type.GetGenericArguments() : [])
        {
            foreach (var inner in Unwrap(argument))
            {
                yield return inner;
            }
        }
    }
}