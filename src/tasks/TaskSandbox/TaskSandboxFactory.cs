// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.DotNet.TaskSandbox
{
    /// <summary>
    /// Task factory for runtime tasks marked with <c>MSBuildDeclaredIOTask</c>. The <c>UsingTask</c> body
    /// names the task assembly; each invocation runs out of process under Landlock (see <see cref="SandboxedTask"/>).
    /// </summary>
    public sealed class TaskSandboxFactory : ITaskFactory
    {
        private TaskContract? _contract;

        public string FactoryName => nameof(TaskSandboxFactory);

        public Type TaskType => typeof(SandboxedTask);

        public bool Initialize(string taskName, IDictionary<string, TaskPropertyInfo> parameterGroup, string taskBody, IBuildEngine taskFactoryLoggingHost)
        {
            var log = new TaskLoggingHelper(taskFactoryLoggingHost, taskName);
            string assemblyPath = taskBody.Trim();

            // MSBuild normalizes separators in UsingTask AssemblyFile but not in the task body.
            if (Path.DirectorySeparatorChar == '/')
            {
                assemblyPath = assemblyPath.Replace('\\', '/');
            }

            if (!Path.IsPathFullyQualified(assemblyPath) || !File.Exists(assemblyPath))
            {
                log.LogError(null, "TSB0002", null, null, 0, 0, 0, 0,
                    $"The task sandbox registration for '{taskName}' must name an existing task assembly by full path in its <Task Evaluate=\"true\"> body, but found '{assemblyPath}'.");
                return false;
            }

            try
            {
                _contract = TaskContract.Inspect(taskName, assemblyPath);
                return true;
            }
            catch (InvalidOperationException ex)
            {
                log.LogError(null, "TSB0002", null, null, 0, 0, 0, 0, ex.Message);
                return false;
            }
        }

        public TaskPropertyInfo[] GetTaskParameters() => _contract!.Parameters;

        public ITask CreateTask(IBuildEngine taskFactoryLoggingHost) => new SandboxedTask(_contract!);

        public void CleanupTask(ITask task)
        {
        }
    }

    /// <summary>The sandbox-relevant shape of a marked task type.</summary>
    internal sealed class TaskContract
    {
        public const string AttributeName = "Microsoft.Build.Framework.MSBuildDeclaredIOTaskAttribute";
        public const string TaskPathsName = "Microsoft.DotNet.TaskSandbox.TaskPaths";
        public const string OutputAttributeName = "Microsoft.Build.Framework.OutputAttribute";
        private const string RequiredAttributeName = "Microsoft.Build.Framework.RequiredAttribute";

        private TaskContract(string taskName, string assemblyPath, string typeName, bool pure, TaskPropertyInfo[] parameters)
        {
            TaskName = taskName;
            AssemblyPath = assemblyPath;
            TypeName = typeName;
            Pure = pure;
            Parameters = parameters;
        }

        public string TaskName { get; }

        public string AssemblyPath { get; }

        public string TypeName { get; }

        /// <summary>True for <c>Pure = true</c>; false for <c>SandboxVersion = 1</c> declared I/O.</summary>
        public bool Pure { get; }

        public TaskPropertyInfo[] Parameters { get; }

        public static bool HasAttribute(MemberInfo member, string attributeName) =>
            member.CustomAttributes.Any(a => a.AttributeType.FullName == attributeName);

        /// <summary>
        /// Reads the task's contract and parameters. The assembly is loaded from bytes into a collectible
        /// context, so the MSBuild node neither locks nor keeps a possibly stale copy of it.
        /// </summary>
        public static TaskContract Inspect(string taskName, string assemblyPath)
        {
            var context = new InspectionContext(Path.GetDirectoryName(assemblyPath)!);
            try
            {
                Assembly assembly = context.LoadFromBytes(assemblyPath);
                Type type = FindTaskType(assembly, taskName, assemblyPath);
                bool pure = ReadKind(type);

                var parameters = new List<TaskPropertyInfo>();
                foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (property.GetIndexParameters().Length == 0 && ParameterValues.IsSupported(property.PropertyType))
                    {
                        parameters.Add(new TaskPropertyInfo(property.Name, property.PropertyType,
                            HasAttribute(property, OutputAttributeName), HasAttribute(property, RequiredAttributeName)));
                    }
                }

                foreach (string name in new[] { "DeclaredInputs", "DeclaredOutputs" })
                {
                    bool declared = parameters.Any(p => p.Name == name && p.PropertyType == typeof(ITaskItem[]));
                    if (declared == pure)
                    {
                        throw new InvalidOperationException(pure
                            ? $"Task '{type.FullName}' is marked Pure but has a '{name}' parameter; pure tasks perform no file I/O."
                            : $"Task '{type.FullName}' is marked SandboxVersion = 1 but has no 'ITaskItem[] {name}' parameter.");
                    }
                }

                return new TaskContract(taskName, assemblyPath, type.FullName!, pure, parameters.ToArray());
            }
            finally
            {
                context.Unload();
            }
        }

        private static Type FindTaskType(Assembly assembly, string taskName, string assemblyPath)
        {
            Type?[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types;
            }

            Type[] matches = types
                .Where(t => t is { IsPublic: true, IsClass: true, IsAbstract: false }
                    && t.GetInterface("Microsoft.Build.Framework.ITask") is not null
                    && (string.Equals(t.FullName, taskName, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(t.Name, taskName, StringComparison.OrdinalIgnoreCase)))
                .Select(t => t!)
                .ToArray();

            return matches.Length switch
            {
                1 => matches[0],
                0 => throw new InvalidOperationException($"Task '{taskName}' was not found in '{assemblyPath}'."),
                _ => throw new InvalidOperationException($"Task name '{taskName}' is ambiguous in '{assemblyPath}'."),
            };
        }

        private static bool ReadKind(Type type)
        {
            CustomAttributeData? attribute = type.CustomAttributes.SingleOrDefault(a => a.AttributeType.FullName == AttributeName);
            int version = 0;
            bool pure = false;
            foreach (CustomAttributeNamedArgument argument in attribute?.NamedArguments ?? (IList<CustomAttributeNamedArgument>)Array.Empty<CustomAttributeNamedArgument>())
            {
                if (argument.MemberName == "SandboxVersion")
                {
                    version = (int)argument.TypedValue.Value!;
                }
                else if (argument.MemberName == "Pure")
                {
                    pure = (bool)argument.TypedValue.Value!;
                }
            }

            return (version, pure) switch
            {
                (0, true) => true,
                (1, false) => false,
                _ => throw new InvalidOperationException(attribute is null
                    ? $"Task '{type.FullName}' is not marked with [MSBuildDeclaredIOTask]; only marked tasks can run in the task sandbox."
                    : $"Task '{type.FullName}' has an unsupported [MSBuildDeclaredIOTask] contract (SandboxVersion = {version}, Pure = {pure}); use Pure = true or SandboxVersion = 1."),
            };
        }

        private sealed class InspectionContext : AssemblyLoadContext
        {
            private readonly string _directory;

            public InspectionContext(string directory)
                : base("TaskSandbox inspection", isCollectible: true)
            {
                _directory = directory;
            }

            public Assembly LoadFromBytes(string path)
            {
                using var stream = new MemoryStream(File.ReadAllBytes(path));
                return LoadFromStream(stream);
            }

            protected override Assembly? Load(AssemblyName assemblyName)
            {
                if (assemblyName.Name is null || TaskLoadContext.IsMSBuildAssembly(assemblyName.Name))
                {
                    return null;
                }

                string candidate = Path.Join(_directory, assemblyName.Name + ".dll");
                return File.Exists(candidate) ? LoadFromBytes(candidate) : null;
            }
        }
    }

    /// <summary>Loads a task assembly and its private dependencies, sharing MSBuild's own assemblies.</summary>
    internal sealed class TaskLoadContext : AssemblyLoadContext
    {
        private readonly string _directory;

        public TaskLoadContext(string assemblyPath)
            : base("TaskSandbox task")
        {
            _directory = Path.GetDirectoryName(assemblyPath)!;
        }

        public static bool IsMSBuildAssembly(string name) =>
            name.StartsWith("Microsoft.Build", StringComparison.OrdinalIgnoreCase)
            || name.Equals("Microsoft.NET.StringTools", StringComparison.OrdinalIgnoreCase);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is null || IsMSBuildAssembly(assemblyName.Name))
            {
                return null;
            }

            string candidate = Path.Join(_directory, assemblyName.Name + ".dll");
            return File.Exists(candidate) ? LoadFromAssemblyPath(candidate) : null;
        }
    }
}
