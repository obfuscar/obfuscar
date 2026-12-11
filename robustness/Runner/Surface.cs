using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Robustness;

// The members which other assemblies can bind to: public and protected members of types which they can see.
// Types and members which are not part of it are written as "<internal>", as they may be renamed.
static class Surface
{
    public static SortedSet<string> Read(string path)
    {
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        var reader = pe.GetMetadataReader();
        var exposed = new HashSet<TypeDefinitionHandle>();
        foreach (var handle in reader.TypeDefinitions)
            if (IsExposed(reader, handle))
                exposed.Add(handle);

        var provider = new Names(reader, exposed);
        var result = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var handle in exposed)
        {
            var type = reader.GetTypeDefinition(handle);
            var name = provider.Of(handle);
            result.Add("type " + name);
            if (!type.BaseType.IsNil)
                result.Add($"base {name} : {Entity(reader, provider, type.BaseType)}");

            foreach (var implementation in type.GetInterfaceImplementations())
            {
                var text = Entity(reader, provider, reader.GetInterfaceImplementation(implementation).Interface);
                if (!text.Contains("<internal>"))
                    result.Add($"interface {name} : {text}");
            }

            foreach (var methodHandle in type.GetMethods())
            {
                var method = reader.GetMethodDefinition(methodHandle);
                if (!IsVisible(method.Attributes))
                    continue;

                var signature = method.DecodeSignature(provider, null);
                var flags = (method.Attributes & MethodAttributes.Static) != 0 ? "static " : "";
                result.Add($"method {name}::{reader.GetString(method.Name)}<{signature.GenericParameterCount}>({string.Join(",", signature.ParameterTypes)}) : {signature.ReturnType} {flags}".TrimEnd());
            }

            foreach (var fieldHandle in type.GetFields())
            {
                var field = reader.GetFieldDefinition(fieldHandle);
                if (IsVisible(field.Attributes))
                    result.Add($"field {name}::{reader.GetString(field.Name)} : {field.DecodeSignature(provider, null)}");
            }

            foreach (var propertyHandle in type.GetProperties())
            {
                var property = reader.GetPropertyDefinition(propertyHandle);
                var accessors = property.GetAccessors();
                if (Accessible(reader, accessors.Getter) || Accessible(reader, accessors.Setter))
                    result.Add($"property {name}::{reader.GetString(property.Name)}");
            }

            foreach (var eventHandle in type.GetEvents())
            {
                var e = reader.GetEventDefinition(eventHandle);
                var accessors = e.GetAccessors();
                if (Accessible(reader, accessors.Adder) || Accessible(reader, accessors.Remover))
                    result.Add($"event {name}::{reader.GetString(e.Name)}");
            }
        }

        return result;
    }

    static bool Accessible(MetadataReader reader, MethodDefinitionHandle handle) =>
        !handle.IsNil && IsVisible(reader.GetMethodDefinition(handle).Attributes);

    static bool IsVisible(MethodAttributes attributes) =>
        (attributes & MethodAttributes.MemberAccessMask) is MethodAttributes.Public or MethodAttributes.Family or MethodAttributes.FamORAssem;

    static bool IsVisible(FieldAttributes attributes) =>
        (attributes & FieldAttributes.FieldAccessMask) is FieldAttributes.Public or FieldAttributes.Family or FieldAttributes.FamORAssem;

    static bool IsExposed(MetadataReader reader, TypeDefinitionHandle handle)
    {
        var type = reader.GetTypeDefinition(handle);
        if (reader.GetString(type.Name) == "<Module>")
            return false;

        var visibility = type.Attributes & TypeAttributes.VisibilityMask;
        if (visibility == TypeAttributes.Public)
            return true;
        if (visibility is TypeAttributes.NestedPublic or TypeAttributes.NestedFamily or TypeAttributes.NestedFamORAssem)
            return IsExposed(reader, type.GetDeclaringType());
        return false;
    }

    static string Entity(MetadataReader reader, Names names, EntityHandle handle) => handle.Kind switch
    {
        HandleKind.TypeDefinition => names.Of((TypeDefinitionHandle)handle),
        HandleKind.TypeReference => names.Of((TypeReferenceHandle)handle),
        HandleKind.TypeSpecification => reader.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(names, null),
        _ => "?"
    };

    sealed class Names(MetadataReader reader, HashSet<TypeDefinitionHandle> exposed) : ISignatureTypeProvider<string, object?>
    {
        public string Of(TypeDefinitionHandle handle)
        {
            if (!exposed.Contains(handle))
                return "<internal>";
            var type = reader.GetTypeDefinition(handle);
            var declaring = type.GetDeclaringType();
            var name = reader.GetString(type.Name);
            return declaring.IsNil ? Join(reader.GetString(type.Namespace), name) : Of(declaring) + "/" + name;
        }

        public string Of(TypeReferenceHandle handle)
        {
            var type = reader.GetTypeReference(handle);
            var name = reader.GetString(type.Name);
            return type.ResolutionScope.Kind == HandleKind.TypeReference
                ? Of((TypeReferenceHandle)type.ResolutionScope) + "/" + name
                : Join(reader.GetString(type.Namespace), name);
        }

        static string Join(string ns, string name) => ns.Length == 0 ? name : ns + "." + name;

        public string GetTypeFromDefinition(MetadataReader r, TypeDefinitionHandle h, byte k) => Of(h);
        public string GetTypeFromReference(MetadataReader r, TypeReferenceHandle h, byte k) => Of(h);
        public string GetTypeFromSpecification(MetadataReader r, object? c, TypeSpecificationHandle h, byte k) => r.GetTypeSpecification(h).DecodeSignature(this, c);
        public string GetPrimitiveType(PrimitiveTypeCode c) => c.ToString();
        public string GetSZArrayType(string e) => e + "[]";
        public string GetArrayType(string e, ArrayShape s) => e + "[" + new string(',', s.Rank - 1) + "]";
        public string GetByReferenceType(string e) => e + "&";
        public string GetPointerType(string e) => e + "*";
        public string GetPinnedType(string e) => e;
        public string GetModifiedType(string m, string u, bool r) => u;
        public string GetGenericInstantiation(string g, ImmutableArray<string> a) => g + "<" + string.Join(",", a) + ">";
        public string GetGenericTypeParameter(object? c, int i) => "!" + i;
        public string GetGenericMethodParameter(object? c, int i) => "!!" + i;
        public string GetFunctionPointerType(MethodSignature<string> s) => "fnptr(" + string.Join(",", s.ParameterTypes) + ")";
    }
}
