// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Microsoft.DotNet.TaskSandbox;

/// <summary>
/// The launcher <see cref="DeclaredExec"/> starts in place of the tool: <c>TaskSandbox manifest temp [@response]</c>.
/// It restricts its main thread to the declared I/O and replaces itself with the tool. execve keeps the Landlock domain
/// and discards every other thread, so nothing but the tool runs under the restrictions, and the process ToolTask
/// started is the tool: its stdio, exit code and cancellation are the tool's. Errors are reported on stderr in
/// canonical MSBuild format, so ToolTask logs them.
/// </summary>
internal static partial class Program
{
    private const int StandardError = 2;

    private static int Main(string[] args)
    {
        try
        {
            if (args is not [string path, string temp, .. string[] response] ||
                response.Length > 1 || (response.Length == 1 && !response[0].StartsWith('@')))
            {
                throw new ArgumentException("usage: TaskSandbox <manifest> <temp> [@response]");
            }

            ToolManifest manifest = JsonSerializer.Deserialize<ToolManifest>(File.ReadAllBytes(path))
                ?? throw new JsonException("Missing tool manifest.");
            string? responseFile = response.Length == 0 ? null : Path.GetFullPath(response[0][1..]);
            Dictionary<string, string> environment = ToolEnvironment();
            environment["TMPDIR"] = temp;
            Landlock.Exec(manifest.Policy(temp, responseFile), manifest.Executable,
                [manifest.Executable, .. manifest.Arguments, .. response], environment);
            return 1;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            // Written directly: once restricted, the launcher may not be able to load System.Console.
            byte[] error = Encoding.UTF8.GetBytes($"TaskSandbox : error TSB0001: {ex.Message}\n");
            write(StandardError, error, error.Length);
            return 1;
        }
    }

    /// <summary>
    /// The environment the tool runs with: locale, search paths and the runtime's own settings. Everything else the build
    /// happens to inherit is dropped, so the tool's result depends only on what it declares and this fixed set.
    /// </summary>
    internal static Dictionary<string, string> ToolEnvironment()
    {
        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
        {
            string name = (string)variable.Key;
            if (name is "PATH" or "HOME" or "LANG" or "LANGUAGE" or "TZ" || name.StartsWith("LC_", StringComparison.Ordinal) ||
                (name.StartsWith("DOTNET_", StringComparison.Ordinal) && !name.StartsWith("DOTNET_CLI_", StringComparison.Ordinal)))
            {
                environment[name] = (string)variable.Value!;
            }
        }

        return environment;
    }

    [LibraryImport("libc")]
    private static partial nint write(int fd, byte[] buffer, nint count);
}
