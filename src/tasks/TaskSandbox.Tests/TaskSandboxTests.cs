// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Xunit;

namespace Microsoft.DotNet.TaskSandbox.Tests
{
    public sealed class TaskSandboxTests : IDisposable
    {
        private readonly DirectoryInfo _fixture = Directory.CreateTempSubdirectory("tasksandbox-fixture-");

        public static bool IsSupported => Landlock.IsAvailable();

        public void Dispose() => _fixture.Delete(recursive: true);

        [ConditionalFact(nameof(IsSupported))]
        public void DeclaredIOTaskMatchesOrdinaryExecution()
        {
            string source = WriteFixture("source.txt", "hello sandbox");
            var item = new TaskItem(source);
            item.SetMetadata("Origin", "a%3Bb%25c%40d");

            var ordinaryEngine = new Engine();
            string ordinaryDestination = Path.Join(_fixture.FullName, "ordinary.txt");
            var ordinary = new UpperCaseFile { BuildEngine = ordinaryEngine, Source = item, Destination = ordinaryDestination };
            Assert.True(ordinary.Execute());

            string destination = Path.Join(_fixture.FullName, "sandboxed.txt");
            (bool success, Engine engine, Func<string, object?> output) = RunSandboxed(nameof(UpperCaseFile),
                ("Source", item), ("Destination", destination), ("DeclaredInputs", Items(source)), ("DeclaredOutputs", Items(destination)));

            Assert.True(success, engine.Summary);
            Assert.Equal(File.ReadAllBytes(ordinaryDestination), File.ReadAllBytes(destination));
            Assert.Equal(ordinaryEngine.Events, engine.Events);
            var written = (ITaskItem)output("Written")!;
            Assert.Equal(destination, written.ItemSpec);
            Assert.Equal(ordinary.Written!.GetMetadata("Origin"), written.GetMetadata("Origin"));
            Assert.Equal("a;b%c@d", written.GetMetadata("Origin"));
        }

        [ConditionalFact(nameof(IsSupported))]
        public void PureTaskOutputsMatchOrdinaryExecution()
        {
            ITaskItem[] items = { new TaskItem("one", new Dictionary<string, string> { ["Value"] = "1%3B2" }), new TaskItem("t%24wo") };
            var ordinary = new JoinItems { BuildEngine = new Engine(), Items = items };
            Assert.True(ordinary.Execute());

            (bool success, Engine engine, Func<string, object?> output) = RunSandboxed(nameof(JoinItems), ("Items", items));

            Assert.True(success, engine.Summary);
            Assert.Equal(ordinary.Joined, output("Joined"));
            Assert.Equal(ordinary.Echoed.Select(i => (i.ItemSpec, i.GetMetadata("Value"))), ((ITaskItem[])output("Echoed")!).Select(i => (i.ItemSpec, i.GetMetadata("Value"))));
        }

        [ConditionalFact(nameof(IsSupported))]
        public void PureTaskCannotReadFiles()
        {
            string secret = WriteFixture("secret.txt", "secret");

            (bool success, Engine engine, _) = RunSandboxed(nameof(JoinItems), ("Items", Items("one")), ("ReadFile", secret));

            Assert.False(success);
            Assert.Contains(engine.Events, e => e.StartsWith("error|TSB0004|", StringComparison.Ordinal) && e.Contains("UnauthorizedAccessException", StringComparison.Ordinal));
        }

        [ConditionalFact(nameof(IsSupported))]
        public void UndeclaredInputFails()
        {
            string source = WriteFixture("source.txt", "hello");
            string undeclared = WriteFixture("undeclared.txt", "other");
            string destination = Path.Join(_fixture.FullName, "out.txt");

            (bool success, Engine engine, _) = RunSandboxed(nameof(UpperCaseFile),
                ("Source", new TaskItem(source)), ("Destination", destination), ("AlsoRead", undeclared),
                ("DeclaredInputs", Items(source)), ("DeclaredOutputs", Items(destination)));

            Assert.False(success);
            Assert.Contains(engine.Events, e => e.Contains($"'{undeclared}' is not a declared input", StringComparison.Ordinal));
            Assert.False(File.Exists(destination));
        }

        [ConditionalFact(nameof(IsSupported))]
        public void WriteOutsideTheSandboxIsDenied()
        {
            string source = WriteFixture("source.txt", "hello");
            string destination = Path.Join(_fixture.FullName, "out.txt");

            (bool success, Engine engine, _) = RunSandboxed(nameof(UpperCaseFile),
                ("Source", new TaskItem(source)), ("Destination", destination), ("BypassMapping", true),
                ("DeclaredInputs", Items(source)), ("DeclaredOutputs", Items(destination)));

            Assert.False(success);
            Assert.Contains(engine.Events, e => e.Contains("UnauthorizedAccessException", StringComparison.Ordinal));
            Assert.False(File.Exists(destination));
        }

        [ConditionalFact(nameof(IsSupported))]
        public void UndeclaredOutputFileFailsAndPublishesNothing()
        {
            string source = WriteFixture("source.txt", "hello");
            string destination = Path.Join(_fixture.FullName, "out.txt");

            (bool success, Engine engine, _) = RunSandboxed(nameof(UpperCaseFile),
                ("Source", new TaskItem(source)), ("Destination", destination), ("ExtraFileName", "extra.txt"),
                ("DeclaredInputs", Items(source)), ("DeclaredOutputs", Items(destination)));

            Assert.False(success);
            Assert.Contains(engine.Events, e => e.StartsWith("error|TSB0004|", StringComparison.Ordinal)
                && e.Contains($"wrote undeclared file '{Path.Join(_fixture.FullName, "extra.txt")}'", StringComparison.Ordinal));
            Assert.False(File.Exists(destination));
            Assert.False(File.Exists(Path.Join(_fixture.FullName, "extra.txt")));
        }

        [ConditionalFact(nameof(IsSupported))]
        public void MissingDeclaredOutputFails()
        {
            string source = WriteFixture("source.txt", "hello");
            string destination = Path.Join(_fixture.FullName, "out.txt");

            (bool success, Engine engine, _) = RunSandboxed(nameof(UpperCaseFile),
                ("Source", new TaskItem(source)), ("Destination", destination), ("SkipWrite", true),
                ("DeclaredInputs", Items(source)), ("DeclaredOutputs", Items(destination)));

            Assert.False(success);
            Assert.Contains(engine.Events, e => e.Contains($"did not write declared output '{destination}'", StringComparison.Ordinal));
        }

        [ConditionalFact(nameof(IsSupported))]
        public void TaskFailureIsReplayedWithTaskLocation()
        {
            (bool success, Engine engine, _) = RunSandboxed(nameof(JoinItems), ("Items", Items("one")), ("Fail", true));

            Assert.False(success);
            Assert.Equal(new[] { $"error||{Engine.ProjectFile}|{Engine.Line}|{Engine.Column}|Requested failure." }, engine.Events);
        }

        [ConditionalFact(nameof(IsSupported))]
        public void ToolWritesDeclaredOutputThroughExecutionDirectory()
        {
            string source = WriteFixture("source.txt", "hello tool");
            WriteFixture("undeclared.txt", "other");
            string ordinaryDirectory = Directory.CreateDirectory(Path.Join(_fixture.FullName, "ordinary")).FullName;
            var ordinaryEngine = new Engine();
            var ordinary = new CopyWithTool { BuildEngine = ordinaryEngine, Source = source, OutputDirectory = ordinaryDirectory };
            Assert.True(ordinary.Execute());
            Assert.Contains(ordinaryEngine.Events, e => e.EndsWith("|Copied source.txt, beside source.txt, undeclared.txt.", StringComparison.Ordinal));

            string directory = Directory.CreateDirectory(Path.Join(_fixture.FullName, "out")).FullName;
            string destination = Path.Join(directory, "source.txt");
            (bool success, Engine engine, _) = RunSandboxed(nameof(CopyWithTool),
                ("Source", source), ("OutputDirectory", directory), ("DeclaredInputs", Items(source)), ("DeclaredOutputs", Items(destination)));

            // The tool receives the mapped input path, whose directory lists only declared files.
            Assert.True(success, engine.Summary);
            Assert.Equal(File.ReadAllBytes(Path.Join(ordinaryDirectory, "source.txt")), File.ReadAllBytes(destination));
            Assert.Contains(engine.Events, e => e.StartsWith("message|", StringComparison.Ordinal) && e.EndsWith("|Copied source.txt, beside source.txt.", StringComparison.Ordinal));
        }

        [ConditionalFact(nameof(IsSupported))]
        public void ToolReadingUndeclaredFileFails()
        {
            string source = WriteFixture("source.txt", "hello tool");
            string undeclared = WriteFixture("undeclared.txt", "other");
            string directory = Directory.CreateDirectory(Path.Join(_fixture.FullName, "out")).FullName;
            string destination = Path.Join(directory, "source.txt");

            (bool success, Engine engine, _) = RunSandboxed(nameof(CopyWithTool),
                ("Source", source), ("OutputDirectory", directory), ("AlsoRead", undeclared),
                ("DeclaredInputs", Items(source)), ("DeclaredOutputs", Items(destination)));

            Assert.False(success);
            Assert.Contains(engine.Events, e => e.StartsWith("error|MSB6006|", StringComparison.Ordinal));
            Assert.Contains(engine.Events, e => e.Contains("UnauthorizedAccessException", StringComparison.Ordinal));
            Assert.False(File.Exists(destination));
        }

        [ConditionalFact(nameof(IsSupported))]
        public void ExecutionDirectoryMustContainDeclaredFile()
        {
            string source = WriteFixture("source.txt", "hello tool");
            string directory = Directory.CreateDirectory(Path.Join(_fixture.FullName, "out")).FullName;
            string elsewhere = Directory.CreateDirectory(Path.Join(_fixture.FullName, "elsewhere")).FullName;

            (bool success, Engine engine, _) = RunSandboxed(nameof(CopyWithTool),
                ("Source", source), ("OutputDirectory", elsewhere),
                ("DeclaredInputs", Items(source)), ("DeclaredOutputs", Items(Path.Join(directory, "source.txt"))));

            Assert.False(success);
            Assert.Contains(engine.Events, e => e.StartsWith("error|TSB0004|", StringComparison.Ordinal)
                && e.Contains($"directory '{elsewhere}' contains no declared input or output", StringComparison.Ordinal));
            Assert.Empty(Directory.EnumerateFileSystemEntries(elsewhere));
        }

        [Fact]
        public void UnmarkedTaskIsRejected()
        {
            var engine = new Engine();
            Assert.False(new TaskSandboxFactory().Initialize(nameof(Unmarked), new Dictionary<string, TaskPropertyInfo>(), typeof(Unmarked).Assembly.Location, engine));
            Assert.Contains(engine.Events, e => e.StartsWith("error|TSB0002|", StringComparison.Ordinal) && e.Contains("is not marked", StringComparison.Ordinal));
        }

        private string WriteFixture(string name, string text)
        {
            string path = Path.Join(_fixture.FullName, name);
            File.WriteAllText(path, text);
            return path;
        }

        private static ITaskItem[] Items(params string[] specs) => specs.Select(spec => (ITaskItem)new TaskItem(spec)).ToArray();

        private static (bool Success, Engine Engine, Func<string, object?> Output) RunSandboxed(string taskName, params (string Name, object Value)[] parameters)
        {
            var engine = new Engine();
            var factory = new TaskSandboxFactory();
            Assert.True(factory.Initialize(taskName, new Dictionary<string, TaskPropertyInfo>(), typeof(TaskSandboxTests).Assembly.Location, engine), engine.Summary);
            TaskPropertyInfo[] properties = factory.GetTaskParameters();
            var task = (IGeneratedTask)factory.CreateTask(engine);
            task.BuildEngine = engine;
            foreach ((string name, object value) in parameters)
            {
                task.SetPropertyValue(properties.Single(p => p.Name == name), value);
            }

            bool success = task.Execute();
            return (success, engine, name => task.GetPropertyValue(properties.Single(p => p.Name == name)));
        }

        private sealed class Engine : IBuildEngine
        {
            public const string ProjectFile = "/fixture/test.proj";
            public const int Line = 7;
            public const int Column = 9;

            public List<string> Events { get; } = new();

            public string Summary => string.Join(Environment.NewLine, Events);

            public bool ContinueOnError => false;

            public int LineNumberOfTaskNode => Line;

            public int ColumnNumberOfTaskNode => Column;

            public string ProjectFileOfTaskNode => ProjectFile;

            public void LogErrorEvent(BuildErrorEventArgs e) => Events.Add($"error|{e.Code}|{e.File}|{e.LineNumber}|{e.ColumnNumber}|{e.Message}");

            public void LogWarningEvent(BuildWarningEventArgs e) => Events.Add($"warning|{e.Code}|{e.File}|{e.LineNumber}|{e.ColumnNumber}|{e.Message}");

            public void LogMessageEvent(BuildMessageEventArgs e) => Events.Add($"message|{e.Importance}|{e.Message}");

            public void LogCustomEvent(CustomBuildEventArgs e) => Events.Add($"custom|{e.Message}");

            public bool BuildProjectFile(string projectFileName, string[] targetNames, System.Collections.IDictionary globalProperties, System.Collections.IDictionary targetOutputs) => false;
        }
    }
}
