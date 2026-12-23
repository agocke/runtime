// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace System.Runtime
{
    // Asserts for code that runs during a GC. System.Diagnostics.Debug allocates when an assert fails, which
    // would wait forever for the GC that the current thread is running.
    internal static class GCDebug
    {
        [Conditional("DEBUG")]
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static void Assert(bool condition)
        {
            if (!condition)
            {
                InternalCalls.RhpFallbackFailFast();
            }
        }
    }
}
