// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.DotNet.TaskSandbox;

/// <summary>Runs an executable directly, with file access restricted to the declared inputs and output directory.</summary>
public sealed class DeclaredExec : ToolTask
{
    /// <summary>Gets or sets the path to the program to run.</summary>
    [Required]
    public string Executable { get; set; } = null!;

    /// <summary>Gets or sets individual arguments, without shell quoting.</summary>
    public string[] Arguments { get; set; } = [];

    /// <summary>Gets or sets the contents of an optional response file passed after the arguments.</summary>
    public string ResponseFileCommands { get; set; } = "";

    /// <summary>Gets or sets additional directories from which the tool loads code.</summary>
    public ITaskItem[] DeclaredImages { get; set; } = [];

    /// <summary>Gets or sets the files the tool reads.</summary>
    public ITaskItem[] DeclaredInputs { get; set; } = [];

    /// <summary>Gets or sets the directory owned by the tool. Its contents are deleted before execution.</summary>
    public string? OutputDirectory { get; set; }

    protected override MessageImportance StandardErrorLoggingImportance => MessageImportance.High;

    protected override string ToolName => Path.GetFileName(Executable);

    protected override bool ValidateParameters()
    {
        if (UseCommandProcessor || !string.IsNullOrEmpty(ToolPath) || ToolExe != ToolName)
        {
            Log.LogError("DeclaredExec runs Executable directly. Do not set UseCommandProcessor, ToolPath, or ToolExe.");
            return false;
        }

        return base.ValidateParameters();
    }

    protected override string GenerateFullPathToTool() => Path.GetFullPath(Executable);

    // ToolTask logs this string. Execution uses the original argument array, not a re-parsed command line.
    protected override string GenerateCommandLineCommands() => string.Join(' ', Arguments);

    protected override string GenerateResponseFileCommands() => ResponseFileCommands;

    protected override int ExecuteTool(string pathToTool, string responseFileCommands, string commandLineCommands)
    {
        if (!Landlock.IsAvailable())
        {
            Log.LogError(null, "TSB0001", null, null, 0, 0, 0, 0, "The task sandbox requires Linux with Landlock ABI version 3 or later.");
            return -1;
        }

        var manifest = new ToolManifest
        {
            Executable = pathToTool,
            Arguments = Arguments,
            Images = [.. DeclaredImages.Select(item => Path.GetFullPath(item.ItemSpec))],
            Inputs = [.. DeclaredInputs.Select(item => Path.GetFullPath(item.ItemSpec))],
            Output = string.IsNullOrEmpty(OutputDirectory) ? null : Path.GetFullPath(OutputDirectory),
        };
        manifest.ResetOutput();
        string sandbox = Directory.CreateTempSubdirectory("task-sandbox-").FullName;
        try
        {
            string path = Path.Join(sandbox, "manifest.json");
            string temp = Directory.CreateDirectory(Path.Join(sandbox, "tmp")).FullName;
            File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(manifest));
            int exitCode = base.ExecuteTool(DotNetHost, responseFileCommands,
                $"exec {Quote(typeof(DeclaredExec).Assembly.Location)} {Quote(path)} {Quote(temp)}");
            if (exitCode != 0)
            {
                return exitCode;
            }
        }
        finally
        {
            Directory.Delete(sandbox, recursive: true);
        }

        List<string> violations = manifest.ValidateOutputs();
        foreach (string violation in violations)
        {
            Log.LogError(null, "TSB0002", null, null, 0, 0, 0, 0, violation);
        }

        return violations.Count == 0 ? 0 : -1;
    }

    // The host of the runtime that runs the task: <dotnet root>/shared/Microsoft.NETCore.App/<version>.
    private static string DotNetHost =>
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host
            ? host
            : Path.GetFullPath(Path.Join(Path.GetDirectoryName(typeof(object).Assembly.Location), "..", "..", "..", "dotnet"));

    private static string Quote(string path) => $"\"{path}\"";
}
