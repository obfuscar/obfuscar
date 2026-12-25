using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Robustness;

// Checks every token operand of every method body, generic ones included: the runtime cannot be asked to
// prepare an open generic method, so a nil or mismatching token there would otherwise go unnoticed.
static class TokenCheck
{
    static readonly Dictionary<short, OpCode> OpCodes = typeof(System.Reflection.Emit.OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    public static void Run(string path, List<string> errors)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        if (!pe.HasMetadata)
            return;

        var reader = pe.GetMetadataReader();
        foreach (var handle in reader.MethodDefinitions)
        {
            var method = reader.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0)
                continue;

            string Name() => reader.GetString(reader.GetTypeDefinition(method.GetDeclaringType()).Name) + "::" + reader.GetString(method.Name);
            try
            {
                Scan(pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!, reader, Name, errors);
            }
            catch (Exception e)
            {
                errors.Add($"<tokens> {Name()}: {e.GetType().Name} {e.Message}");
            }
        }
    }

    static void Scan(byte[] il, MetadataReader reader, Func<string> name, List<string> errors)
    {
        for (int i = 0; i < il.Length;)
        {
            short value = il[i++];
            if (value == 0xFE)
                value = (short)(0xFE00 | il[i++]);
            if (!OpCodes.TryGetValue(value, out var opcode))
            {
                errors.Add($"<tokens> {name()}: unknown opcode {value:X}");
                return;
            }

            switch (opcode.OperandType)
            {
                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                case OperandType.InlineSig:
                    var token = BitConverter.ToInt32(il, i);
                    i += 4;
                    var problem = Validate(reader, token, opcode);
                    if (problem != null)
                        errors.Add($"<tokens> {name()} at {opcode.Name}: {problem}");
                    break;
                case OperandType.InlineSwitch:
                    i += 4 + 4 * BitConverter.ToInt32(il, i);
                    break;
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    i += 1;
                    break;
                case OperandType.InlineVar:
                    i += 2;
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    i += 8;
                    break;
                default:
                    i += 4;
                    break;
            }
        }
    }

    static string? Validate(MetadataReader reader, int token, OpCode opcode)
    {
        if ((token & 0x00FFFFFF) == 0)
            return $"nil token {token:X8}";

        EntityHandle handle;
        try
        {
            handle = MetadataTokens.EntityHandle(token);
        }
        catch (ArgumentException)
        {
            return $"invalid token {token:X8}";
        }

        TableIndex table;
        if (!MetadataTokens.TryGetTableIndex(handle.Kind, out table) || MetadataTokens.GetRowNumber(reader, handle) > reader.GetTableRowCount(table))
            return $"token {token:X8} is outside of its table";

        bool fieldOpcode = opcode.OperandType == OperandType.InlineField;
        bool methodOpcode = opcode.OperandType == OperandType.InlineMethod;
        if (fieldOpcode && handle.Kind != HandleKind.FieldDefinition && handle.Kind != HandleKind.MemberReference)
            return $"{handle.Kind} is not a field";
        if (methodOpcode && handle.Kind is not (HandleKind.MethodDefinition or HandleKind.MemberReference or HandleKind.MethodSpecification))
            return $"{handle.Kind} is not a method";

        if (handle.Kind == HandleKind.MemberReference)
        {
            var member = reader.GetMemberReference((MemberReferenceHandle)handle);
            var kind = member.GetKind();
            // Compilers use the definition token here. Tools which look up fields by name alone would pick
            // the wrong one of several fields with the same name (issue #630).
            if (member.Parent.Kind == HandleKind.TypeDefinition)
                return $"{kind} {reader.GetString(member.Name)} of this module is accessed by a member reference";
            if (fieldOpcode && kind != MemberReferenceKind.Field)
                return "member reference is a method, used as a field";
            if (methodOpcode && kind != MemberReferenceKind.Method)
                return "member reference is a field, used as a method";
        }

        return null;
    }
}
