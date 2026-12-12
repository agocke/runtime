// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.DotNet.TaskSandbox.Tests
{
    // Fixture tasks. The sandbox host loads them from this test assembly.

    [MSBuildDeclaredIOTask(SandboxVersion = 1)]
    public sealed class UpperCaseFile : Task
    {
        [Required]
        public ITaskItem Source { get; set; } = null!;

        [Required]
        public string Destination { get; set; } = "";

        /// <summary>Also reads this path through TaskPaths.</summary>
        public string? AlsoRead { get; set; }

        /// <summary>Opens the logical paths directly instead of through TaskPaths.</summary>
        public bool BypassMapping { get; set; }

        /// <summary>Also writes a file with this name next to the declared output.</summary>
        public string? ExtraFileName { get; set; }

        public bool SkipWrite { get; set; }

        public ITaskItem[] DeclaredInputs { get; set; } = Array.Empty<ITaskItem>();

        public ITaskItem[] DeclaredOutputs { get; set; } = Array.Empty<ITaskItem>();

        [Output]
        public ITaskItem? Written { get; set; }

        public override bool Execute()
        {
            string text = File.ReadAllText(BypassMapping ? Source.ItemSpec : TaskPaths.GetInputPath(Source.ItemSpec));
            if (AlsoRead is not null)
            {
                File.ReadAllText(TaskPaths.GetInputPath(AlsoRead));
            }

            Log.LogMessage(MessageImportance.High, $"Upper-casing '{Source.ItemSpec}'.");
            Log.LogWarning(null, "FIX0001", null, Source.ItemSpec, 3, 4, 0, 0, "A warning with a location.");

            string destination = BypassMapping ? Destination : TaskPaths.GetOutputPath(Destination);
            if (!SkipWrite)
            {
                File.WriteAllText(destination, text.ToUpperInvariant());
            }

            if (ExtraFileName is not null)
            {
                File.WriteAllText(Path.Join(Path.GetDirectoryName(destination), ExtraFileName), "extra");
            }

            Written = new TaskItem(Destination, new Dictionary<string, string> { ["Origin"] = Source.GetMetadata("Origin") });
            return true;
        }
    }

    [MSBuildDeclaredIOTask(Pure = true)]
    public sealed class JoinItems : Task
    {
        [Required]
        public ITaskItem[] Items { get; set; } = Array.Empty<ITaskItem>();

        /// <summary>Reads this file, which a pure task must not do.</summary>
        public string? ReadFile { get; set; }

        public bool Fail { get; set; }

        [Output]
        public string Joined { get; set; } = "";

        [Output]
        public ITaskItem[] Echoed { get; set; } = Array.Empty<ITaskItem>();

        public override bool Execute()
        {
            if (ReadFile is not null)
            {
                File.ReadAllText(ReadFile);
            }

            if (Fail)
            {
                Log.LogError("Requested failure.");
                return false;
            }

            Joined = string.Join("|", Items.Select(item => $"{item.ItemSpec}={item.GetMetadata("Value")}"));
            Echoed = Items;
            return true;
        }
    }

    public sealed class Unmarked : Task
    {
        public override bool Execute() => true;
    }

    /// <summary>Runs <see cref="Program"/> as a .NET child process that copies a file into a directory.</summary>
    [MSBuildDeclaredIOTask(SandboxVersion = 1)]
    public sealed class CopyWithTool : ToolTask
    {
        [Required]
        public string Source { get; set; } = "";

        [Required]
        public string OutputDirectory { get; set; } = "";

        /// <summary>The tool also reads this file.</summary>
        public string? AlsoRead { get; set; }

        public ITaskItem[] DeclaredInputs { get; set; } = Array.Empty<ITaskItem>();

        public ITaskItem[] DeclaredOutputs { get; set; } = Array.Empty<ITaskItem>();

        // The tool runs on this process's runtime: <dotnet root>/shared/Microsoft.NETCore.App/<version>.
        private static string RuntimeDirectory => Path.GetDirectoryName(typeof(object).Assembly.Location)!;

        protected override string ToolName => "dotnet";

        protected override string GenerateFullPathToTool() => Path.GetFullPath(Path.Join(RuntimeDirectory, "..", "..", "..", ToolName));

        protected override string GenerateCommandLineCommands()
        {
            var builder = new CommandLineBuilder();
            builder.AppendSwitch("exec");
            builder.AppendSwitchIfNotNull("--fx-version ", Path.GetFileName(RuntimeDirectory));
            builder.AppendFileNameIfNotNull(typeof(CopyWithTool).Assembly.Location);
            builder.AppendSwitch("copy");
            builder.AppendFileNameIfNotNull(TaskPaths.GetInputPath(Source));
            builder.AppendFileNameIfNotNull(TaskPaths.GetExecutionDirectory(OutputDirectory));
            builder.AppendFileNameIfNotNull(AlsoRead);
            return builder.ToString();
        }
    }

    internal static class Program
    {
        // The tool run by CopyWithTool: copy <source> <directory> [<also read>]
        private static int Main(string[] args)
        {
            if (args is not ["copy", string source, string directory, ..])
            {
                return 2;
            }

            // Like ILLink's satellite assembly probe, look at what is beside the input.
            string beside = string.Join(", ", Directory.GetFiles(Path.GetDirectoryName(source)!).Select(Path.GetFileName).Order(StringComparer.Ordinal));

            if (args.Length > 3)
            {
                File.ReadAllText(args[3]);
            }

            File.Copy(source, Path.Join(directory, Path.GetFileName(source)));
            Console.WriteLine($"Copied {Path.GetFileName(source)}, beside {beside}.");
            return 0;
        }
    }
}
