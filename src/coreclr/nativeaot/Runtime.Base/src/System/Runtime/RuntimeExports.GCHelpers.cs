// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.InteropServices;

using Internal.Runtime;

using Debug = Internal.Runtime.CompilerHelpers.StartupDebug;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        private const nuint RhLargeObjectSize = 85000;
        private const uint MaxArrayLength = 0x7FFFFFC7;

        private const uint GcAllocContainsRef = 2;
        private const uint GcAllocLargeObjectHeap = 32;
        private const uint GcAllocPinnedObjectHeap = (uint)GC_ALLOC_FLAGS.GC_ALLOC_PINNED_OBJECT_HEAP;
        private const uint GcAllocUserOldHeap = GcAllocLargeObjectHeap | GcAllocPinnedObjectHeap;
        private const uint GcAllocSohFastPathUnsupportedFlags =
            (uint)GC_ALLOC_FLAGS.GC_ALLOC_FINALIZE |
            (uint)GC_ALLOC_FLAGS.GC_ALLOC_ALIGN8 |
            (uint)GC_ALLOC_FLAGS.GC_ALLOC_ALIGN8_BIAS;
        private const int LohGeneration = 3;
        private const int PohGeneration = 4;

        [StructLayout(LayoutKind.Sequential)]
        private unsafe struct GCAllocContext
        {
            internal byte* AllocPtr;
            internal byte* AllocLimit;
            internal long AllocBytes;
            internal long AllocBytesUoh;
            internal void* GcReserved1;
            internal void* GcReserved2;
            internal int AllocCount;
        }

        [RuntimeExport("RhNewObjectSlow")]
        public static unsafe object RhNewObjectSlow(MethodTable* pEEType, uint flags)
        {
            return AllocateObjectOrThrow(pEEType, flags, 0);
        }

        [RuntimeExport("RhNewVariableSizeObjectSlow")]
        public static unsafe object RhNewVariableSizeObjectSlow(
            MethodTable* pEEType,
            nint numElements,
            uint flags)
        {
            return AllocateObjectOrThrow(pEEType, flags, unchecked((nuint)numElements));
        }

        private static unsafe object AllocateObjectOrThrow(
            MethodTable* pEEType,
            uint flags,
            nuint numElements)
        {
            object? result = AllocateObject(pEEType, flags, numElements);
            if (result is null)
            {
                throw pEEType->GetClasslibException(ExceptionIDs.OutOfMemory);
            }

            return result;
        }

        internal static unsafe object? AllocateObject(
            MethodTable* pEEType,
            uint flags,
            nuint numElements)
        {
            Debug.Assert(InternalCalls.RhpGCHeapIsThreadDoNotTriggerGc() == 0);

            if (pEEType->ContainsGCPointers)
            {
                flags |= GcAllocContainsRef;
                flags &= ~(uint)GC_ALLOC_FLAGS.GC_ALLOC_ZEROING_OPTIONAL;
            }

            nuint cbSize = pEEType->BaseSize;

            if (pEEType->HasComponentSize)
            {
                if (pEEType->ElementType == EETypeElementType.SzArray && numElements > MaxArrayLength)
                {
                    return null;
                }

#if !TARGET_64BIT
                if (numElements > 0x10000)
                {
                    ulong size64 = (ulong)cbSize + ((ulong)numElements * pEEType->ComponentSize);
                    size64 = (size64 + (ulong)(sizeof(nuint) - 1)) & ~(ulong)(sizeof(nuint) - 1);
                    cbSize = (nuint)size64;
                    if ((ulong)cbSize != size64)
                    {
                        return null;
                    }
                }
                else
#endif
                {
                    cbSize = unchecked(cbSize + ((nuint)numElements * pEEType->ComponentSize));
                    cbSize = (cbSize + (nuint)(sizeof(nuint) - 1)) & ~(nuint)(sizeof(nuint) - 1);
                }
            }
            else
            {
                Debug.Assert(numElements == 0);
            }

            if (cbSize >= RhLargeObjectSize &&
                cbSize >= InternalCalls.RhpGCHeapGetLOHThreshold())
            {
                flags |= GcAllocLargeObjectHeap;

#if TARGET_64BIT
                nuint maxObjectSize = (nuint)(long.MaxValue - 7 - (long)(3 * sizeof(nuint)));
#else
                nuint maxObjectSize = (nuint)(int.MaxValue - 7 - (int)(3 * sizeof(nuint)));
#endif

                if (cbSize >= maxObjectSize)
                {
                    return null;
                }
            }

            IntPtr eeAllocContextAddress = InternalCalls.RhpGCHeapGetThreadEEAllocContext();
            byte* eeAllocContext = (byte*)eeAllocContextAddress;
            GCAllocContext* allocContext = (GCAllocContext*)(eeAllocContext + sizeof(nuint));

            object? result = null;
            bool handled = false;
            if ((flags & GcAllocUserOldHeap) != 0)
            {
                int generation = (flags & GcAllocPinnedObjectHeap) != 0 ? PohGeneration : LohGeneration;
                UohOuterAllocationView view = default;
                InternalCalls.RhpGCHeapEnterAllocationCritical();
                if (InternalCalls.RhpGCHeapTryBeginUohAllocation(pEEType, cbSize, flags, allocContext, generation, &view) != 0)
                {
                    bool isSampled = false;
                    nuint samplingBudget = 0;
                    bool randomizedSamplingEnabled = InternalCalls.RhpGCHeapIsRandomizedSamplingEnabled() != 0;
                    if (randomizedSamplingEnabled)
                    {
                        samplingBudget = (nuint)(*(byte**)eeAllocContext - allocContext->AllocPtr);
                        nuint availableSpace = (nuint)(allocContext->AllocLimit - allocContext->AllocPtr);
                        isSampled =
                            (*(byte**)eeAllocContext < allocContext->AllocLimit) &&
                            samplingBudget < cbSize;

                        if (cbSize > availableSpace && !isSampled)
                        {
                            samplingBudget = unchecked(
                                (nuint)InternalCalls.RhpGCHeapComputeGeometricRandom() + availableSpace);
                            isSampled = samplingBudget < cbSize;
                        }
                    }

                    AllocateUohObject(
                        pEEType, cbSize, flags, numElements, isSampled, samplingBudget, randomizedSamplingEnabled,
                        generation, &view, &result);
                    handled = true;
                }
                else
                {
                    InternalCalls.RhpGCHeapLeaveAllocationCritical();
                }
            }

            if (!handled &&
                (flags & GcAllocUserOldHeap) == 0 &&
                (flags & GcAllocSohFastPathUnsupportedFlags) == 0)
            {
                handled = TryAllocateSohObject(
                    pEEType, cbSize, flags, numElements, eeAllocContext, allocContext, &result);
            }

            if (!handled)
            {
                InternalCalls.RhpGCHeapAllocNative(
                    pEEType,
                    cbSize,
                    flags,
                    numElements,
                    &result);
            }

            if (result is null)
            {
                return null;
            }

#if DEBUG
            Debug.Assert((nuint)(allocContext->AllocLimit - allocContext->AllocPtr) <= RhLargeObjectSize);
#endif

            return result;
        }
    }
}
