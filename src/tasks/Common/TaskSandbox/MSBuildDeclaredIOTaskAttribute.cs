// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;

namespace Microsoft.Build.Framework
{
    /// <summary>
    /// Declares the file I/O contract of a task. Consumers match this attribute by name, so each task
    /// assembly compiles its own internal copy.
    /// </summary>
    /// <remarks>
    /// <para><c>Pure = true</c>: the task reads and writes no files.</para>
    /// <para><c>SandboxVersion = 1</c>: every file the task reads or writes is listed by the caller in the
    /// task's <c>DeclaredInputs</c> and <c>DeclaredOutputs</c> parameters, and the task opens those files
    /// through <c>TaskPaths.GetInputPath</c> and <c>TaskPaths.GetOutputPath</c>.</para>
    /// <para>The task sandbox (<c>EnableExperimentalTaskSandbox=true</c>) enforces both contracts.</para>
    /// </remarks>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
    internal sealed class MSBuildDeclaredIOTaskAttribute : Attribute
    {
        public int SandboxVersion { get; set; }

        public bool Pure { get; set; }
    }
}
