// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        private const uint MaxYpSpinCountUnit = 32768;

        private const int MaxGeneration = 2;

        private const int UohStartGeneration = 3;

        private const int TotalGenerationCount = 5;

        [StructLayout(LayoutKind.Sequential)]
        internal struct RecordedGenerationInfo
        {
            internal nuint SizeBefore;
            internal nuint FragmentationBefore;
            internal nuint SizeAfter;
            internal nuint FragmentationAfter;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct LastRecordedGcInfo
        {
            internal nuint Index;
            internal nuint TotalCommitted;
            internal nuint Promoted;
            internal nuint PinnedObjects;
            internal nuint FinalizePromotedObjects;
            internal nuint PauseDuration0;
            internal nuint PauseDuration1;
            internal float PausePercentage;
            internal RecordedGenerationInfo GenInfo0;
            internal RecordedGenerationInfo GenInfo1;
            internal RecordedGenerationInfo GenInfo2;
            internal RecordedGenerationInfo GenInfo3;
            internal RecordedGenerationInfo GenInfo4;
            internal nuint HeapSize;
            internal nuint Fragmentation;
            internal uint MemoryLoad;
            internal byte CondemnedGeneration;
            internal byte Compaction;
            internal byte Concurrent;
        }

        // Corresponds to heap_segment.
        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct HeapSegment
        {
            internal byte* Allocated;
            internal byte* Committed;
            internal byte* Reserved;
            internal byte* Used;
            internal byte* Mem;
            internal nuint Flags;
            internal HeapSegment* Next;
            internal byte* BackgroundAllocated;
            // The gc_heap instance for server GC, and not used for workstation GC. That's also the case for the
            // decommit target.
            internal HeapState* Heap;
            internal byte* DecommitTarget;
            internal byte* PlanAllocated;
            internal byte* SavedAllocated;
            internal byte* SavedBackgroundAllocated;
            internal nuint Survived;
            internal byte Generation;
            internal byte SweptInPlan;
            internal int PlanGeneration;
            internal int OldCardSurvived;
            internal int PinnedSurvived;
            internal int AgeInFree;
            internal byte* FreeListHead;
            internal byte* FreeListTail;
            internal nuint FreeListSize;
            internal nuint FreeObjectSize;
            internal HeapSegment* PreviousFreeRegion;
            internal RegionFreeList* ContainingFreeList;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct GarbageCollectData
        {
            internal nuint* CollectionCount;
            internal nuint* DesiredAllocation;
            internal nint* NewAllocation;
        }

        private const nuint HeapSegmentFlagsReadOnly = 1;

        private const nuint HeapSegmentFlagsLoh = 8;

        private const nuint HeapSegmentFlagsPoh = 512;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe HeapSegment* HeapSegmentReadWrite(HeapSegment* segment)
        {
            if (segment is null || (segment->Flags & HeapSegmentFlagsReadOnly) == 0)
            {
                return segment;
            }

            do
            {
                segment = segment->Next;
            }
            while (segment is not null && (segment->Flags & HeapSegmentFlagsReadOnly) != 0);

            return segment;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe HeapSegment* HeapSegmentNextReadWrite(HeapSegment* segment)
        {
            return HeapSegmentReadWrite(segment->Next);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe byte* SegmentField(HeapSegment* segment, nuint offset)
        {
            return *(byte**)((byte*)segment + (nint)offset);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe bool InRangeForSegment(byte* address, HeapSegment* segment)
        {
            return (address >= segment->Mem) && (address < segment->Reserved);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe byte* GenerationAddress(byte* generationData, nuint generationSize, int generationNumber)
        {
            return generationData + (nint)((nuint)generationNumber * generationSize);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint GenerationSize(
            int generationNumber,
            byte* generationData,
            nuint generationSize,
            HeapSegment** ephemeralHeapSegmentLocation,
            nuint alignedMinObjectSize,
            uint useRegions,
            nuint generationStartSegmentOffset,
            nuint generationAllocationStartOffset)
        {
            byte* generation = GenerationAddress(generationData, generationSize, generationNumber);
            if (useRegions != 0)
            {
                nuint result = 0;
                HeapSegment* segment = HeapSegmentReadWrite(*(HeapSegment**)(generation + (nint)generationStartSegmentOffset));
                while (segment is not null)
                {
                    result += (nuint)(segment->Allocated - segment->Mem);
                    segment = segment->Next;
                }

                return result;
            }

            if (generationNumber == 0)
            {
                HeapSegment* ephemeralHeapSegment = *ephemeralHeapSegmentLocation;
                nint generationBytes = (nint)(ephemeralHeapSegment->Allocated - *(byte**)(generation + (nint)generationAllocationStartOffset));
                return generationBytes > (nint)alignedMinObjectSize ? (nuint)generationBytes : alignedMinObjectSize;
            }

            HeapSegment* ephemeralHeapSegmentForGeneration = *ephemeralHeapSegmentLocation;
            if (HeapSegmentReadWrite(*(HeapSegment**)(generation + (nint)generationStartSegmentOffset)) == ephemeralHeapSegmentForGeneration)
            {
                byte* previousGeneration = GenerationAddress(generationData, generationSize, generationNumber - 1);
                return (nuint)(*(byte**)(previousGeneration + (nint)generationAllocationStartOffset) -
                    *(byte**)(generation + (nint)generationAllocationStartOffset));
            }

            nuint resultForGeneration = 0;
            HeapSegment* segmentForGeneration = HeapSegmentReadWrite(*(HeapSegment**)(generation + (nint)generationStartSegmentOffset));
            Debug.Assert(segmentForGeneration is not null);
            while (segmentForGeneration is not null && segmentForGeneration != ephemeralHeapSegmentForGeneration)
            {
                resultForGeneration += (nuint)(segmentForGeneration->Allocated - segmentForGeneration->Mem);
                segmentForGeneration = HeapSegmentNextReadWrite(segmentForGeneration);
            }

            if (segmentForGeneration is not null)
            {
                byte* previousGeneration = GenerationAddress(generationData, generationSize, generationNumber - 1);
                resultForGeneration += (nuint)(*(byte**)(previousGeneration + (nint)generationAllocationStartOffset) -
                    ephemeralHeapSegmentForGeneration->Mem);
            }

            return resultForGeneration;
        }

    }
}
