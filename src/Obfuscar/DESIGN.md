# Renaming Design

Renaming is safe only if every place which refers to a renamed item by name follows it, and every name
which something else depends on is kept. Most renaming defects break one of the rules below. Check a
change against them.

## Type names stored as text

Custom attribute values hold type names as strings, with their own grammar: escapes, nested types, generic
arguments, arrays, pointers and assembly names. `SerializedTypeName` in the metadata library is the only
reader and writer of this grammar. It converts between text and type references, so renaming works on
references and never on strings. Do not split or concatenate type names anywhere else.

## Resolving references

`SrmAssemblyResolver.GetTypeDefinition` turns a reference into a definition. It follows type forwarders,
because facades and reference assemblies define nothing themselves.

A type is identified by its assembly and its name. An equal full name does not make an external type a
project type.

*Unknown means keep.* If a base type or an interface cannot be found, the virtual methods of the types
which use it keep their names, and a warning names the missing type. Any of those methods can be bound to
the missing type by name.

## Method identity and virtual groups

`MethodKey.SignatureMatch` is the single definition of "same signature". It compares exactly: generic
arity, return type and parameters, with type arguments of generic base types substituted, and including
custom modifiers and function pointers. A generic parameter matches only a parameter of the same kind and
position. There are no wildcards. Teach a new kind of type reference to `TypeMatch`; the fallback
compares full names and does not substitute.

`InheritMap` puts methods which must share a name into one group. A new name for a group must be unused
for every signature spelling of its members in every type of their base chains: a parameter of a generic
base type is a concrete type in an override, and the runtime compares the instantiated signatures. An
explicit implementation is bound by its `MethodImpl` entry, so it gets its own name when sharing one
would collide.

## References from code

Member and type references are collected from all types, including `<Module>`. `<Module>` is never
renamed, but a module initializer calls members which are.

## Names which are contracts

Types marked with `Microsoft.CodeAnalysis.EmbeddedAttribute` are added by the compiler. The runtime and
other compilers recognize them by name, so no setting renames them.

## Verification

Unit tests check mappings and metadata. They do not show that the result loads. `robustness/` does:

- add a minimal reproduction to `robustness/Samples` for every renaming defect;
- run the corpus check after a change to resolution, matching or grouping.

## Known limitations

- Renaming a member scans all references of the referencing assemblies. Very large assemblies, such as
  `DocumentFormat.OpenXml`, take several minutes.
- `ParamSig`, which keys the pool of used names, still compares type names as strings. It only decides
  which new names are free. Do not use it to decide whether two methods are the same.
- Base types collected by name (`InheritMap.GetBaseTypes`) stop at a generic base type. Configuration
  rules which filter by inherited type are subject to this.
