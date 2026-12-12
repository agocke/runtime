// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

#nullable enable

#if TASK_SANDBOX
using System;
#endif

namespace Microsoft.DotNet.TaskSandbox
{
    /// <summary>
    /// Maps the logical path of a declared file, or of a directory containing declared files, to the
    /// path a task or the tool it runs should open.
    /// </summary>
    /// <remarks>
    /// Ordinary execution returns paths unchanged; builds without the experimental task sandbox
    /// (<c>TASK_SANDBOX</c>) compile only that identity mapping. In the task sandbox, the host installs a mapping
    /// into the task's own copy of this type: declared paths resolve into a private execution root,
    /// and undeclared paths throw. Only file opens are mapped; logged text, generated content and
    /// output parameters keep logical paths. Writes must be mapped, since the execution root is the
    /// only writable location. Declared inputs can also be read at their logical paths, but a tool
    /// that probes next to an input (listing its directory, checking for sibling files) must receive
    /// the mapped path, since only directories in the execution root list just the declared files.
    /// </remarks>
    internal static class TaskPaths
    {
#if TASK_SANDBOX
        private static Func<string, string>? s_inputPath;
        private static Func<string, string>? s_outputPath;
        private static Func<string, string>? s_executionDirectory;

        public static string GetInputPath(string path) => s_inputPath is null ? path : s_inputPath(path);

        public static string GetOutputPath(string path) => s_outputPath is null ? path : s_outputPath(path);

        /// <summary>
        /// Maps a directory that contains declared inputs or outputs, such as the output directory a tool
        /// writes its declared outputs into.
        /// </summary>
        public static string GetExecutionDirectory(string path) => s_executionDirectory is null ? path : s_executionDirectory(path);

        // Invoked through reflection by the sandbox host before the task executes.
        private static void Install(Func<string, string> inputPath, Func<string, string> outputPath, Func<string, string> executionDirectory)
        {
            s_inputPath = inputPath;
            s_outputPath = outputPath;
            s_executionDirectory = executionDirectory;
        }
#else
        public static string GetInputPath(string path) => path;

        public static string GetOutputPath(string path) => path;

        public static string GetExecutionDirectory(string path) => path;
#endif
    }
}
