// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.DotNet.TaskSandbox
{
    /// <summary>
    /// Runs one invocation of a marked task in its own host process under Landlock.
    /// </summary>
    /// <remarks>
    /// Runs in the MSBuild node, unrestricted. It creates a private staging root whose execution root
    /// mirrors logical absolute paths: declared inputs are symlinks to the real files, and declared
    /// outputs are written there by the task through <c>TaskPaths</c>. The host may read only the
    /// execution image and the declared inputs, and may write only beneath the staging root. After the
    /// task succeeds, the staging root must hold exactly the declared outputs, which are then published.
    /// </remarks>
    internal sealed class SandboxedTask : IGeneratedTask
    {
        private const string InvocationFileName = "invocation.json";
        private const string ResultFileName = "result.json";

        private readonly TaskContract _contract;
        private readonly Dictionary<string, object?> _values = new(StringComparer.OrdinalIgnoreCase);

        public SandboxedTask(TaskContract contract)
        {
            _contract = contract;
        }

        public IBuildEngine BuildEngine { get; set; } = null!;

        public ITaskHost HostObject { get; set; } = null!;

        public void SetPropertyValue(TaskPropertyInfo property, object? value) => _values[property.Name] = value;

        public object? GetPropertyValue(TaskPropertyInfo property) => _values.TryGetValue(property.Name, out object? value) ? value : null;

        public bool Execute()
        {
            var log = new TaskLoggingHelper(BuildEngine, _contract.TaskName);
            if (!OperatingSystem.IsLinux())
            {
                log.LogError(null, "TSB0001", null, null, 0, 0, 0, 0, "The task sandbox requires Linux with Landlock. Build without EnableExperimentalTaskSandbox=true on this platform.");
                return false;
            }

            List<string> inputs = DeclaredPaths("DeclaredInputs");
            List<string> outputs = DeclaredPaths("DeclaredOutputs");
            if (!ValidateDeclarations(log, inputs, outputs))
            {
                return false;
            }

            DirectoryInfo root = Directory.CreateTempSubdirectory("tasksandbox-");
            try
            {
                string executionRoot = Path.Join(root.FullName, "exec");
                Stage(root.FullName, executionRoot, inputs, outputs);

                Invocation invocation = CreateInvocation(executionRoot, inputs, outputs);
                File.WriteAllBytes(Path.Join(root.FullName, InvocationFileName), JsonSerializer.SerializeToUtf8Bytes(invocation, SandboxJson.Default.Invocation));

                (int exitCode, string hostOutput) = RunHost(invocation, root.FullName);
                string resultPath = Path.Join(root.FullName, ResultFileName);
                if (exitCode != 0 || !File.Exists(resultPath))
                {
                    log.LogError(null, "TSB0005", null, null, 0, 0, 0, 0,
                        $"The task sandbox host for '{_contract.TaskName}' failed with exit code {exitCode}.{Environment.NewLine}{hostOutput}");
                    return false;
                }

                Result result = JsonSerializer.Deserialize(File.ReadAllBytes(resultPath), SandboxJson.Default.Result)!;
                Replay(result.Events);
                if (result.AllowFailureWithoutError && BuildEngine is IBuildEngine7 engine7)
                {
                    engine7.AllowFailureWithoutError = true;
                }

                if (!result.Success)
                {
                    return false;
                }

                if (!ValidateExecutionRoot(log, executionRoot, inputs, outputs) || !ReadOutputs(log, result.Outputs, root.FullName))
                {
                    return false;
                }

                foreach (string output in outputs)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                    File.Move(executionRoot + output, output, overwrite: true);
                }

                return true;
            }
            finally
            {
                try
                {
                    root.Delete(recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    log.LogMessage(MessageImportance.Low, $"Could not delete task sandbox staging root '{root.FullName}': {ex.Message}");
                }
            }
        }

        private List<string> DeclaredPaths(string parameterName) =>
            _values.TryGetValue(parameterName, out object? value) && value is ITaskItem[] items
                ? items.Select(item => Path.GetFullPath(item.ItemSpec)).Distinct(StringComparer.Ordinal).ToList()
                : new List<string>();

        private bool ValidateDeclarations(TaskLoggingHelper log, List<string> inputs, List<string> outputs)
        {
            bool valid = true;
            foreach (string input in inputs.Where(input => !File.Exists(input)))
            {
                log.LogError(null, "TSB0003", null, null, 0, 0, 0, 0, $"Declared input '{input}' of '{_contract.TaskName}' is not an existing file.");
                valid = false;
            }

            foreach (string output in outputs)
            {
                if (Directory.Exists(output))
                {
                    log.LogError(null, "TSB0003", null, null, 0, 0, 0, 0, $"Declared output '{output}' of '{_contract.TaskName}' is a directory; declare the output files.");
                    valid = false;
                }
                else if (inputs.Contains(output, StringComparer.Ordinal))
                {
                    log.LogError(null, "TSB0003", null, null, 0, 0, 0, 0, $"'{output}' is declared as both an input and an output of '{_contract.TaskName}'; tasks must write distinct output paths.");
                    valid = false;
                }
            }

            return valid;
        }

        private static void Stage(string root, string executionRoot, List<string> inputs, List<string> outputs)
        {
            Directory.CreateDirectory(executionRoot);
            Directory.CreateDirectory(Path.Join(root, "tmp"));
            foreach (string input in inputs)
            {
                string mirror = executionRoot + input;
                Directory.CreateDirectory(Path.GetDirectoryName(mirror)!);
                File.CreateSymbolicLink(mirror, input);
            }

            // Mirror an output's parent only where the real parent exists, so a missing output directory
            // fails the task in the sandbox exactly as it would in an ordinary build.
            foreach (string output in outputs)
            {
                if (Directory.Exists(Path.GetDirectoryName(output)))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(executionRoot + output)!);
                }
            }
        }

        private Invocation CreateInvocation(string executionRoot, List<string> inputs, List<string> outputs)
        {
            // The host runs on exactly the runtime of this MSBuild node: <root>/shared/Microsoft.NETCore.App/<version>.
            string runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
            string dotnetRoot = Path.GetFullPath(Path.Join(runtimeDirectory, "..", "..", ".."));
            string msbuildDirectory = Path.GetDirectoryName(typeof(ITask).Assembly.Location)!;

            var invocation = new Invocation
            {
                TaskName = _contract.TaskName,
                AssemblyPath = _contract.AssemblyPath,
                TypeName = _contract.TypeName,
                Pure = _contract.Pure,
                DotNetHost = Path.Join(dotnetRoot, "dotnet"),
                FrameworkVersion = Path.GetFileName(runtimeDirectory),
                MSBuildDirectory = msbuildDirectory,
                ProjectDirectory = Directory.GetCurrentDirectory(),
                ExecutionRoot = executionRoot,
                ImageDirectories =
                {
                    dotnetRoot,
                    runtimeDirectory,
                    msbuildDirectory,
                    Path.GetDirectoryName(typeof(SandboxedTask).Assembly.Location)!,
                    Path.GetDirectoryName(_contract.AssemblyPath)!,
                },
                Inputs = inputs,
                Outputs = outputs,
                ProjectFileOfTaskNode = BuildEngine.ProjectFileOfTaskNode,
                LineNumberOfTaskNode = BuildEngine.LineNumberOfTaskNode,
                ColumnNumberOfTaskNode = BuildEngine.ColumnNumberOfTaskNode,
                ContinueOnError = BuildEngine.ContinueOnError,
                IsRunningMultipleNodes = BuildEngine is IBuildEngine2 { IsRunningMultipleNodes: true },
            };

            if (BuildEngine is IBuildEngine6 engine6)
            {
                foreach (KeyValuePair<string, string> property in engine6.GetGlobalProperties())
                {
                    invocation.GlobalProperties[property.Key] = property.Value;
                }
            }

            foreach (TaskPropertyInfo property in _contract.Parameters)
            {
                if (_values.TryGetValue(property.Name, out object? value) && value is not null)
                {
                    invocation.Parameters.Add(ParameterValues.Write(property.Name, property.PropertyType, value));
                }
            }

            return invocation;
        }

        private static (int ExitCode, string Output) RunHost(Invocation invocation, string root)
        {
            var startInfo = new ProcessStartInfo(invocation.DotNetHost)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = invocation.ProjectDirectory,
            };
            foreach (string argument in new[] { "exec", "--fx-version", invocation.FrameworkVersion, typeof(SandboxedTask).Assembly.Location, "restrict", root })
            {
                startInfo.ArgumentList.Add(argument);
            }

            string temp = Path.Join(root, "tmp");
            startInfo.Environment["TMPDIR"] = temp;
            startInfo.Environment["TMP"] = temp;
            startInfo.Environment["TEMP"] = temp;

            using Process process = Process.Start(startInfo)!;
            process.StandardInput.Close();
            System.Threading.Tasks.Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
            System.Threading.Tasks.Task<string> standardError = process.StandardError.ReadToEndAsync();
            process.WaitForExit();
            return (process.ExitCode, standardOutput.Result + standardError.Result);
        }

        private void Replay(List<LoggedEvent> events)
        {
            foreach (LoggedEvent e in events)
            {
                switch (e.Kind)
                {
                    case "error":
                        BuildEngine.LogErrorEvent(new BuildErrorEventArgs(e.Subcategory, e.Code, e.File, e.LineNumber, e.ColumnNumber, e.EndLineNumber, e.EndColumnNumber, e.Message, e.HelpKeyword, e.SenderName));
                        break;
                    case "warning":
                        BuildEngine.LogWarningEvent(new BuildWarningEventArgs(e.Subcategory, e.Code, e.File, e.LineNumber, e.ColumnNumber, e.EndLineNumber, e.EndColumnNumber, e.Message, e.HelpKeyword, e.SenderName));
                        break;
                    default:
                        BuildEngine.LogMessageEvent(new BuildMessageEventArgs(e.Subcategory, e.Code, e.File, e.LineNumber, e.ColumnNumber, e.EndLineNumber, e.EndColumnNumber, e.Message, e.HelpKeyword, e.SenderName, (MessageImportance)e.Importance));
                        break;
                }
            }
        }

        private bool ValidateExecutionRoot(TaskLoggingHelper log, string executionRoot, List<string> inputs, List<string> outputs)
        {
            var inputMirrors = inputs.ToDictionary(input => executionRoot + input, StringComparer.Ordinal);
            var outputMirrors = outputs.Select(output => executionRoot + output).ToHashSet(StringComparer.Ordinal);
            var directories = new HashSet<string>(StringComparer.Ordinal);
            foreach (string mirror in inputMirrors.Keys.Concat(outputMirrors))
            {
                for (string? directory = Path.GetDirectoryName(mirror); directory is not null && directory.Length > executionRoot.Length; directory = Path.GetDirectoryName(directory))
                {
                    directories.Add(directory);
                }
            }

            bool valid = true;
            void Violation(string message)
            {
                log.LogError(null, "TSB0004", null, null, 0, 0, 0, 0, message);
                valid = false;
            }

            var enumeration = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false };
            var pending = new Stack<string>();
            pending.Push(executionRoot);
            while (pending.TryPop(out string? directory))
            {
                foreach (FileSystemInfo entry in new DirectoryInfo(directory).EnumerateFileSystemInfos("*", enumeration))
                {
                    string logical = entry.FullName.Substring(executionRoot.Length);
                    if (entry.LinkTarget is not null)
                    {
                        if (!inputMirrors.TryGetValue(entry.FullName, out string? target) || entry.LinkTarget != target)
                        {
                            Violation($"'{_contract.TaskName}' created undeclared link '{logical}'.");
                        }
                    }
                    else if (entry is DirectoryInfo)
                    {
                        if (directories.Contains(entry.FullName))
                        {
                            pending.Push(entry.FullName);
                        }
                        else
                        {
                            Violation($"'{_contract.TaskName}' created undeclared directory '{logical}'.");
                        }
                    }
                    else if (!outputMirrors.Contains(entry.FullName))
                    {
                        Violation($"'{_contract.TaskName}' wrote undeclared file '{logical}'. Add it to DeclaredOutputs.");
                    }
                }
            }

            foreach (KeyValuePair<string, string> input in inputMirrors.Where(input => new FileInfo(input.Key).LinkTarget != input.Value))
            {
                Violation($"'{_contract.TaskName}' replaced declared input '{input.Value}'.");
            }

            foreach (string output in outputs)
            {
                var staged = new FileInfo(executionRoot + output);
                if (!staged.Exists || staged.LinkTarget is not null)
                {
                    Violation($"'{_contract.TaskName}' did not write declared output '{output}' as a regular file.");
                }
            }

            return valid;
        }

        private bool ReadOutputs(TaskLoggingHelper log, List<Parameter> outputs, string root)
        {
            bool valid = true;
            foreach (Parameter output in outputs)
            {
                TaskPropertyInfo? property = _contract.Parameters.FirstOrDefault(p => p.Output && string.Equals(p.Name, output.Name, StringComparison.OrdinalIgnoreCase));
                if (property is null)
                {
                    continue;
                }

                if (ParameterValues.Strings(output).Any(value => value.Contains(root, StringComparison.Ordinal)))
                {
                    log.LogError(null, "TSB0004", null, null, 0, 0, 0, 0,
                        $"Output parameter '{output.Name}' of '{_contract.TaskName}' contains a task sandbox path; outputs must use logical paths.");
                    valid = false;
                    continue;
                }

                _values[property.Name] = ParameterValues.Read(output, property.PropertyType);
            }

            return valid;
        }
    }
}
