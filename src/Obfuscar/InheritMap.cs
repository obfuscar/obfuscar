#region Copyright (c) 2007 Ryan Williams <drcforbin@gmail.com>

/// <copyright>
/// Copyright (c) 2007 Ryan Williams <drcforbin@gmail.com>
/// 
/// Permission is hereby granted, free of charge, to any person obtaining a copy
/// of this software and associated documentation files (the "Software"), to deal
/// in the Software without restriction, including without limitation the rights
/// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
/// copies of the Software, and to permit persons to whom the Software is
/// furnished to do so, subject to the following conditions:
/// 
/// The above copyright notice and this permission notice shall be included in
/// all copies or substantial portions of the Software.
/// 
/// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
/// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
/// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
/// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
/// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
/// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
/// THE SOFTWARE.
/// </copyright>

#endregion

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using LeXtudio.Metadata.Abstractions;
using LeXtudio.Metadata.Mutable;
using Microsoft.Extensions.Logging;
using Obfuscar.Helpers;

namespace Obfuscar
{
    class MethodGroup
    {
        public HashSet<MethodKey> Methods { get; } = new HashSet<MethodKey>();

        public string Name { get; set; } = null;

        public bool External { get; set; } = false;

        public bool HasMethodImplementations { get; set; } = false;

        public override string ToString()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(Name);
            if (External)
                sb.Append("(ext)");
            else
                sb.Append("(int)");
            sb.Append(": ");
            foreach (MethodKey k in Methods)
            {
                sb.Append(k.ToString());
                sb.Append(" ");
            }
            return sb.ToString();
        }
    }

    class InheritMap
    {
        private readonly Project project;

        // method to group map
        private readonly Dictionary<MethodKey, MethodGroup> methodGroups = new Dictionary<MethodKey, MethodGroup>();

        private readonly HashSet<string> unresolvedTypes = new HashSet<string>(StringComparer.Ordinal);
        private readonly Dictionary<TypeKey, TypeKey[]> baseTypes = new Dictionary<TypeKey, TypeKey[]>();
        private readonly Dictionary<ITypeDefinition, TypeDescriptor> typeDescriptors = new Dictionary<ITypeDefinition, TypeDescriptor>();
        private readonly Dictionary<string, IType> typesByFullName = new Dictionary<string, IType>(StringComparer.Ordinal);

        public InheritMap(Project project)
        {
            this.project = project;
            var typeInfos = new List<TypeInfo>();
            foreach (AssemblyInfo info in project.AssemblyList)
            {
                foreach (ITypeDefinition type in info.GetAllTypes())
                {
                    if (type.FullName == "<Module>")
                        continue;

                    var typeKey = new TypeKey(type);
                    typeInfos.Add(new TypeInfo(info, type, typeKey));

                    if (!typesByFullName.ContainsKey(type.FullName))
                        typesByFullName[type.FullName] = type;
                }
            }

            foreach (var typeInfo in typeInfos)
            {
                GetDescriptor(typeInfo.TypeDef);

                baseTypes[typeInfo.Key] = GetBaseTypes(typeInfo.TypeDef);

                int i = 0;
                int j;

                var mutableType = typeInfo.TypeDef as MutableTypeDefinition;
                bool incomplete = false;
                var entries = mutableType != null
                    ? GetVirtualMethods(mutableType, out incomplete)
                    : new List<VirtualMethod>();
                while (i < entries.Count)
                {
                    MethodGroup group;
                    var left = entries[i].Key;
                    if (!methodGroups.TryGetValue(left, out group))
                        group = null;

                    for (j = i + 1; j < entries.Count; j++)
                    {
                        var right = entries[j].Key;
                        if (!MethodsMatch(entries[i], entries[j]))
                            continue;

                        // found an override

                        // see if either method is already in a group
                        if (group != null)
                            group = AddToGroup(group, right);
                        else if (methodGroups.TryGetValue(right, out group))
                            group = AddToGroup(group, left);
                        else
                        {
                            group = new MethodGroup();

                            group = AddToGroup(group, left);
                            group = AddToGroup(group, right);
                        }

                        // if the group isn't already external, see if it should be
                        Debug.Assert(group != null, "should have a group by now");
                        if (!group.External && !IsProjectMethod(right))
                            group.External = true;
                    }

                    // if the group isn't already external, see if it should be
                    if (group != null && !group.External && !IsProjectMethod(left))
                        group.External = true;

                    // move on to the next thing that doesn't match
                    i++;
                }

                // Use the MethodImpl table to group explicit interface implementations with their
                // interface methods. Name-matching alone fails for explicit impls because they use
                // qualified names (e.g. "Namespace.Interface.Method" instead of "Method").
                if (mutableType != null && mutableType.MethodImplementations.Count > 0)
                {
                    foreach (var impl in mutableType.MethodImplementations)
                    {
                        if (impl.MethodBody == null || impl.MethodDeclaration == null)
                            continue;

                        // Find the body and declaration MethodKeys in the collected virtual methods
                        // for this type (which includes interface methods from the hierarchy).
                        MethodKey bodyKey = FindImplemented(entries, impl.MethodBody);
                        MethodKey declKey = FindImplemented(entries, impl.MethodDeclaration);

                        if (bodyKey == null || declKey == null || bodyKey == declKey)
                            continue;

                        // A private body is bound to its declaration by the MethodImpl entry, so it can have its
                        // own name. It needs one when the type also has a virtual method of the same signature:
                        // with a shared name, derived types would override the final body instead of that method.
                        // An external declaration keeps both names.
                        if (bodyKey.Method.IsPrivate && IsProjectMethod(declKey) &&
                            HasNameSake(entries, bodyKey, declKey))
                            continue;

                        MethodGroup bodyGroup = methodGroups.TryGetValue(bodyKey, out var bg) ? bg : null;
                        MethodGroup declGroup = methodGroups.TryGetValue(declKey, out var dg) ? dg : null;

                        MethodGroup implGroup;
                        if (bodyGroup != null)
                            implGroup = AddToGroup(bodyGroup, declKey);
                        else if (declGroup != null)
                            implGroup = AddToGroup(declGroup, bodyKey);
                        else
                        {
                            implGroup = new MethodGroup();
                            implGroup = AddToGroup(implGroup, bodyKey);
                            implGroup = AddToGroup(implGroup, declKey);
                        }

                        implGroup.HasMethodImplementations = true;

                        if (!implGroup.External && !IsProjectMethod(bodyKey))
                            implGroup.External = true;
                        if (!implGroup.External && !IsProjectMethod(declKey))
                            implGroup.External = true;
                    }
                }

                // Unknown means keep: with an unresolved base type or interface, any of these methods can be
                // bound to it by name.
                if (incomplete)
                {
                    foreach (var entry in entries)
                    {
                        if (!methodGroups.TryGetValue(entry.Key, out var group))
                            group = AddToGroup(new MethodGroup(), entry.Key);
                        group.External = true;
                    }
                }
            }
        }

        private sealed class TypeInfo
        {
            public TypeInfo(AssemblyInfo owner, ITypeDefinition typeDef, TypeKey key)
            {
                Owner = owner;
                TypeDef = typeDef;
                Key = key;
            }

            public AssemblyInfo Owner { get; }
            public ITypeDefinition TypeDef { get; }
            public TypeKey Key { get; }
        }

        private readonly struct VirtualMethod
        {
            public VirtualMethod(MethodKey key, TypeArguments arguments)
            {
                Key = key;
                Arguments = arguments;
            }

            public MethodKey Key { get; }

            // Type arguments of the declaring type, seen from the type whose methods are collected.
            public TypeArguments Arguments { get; }
        }

        static bool MethodsMatch(VirtualMethod left, VirtualMethod right)
        {
            return left.Key.Method.Name == right.Key.Method.Name &&
                   MethodKey.SignatureMatch(left.Key.Method, left.Arguments, right.Key.Method, right.Arguments);
        }

        private static bool HasNameSake(List<VirtualMethod> methods, MethodKey body, MethodKey declaration)
        {
            foreach (var declared in methods)
            {
                if (!ReferenceEquals(declared.Key.Method, declaration.Method))
                    continue;

                foreach (var other in methods)
                    if (ReferenceEquals(other.Key.Method.DeclaringType, body.Method.DeclaringType) &&
                        MethodsMatch(declared, other))
                        return true;
            }

            return false;
        }

        // A MethodImpl entry names its declaring type, which tells apart methods of equal name and signature.
        private static MethodKey FindImplemented(List<VirtualMethod> methods, MutableMethodReference reference)
        {
            foreach (var method in methods)
                if (ReferenceEquals(method.Key.Method, reference))
                    return method.Key;

            var declaringType = reference.DeclaringType is MutableGenericInstanceType instance
                ? instance.ElementType
                : reference.DeclaringType;
            if (declaringType == null)
                return null;

            string name = declaringType.GetFullName();
            foreach (var method in methods)
                if (method.Key.Method.DeclaringType?.GetFullName() == name &&
                    MethodKey.MethodMatch(method.Key.Method, reference))
                    return method.Key;

            return null;
        }

        private bool IsProjectMethod(MethodKey method)
        {
            if (method == null)
                return false;

            if (project.Contains(method.TypeKey))
                return true;

            var declaringType = method.Method?.DeclaringType;
            // The same full name can also exist in an assembly outside of the project.
            return declaringType != null &&
                   typesByFullName.TryGetValue(declaringType.GetFullName(), out var projectType) &&
                   ReferenceEquals(projectType, declaringType);
        }

        TypeKey[] GetBaseTypes(IType type)
        {
            HashSet<TypeKey> baseTypes = new HashSet<TypeKey>();
            var visited = new HashSet<string>(StringComparer.Ordinal);
            CollectBaseTypes(type, baseTypes, visited);
            return new List<TypeKey>(baseTypes).ToArray();
        }

        private static string WithoutArguments(string name)
        {
            if (name.IndexOf('<') < 0)
                return name;

            var result = new StringBuilder(name.Length);
            int depth = 0;
            foreach (char c in name)
            {
                if (c == '<')
                    depth++;
                else if (c == '>')
                    depth--;
                else if (depth == 0)
                    result.Append(c);
            }

            return result.ToString();
        }

        private void CollectBaseTypes(IType type, HashSet<TypeKey> baseTypes, HashSet<string> visited)
        {
            if (type == null)
                return;

            if (!string.IsNullOrEmpty(type.FullName) && !visited.Add(type.FullName))
                return;

            if (type.InterfaceTypeFullNames != null)
            {
                foreach (var ifaceName in type.InterfaceTypeFullNames)
                {
                    if (string.IsNullOrEmpty(ifaceName))
                        continue;

                    // The name of a generic instance lists its type arguments; the definition has none.
                    if (typesByFullName.TryGetValue(WithoutArguments(ifaceName), out var ifaceType))
                        CollectBaseTypes(ifaceType, baseTypes, visited);

                    baseTypes.Add(new TypeKey(ifaceName));
                }
            }

            var baseTypeName = type.BaseTypeFullName;
            if (!string.IsNullOrEmpty(baseTypeName) && baseTypeName != "System.Object")
            {
                if (typesByFullName.TryGetValue(WithoutArguments(baseTypeName), out var baseType))
                    CollectBaseTypes(baseType, baseTypes, visited);

                baseTypes.Add(new TypeKey(baseTypeName));
            }
        }

        private void GetVirtualMethods(List<VirtualMethod> methods, MutableTypeDefinition type, TypeArguments arguments,
            ref bool incomplete)
        {
            if (type == null)
                return;

            foreach (var ifaceRef in type.Interfaces)
            {
                var iface = project.GetTypeDefinition(ifaceRef.InterfaceType) ?? project.Cache.GetTypeDefinition(ifaceRef.InterfaceType);
                if (iface != null)
                    GetVirtualMethods(methods, iface, ArgumentsOf(ifaceRef.InterfaceType, arguments), ref incomplete);
                else
                    ReportUnresolved(ifaceRef.InterfaceType, ref incomplete);
            }

            var baseType = project.GetTypeDefinition(type.BaseType) ?? project.Cache.GetTypeDefinition(type.BaseType);
            if (baseType != null)
                GetVirtualMethods(methods, baseType, ArgumentsOf(type.BaseType, arguments), ref incomplete);
            else if (type.BaseType != null)
                ReportUnresolved(type.BaseType, ref incomplete);

            foreach (var method in type.Methods)
            {
                if (method.IsVirtual)
                    Add(methods, method, arguments);
            }

            foreach (var property in type.Properties)
            {
                if (property.GetMethod != null && property.GetMethod.IsVirtual)
                    Add(methods, property.GetMethod, arguments);

                if (property.SetMethod != null && property.SetMethod.IsVirtual)
                    Add(methods, property.SetMethod, arguments);
            }

            foreach (var evt in type.Events)
            {
                if (evt.AddMethod != null && evt.AddMethod.IsVirtual)
                    Add(methods, evt.AddMethod, arguments);

                if (evt.RemoveMethod != null && evt.RemoveMethod.IsVirtual)
                    Add(methods, evt.RemoveMethod, arguments);
            }
        }

        private List<VirtualMethod> GetVirtualMethods(MutableTypeDefinition type, out bool incomplete)
        {
            var methods = new List<VirtualMethod>();
            incomplete = false;
            GetVirtualMethods(methods, type, null, ref incomplete);
            return methods;
        }

        private void ReportUnresolved(MutableTypeReference type, ref bool incomplete)
        {
            incomplete = true;
            string name = type.GetFullName();
            if (unresolvedTypes.Add(name))
                LoggerService.Logger.LogWarning(
                    "Type {Type} is not found in the referenced assemblies. Virtual methods of types which use it keep their names.",
                    name);
        }

        // Without type arguments a method is listed once. With them, one entry per instantiation is kept,
        // as a type can implement the same generic interface several times.
        private static void Add(List<VirtualMethod> methods, MutableMethodDefinition method, TypeArguments arguments)
        {
            if (arguments == null)
                foreach (var existing in methods)
                    if (existing.Arguments == null && ReferenceEquals(existing.Key.Method, method))
                        return;

            methods.Add(new VirtualMethod(new MethodKey(method), arguments));
        }

        private static TypeArguments ArgumentsOf(MutableTypeReference type, TypeArguments outer)
        {
            return type is MutableGenericInstanceType instance
                ? new TypeArguments(instance.GenericArguments, outer)
                : null;
        }

        MethodGroup AddToGroup(MethodGroup group, MethodKey methodKey)
        {
            // add the method to the group
            group.Methods.Add(methodKey);

            // point the method at the group
            MethodGroup group2;
            if (methodGroups.TryGetValue(methodKey, out group2) && group2 != group)
            {
                // we have a problem; two unrelated groups come together; merge them
                if (group.Methods.Count > group2.Methods.Count)
                {
                    group.Name = group.Name ?? group2.Name;
                    group.External = group.External | group2.External;
                    foreach (MethodKey mk in group2.Methods)
                    {
                        methodGroups[mk] = group;
                        group.Methods.Add(mk);
                    }
                    return group;
                }
                else
                {
                    group2.Name = group2.Name ?? group.Name;
                    group2.External = group2.External | group.External;
                    foreach (MethodKey mk in group.Methods)
                    {
                        methodGroups[mk] = group2;
                        group2.Methods.Add(mk);
                    }
                    return group2;
                }
            }
            methodGroups[methodKey] = group;

            return group;
        }

        public MethodGroup GetMethodGroup(MethodKey methodKey)
        {
            MethodGroup group;
            if (methodGroups.TryGetValue(methodKey, out group))
                return group;

            foreach (var pair in methodGroups)
                if (ReferenceEquals(pair.Key.Method, methodKey.Method))
                    return pair.Value;

            return null;
        }

        /// <summary>
        /// Checks if an ITypeDefinition inherits from or implements a type with the given full name.
        /// </summary>
        public bool Inherits(ITypeDefinition type, string interfaceFullName)
        {
            var descriptor = GetDescriptor(type);
            if (descriptor == null)
                return false;

            if (descriptor.FullName == interfaceFullName)
                return true;

            // Check through base types collected earlier
            var key = new TypeKey(type);
            if (baseTypes.TryGetValue(key, out var bases))
            {
                foreach (var baseType in bases)
                {
                    if (baseType.Fullname == interfaceFullName)
                        return true;
                }
            }

            return false;
        }

        public TypeKey[] GetBaseTypes(TypeKey typeKey)
        {
            if (baseTypes.TryGetValue(typeKey, out var bases))
                return bases;

            // Key not found - try to compute base types
            IType type = typeKey.TypeDefinition;
            if (type == null && !string.IsNullOrEmpty(typeKey.Fullname))
                typesByFullName.TryGetValue(typeKey.Fullname, out type);

            if (type == null)
                return Array.Empty<TypeKey>();

            bases = GetBaseTypes(type);
            baseTypes[typeKey] = bases;
            return bases;
        }

        public bool Inherits(TypeKey typeKey, string interfaceFullName)
        {
            if (typeKey == null)
                return false;

            if (typeKey.Fullname == interfaceFullName)
                return true;

            var bases = GetBaseTypes(typeKey);
            foreach (var baseType in bases)
            {
                if (baseType.Fullname == interfaceFullName)
                    return true;
            }

            return false;
        }

        private TypeDescriptor GetDescriptor(ITypeDefinition type)
        {
            if (type == null)
                return null;

            if (!typeDescriptors.TryGetValue(type, out var descriptor))
            {
                descriptor = TypeDescriptor.FromType(type);
                typeDescriptors[type] = descriptor;
            }

            return descriptor;
        }
    }
}
