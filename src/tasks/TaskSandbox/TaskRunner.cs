// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Build.Framework;

namespace Microsoft.DotNet.TaskSandbox
{
    /// <summary>Runs the task inside the restricted host and records everything it reports.</summary>
    internal static class TaskRunner
    {
        public static Result Run(Invocation invocation)
        {
            var engine = new HostEngine(invocation);
            var result = new Result();
            try
            {
                // Relative paths resolve against the logical project directory, as in an ordinary build.
                Directory.SetCurrentDirectory(invocation.ProjectDirectory);

                Assembly assembly = new TaskLoadContext(invocation.AssemblyPath).LoadFromAssemblyPath(invocation.AssemblyPath);
                Type type = assembly.GetType(invocation.TypeName, throwOnError: true)!;
                if (!invocation.Pure)
                {
                    InstallPaths(assembly, invocation);
                }

                var task = (ITask)Activator.CreateInstance(type)!;
                task.BuildEngine = engine;
                foreach (Parameter parameter in invocation.Parameters)
                {
                    PropertyInfo property = type.GetProperty(parameter.Name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase)!;
                    property.SetValue(task, ParameterValues.Read(parameter, property.PropertyType));
                }

                result.Success = task.Execute();

                foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (TaskContract.HasAttribute(property, TaskContract.OutputAttributeName)
                        && property.CanRead
                        && ParameterValues.IsSupported(property.PropertyType)
                        && property.GetValue(task) is { } value)
                    {
                        result.Outputs.Add(ParameterValues.Write(property.Name, property.PropertyType, value));
                    }
                }
            }
            catch (Exception ex)
            {
                Exception reported = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
                engine.LogError($"The \"{invocation.TaskName}\" task failed unexpectedly in the task sandbox.{Environment.NewLine}{reported}");
                result.Success = false;
            }

            result.Events = engine.Events;
            result.AllowFailureWithoutError = engine.AllowFailureWithoutError;
            return result;
        }

        private static void InstallPaths(Assembly assembly, Invocation invocation)
        {
            MethodInfo? install = assembly.GetType(TaskContract.TaskPathsName)?.GetMethod("Install", BindingFlags.NonPublic | BindingFlags.Static);
            if (install is null)
            {
                throw new InvalidOperationException(
                    $"'{invocation.AssemblyPath}' declares a SandboxVersion = 1 task but does not include {TaskContract.TaskPathsName}; declared-I/O tasks open files through TaskPaths.");
            }

            var mapper = new PathMapper(invocation);
            install.Invoke(null, new object[]
            {
                new Func<string, string>(mapper.MapInput),
                new Func<string, string>(mapper.MapOutput),
                new Func<string, string>(mapper.MapDirectory),
            });
        }
    }

    /// <summary>Maps declared logical paths, and directories containing them, into the execution root; other paths throw.</summary>
    internal sealed class PathMapper
    {
        private readonly string _taskName;
        private readonly string _executionRoot;
        private readonly HashSet<string> _inputs;
        private readonly HashSet<string> _outputs;

        public PathMapper(Invocation invocation)
        {
            _taskName = invocation.TaskName;
            _executionRoot = invocation.ExecutionRoot;
            _inputs = new HashSet<string>(invocation.Inputs, StringComparer.Ordinal);
            _outputs = new HashSet<string>(invocation.Outputs, StringComparer.Ordinal);
        }

        public string MapInput(string path)
        {
            string fullPath = Path.GetFullPath(path);
            return _inputs.Contains(fullPath) || _outputs.Contains(fullPath)
                ? _executionRoot + fullPath
                : throw new InvalidOperationException($"Task sandbox: '{path}' is not a declared input of '{_taskName}'. Add it to DeclaredInputs.");
        }

        public string MapOutput(string path)
        {
            string fullPath = Path.GetFullPath(path);
            return _outputs.Contains(fullPath)
                ? _executionRoot + fullPath
                : throw new InvalidOperationException($"Task sandbox: '{path}' is not a declared output of '{_taskName}'. Add it to DeclaredOutputs.");
        }

        // The execution root holds only declared files and their ancestors, so a mapped directory must contain a
        // declared file. Like those ancestors, it is mirrored only where it exists on disk.
        public string MapDirectory(string path)
        {
            string fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            string prefix = Path.EndsInDirectorySeparator(fullPath) ? fullPath : fullPath + Path.DirectorySeparatorChar;
            if (!_inputs.Any(file => file.StartsWith(prefix, StringComparison.Ordinal)) &&
                !_outputs.Any(file => file.StartsWith(prefix, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException($"Task sandbox: directory '{path}' contains no declared input or output of '{_taskName}'.");
            }

            string mapped = _executionRoot + fullPath;
            if (Directory.Exists(fullPath))
            {
                Directory.CreateDirectory(mapped);
            }

            return mapped;
        }
    }

    /// <summary>Build engine for the sandboxed task: records log events and refuses to build projects.</summary>
    internal sealed class HostEngine : IBuildEngine7
    {
        private readonly Invocation _invocation;
        private readonly Dictionary<(object Key, RegisteredTaskObjectLifetime Lifetime), object> _taskObjects = new();

        public HostEngine(Invocation invocation)
        {
            _invocation = invocation;
        }

        public List<LoggedEvent> Events { get; } = new();

        public bool ContinueOnError => _invocation.ContinueOnError;

        public int LineNumberOfTaskNode => _invocation.LineNumberOfTaskNode;

        public int ColumnNumberOfTaskNode => _invocation.ColumnNumberOfTaskNode;

        public string ProjectFileOfTaskNode => _invocation.ProjectFileOfTaskNode;

        public bool IsRunningMultipleNodes => _invocation.IsRunningMultipleNodes;

        public bool AllowFailureWithoutError { get; set; }

        public void LogError(string message) => Events.Add(new LoggedEvent
        {
            Kind = "error",
            Code = "TSB0004",
            File = ProjectFileOfTaskNode,
            LineNumber = LineNumberOfTaskNode,
            ColumnNumber = ColumnNumberOfTaskNode,
            Message = message,
            SenderName = _invocation.TaskName,
        });

        public void LogErrorEvent(BuildErrorEventArgs e) => Events.Add(Record("error", e.Subcategory, e.Code, e.File, e.LineNumber, e.ColumnNumber, e.EndLineNumber, e.EndColumnNumber, e.Message, e.HelpKeyword, e.SenderName, MessageImportance.High));

        public void LogWarningEvent(BuildWarningEventArgs e) => Events.Add(Record("warning", e.Subcategory, e.Code, e.File, e.LineNumber, e.ColumnNumber, e.EndLineNumber, e.EndColumnNumber, e.Message, e.HelpKeyword, e.SenderName, MessageImportance.High));

        public void LogMessageEvent(BuildMessageEventArgs e) => Events.Add(Record("message", e.Subcategory, e.Code, e.File, e.LineNumber, e.ColumnNumber, e.EndLineNumber, e.EndColumnNumber, e.Message, e.HelpKeyword, e.SenderName, e.Importance));

        public void LogCustomEvent(CustomBuildEventArgs e) => Events.Add(Record("message", null, null, null, 0, 0, 0, 0, e.Message, e.HelpKeyword, e.SenderName, MessageImportance.Low));

        public bool BuildProjectFile(string projectFileName, string[] targetNames, IDictionary globalProperties, IDictionary targetOutputs) => BuildUnsupported();

        public bool BuildProjectFile(string projectFileName, string[] targetNames, IDictionary globalProperties, IDictionary targetOutputs, string toolsVersion) => BuildUnsupported();

        public bool BuildProjectFilesInParallel(string[] projectFileNames, string[] targetNames, IDictionary[] globalProperties, IDictionary[] targetOutputsPerProject, string[] toolsVersion, bool useResultsCache, bool unloadProjectsOnCompletion) => BuildUnsupported();

        public BuildEngineResult BuildProjectFilesInParallel(string[] projectFileNames, string[] targetNames, IDictionary[] globalProperties, IList<string>[] removeGlobalProperties, string[] toolsVersion, bool returnTargetOutputs) =>
            new BuildEngineResult(BuildUnsupported(), new List<IDictionary<string, ITaskItem[]>>());

        public void Yield()
        {
        }

        public void Reacquire()
        {
        }

        public void RegisterTaskObject(object key, object obj, RegisteredTaskObjectLifetime lifetime, bool allowEarlyCollection) => _taskObjects[(key, lifetime)] = obj;

        public object? GetRegisteredTaskObject(object key, RegisteredTaskObjectLifetime lifetime) => _taskObjects.TryGetValue((key, lifetime), out object? value) ? value : null;

        public object? UnregisterTaskObject(object key, RegisteredTaskObjectLifetime lifetime) => _taskObjects.Remove((key, lifetime), out object? value) ? value : null;

        public void LogTelemetry(string eventName, IDictionary<string, string> properties)
        {
        }

        public IReadOnlyDictionary<string, string> GetGlobalProperties() => _invocation.GlobalProperties;

        private bool BuildUnsupported()
        {
            LogError("Tasks in the task sandbox cannot build projects.");
            return false;
        }

        private static LoggedEvent Record(string kind, string? subcategory, string? code, string? file, int lineNumber, int columnNumber, int endLineNumber, int endColumnNumber, string? message, string? helpKeyword, string? senderName, MessageImportance importance) => new()
        {
            Kind = kind,
            Subcategory = subcategory,
            Code = code,
            File = file,
            LineNumber = lineNumber,
            ColumnNumber = columnNumber,
            EndLineNumber = endLineNumber,
            EndColumnNumber = endColumnNumber,
            Message = message,
            HelpKeyword = helpKeyword,
            SenderName = senderName,
            Importance = (int)importance,
        };
    }
}
