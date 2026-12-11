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
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Obfuscar.Helpers;
using LeXtudio.Metadata.Mutable;
using System.Xml.Linq;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Obfuscar
{
    class Project
    {
        private const string SPECIALVAR_PROJECTFILEDIRECTORY = "ProjectFileDirectory";
        public List<AssemblyInfo> AssemblyList { get; } = new List<AssemblyInfo>();
        public List<AssemblyInfo> CopyAssemblyList { get; } = new List<AssemblyInfo>();

        private readonly Dictionary<string, AssemblyInfo> assemblyMap = new Dictionary<string, AssemblyInfo>();
        private readonly Variables vars = new Variables();
        private readonly List<string> assemblySearchPaths = new List<string>();

        Settings settings;

        // FIXME: Figure out why this exists if it is never used.
        //private RSA keyvalue;
        // don't create.  call FromXml.
        private Project()
        {
        }

        public IEnumerable<string> ExtraPaths
        {
            get
            {
                return vars.GetValue("ExtraFrameworkFolders", "").Split(new char[] {Path.PathSeparator},
                    StringSplitOptions.RemoveEmptyEntries);
            }
        }

        public IEnumerable<string> AllAssemblySearchPaths
        {
            get
            {
                return
                    ExtraPaths
                        .Concat(assemblySearchPaths)
                        .Concat(new[] {Settings.InPath});
            }
        }

        public string KeyContainerName = null;
        private string keyPair;
        private RSA keyValue;

        public string KeyPair
        {
            get
            {
                if (keyPair != null)
                    return keyPair;

                var lKeyFileName = vars.GetValue("KeyFile", null);
                var lKeyContainerName = vars.GetValue("KeyContainer", null);

                if (lKeyFileName == null && lKeyContainerName == null)
                    return null;
                if (lKeyFileName != null && lKeyContainerName != null)
                    throw new ObfuscarException("'Key file' and 'Key container' properties cann't be setted together.");                               

                return keyPair = vars.GetValue("KeyFile", null);
            }
        }

        public RSA KeyValue
        {
            get
            {
                if (keyValue != null)
                {
                    return keyValue;
                }

                if (Type.GetType("System.MonoType") != null)
                    throw new ObfuscarException("Key containers are not supported for Mono.");

                var lKeyFileName = vars.GetValue("KeyFile", null);
                var lKeyContainerName = vars.GetValue("KeyContainer", null);

                if (lKeyFileName == null && lKeyContainerName == null)
                    return null;
                if (lKeyFileName != null && lKeyContainerName != null)
                    throw new ObfuscarException("'Key file' and 'Key container' properties cann't be setted together.");

                KeyContainerName = vars.GetValue("KeyContainer", null);
                if (KeyContainerName != null)
                {
                    CspParameters cp = new CspParameters();
                    cp.KeyContainerName = KeyContainerName;

                    keyValue = new RSACryptoServiceProvider(cp);
                    return keyValue;
                }

                return null;
            }
        }

        SrmAssemblyResolver m_cache;

        internal SrmAssemblyResolver Cache
        {
            get
            {
                if (m_cache == null)
                {
                    m_cache = new SrmAssemblyResolver(this);
                }

                return m_cache;
            }
            set { m_cache = value; }
        }

        public static Project FromXml(XDocument reader, string projectFileDirectory)
        {
            Project project = new Project();

            if (!string.IsNullOrEmpty(projectFileDirectory) && !Path.IsPathRooted(projectFileDirectory))
                throw new ObfuscarException($"Project file directory must be an absolute path: '{projectFileDirectory}'");

            project.vars.Add(SPECIALVAR_PROJECTFILEDIRECTORY,
                string.IsNullOrEmpty(projectFileDirectory) ? Environment.CurrentDirectory : projectFileDirectory);

            if (reader.Root.Name != "Obfuscator")
            {
                throw new ObfuscarException("XML configuration file should have <Obfuscator> root tag.");
            }

            FromXmlReadNode(reader.Root, project);

            return project;
        }

        private static void FromXmlReadNode(XElement reader, Project project)
        {
            ReadVariables(reader, project);
            ReadIncludeTags(reader, project);
            ReadAssemblySearchPath(reader, project);
            ReadModules(reader, project);
            ReadModuleGroups(reader, project);
        }

        private static void ReadVariables(XElement reader, Project project)
        {
            var settings = reader.Elements("Var");
            foreach (var setting in settings)
            {
                var name = setting.Attribute("name")?.Value;
                if (!string.IsNullOrEmpty(name))
                {
                    var value = setting.Attribute("value")?.Value;
                    if (!string.IsNullOrEmpty(value))
                        project.vars.Add(name, value);
                    else
                        project.vars.Remove(name);
                }
                else
                    throw new ArgumentNullException("name");
            }
        }

        private static void ReadIncludeTags(XElement reader, Project project)
        {
            var includes = reader.Elements("Include");
            foreach (var include in includes)
            {
                ReadIncludeTag(include, project, FromXmlReadNode);
            }
        }

        internal static void ReadIncludeTag(XElement parentReader, Project project,
            Action<XElement, Project> readAction)
        {
            if (parentReader == null)
                throw new ArgumentNullException("parentReader");

            if (readAction == null)
                throw new ArgumentNullException("readAction");

            var rawPathAttr = Helper.GetAttribute(parentReader, "path", project.vars);
            if (string.IsNullOrEmpty(rawPathAttr))
                throw new ObfuscarException("Include path attribute is required and must be an absolute path.");

            // Disallow environment-variable markers or legacy variable placeholders
            if (rawPathAttr.Contains("%") || rawPathAttr.Contains("${") || rawPathAttr.Contains("$("))
            {
                throw new ObfuscarException("Environment-variable expansion and variable placeholders are not supported in Include path.");
            }

                if (!IsPathRootedPlatformAgnostic(rawPathAttr))
                    throw new ObfuscarException($"Include path must be an absolute path: '{rawPathAttr}'");

            var includeReader = XDocument.Load(rawPathAttr);
            if (includeReader.Root.Name == "Include")
            {
                readAction(includeReader.Root, project);
            }
        }

        private static void ReadAssemblySearchPath(XElement reader, Project project)
        {
            var searchPaths = reader.Elements("AssemblySearchPath");
            foreach (var searchPath in searchPaths)
            {
                var rawSearchAttr = Helper.GetAttribute(searchPath, "path", project.vars);
                if (string.IsNullOrEmpty(rawSearchAttr))
                    throw new ObfuscarException("AssemblySearchPath 'path' attribute is required and must be an absolute path.");

                if (rawSearchAttr.Contains("%") || rawSearchAttr.Contains("${") || rawSearchAttr.Contains("$("))
                    throw new ObfuscarException("Environment-variable expansion and variable placeholders are not supported in AssemblySearchPath path.");

                if (!IsPathRootedPlatformAgnostic(rawSearchAttr))
                    throw new ObfuscarException($"AssemblySearchPath path must be an absolute path: '{rawSearchAttr}'");

                project.assemblySearchPaths.Add(rawSearchAttr);
            }
        }

        private static void ReadModules(XElement reader, Project project)
        {
            var modules = reader.Elements("Module");
            foreach (var module in modules)
            {
                var file = Helper.GetAttribute(module, "file", project.vars);
                if (string.IsNullOrWhiteSpace(file))
                    throw new InvalidOperationException("Need valid file attribute.");

                if (file.Contains("%") || file.Contains("${") || file.Contains("$("))
                    throw new ObfuscarException("Environment-variable expansion and variable placeholders are not supported in Module file attribute.");

                if (!IsPathRootedPlatformAgnostic(file))
                    throw new ObfuscarException($"Module file attribute must be an absolute path: '{file}'");

                ReadModule(file, module, project);
            }
        }

        private static void ReadModuleGroups(XElement reader, Project project)
        {
            var modules = reader.Elements("Modules");
            foreach (var module in modules)
            {
                var includes = ReadModuleGroupPattern("IncludeFiles", module, project);
                if (!includes.Any())
                {
                    continue;
                }

                var excludes = ReadModuleGroupPattern("ExcludeFiles", module, project);
                var filter = new Filter(project.Settings.InPath, includes, excludes);
                foreach (var file in filter)
                {
                    ReadModule(file, module, project);
                }
            }
        }

        private static List<string> ReadModuleGroupPattern(string name, XElement module, Project project)
        {
            return (from i in module.Elements(name)
                    let value = project.vars.Replace(i.Value)
                    where !string.IsNullOrWhiteSpace(value)
                    select value).ToList();
        }

        private static bool IsPathRootedPlatformAgnostic(string path)
        {
            if (string.IsNullOrEmpty(path))
                return false;

            if (Path.IsPathRooted(path))
                return true;

            // Accept Windows drive-letter paths (e.g., C:\Program Files\) on non-Windows platforms
            if (path.Length >= 2 && char.IsLetter(path[0]) && path[1] == ':')
                return true;

            if (Regex.IsMatch(path, "^[A-Za-z]:\\\\"))
                return true;

            return false;
        }

        private static void ReadModule(string file, XElement module, Project project)
        {
            var info = AssemblyInfo.FromXml(project, module, file, project.vars);
            if (info.Exclude)
            {
                project.CopyAssemblyList.Add(info);
            }
            else
            {
                var logger = LoggerService.Logger;
                logger.LogInformation("Processing assembly: {Assembly}", info.Definition.Name.FullName);
                project.AssemblyList.Add(info);
                project.assemblyMap[info.Name] = info;
            }
        }

        private class Graph
        {
            public List<Node<AssemblyInfo>> Root = new List<Node<AssemblyInfo>>();

            public Graph(List<AssemblyInfo> items)
            {
                foreach (var item in items)
                    Root.Add(new Node<AssemblyInfo> {Item = item});

                AddParents(Root);
            }

            private static void AddParents(List<Node<AssemblyInfo>> nodes)
            {
                foreach (var node in nodes)
                {
                    var references = node.Item.References;
                    foreach (var reference in references)
                    {
                        var parent = SearchNode(reference, nodes);
                        node.AppendTo(parent);
                    }
                }
            }

            private static Node<AssemblyInfo> SearchNode(AssemblyInfo baseType, List<Node<AssemblyInfo>> nodes)
            {
                return nodes.FirstOrDefault(node => node.Item == baseType);
            }

            internal IEnumerable<AssemblyInfo> GetOrderedList()
            {
                var result = new List<AssemblyInfo>();
                CleanPool(Root, result);
                return result;
            }

            private void CleanPool(List<Node<AssemblyInfo>> pool, List<AssemblyInfo> result)
            {
                while (pool.Count > 0)
                {
                    var toRemoved = new List<Node<AssemblyInfo>>();
                    foreach (var node in pool)
                    {
                        if (node.Parents.Count == 0)
                        {
                            toRemoved.Add(node);
                            if (result.Contains(node.Item))
                                continue;

                            result.Add(node.Item);
                        }
                    }

                    // Assemblies which reference each other have no dependency order: take one as it is.
                    if (toRemoved.Count == 0)
                    {
                        toRemoved.Add(pool[0]);
                        if (!result.Contains(pool[0].Item))
                            result.Add(pool[0].Item);
                    }

                    foreach (var remove in toRemoved)
                    {
                        pool.Remove(remove);
                        foreach (var child in remove.Children)
                        {
                            if (result.Contains(child.Item))
                                continue;

                            child.Parents.Remove(remove);
                        }
                    }
                }
            }
        }

        private void ReorderAssemblies()
        {
            var graph = new Graph(AssemblyList);
            AssemblyList.Clear();
            AssemblyList.AddRange(graph.GetOrderedList());
        }

        /// <summary>
        /// Looks through the settings, trys to make sure everything looks ok.
        /// </summary>
        public void CheckSettings()
        {
            for (int i = 0; i < assemblySearchPaths.Count; i++)
            {
                string assemblySearchPath = assemblySearchPaths[i];
                if (!Directory.Exists(assemblySearchPath))
                {
                    //throw new ObfuscarException($"Path specified by AssemblySearchPath must exist:{assemblySearchPath}");
                    assemblySearchPaths.Remove(assemblySearchPath);
                }
            }

            if (!Directory.Exists(Settings.InPath))
                throw new ObfuscarException("Path specified by InPath variable must exist:" + Settings.InPath);

            if (!Directory.Exists(Settings.OutPath))
            {
                try
                {
                    Directory.CreateDirectory(Settings.OutPath);
                }
                catch (IOException e)
                {
                    throw new ObfuscarException("Could not create path specified by OutPath:  " + Settings.OutPath, e);
                }
            }
        }

        internal InheritMap InheritMap { get; private set; }

        internal Settings Settings
        {
            get
            {
                if (settings == null)
                    settings = new Settings(vars);

                return settings;
            }
        }

        public void LoadAssemblies()
        {
            // build reference tree
            foreach (AssemblyInfo info in AssemblyList)
            {
                // add self reference...makes things easier later, when
                // we need to go through the member references
                info.ReferencedBy.Add(info);

                // try to get each assembly referenced by this one.  if it's in
                // the map (and therefore in the project), set up the mappings
                foreach (MutableAssemblyNameReference nameRef in info.Definition.MainModule.AssemblyReferences)
                {
                    AssemblyInfo reference;
                    // An assembly can list itself as a reference.
                    if (assemblyMap.TryGetValue(nameRef.Name, out reference) && reference != info)
                    {
                        info.References.Add(reference);
                        reference.ReferencedBy.Add(info);
                    }
                }
            }

            // make each assembly's list of member refs
            foreach (AssemblyInfo info in AssemblyList)
            {
                info.Init();
            }

            foreach (AssemblyInfo info in AssemblyList)
            {
                info.PrepareDecoratorMatches();
            }

            // build inheritance map
            InheritMap = new InheritMap(this);
            ReorderAssemblies();
        }

        /// <summary>
        /// Returns whether the project contains a given type.
        /// </summary>
        public bool Contains(MutableTypeReference type)
        {
            string name = NormalizeAssemblyScopeName(type.GetScopeName());
            return assemblyMap.ContainsKey(name);
        }

        /// <summary>
        /// Returns whether the project contains a given type.
        /// </summary>
        internal bool Contains(TypeKey type)
        {
            return assemblyMap.ContainsKey(NormalizeAssemblyScopeName(type.Scope));
        }

        private static string NormalizeAssemblyScopeName(string scope)
        {
            if (string.IsNullOrEmpty(scope))
                return string.Empty;

            var name = scope.Trim();
            var commaIndex = name.IndexOf(',');
            if (commaIndex >= 0)
                name = name.Substring(0, commaIndex).Trim();

            var fileName = System.IO.Path.GetFileName(name);
            if (fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                fileName = System.IO.Path.GetFileNameWithoutExtension(fileName);
            }

            return fileName;
        }

        private HashSet<string> unsafeAccessorTargets;

        /// <summary>
        /// Whether a method with UnsafeAccessorAttribute names this member of this type. The runtime binds it by
        /// name, so the member cannot be renamed.
        /// </summary>
        internal bool IsUnsafeAccessorTarget(string typeFullName, string memberName)
        {
            if (unsafeAccessorTargets == null)
            {
                var targets = new HashSet<string>(StringComparer.Ordinal);
                foreach (var info in AssemblyList)
                {
                    foreach (var typeDef in info.GetAllTypes())
                    {
                        if (typeDef is not MutableTypeDefinition type)
                            continue;

                        foreach (var method in type.Methods)
                        {
                            var attribute = method.CustomAttributes.FirstOrDefault(a =>
                                a.AttributeTypeName == "System.Runtime.CompilerServices.UnsafeAccessorAttribute");
                            if (attribute == null || method.Parameters.Count == 0)
                                continue;

                            // The first parameter is the type whose member is accessed.
                            var target = method.Parameters[0].ParameterType;
                            while (true)
                            {
                                if (target is MutableByReferenceType byReference)
                                    target = byReference.ElementType;
                                else if (target is MutableGenericInstanceType instance)
                                    target = instance.ElementType;
                                else
                                    break;
                            }

                            var name = attribute.Properties.FirstOrDefault(p => p.Name == "Name")?.Argument.Value as string;
                            targets.Add(target.GetFullName() + "::" + (name ?? method.Name));
                        }
                    }
                }

                unsafeAccessorTargets = targets;
            }

            return unsafeAccessorTargets.Contains(typeFullName + "::" + memberName);
        }

        internal AssemblyInfo GetAssemblyInfoByName(string name)
        {
            if (name == null)
                return null;

            assemblyMap.TryGetValue(name, out var info);
            return info;
        }

        public MutableTypeDefinition GetTypeDefinition(MutableTypeReference type)
        {
            if (type == null)
                return null;

            MutableTypeDefinition typeDef = type as MutableTypeDefinition;
            if (typeDef == null)
            {
                string name = type.GetScopeName();

                AssemblyInfo info;
                if (assemblyMap.TryGetValue(name, out info))
                {
                    typeDef = info.Definition.MainModule.GetType(type.FullName);
                }
            }

            return typeDef;
        }
    }
}
