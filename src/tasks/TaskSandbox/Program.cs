// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Loader;
using System.Text.Json;

namespace Microsoft.DotNet.TaskSandbox
{
    /// <summary>
    /// The task sandbox host. <c>restrict</c> applies the Landlock policy to the main thread and replaces
    /// the process image with <c>run</c>: execve discards every other thread while the new image keeps the
    /// Landlock domain (and the PID). <c>run</c> then executes the task and writes its result.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length != 2 || args[0] is not ("restrict" or "run"))
            {
                Console.Error.WriteLine("usage: TaskSandbox (restrict|run) <staging-root>");
                return 2;
            }

            string root = args[1];
            try
            {
                Invocation invocation = JsonSerializer.Deserialize(File.ReadAllBytes(Path.Join(root, "invocation.json")), SandboxJson.Default.Invocation)!;
                if (args[0] == "restrict")
                {
                    Landlock.RestrictSelf(Policy(invocation, root));
                    Landlock.Exec(invocation.DotNetHost, new[] { invocation.DotNetHost, "exec", "--fx-version", invocation.FrameworkVersion, typeof(Program).Assembly.Location, "run", root });
                }

                string msbuildDirectory = invocation.MSBuildDirectory;
                AssemblyLoadContext.Default.Resolving += (context, name) =>
                {
                    string candidate = Path.Join(msbuildDirectory, name.Name + ".dll");
                    return File.Exists(candidate) ? context.LoadFromAssemblyPath(candidate) : null;
                };

                // TaskRunner is the first code that touches MSBuild types, so it is compiled only after the resolver is registered.
                Result result = TaskRunner.Run(invocation);
                File.WriteAllBytes(Path.Join(root, "result.json"), JsonSerializer.SerializeToUtf8Bytes(result, SandboxJson.Default.Result));
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return 1;
            }
        }

        private static List<Landlock.Rule> Policy(Invocation invocation, string root)
        {
            const Landlock.Access image = Landlock.Access.ReadFile | Landlock.Access.ReadDir | Landlock.Access.Execute;
            var rules = new List<Landlock.Rule>();
            foreach (string directory in invocation.ImageDirectories)
            {
                rules.Add(new Landlock.Rule(directory, image, Required: true));
            }

            // Loader and native libraries of the execution image.
            foreach (string directory in new[] { "/lib", "/lib64", "/usr/lib", "/usr/lib64" })
            {
                rules.Add(new Landlock.Rule(directory, image, Required: false));
            }

            // Machine state and system configuration (CPU topology, cgroup limits, OpenSSL configuration, time zones)
            // stay readable, as in Bazel's sandbox: the runtime falls back silently when they are denied.
            foreach (string directory in new[] { "/etc", "/sys", "/usr" })
            {
                rules.Add(new Landlock.Rule(directory, Landlock.Access.ReadFile | Landlock.Access.ReadDir, Required: false));
            }

            // The .NET runtime reads its own /proc/<pid>/maps. Rules bind to the files that exist when the policy is
            // created, so a child process the task starts (such as a ToolTask's tool) can only reach its own
            // entries through a rule on /proc itself.
            rules.Add(new Landlock.Rule("/proc", Landlock.Access.ReadFile | Landlock.Access.ReadDir, Required: false));
            rules.Add(new Landlock.Rule("/dev/null", Landlock.Access.ReadFile | Landlock.Access.WriteFile | Landlock.Access.Truncate, Required: false));
            rules.Add(new Landlock.Rule("/dev/urandom", Landlock.Access.ReadFile, Required: false));

            // Private staging: invocation/result, the execution root with staged outputs, and TMPDIR.
            rules.Add(new Landlock.Rule(root, Landlock.Access.All, Required: true));

            foreach (string input in invocation.Inputs)
            {
                rules.Add(new Landlock.Rule(input, Landlock.Access.ReadFile, Required: true));
            }

            return rules;
        }
    }
}
