// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Microsoft.DotNet.TaskSandbox
{
    /// <summary>Minimal Landlock bindings: restrict the calling thread, then replace the process image.</summary>
    internal static unsafe partial class Landlock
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

        public static bool IsAvailable() =>
            OperatingSystem.IsLinux() && IsSupportedAbiVersion(syscall(CreateRulesetSyscall, 0, 0, CreateRulesetVersion, 0));

        internal static bool IsSupportedAbiVersion(long abi) => abi >= 3;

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
        /// Restricts the calling thread to <paramref name="rules"/> and replaces the process image with
        /// <paramref name="path"/>, which inherits the restrictions. Everything the image change needs is prepared first,
        /// so nothing but system calls runs restricted: the launcher's own runtime may be outside the rules. Returns only by
        /// throwing, and a failure after the restriction cannot load anything to report itself.
        /// </summary>
        public static void Exec(IEnumerable<Rule> rules, string path, string[] arguments, IReadOnlyDictionary<string, string> environment)
        {
            nint file = Marshal.StringToCoTaskMemUTF8(path);
            nint[] argv = ToNative(arguments);
            nint[] envp = ToNative([.. environment.Select(variable => $"{variable.Key}={variable.Value}")]);
            int ruleset = CreateRuleset(rules);
            try
            {
                Check(prctl(PrSetNoNewPrivs, 1, 0, 0, 0), "prctl(PR_SET_NO_NEW_PRIVS)");
                Check(syscall(RestrictSelfSyscall, ruleset, 0, 0, 0), "landlock_restrict_self");
            }
            finally
            {
                close(ruleset);
            }

            fixed (nint* argvPointer = argv)
            fixed (nint* envpPointer = envp)
            {
                execve(file, argvPointer, envpPointer);
            }

            throw new InvalidOperationException($"execve('{path}') failed (errno {Marshal.GetLastPInvokeError()}).");
        }

        private static int CreateRuleset(IEnumerable<Rule> rules)
        {
            long abi = syscall(CreateRulesetSyscall, 0, 0, CreateRulesetVersion, 0);
            if (!IsSupportedAbiVersion(abi))
            {
                string reason = abi < 0
                    ? $"Landlock is unavailable (errno {Marshal.GetLastPInvokeError()})"
                    : $"Landlock ABI version {abi} is older than the required version 3";
                throw new InvalidOperationException($"The task sandbox requires Landlock ABI version 3 or later. {reason}.");
            }

            Access handled = (Access)((1UL << 13) - 1) | Access.Refer | Access.Truncate;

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

                return ruleset;
            }
            catch
            {
                close(ruleset);
                throw;
            }
        }

        private static nint[] ToNative(string[] values)
        {
            var native = new nint[values.Length + 1];
            for (int i = 0; i < values.Length; i++)
            {
                native[i] = Marshal.StringToCoTaskMemUTF8(values[i]);
            }

            return native;
        }

        private static long Check(long result, string operation) =>
            result >= 0 ? result : throw new InvalidOperationException($"{operation} failed (errno {Marshal.GetLastPInvokeError()}).");

        [LibraryImport("libc", SetLastError = true)]
        private static partial long syscall(long number, nint arg1, nint arg2, nint arg3, nint arg4);

        [LibraryImport("libc", SetLastError = true)]
        private static partial int prctl(int option, nint arg2, nint arg3, nint arg4, nint arg5);

        [LibraryImport("libc", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
        private static partial int open(string path, int flags);

        [LibraryImport("libc")]
        private static partial int close(int fd);

        [LibraryImport("libc", SetLastError = true)]
        private static partial int execve(nint path, nint* argv, nint* envp);
    }
}
