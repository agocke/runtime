// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Microsoft.DotNet.TaskSandbox;

/// <summary>Transfers the invocation from <see cref="DeclaredExec"/> to the launcher without shell parsing.</summary>
internal sealed class ToolManifest
{
    public required string Executable { get; init; }

    public required string[] Arguments { get; init; }

    public required string[] Images { get; init; }

    public required string[] Inputs { get; init; }

    public string? Output { get; init; }

    /// <summary>The directories whose names the tool may list: those of its inputs, where tools probe for companions.</summary>
    internal IEnumerable<string> InputDirectories => Inputs.Select(input => Path.GetDirectoryName(input)!).Distinct(StringComparer.Ordinal);

    internal List<Landlock.Rule> Policy(string temp, string? responseFile)
    {
        const Landlock.Access read = Landlock.Access.ReadFile | Landlock.Access.ReadDir;
        const Landlock.Access image = read | Landlock.Access.Execute;
        var rules = new List<Landlock.Rule>
        {
            new(Path.GetDirectoryName(Executable)!, image, Required: true),

            // Loader and native libraries.
            new("/lib", image, Required: false),
            new("/lib64", image, Required: false),
            new("/usr/lib", image, Required: false),
            new("/usr/lib64", image, Required: false),

            // Machine state and system configuration (CPU topology, cgroup limits, OpenSSL configuration, time zones)
            // stay readable, as in Bazel's sandbox: the runtime falls back silently when they are denied.
            new("/etc", read, Required: false),
            new("/sys", read, Required: false),
            new("/usr", read, Required: false),
            new("/proc", read, Required: false),
            new("/dev/null", Landlock.Access.ReadFile | Landlock.Access.WriteFile | Landlock.Access.Truncate, Required: false),
            new("/dev/urandom", Landlock.Access.ReadFile, Required: false),

            new(temp, Landlock.Access.All, Required: true),
        };

        rules.AddRange(Images.Select(directory => new Landlock.Rule(directory, image, Required: true)));
        rules.AddRange(Inputs.Select(input => new Landlock.Rule(input, Landlock.Access.ReadFile, Required: true)));
        rules.AddRange(InputDirectories.Select(directory => new Landlock.Rule(directory, Landlock.Access.ReadDir, Required: true)));
        if (Output is not null)
        {
            rules.Add(new Landlock.Rule(Output, Landlock.Access.All, Required: true));
        }

        if (responseFile is not null)
        {
            rules.Add(new Landlock.Rule(responseFile, Landlock.Access.ReadFile, Required: true));
        }

        return rules;
    }

    /// <summary>Empties the output directory, which the tool owns, so it holds exactly what the run produces.</summary>
    internal void ResetOutput()
    {
        if (Output is not null)
        {
            if (Directory.Exists(Output))
            {
                Directory.Delete(Output, recursive: true);
            }

            Directory.CreateDirectory(Output);
        }
    }

    /// <summary>Outputs may not be symbolic links: a link would make the result depend on a file outside the declaration.</summary>
    internal List<string> ValidateOutputs()
    {
        var violations = new List<string>();
        if (Output is null)
        {
            return violations;
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false };
        foreach (FileSystemInfo entry in new DirectoryInfo(Output).EnumerateFileSystemInfos("*", options))
        {
            if (entry.LinkTarget is not null)
            {
                violations.Add($"The tool created the symbolic link '{entry.FullName}'; outputs must not be symbolic links.");
            }
        }

        return violations;
    }
}
