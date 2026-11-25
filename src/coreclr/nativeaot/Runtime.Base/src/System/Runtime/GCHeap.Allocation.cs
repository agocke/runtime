// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        [UnmanagedCallersOnly(EntryPoint = "RhpGCHeapFindSohFreeListFit", CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe byte* RhpGCHeapFindSohFreeListFit(
            byte** bucketHeads,
            uint firstBucket,
            uint bucketCount,
            nuint size,
            nuint alignedMinObjectSize,
            nuint freeObjectBaseSize,
            nuint numComponentsOffset,
            nuint freeListSlotOffset,
            uint* bucketIndex,
            byte** previousItem)
        {
            *bucketIndex = 0;
            *previousItem = null;

            nuint minimumSize = unchecked(size + alignedMinObjectSize);
            for (uint bucket = firstBucket; bucket < bucketCount; bucket++)
            {
                byte* previous = null;
                byte* item = bucketHeads[bucket];
                while (item is not null)
                {
                    nuint itemSize = unchecked(
                        freeObjectBaseSize + *(nuint*)(item + unchecked((nint)numComponentsOffset)));
                    if (minimumSize <= itemSize)
                    {
                        *bucketIndex = bucket;
                        *previousItem = previous;
                        return item;
                    }

                    previous = item;
                    item = *(byte**)(item + unchecked((nint)freeListSlotOffset));
                }
            }

            return null;
        }
    }
}
