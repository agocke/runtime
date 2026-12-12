// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace Microsoft.DotNet.TaskSandbox
{
    /// <summary>Minimal Landlock bindings: restrict the calling thread, then replace the process image.</summary>
    internal static unsafe class Landlock
    {
        [Flags]
        public enum Access : ulong
        {
            Execute = 1UL << 0,
            WriteFile = 1UL << 1,
            ReadFile = 1UL << 2,
            ReadDir = 1UL << 3,
            RemoveDir = 1UL << 4,
            RemoveFile = 1UL << 5,
            MakeChar = 1UL << 6,
            MakeDir = 1UL << 7,
            MakeReg = 1UL << 8,
            MakeSock = 1UL << 9,
            MakeFifo = 1UL << 10,
            MakeBlock = 1UL << 11,
            MakeSym = 1UL << 12,
            Refer = 1UL << 13,      // ABI 2
            Truncate = 1UL << 14,   // ABI 3
            IoctlDev = 1UL << 15,   // ABI 5
            All = (1UL << 16) - 1,
        }

        public readonly record struct Rule(string Path, Access Access, bool Required);

        public static bool IsAvailable() => OperatingSystem.IsLinux() && syscall(CreateRulesetSyscall, 0, 0, CreateRulesetVersion, 0) >= 1;

        private const long CreateRulesetSyscall = 444;
        private const long AddRuleSyscall = 445;
        private const long RestrictSelfSyscall = 446;
        private const int CreateRulesetVersion = 1;
        private const int RulePathBeneath = 1;
        private const int PrSetNoNewPrivs = 38;
        private const int OPath = 0x200000;
        private const int OCloexec = 0x80000;
        private const int ENOENT = 2;

        // Rights that apply to a file rather than a directory hierarchy.
        private const Access FileAccess = Access.Execute | Access.WriteFile | Access.ReadFile | Access.Truncate | Access.IoctlDev;

        [StructLayout(LayoutKind.Sequential)]
        private struct RulesetAttr
        {
            public ulong HandledAccessFs;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct PathBeneathAttr
        {
            public ulong AllowedAccess;
            public int ParentFd;
        }

        /// <summary>
        /// Restricts the calling thread to <paramref name="rules"/>. Only the calling thread is restricted,
        /// so the caller must replace the process image (<see cref="Exec"/>) before running anything else.
        /// </summary>
        public static void RestrictSelf(IEnumerable<Rule> rules)
        {
            long abi = syscall(CreateRulesetSyscall, 0, 0, CreateRulesetVersion, 0);
            if (abi < 1)
            {
                throw new InvalidOperationException($"Landlock is not available (errno {Marshal.GetLastPInvokeError()}). The task sandbox requires Linux 5.13 or later with Landlock enabled.");
            }

            Access handled = (Access)((1UL << 13) - 1);
            if (abi >= 2)
            {
                handled |= Access.Refer;
            }

            if (abi >= 3)
            {
                handled |= Access.Truncate;
            }

            if (abi >= 5)
            {
                handled |= Access.IoctlDev;
            }

            var attr = new RulesetAttr { HandledAccessFs = (ulong)handled };
            int ruleset = (int)Check(syscall(CreateRulesetSyscall, (nint)(&attr), sizeof(RulesetAttr), 0, 0), "landlock_create_ruleset");
            try
            {
                foreach (Rule rule in rules)
                {
                    int fd = open(rule.Path, OPath | OCloexec);
                    if (fd < 0)
                    {
                        if (!rule.Required && Marshal.GetLastPInvokeError() == ENOENT)
                        {
                            continue;
                        }

                        throw new InvalidOperationException($"Cannot open '{rule.Path}' for the Landlock policy (errno {Marshal.GetLastPInvokeError()}).");
                    }

                    try
                    {
                        Access access = rule.Access & handled;
                        if (!Directory.Exists(rule.Path))
                        {
                            access &= FileAccess;
                        }

                        var beneath = new PathBeneathAttr { AllowedAccess = (ulong)access, ParentFd = fd };
                        Check(syscall(AddRuleSyscall, ruleset, RulePathBeneath, (nint)(&beneath), 0), $"landlock_add_rule({rule.Path})");
                    }
                    finally
                    {
                        close(fd);
                    }
                }

                Check(prctl(PrSetNoNewPrivs, 1, 0, 0, 0), "prctl(PR_SET_NO_NEW_PRIVS)");
                Check(syscall(RestrictSelfSyscall, ruleset, 0, 0, 0), "landlock_restrict_self");
            }
            finally
            {
                close(ruleset);
            }
        }

        /// <summary>Replaces the process image, keeping the environment. Returns only by throwing.</summary>
        public static void Exec(string path, string[] arguments)
        {
            var environment = new List<string>();
            foreach (DictionaryEntry variable in Environment.GetEnvironmentVariables())
            {
                environment.Add($"{variable.Key}={variable.Value}");
            }

            nint[] argv = ToNative(arguments);
            nint[] envp = ToNative(environment);
            nint file = Marshal.StringToCoTaskMemUTF8(path);
            fixed (nint* argvPointer = argv)
            fixed (nint* envpPointer = envp)
            {
                execve(file, argvPointer, envpPointer);
            }

            throw new InvalidOperationException($"execve('{path}') failed (errno {Marshal.GetLastPInvokeError()}).");
        }

        private static nint[] ToNative(IReadOnlyList<string> values)
        {
            var native = new nint[values.Count + 1];
            for (int i = 0; i < values.Count; i++)
            {
                native[i] = Marshal.StringToCoTaskMemUTF8(values[i]);
            }

            return native;
        }

        private static long Check(long result, string operation) =>
            result >= 0 ? result : throw new InvalidOperationException($"{operation} failed (errno {Marshal.GetLastPInvokeError()}).");

        [DllImport("libc", SetLastError = true)]
        private static extern long syscall(long number, nint arg1, nint arg2, nint arg3, nint arg4);

        [DllImport("libc", SetLastError = true)]
        private static extern int prctl(int option, nint arg2, nint arg3, nint arg4, nint arg5);

        [DllImport("libc", SetLastError = true)]
        private static extern int open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

        [DllImport("libc")]
        private static extern int close(int fd);

        [DllImport("libc", SetLastError = true)]
        private static extern int execve(nint path, nint* argv, nint* envp);
    }
}
