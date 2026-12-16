// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Microsoft.DotNet.SandboxedTasks;
using Xunit;

namespace Microsoft.DotNet.TaskSandbox.Tests;

public sealed class TaskSandboxTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("tasksandbox-fixture-").FullName;
    private readonly string _output;

    public TaskSandboxTests() => _output = Directory.CreateDirectory(Path.Join(_root, "out")).FullName;

    public static bool IsSupported => Landlock.IsAvailable();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData(true, "", false)]
    [InlineData(false, "", true)]
    [InlineData(true, "-b true", true)]
    [InlineData(false, "-b false", false)]
    public void PlanILLinkComputesResponseAndInputsWithoutRunningTool(bool removeSymbols, string extraArgs, bool linkSymbols)
    {
        string assembly = Path.Join(_root, "app.dll");
        string reference = Path.Join(_root, "ref.dll");
        string marker = Path.Join(_output, "marker");
        File.WriteAllText(marker, "fixture");
        var task = new PlanILLink
        {
            AssemblyPaths = [new TaskItem(assembly)],
            ReferenceAssemblyPaths = [new TaskItem(reference)],
            RootAssemblyNames = [new TaskItem("app")],
            OutputDirectory = new TaskItem(_output),
            RemoveSymbols = removeSymbols,
            ExtraArgs = extraArgs,
        };

        Assert.True(task.Execute());

        Assert.Contains($"-reference \"{assembly}\"", task.ResponseFileCommands);
        Assert.Contains($"-out \"{_output}\"", task.ResponseFileCommands);
        if (extraArgs.Length > 0)
            Assert.Contains(extraArgs, task.ResponseFileCommands);
        else
            Assert.Equal(linkSymbols, task.ResponseFileCommands.Split((char[]?)null).Contains("-b"));
        string[] inputs = linkSymbols ? [assembly, Path.ChangeExtension(assembly, ".pdb"), reference] : [assembly, reference];
        Assert.Equal(inputs, task.Inputs.Select(item => item.ItemSpec));
        Assert.Equal("fixture", File.ReadAllText(marker));
    }

    [Fact]
    public void PlanILLinkRejectsUndeclaredOutputs()
    {
        var engine = new Engine();
        var task = new PlanILLink { BuildEngine = engine, DumpDependencies = true };

        Assert.False(task.Execute());
        Assert.Contains("dependency dumps", Assert.Single(engine.Events));
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(5, true)]
    public void LandlockIsSupportedAbiVersion(long abi, bool expected)
    {
        Assert.Equal(expected, Landlock.IsSupportedAbiVersion(abi));
    }

    [ConditionalFact(nameof(IsSupported))]
    public void DeclaredExecPreservesLiteralArguments()
    {
        DeclaredExec tool = CreateTool([], "echo", "two words", "", "\"quoted\"", "$HOME", "@file", "a;b", @"end\");
        tool.OutputDirectory = null;
        var engine = (Engine)tool.BuildEngine;

        Assert.True(tool.Execute(), engine.Summary);
        Assert.Contains(engine.Events, e => e.EndsWith("|echo|two words||\"quoted\"|$HOME|@file|a;b|end\\", StringComparison.Ordinal));
    }

    [ConditionalFact(nameof(IsSupported))]
    public void ResponseFileMustBeDeclaredAsInput()
    {
        string responseFile = Path.Join(_root, "tool commands.rsp");
        string output = Path.Join(_output, "result.txt");
        File.WriteAllText(responseFile, $"write {output}");

        (bool success, Engine engine, _) = Run([], $"@{responseFile}");
        Assert.False(success);
        Assert.Contains(engine.Events, e => e.Contains("UnauthorizedAccessException", StringComparison.Ordinal));

        (success, engine, _) = Run([responseFile], $"@{responseFile}");
        Assert.True(success, engine.Summary);
        Assert.Equal("written", File.ReadAllText(output));
    }

    [Fact]
    public void DeclaredExecRejectsShellExecutionBeforeResettingOutput()
    {
        string marker = Path.Join(_output, "marker");
        File.WriteAllText(marker, "fixture");
        DeclaredExec tool = CreateTool([], "exit 0");
        tool.UseCommandProcessor = true;

        Assert.False(tool.Execute());
        Assert.Contains(((Engine)tool.BuildEngine).Events, e => e.Contains("UseCommandProcessor", StringComparison.Ordinal));
        Assert.Equal("fixture", File.ReadAllText(marker));
    }

    [ConditionalFact(nameof(IsSupported))]
    public void ToolReadsDeclaredInputsAndWritesItsOutputDirectory()
    {
        string input = WriteFile("input.txt");
        WriteFile("beside.txt");
        string stale = Path.Join(_output, "stale.txt");
        File.WriteAllText(stale, "stale");

        (bool success, Engine engine, _) = Run([input],
            $"read {input}", $"list {_root}", $"mkdir {_output}/sub", $"write {_output}/sub/output.txt", "tmp");

        // Undeclared names beside an input are listed, like ILLink's satellite assembly probe; only their contents are denied.
        Assert.True(success, engine.Summary);
        Assert.Equal("written", File.ReadAllText(Path.Join(_output, "sub", "output.txt")));
        Assert.False(File.Exists(stale));
        Assert.Contains(engine.Events, e => e.EndsWith("|Listed beside.txt, input.txt.", StringComparison.Ordinal));
    }

    [ConditionalTheory(nameof(IsSupported))]
    [InlineData("read")]
    [InlineData("write")]
    public void UndeclaredFileAccessIsDenied(string command)
    {
        string undeclared = WriteFile("undeclared.txt");

        (bool success, Engine engine, _) = Run([], $"{command} {undeclared}");

        Assert.False(success);
        Assert.Contains(engine.Events, e => e.Contains("UnauthorizedAccessException", StringComparison.Ordinal));
        Assert.Equal("fixture", File.ReadAllText(undeclared));
    }

    [ConditionalFact(nameof(IsSupported))]
    public void OutputsMustNotBeSymbolicLinks()
    {
        (bool success, Engine engine, _) = Run([], $"link {_output}/link");

        Assert.False(success);
        Assert.Contains($"error|TSB0002|The tool created the symbolic link '{_output}/link'; outputs must not be symbolic links.", engine.Events);
    }

    [ConditionalFact(nameof(IsSupported))]
    public void ToolSeesOnlyItsFixedEnvironment()
    {
        (bool success, Engine engine, _) = Run([], "env DOTNET_FIXTURE", "env TASK_SANDBOX_FIXTURE");

        Assert.True(success, engine.Summary);
        Assert.Contains(engine.Events, e => e.EndsWith("|DOTNET_FIXTURE=1", StringComparison.Ordinal));
        Assert.Contains(engine.Events, e => e.EndsWith("|TASK_SANDBOX_FIXTURE=<unset>", StringComparison.Ordinal));
    }

    [ConditionalFact(nameof(IsSupported))]
    public void ToolExitCodeIsPropagated()
    {
        (bool success, Engine engine, DeclaredExec tool) = Run([], "exit 3");

        Assert.False(success);
        Assert.Equal(3, tool.ExitCode);
        Assert.Contains(engine.Events, e => e.StartsWith("error|MSB6006|", StringComparison.Ordinal));
    }

    [ConditionalFact(nameof(IsSupported))]
    public void CancelStopsTool()
    {
        string marker = Path.Join(_output, "pid");
        DeclaredExec tool = CreateTool([], $"block {marker}");
        var execution = System.Threading.Tasks.Task.Run(tool.Execute);
        var stopwatch = Stopwatch.StartNew();
        while (!File.Exists(marker) || new FileInfo(marker).Length == 0)
        {
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), "The tool did not start.");
            Thread.Sleep(50);
        }

        using Process process = Process.GetProcessById(int.Parse(File.ReadAllText(marker)));
        tool.Cancel();

        Assert.True(execution.Wait(TimeSpan.FromSeconds(10)), "Cancel did not stop the tool.");
        Assert.False(execution.Result);
        Assert.True(process.WaitForExit(TimeSpan.FromSeconds(10)), "The tool is still running.");
    }

    private string WriteFile(string name)
    {
        string path = Path.Join(_root, name);
        File.WriteAllText(path, "fixture");
        return path;
    }

    private (bool Success, Engine Engine, DeclaredExec Tool) Run(string[] inputs, params string[] commands)
    {
        DeclaredExec tool = CreateTool(inputs, commands);
        bool success = tool.Execute();
        return (success, (Engine)tool.BuildEngine, tool);
    }

    private DeclaredExec CreateTool(string[] inputs, params string[] commands)
    {
        string runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        return new DeclaredExec
        {
            BuildEngine = new Engine(),
            Executable = Path.GetFullPath(Path.Join(runtime, "..", "..", "..", "dotnet")),
            Arguments = ["exec", "--fx-version", Path.GetFileName(runtime), typeof(TaskSandboxTests).Assembly.Location, .. commands],
            DeclaredImages = [new TaskItem(AppContext.BaseDirectory)],
            DeclaredInputs = [.. inputs.Select(input => new TaskItem(input))],
            OutputDirectory = _output,
            EnvironmentVariables = ["DOTNET_FIXTURE=1", "TASK_SANDBOX_FIXTURE=1"],
        };
    }

    private sealed class Engine : IBuildEngine
    {
        public List<string> Events { get; } = [];

        public string Summary => string.Join(Environment.NewLine, Events);

        public bool ContinueOnError => false;

        public int LineNumberOfTaskNode => 0;

        public int ColumnNumberOfTaskNode => 0;

        public string ProjectFileOfTaskNode => "/fixture/test.proj";

        public void LogErrorEvent(BuildErrorEventArgs e) => Events.Add($"error|{e.Code}|{e.Message}");

        public void LogWarningEvent(BuildWarningEventArgs e) => Events.Add($"warning|{e.Code}|{e.Message}");

        public void LogMessageEvent(BuildMessageEventArgs e) => Events.Add($"message|{e.Importance}|{e.Message}");

        public void LogCustomEvent(CustomBuildEventArgs e) => Events.Add($"custom|{e.Message}");

        public bool BuildProjectFile(string projectFileName, string[] targetNames, System.Collections.IDictionary globalProperties, System.Collections.IDictionary targetOutputs) => false;
    }
}
