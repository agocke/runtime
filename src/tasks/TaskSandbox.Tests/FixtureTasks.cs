// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace Microsoft.DotNet.TaskSandbox.Tests;

internal static class Program
{
    // The test tool accepts either literal arguments or a response file with one command per line.
    private static int Main(string[] args)
    {
        if (args is ["echo", ..])
        {
            Console.WriteLine(string.Join('|', args));
            return 0;
        }

        if (args is not [string responseFile] || !responseFile.StartsWith('@'))
        {
            return 2;
        }

        foreach (string line in File.ReadAllLines(responseFile[1..]))
        {
            string[] command = line.Split(' ', 2);
            switch (command)
            {
                case ["read", string path]:
                    File.ReadAllText(path);
                    break;
                case ["write", string path]:
                    File.WriteAllText(path, "written");
                    break;
                case ["mkdir", string path]:
                    Directory.CreateDirectory(path);
                    break;
                case ["link", string path]:
                    File.CreateSymbolicLink(path, "/etc/hostname");
                    break;
                case ["list", string path]:
                    Console.WriteLine($"Listed {string.Join(", ", Directory.GetFiles(path).Select(Path.GetFileName).Order(StringComparer.Ordinal))}.");
                    break;
                case ["env", string name]:
                    Console.WriteLine($"{name}={Environment.GetEnvironmentVariable(name) ?? "<unset>"}");
                    break;
                case ["tmp"]:
                    File.WriteAllText(Path.Join(Path.GetTempPath(), "scratch"), "scratch");
                    break;
                case ["exit", string code]:
                    return int.Parse(code);
                case ["block", string path]:
                    File.WriteAllText(path, Environment.ProcessId.ToString());
                    Thread.Sleep(Timeout.Infinite);
                    break;
                default:
                    return 2;
            }
        }

        return 0;
    }
}
