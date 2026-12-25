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
using MethodAttributes = System.Reflection.MethodAttributes;
using Obfuscar.Helpers;
using LeXtudio.Metadata.Mutable;

namespace Obfuscar
{
    /// <summary>
    /// The type arguments of a base type or interface. They may refer to the type parameters of the
    /// derived type, which <see cref="Outer"/> resolves.
    /// </summary>
    sealed class TypeArguments
    {
        public TypeArguments(IList<MutableTypeReference> types, TypeArguments outer)
        {
            Types = types;
            Outer = outer;
        }

        public IList<MutableTypeReference> Types { get; }

        public TypeArguments Outer { get; }
    }

    class MethodKey : NameParamSig, IComparable<MethodKey>
    {
        readonly int hashCode;

        public MethodKey(MutableMethodDefinition method)
            : this(new TypeKey(method?.DeclaringType), method)
        {
        }

        public MethodKey(TypeKey typeKey, MutableMethodDefinition method)
            : base(method)
        {
            this.TypeKey = typeKey;
            this.Method = method;

            hashCode = CalcHashCode();
        }

        private int CalcHashCode()
        {
            return TypeKey.GetHashCode() ^ base.GetHashCode();
        }

        public MethodAttributes MethodAttributes
        {
            get { return Method.Attributes; }
        }

        public MutableTypeDefinition DeclaringType
        {
            get { return Method?.DeclaringType as MutableTypeDefinition; }
        }

        public TypeKey TypeKey { get; }

        public MutableMethodDefinition Method { get; }

        public bool Matches(MutableMethodReference member)
        {
            if (member != null)
            {
                if (TypeKey.Matches(member.DeclaringType))
                    return MethodMatch(Method, member);
            }

            return false;
        }

        public bool Equals(MethodKey other)
        {
            return other != null &&
                   hashCode == other.hashCode &&
                   (TypeKey == null ? other.TypeKey == null : TypeKey == other.TypeKey) &&
                   Method?.GenericParameters.Count == other.Method?.GenericParameters.Count &&
                   Equals((NameParamSig) other);
        }

        public override bool Equals(object obj)
        {
            return obj is MethodKey ? Equals((MethodKey) obj) : false;
        }

        public static bool operator ==(MethodKey a, MethodKey b)
        {
            if ((object) a == null)
                return (object) b == null;
            else if ((object) b == null)
                return false;
            else
                return a.Equals(b);
        }

        public static bool operator !=(MethodKey a, MethodKey b)
        {
            if ((object) a == null)
                return (object) b != null;
            else if ((object) b == null)
                return true;
            else
                return !a.Equals(b);
        }

        public override int GetHashCode()
        {
            return hashCode;
        }

        public override string ToString()
        {
            return string.Format("{0}::{1}", TypeKey, base.ToString());
        }

        public int CompareTo(MethodKey other)
        {
            int cmp = CompareTo((NameParamSig) other);
            if (cmp == 0)
                cmp = TypeKey.CompareTo(other.TypeKey);
            return cmp;
        }

        /// <summary>
        /// Whether a reference points to the candidate definition. A reference repeats the signature of its
        /// definition, so generic parameters only match generic parameters of the same kind and position.
        /// </summary>
        internal static bool MethodMatch(MutableMethodDefinition candidate, MutableMethodReference method)
        {
            return candidate.Name == method.Name && SignatureMatch(candidate, null, method, null);
        }

        /// <summary>
        /// Whether two methods have the same signature once the type arguments of the declaring types,
        /// as seen from a common derived type, are substituted for their type parameters.
        /// </summary>
        internal static bool SignatureMatch(MutableMethodReference a, TypeArguments aArguments,
            MutableMethodReference b, TypeArguments bArguments)
        {
            // A generic method instance may carry no signature of its own.
            if (a is MutableGenericInstanceMethod aInstance)
                a = aInstance.ElementMethod;
            if (b is MutableGenericInstanceMethod bInstance)
                b = bInstance.ElementMethod;

            if (a.GenericParameters.Count != b.GenericParameters.Count)
                return false;

            if (a.Parameters.Count != b.Parameters.Count)
                return false;

            if (!TypeMatch(a.ReturnType, aArguments, b.ReturnType, bArguments))
                return false;

            for (int i = 0; i < a.Parameters.Count; i++)
                if (!TypeMatch(a.Parameters[i].ParameterType, aArguments, b.Parameters[i].ParameterType, bArguments))
                    return false;

            return true;
        }

        internal static bool TypeMatch(MutableTypeReference a, TypeArguments aArguments,
            MutableTypeReference b, TypeArguments bArguments)
        {
            Substitute(ref a, ref aArguments);
            Substitute(ref b, ref bArguments);

            if (a == null || b == null)
                return a == b;

            if (a is MutableGenericParameter pa)
                return b is MutableGenericParameter pb &&
                       pa.IsMethodParameter == pb.IsMethodParameter && pa.Position == pb.Position;
            if (b is MutableGenericParameter)
                return false;

            if (a is MutableGenericInstanceType ga)
            {
                if (b is not MutableGenericInstanceType gb ||
                    !TypeMatch(ga.ElementType, null, gb.ElementType, null) ||
                    ga.GenericArguments.Count != gb.GenericArguments.Count)
                    return false;

                for (int i = 0; i < ga.GenericArguments.Count; i++)
                    if (!TypeMatch(ga.GenericArguments[i], aArguments, gb.GenericArguments[i], bArguments))
                        return false;

                return true;
            }

            if (b is MutableGenericInstanceType)
                return false;

            if (a is MutableArrayType aa)
                return b is MutableArrayType ab && aa.Rank == ab.Rank &&
                       TypeMatch(aa.ElementType, aArguments, ab.ElementType, bArguments);
            if (b is MutableArrayType)
                return false;

            if (a is MutableByReferenceType bra)
                return b is MutableByReferenceType brb &&
                       TypeMatch(bra.ElementType, aArguments, brb.ElementType, bArguments);
            if (b is MutableByReferenceType)
                return false;

            if (a is MutablePointerType ptra)
                return b is MutablePointerType ptrb &&
                       TypeMatch(ptra.ElementType, aArguments, ptrb.ElementType, bArguments);
            if (b is MutablePointerType)
                return false;

            // Modifiers and function pointers wrap types, so their type parameters need substitution too.
            if (a is MutableModifiedType ma)
                return b is MutableModifiedType mb && ma.IsRequired == mb.IsRequired &&
                       TypeMatch(ma.Modifier, null, mb.Modifier, null) &&
                       TypeMatch(ma.ElementType, aArguments, mb.ElementType, bArguments);
            if (b is MutableModifiedType)
                return false;

            if (a is MutableFunctionPointerType fa)
            {
                if (b is not MutableFunctionPointerType fb ||
                    fa.Signature.CallingConvention != fb.Signature.CallingConvention ||
                    fa.Signature.ParameterTypes.Count != fb.Signature.ParameterTypes.Count ||
                    !TypeMatch(fa.Signature.ReturnType, aArguments, fb.Signature.ReturnType, bArguments))
                    return false;

                for (int i = 0; i < fa.Signature.ParameterTypes.Count; i++)
                    if (!TypeMatch(fa.Signature.ParameterTypes[i], aArguments, fb.Signature.ParameterTypes[i], bArguments))
                        return false;

                return true;
            }

            return a.GetFullName() == b.GetFullName();
        }

        private static void Substitute(ref MutableTypeReference type, ref TypeArguments arguments)
        {
            while (arguments != null && type is MutableGenericParameter parameter && !parameter.IsMethodParameter &&
                   parameter.Position < arguments.Types.Count)
            {
                type = arguments.Types[parameter.Position];
                arguments = arguments.Outer;
            }
        }
    }
}
