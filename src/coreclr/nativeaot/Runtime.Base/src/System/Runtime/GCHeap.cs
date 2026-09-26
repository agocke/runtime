// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        private const uint MaxYpSpinCountUnit = 32768;
        private const int GcKindAny = 0;
        private const int GcKindEphemeral = 1;
        private const int GcKindFullBlocking = 2;
        private const int GcKindBackground = 3;
        private const int MaxGeneration = 2;
        private const int TotalGenerationCount = 5;
        private const int PauseLowLatency = 2;
        private const int PauseSustainedLowLatency = 3;
        private const int PauseNoGc = 4;
        private const int SetPauseModeSuccess = 0;
        private const int SetPauseModeNoGc = 1;
        private const int GcOhSoh = 0;
        private const int GcOhLoh = 1;
        private const int GcOhPoh = 2;
        private const int GcOhUnknown = -1;
        private const int TuningDecidingCondemnedGen = 0;
        private const int TuningDecidingFullGc = 1;
        private const int TuningDecidingCompaction = 2;
        private const int TuningDecidingExpansion = 3;
        private const int CompactHighFrag = 1;
        private const int CompactHighMemFrag = 8;
        private const int CompactVeryHighMemFrag = 9;
        private const uint MakeFreeListThreadGap = 1;
        private const uint MakeFreeListResetAllocationPointers = 2;
        private const uint MakeFreeListMakeUnusedArray = 3;
        private const uint ThreadGapClear = 1;
        private const uint ThreadGapReset = 2;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint ReadVolatile(nuint* location)
        {
            return (nuint)Volatile.Read(ref *(nint*)location);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe int ReadVolatile(int* location)
        {
            return Volatile.Read(ref *location);
        }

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

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct GenerationToCondemnInput
        {
            internal int NInitial;
            internal int HeapIndex;
            internal int MaxGeneration;
            internal int UohStartGeneration;
            internal int TotalGenerationCount;
            internal int TimeTuningGeneration;
            internal int PauseMode;
            internal int Reason;
            internal uint CheckOnly;
            internal uint CheckMaxGenerationAllocation;
            internal uint LowMemoryDetected;
            internal uint ProvisionalModeTriggered;
            internal uint GcCanUseConcurrent;
            internal uint LastGcBeforeOom;
            internal uint ShouldExpandInFullGc;
            internal uint StressInduced;
            internal int GenerationSkipRatio;
            internal int GenerationSkipRatioThreshold;
            internal uint LowEphemeralCondemnedFit;
            internal uint LowEphemeralFullFit;
            internal uint HighFragElevated;
            internal uint HighFrag0;
            internal uint HighFrag1;
            internal uint HighFrag2;
            internal uint HighFrag3;
            internal uint HighFrag4;
            internal uint MemoryLoad;
            internal uint HighMemoryLoadThreshold;
            internal uint VeryHighMemoryLoadThreshold;
            internal ulong AvailablePhysical;
            internal ulong AvailablePageFile;
            internal ulong EntryAvailablePhysical;
            internal uint EntryMemoryLoad;
            internal ulong MemoryOnePercent;
            internal uint NumHeaps;
            internal uint BgcHeapTooSmall;
            internal uint BackgroundGc;
            internal uint Host64Bit;
            internal uint Promotion;
            internal uint BgcFlTuningEnabled;
            internal nuint MaxGenerationSize;
            internal nuint MaxGenerationFreeListSpace;
            internal byte* DynamicData;
            internal nuint DynamicDataSize;
            internal nuint NewAllocationOffset;
            internal nuint DesiredAllocationOffset;
            internal nuint CurrentSizeOffset;
            internal nuint SurvOffset;
            internal nuint FragmentationOffset;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct GenerationToCondemnOutput
        {
            internal int Generation;
            internal uint BlockingCollection;
            internal uint ElevationRequested;
            internal uint Promotion;
            internal uint CheckMemory;
            internal uint EntryMemoryLoad;
            internal ulong EntryAvailablePhysical;
            internal uint ReasonsGen;
            internal uint ReasonsCondition;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct CompactingDecisionInput
        {
            internal int CondemnedGeneration;
            internal int MaxGeneration;
            internal int Reason;
            internal int PauseMode;
            internal uint UseRegions;
            internal uint InitialShouldCompact;
            internal uint InitialShouldExpand;
            internal uint BackgroundGc;
            internal uint StressInduced;
            internal uint Concurrent;
            internal uint Host64Bit;
            internal nuint Fragmentation;
            internal nuint GenerationSizes;
            internal nuint FragmentationLimit;
            internal float FragmentationBurdenLimit;
            internal uint EntryMemoryLoad;
            internal uint HighMemoryLoadThreshold;
            internal uint VeryHighMemoryLoadThreshold;
            internal uint NumHeaps;
            internal ulong EntryAvailablePhysical;
            internal nuint GenerationSize;
            internal nuint GenerationPlanSize;
            internal nuint MinHighFragmentationThreshold;
            internal nuint MinReclaimFragmentationThreshold;
            internal byte* Generation1AllocationStart;
            internal byte* Generation1PlanAllocationStart;
            internal HeapSegmentPrefix* Generation1StartRegion;
            internal HeapSegmentPrefix* Generation2TailRegion;
            internal nuint RegionPlanGenerationNumberOffset;
            internal nuint RegionPlanAllocatedOffset;
            internal nuint RegionAllocatedOffset;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct CompactingDecisionOutput
        {
            internal uint ShouldCompact;
            internal uint ShouldExpand;
            internal uint HighMemory;
            internal int MechanismReason;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct HeapSegmentPrefix
        {
            internal byte* Allocated;
            internal byte* Committed;
            internal byte* Reserved;
            internal byte* Used;
            internal byte* Mem;
            internal nuint Flags;
            internal HeapSegmentPrefix* Next;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct MakeFreeListAction
        {
            internal byte* Address;
            internal nuint Size;
            internal int GenerationNumber;
            internal uint Kind;
            internal uint Flags;
        }

        private const nuint HeapSegmentFlagsReadOnly = 1;
        private const nuint HeapSegmentFlagsInRange = 2;
        private const nuint HeapSegmentFlagsLoh = 8;
        private const nuint HeapSegmentFlagsPoh = 512;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe HeapSegmentPrefix* HeapSegmentReadWrite(HeapSegmentPrefix* segment)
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
        private static unsafe HeapSegmentPrefix* HeapSegmentNextReadWrite(HeapSegmentPrefix* segment)
        {
            return HeapSegmentReadWrite(segment->Next);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe HeapSegmentPrefix* HeapSegmentInRange(HeapSegmentPrefix* segment)
        {
            if (segment is null || (segment->Flags & HeapSegmentFlagsReadOnly) == 0 ||
                (segment->Flags & HeapSegmentFlagsInRange) != 0)
            {
                return segment;
            }

            do
            {
                segment = segment->Next;
            }
            while (segment is not null &&
                (segment->Flags & HeapSegmentFlagsReadOnly) != 0 &&
                (segment->Flags & HeapSegmentFlagsInRange) == 0);

            return segment;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe HeapSegmentPrefix* HeapSegmentNextInRange(HeapSegmentPrefix* segment)
        {
            return HeapSegmentInRange(segment->Next);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe bool IsFullCompactingGcProductive(
            CompactingDecisionInput* input)
        {
            if (input->UseRegions != 0)
            {
                if (*(int*)((byte*)input->Generation1StartRegion +
                    (nint)input->RegionPlanGenerationNumberOffset) == input->MaxGeneration)
                {
                    return false;
                }

                return *(byte**)((byte*)input->Generation2TailRegion +
                    (nint)input->RegionPlanAllocatedOffset) <
                    *(byte**)((byte*)input->Generation2TailRegion +
                        (nint)input->RegionAllocatedOffset);
            }

            return input->Generation1PlanAllocationStart < input->Generation1AllocationStart;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint AlignObjectSize(nuint size, nuint alignment)
        {
            return unchecked((size + alignment) & ~alignment);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void SetFreeObject(
            byte* objectAddress,
            nuint size,
            nuint freeObjectMethodTable,
            nuint numComponentsOffset,
            nuint freeObjectBaseSize,
            nuint arrayBaseSize,
            nuint minFreeList,
            nuint freeListSlotOffset,
            nuint freeListPrevOffset,
            nuint freeListPrevEmpty,
            uint heapVerifyGc,
            uint doublyLinkedFreeList)
        {
            *(nuint*)objectAddress = freeObjectMethodTable;
            nuint numComponents = unchecked(size - freeObjectBaseSize);
            *(nuint*)(objectAddress + (nint)numComponentsOffset) = numComponents;

            if (heapVerifyGc != 0)
            {
                FillBytes(objectAddress + (nint)arrayBaseSize, numComponents, 0xcc);
                if (doublyLinkedFreeList != 0 && numComponents > 0)
                {
                    *(nuint*)(objectAddress + (nint)freeListSlotOffset) = 0;
                }
            }

            if (doublyLinkedFreeList != 0 && size >= minFreeList)
            {
                *(nuint*)(objectAddress + (nint)freeListPrevOffset) = freeListPrevEmpty;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void FillBytes(byte* address, nuint size, byte value)
        {
            nuint pattern = value;
            pattern |= pattern << 8;
            pattern |= pattern << 16;
            if (sizeof(nuint) == sizeof(ulong))
            {
                pattern |= pattern << 32;
            }

            while (size >= (nuint)sizeof(nuint))
            {
                *(nuint*)address = pattern;
                address += sizeof(nuint);
                size -= (nuint)sizeof(nuint);
            }

            while (size != 0)
            {
                *address++ = value;
                size--;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe int MakeFreeListChild(
            byte* nodeHeader,
            nuint childOffset,
            uint childDivisor,
            int childMask)
        {
            short value = *(short*)(nodeHeader + (nint)childOffset);
            if (childDivisor == 1)
            {
                return value;
            }

            return (value / (int)childDivisor) & childMask;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe byte* MakeFreeListGenerationLimit(
            byte* generationData,
            nuint generationSize,
            int generationNumber,
            nuint generationAllocationStartOffset,
            byte* ephemeralReserved,
            uint promotion)
        {
            if (promotion != 0)
            {
                if (generationNumber <= 1)
                {
                    return ephemeralReserved;
                }

                generationNumber -= 2;
            }
            else
            {
                if (generationNumber <= 0)
                {
                    return ephemeralReserved;
                }

                generationNumber--;
            }

            byte* generation = GenerationAddress(generationData, generationSize, generationNumber);
            return *(byte**)(generation + (nint)generationAllocationStartOffset);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe bool AppendMakeFreeListAction(
            MakeFreeListAction* actions,
            uint* actionCount,
            uint actionCapacity,
            byte* address,
            nuint size,
            int generationNumber,
            uint kind,
            uint flags)
        {
            if (*actionCount >= actionCapacity)
            {
                *actionCount = uint.MaxValue;
                return false;
            }

            MakeFreeListAction* action = actions + *actionCount;
            action->Address = address;
            action->Size = size;
            action->GenerationNumber = generationNumber;
            action->Kind = kind;
            action->Flags = flags;
            *actionCount = *actionCount + 1;
            return true;
        }

        private static unsafe bool EmitMakeFreeListNode(
            byte* tree,
            int* freeListGenNumber,
            byte** currentGenLimit,
            byte* generationData,
            nuint generationSize,
            nuint generationAllocationStartOffset,
            byte* ephemeralReserved,
            byte* ephemeralLow,
            byte* ephemeralHigh,
            int maxGeneration,
            uint promotion,
            uint useRegions,
            uint concurrent,
            nuint alignedMinObjectSize,
            nuint pairHeaderSize,
            nuint gapHeaderSize,
            nuint nodeLeftOffset,
            nuint nodeRightOffset,
            nuint nodeGapOffset,
            uint childDivisor,
            int childMask,
            uint shortPlugs,
            nuint shortPlugClearMask,
            uint doublyLinkedFreeList,
            nuint bgcMarkBit,
            nuint freeObjInCompactBit,
            MakeFreeListAction* actions,
            uint* actionCount,
            uint actionCapacity,
            byte** highestPlug)
        {
            *highestPlug = null;
            if (tree is null)
            {
                return true;
            }

            byte* pairHeader = tree - (nint)pairHeaderSize;
            byte* gapHeader = tree - (nint)gapHeaderSize;
            int leftNode = MakeFreeListChild(pairHeader, nodeLeftOffset, childDivisor, childMask);
            int rightNode = MakeFreeListChild(pairHeader, nodeRightOffset, childDivisor, childMask);

            if (leftNode != 0 &&
                !EmitMakeFreeListNode(
                    tree + leftNode,
                    freeListGenNumber,
                    currentGenLimit,
                    generationData,
                    generationSize,
                    generationAllocationStartOffset,
                    ephemeralReserved,
                    ephemeralLow,
                    ephemeralHigh,
                    maxGeneration,
                    promotion,
                    useRegions,
                    concurrent,
                    alignedMinObjectSize,
                    pairHeaderSize,
                    gapHeaderSize,
                    nodeLeftOffset,
                    nodeRightOffset,
                    nodeGapOffset,
                    childDivisor,
                    childMask,
                    shortPlugs,
                    shortPlugClearMask,
                    doublyLinkedFreeList,
                    bgcMarkBit,
                    freeObjInCompactBit,
                    actions,
                    actionCount,
                    actionCapacity,
                    highestPlug))
            {
                return false;
            }

            nuint gapSize = *(nuint*)(gapHeader + (nint)nodeGapOffset);
            byte* gap = tree - (nint)gapSize;
            *highestPlug = tree;

            if (shortPlugs != 0)
            {
                nuint header = *(nuint*)tree;
                if ((header & shortPlugClearMask) != 0)
                {
                    *(nuint*)tree = header & ~shortPlugClearMask;
                }
            }

            if (doublyLinkedFreeList != 0)
            {
                nuint header = *(nuint*)tree;
                if ((header & bgcMarkBit) != 0)
                {
                    *(nuint*)tree = header & ~bgcMarkBit;
                    header &= ~bgcMarkBit;
                }

                if ((header & freeObjInCompactBit) != 0)
                {
                    *(nuint*)tree = header & ~freeObjInCompactBit;
                }
            }

            byte* maxPointer = (byte*)unchecked((nuint)(-1));
            while (useRegions == 0 &&
                (*currentGenLimit == maxPointer ||
                (tree >= *currentGenLimit &&
                    tree >= ephemeralLow &&
                    tree < ephemeralHigh)))
            {
                if (*currentGenLimit != maxPointer)
                {
                    *freeListGenNumber = *freeListGenNumber - 1;
                }

                if (!AppendMakeFreeListAction(
                    actions,
                    actionCount,
                    actionCapacity,
                    gap,
                    0,
                    *freeListGenNumber,
                    MakeFreeListResetAllocationPointers,
                    0))
                {
                    return false;
                }

                *currentGenLimit = MakeFreeListGenerationLimit(
                    generationData,
                    generationSize,
                    *freeListGenNumber,
                    generationAllocationStartOffset,
                    ephemeralReserved,
                    promotion);

                if (gapSize >= 2 * alignedMinObjectSize)
                {
                    if (!AppendMakeFreeListAction(
                        actions,
                        actionCount,
                        actionCapacity,
                        gap,
                        alignedMinObjectSize,
                        *freeListGenNumber,
                        MakeFreeListMakeUnusedArray,
                        0))
                    {
                        return false;
                    }

                    gapSize -= alignedMinObjectSize;
                    gap += (nint)alignedMinObjectSize;
                }
                else
                {
                    if (!AppendMakeFreeListAction(
                        actions,
                        actionCount,
                        actionCapacity,
                        gap,
                        gapSize,
                        *freeListGenNumber,
                        MakeFreeListMakeUnusedArray,
                        0))
                    {
                        return false;
                    }

                    gapSize = 0;
                }
            }

            if (gapSize != 0 &&
                !AppendMakeFreeListAction(
                    actions,
                    actionCount,
                    actionCapacity,
                    gap,
                    gapSize,
                    *freeListGenNumber,
                    MakeFreeListThreadGap,
                    ThreadGapAction(
                        gapSize,
                        *freeListGenNumber,
                        maxGeneration,
                        concurrent,
                        *freeListGenNumber == 0 ? 1U : 0U)))
            {
                return false;
            }

            if (rightNode != 0 &&
                !EmitMakeFreeListNode(
                    tree + rightNode,
                    freeListGenNumber,
                    currentGenLimit,
                    generationData,
                    generationSize,
                    generationAllocationStartOffset,
                    ephemeralReserved,
                    ephemeralLow,
                    ephemeralHigh,
                    maxGeneration,
                    promotion,
                    useRegions,
                    concurrent,
                    alignedMinObjectSize,
                    pairHeaderSize,
                    gapHeaderSize,
                    nodeLeftOffset,
                    nodeRightOffset,
                    nodeGapOffset,
                    childDivisor,
                    childMask,
                    shortPlugs,
                    shortPlugClearMask,
                    doublyLinkedFreeList,
                    bgcMarkBit,
                    freeObjInCompactBit,
                    actions,
                    actionCount,
                    actionCapacity,
                    highestPlug))
            {
                return false;
            }

            return true;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe void UnsetFreeObject(
            byte* objectAddress,
            nuint plugSkew,
            nuint freeObjectBaseSize,
            uint clearSyncBlock)
        {
            if (clearSyncBlock != 0)
            {
                *(nuint*)(objectAddress - (nint)plugSkew) = 0;
            }

            nuint clearSize = unchecked(freeObjectBaseSize - plugSkew);
            for (nuint offset = 0; offset < clearSize; offset += (nuint)sizeof(nuint))
            {
                *(nuint*)(objectAddress + (nint)offset) = 0;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint RawObjectSize(
            byte* objectAddress,
            nuint specialHeaderBits,
            nuint numComponentsOffset)
        {
            nuint rawMethodTable = *(nuint*)objectAddress & ~specialHeaderBits;
            Internal.Runtime.MethodTable* methodTable = (Internal.Runtime.MethodTable*)rawMethodTable;
            nuint objectSize = methodTable->BaseSize;
            if (methodTable->HasComponentSize)
            {
                objectSize += (nuint)(*(uint*)(objectAddress + (nint)numComponentsOffset)) *
                    methodTable->ComponentSize;
            }

            return objectSize;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe bool InRangeForSegment(byte* address, HeapSegmentPrefix* segment)
        {
            return (address >= segment->Mem) && (address < segment->Reserved);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe int HeapSegmentOh(HeapSegmentPrefix* segment)
        {
            if ((segment->Flags & HeapSegmentFlagsLoh) != 0)
            {
                return GcOhLoh;
            }

            if ((segment->Flags & HeapSegmentFlagsPoh) != 0)
            {
                return GcOhPoh;
            }

            return GcOhSoh;
        }

        private static unsafe void AccumulateCommittedBytes(
            HeapSegmentPrefix* segment,
            int oh,
            uint useRegions,
            nuint regionStartOffset,
            nuint* committedBytes)
        {
            unchecked
            {
                segment = HeapSegmentReadWrite(segment);
                while (segment is not null)
                {
                    if ((oh == GcOhUnknown) || (HeapSegmentOh(segment) == oh))
                    {
                        byte* start = useRegions != 0 ?
                            segment->Mem - (nint)regionStartOffset :
                            (byte*)segment;
                        *committedBytes += (nuint)(segment->Committed - start);
                    }

                    segment = HeapSegmentNextReadWrite(segment);
                }
            }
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
            HeapSegmentPrefix** ephemeralHeapSegmentLocation,
            nuint alignedMinObjectSize,
            uint useRegions,
            nuint generationStartSegmentOffset,
            nuint generationAllocationStartOffset)
        {
            byte* generation = GenerationAddress(generationData, generationSize, generationNumber);
            if (useRegions != 0)
            {
                nuint result = 0;
                HeapSegmentPrefix* segment = HeapSegmentReadWrite(*(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset));
                while (segment is not null)
                {
                    result += (nuint)(segment->Allocated - segment->Mem);
                    segment = segment->Next;
                }

                return result;
            }

            if (generationNumber == 0)
            {
                HeapSegmentPrefix* ephemeralHeapSegment = *ephemeralHeapSegmentLocation;
                nint generationBytes = (nint)(ephemeralHeapSegment->Allocated - *(byte**)(generation + (nint)generationAllocationStartOffset));
                return generationBytes > (nint)alignedMinObjectSize ? (nuint)generationBytes : alignedMinObjectSize;
            }

            HeapSegmentPrefix* ephemeralHeapSegmentForGeneration = *ephemeralHeapSegmentLocation;
            if (HeapSegmentReadWrite(*(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset)) == ephemeralHeapSegmentForGeneration)
            {
                byte* previousGeneration = GenerationAddress(generationData, generationSize, generationNumber - 1);
                return (nuint)(*(byte**)(previousGeneration + (nint)generationAllocationStartOffset) -
                    *(byte**)(generation + (nint)generationAllocationStartOffset));
            }

            nuint resultForGeneration = 0;
            HeapSegmentPrefix* segmentForGeneration = HeapSegmentReadWrite(*(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset));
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

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe byte* SegmentField(HeapSegmentPrefix* segment, nuint offset)
        {
            return *(byte**)((byte*)segment + (nint)offset);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static nuint AlignLowerGoodSizeAllocation(nuint size)
        {
            return (size / 64) * 64;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint ApproximateNewAllocation(
            byte* dynamicData,
            nuint minSizeOffset,
            nuint desiredAllocationOffset)
        {
            unchecked
            {
                nuint minimumAllocation = 2 * *(nuint*)(dynamicData + (nint)minSizeOffset);
                nuint desiredAllocation = (*(nuint*)(dynamicData + (nint)desiredAllocationOffset) * 2) / 3;
                return minimumAllocation > desiredAllocation ? minimumAllocation : desiredAllocation;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint EndSpaceAfterGc(
            byte* dynamicData,
            nuint minSizeOffset,
            nuint endSpaceAfterGcFl)
        {
            nuint minimumEndSpace = *(nuint*)(dynamicData + (nint)minSizeOffset) / 2;
            return minimumEndSpace > endSpaceAfterGcFl ? minimumEndSpace : endSpaceAfterGcFl;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint CheckAgainstHardLimit(
            nuint spaceRequired,
            nuint heapHardLimit,
            nuint currentTotalCommitted,
            nuint numHeaps)
        {
            if (heapHardLimit == 0)
            {
                return 1;
            }

            unchecked
            {
                nuint leftInCommit = (heapHardLimit - currentTotalCommitted) / numHeaps;
                return leftInCommit < spaceRequired ? 0U : 1U;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint SufficientSpaceRegions(
            nuint endSpace,
            nuint endSpaceRequired,
            nuint freeRegionsSpace,
            nuint heapHardLimit,
            nuint currentTotalCommitted,
            nuint numHeaps)
        {
            unchecked
            {
                nuint totalAllocSpace = endSpace + freeRegionsSpace;
                return totalAllocSpace > endSpaceRequired ?
                    CheckAgainstHardLimit(
                        endSpaceRequired,
                        heapHardLimit,
                        currentTotalCommitted,
                        numHeaps) :
                    0;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint SufficientSpaceRegionsForAllocation(
            nuint endSpace,
            nuint endSpaceRequired,
            nuint freeRegionsSpace,
            nuint totalCommitSpace,
            nuint heapHardLimit,
            nuint currentTotalCommitted,
            nuint numHeaps)
        {
            unchecked
            {
                nuint totalAllocSpace = endSpace + freeRegionsSpace;
                if (totalAllocSpace <= endSpaceRequired)
                {
                    return 0;
                }

                return endSpaceRequired > totalCommitSpace ?
                    CheckAgainstHardLimit(
                        endSpaceRequired - totalCommitSpace,
                        heapHardLimit,
                        currentTotalCommitted,
                        numHeaps) :
                    1;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe uint SufficientSpaceEndSeg(
            byte* start,
            byte* committed,
            byte* reserved,
            nuint endSpaceRequired,
            nuint heapHardLimit,
            nuint currentTotalCommitted,
            nuint numHeaps)
        {
            unchecked
            {
                nuint committedSpace = (nuint)(committed - start);
                nuint endSegmentSpace = (nuint)(reserved - start);
                if (committedSpace > endSpaceRequired)
                {
                    return 1;
                }

                return endSegmentSpace > endSpaceRequired ?
                    CheckAgainstHardLimit(
                        endSpaceRequired - committedSpace,
                        heapHardLimit,
                        currentTotalCommitted,
                        numHeaps) :
                    0;
            }
        }

        [RuntimeExport("RhpGCHeapIsFullCompactingGcProductive")]
        internal static unsafe uint RhpGCHeapIsFullCompactingGcProductive(
            uint useRegions,
            int maxGeneration,
            byte* generation1AllocationStart,
            byte* generation1PlanAllocationStart,
            HeapSegmentPrefix* generation1StartRegion,
            HeapSegmentPrefix* generation2TailRegion,
            nuint regionPlanGenerationNumberOffset,
            nuint regionPlanAllocatedOffset,
            nuint regionAllocatedOffset)
        {
            CompactingDecisionInput input = new()
            {
                UseRegions = useRegions,
                MaxGeneration = maxGeneration,
                Generation1AllocationStart = generation1AllocationStart,
                Generation1PlanAllocationStart = generation1PlanAllocationStart,
                Generation1StartRegion = generation1StartRegion,
                Generation2TailRegion = generation2TailRegion,
                RegionPlanGenerationNumberOffset = regionPlanGenerationNumberOffset,
                RegionPlanAllocatedOffset = regionPlanAllocatedOffset,
                RegionAllocatedOffset = regionAllocatedOffset
            };

            return IsFullCompactingGcProductive(&input) ? 1U : 0U;
        }

        [RuntimeExport("RhpGCHeapDecideOnCompacting")]
        internal static unsafe void RhpGCHeapDecideOnCompacting(
            CompactingDecisionInput* input,
            CompactingDecisionOutput* output)
        {
            bool shouldCompact = input->InitialShouldCompact != 0;
            bool shouldExpand = input->InitialShouldExpand != 0;
            int mechanismReason = -1;
            bool highMemory = false;

            if (!shouldCompact)
            {
                float fragmentationBurden = (input->Fragmentation == 0 || input->GenerationSizes == 0) ?
                    0.0f :
                    (float)input->Fragmentation / (float)input->GenerationSizes;
                bool fragmentationExceeded =
                    input->Fragmentation >= input->FragmentationLimit &&
                    fragmentationBurden >= input->FragmentationBurdenLimit;

                if (fragmentationExceeded &&
                    (input->BackgroundGc == 0 || input->StressInduced == 0))
                {
                    Debug.Assert(input->Concurrent == 0);
                    shouldCompact = true;
                    mechanismReason = CompactHighFrag;
                }

                if (input->Host64Bit != 0 && !shouldCompact)
                {
                    nuint reclaimSpaceUnsigned = input->GenerationSize - input->GenerationPlanSize;
                    nint reclaimSpace = unchecked((nint)reclaimSpaceUnsigned);
                    if (input->EntryMemoryLoad >= input->HighMemoryLoadThreshold &&
                        input->EntryMemoryLoad < input->VeryHighMemoryLoadThreshold)
                    {
                        if (reclaimSpace > (nint)input->MinHighFragmentationThreshold)
                        {
                            shouldCompact = true;
                            mechanismReason = CompactHighMemFrag;
                        }

                        highMemory = true;
                    }
                    else if (input->EntryMemoryLoad >= input->VeryHighMemoryLoadThreshold)
                    {
                        if (reclaimSpace > (nint)input->MinReclaimFragmentationThreshold)
                        {
                            shouldCompact = true;
                            mechanismReason = CompactVeryHighMemFrag;
                        }

                        highMemory = true;
                    }
                }
            }

            output->ShouldCompact = shouldCompact ? 1U : 0U;
            output->ShouldExpand = shouldExpand ? 1U : 0U;
            output->HighMemory = highMemory ? 1U : 0U;
            output->MechanismReason = mechanismReason;
        }

        [RuntimeExport("RhpGCHeapGetCurrentGenerationSize")]
        internal static unsafe nuint RhpGCHeapGetCurrentGenerationSize(
            byte* dynamicData,
            nuint currentSizeOffset,
            nuint desiredAllocationOffset,
            nuint newAllocationOffset)
        {
            unchecked
            {
                return *(nuint*)(dynamicData + (nint)currentSizeOffset) +
                    *(nuint*)(dynamicData + (nint)desiredAllocationOffset) -
                    (nuint)(*(nint*)(dynamicData + (nint)newAllocationOffset));
            }
        }

        [RuntimeExport("RhpGCHeapGetGenerationSize")]
        internal static unsafe nuint RhpGCHeapGetGenerationSize(
            byte* generationData,
            nuint generationSize,
            int generationNumber,
            HeapSegmentPrefix* ephemeralHeapSegment,
            byte* generationAllocationStart,
            byte* generationPlanAllocationStart,
            uint useRegions,
            uint usePlan,
            nuint generationStartSegmentOffset,
            nuint generationAllocationStartOffset,
            nuint generationPlanAllocationStartOffset,
            nuint alignedMinObjectSize,
            nuint segmentEndOffset)
        {
            unchecked
            {
                byte* generation = GenerationAddress(generationData, generationSize, generationNumber);
                if (useRegions != 0)
                {
                    nuint result = 0;
                    HeapSegmentPrefix* segment = HeapSegmentReadWrite(
                        *(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset));
                    while (segment is not null)
                    {
                        byte* end = SegmentField(segment, segmentEndOffset);
                        result += (nuint)(end - segment->Mem);
                        segment = segment->Next;
                    }

                    return result;
                }

                byte* allocationStart = usePlan != 0 ? generationPlanAllocationStart : generationAllocationStart;
                if (generationNumber == 0)
                {
                    nint generationBytes = (nint)(SegmentField(ephemeralHeapSegment, segmentEndOffset) - allocationStart);
                    return generationBytes > (nint)alignedMinObjectSize ? (nuint)generationBytes : alignedMinObjectSize;
                }

                if (HeapSegmentReadWrite(*(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset)) ==
                    ephemeralHeapSegment)
                {
                    byte* previousGeneration = GenerationAddress(generationData, generationSize, generationNumber - 1);
                    byte* previousAllocationStart = *(byte**)(previousGeneration +
                        (nint)(usePlan != 0 ? generationPlanAllocationStartOffset : generationAllocationStartOffset));

                    return (nuint)(previousAllocationStart - allocationStart);
                }

                nuint resultForGeneration = 0;
                HeapSegmentPrefix* segmentForGeneration = HeapSegmentReadWrite(
                    *(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset));
                Debug.Assert(segmentForGeneration is not null);
                while (segmentForGeneration is not null && segmentForGeneration != ephemeralHeapSegment)
                {
                    resultForGeneration += (nuint)(
                        SegmentField(segmentForGeneration, segmentEndOffset) - segmentForGeneration->Mem);
                    segmentForGeneration = HeapSegmentNextReadWrite(segmentForGeneration);
                }

                if (segmentForGeneration is not null)
                {
                    byte* previousGeneration = GenerationAddress(generationData, generationSize, generationNumber - 1);
                    byte* previousAllocationStart = *(byte**)(previousGeneration +
                        (nint)(usePlan != 0 ?
                            generationPlanAllocationStartOffset :
                            generationAllocationStartOffset));
                    resultForGeneration += (nuint)(previousAllocationStart - ephemeralHeapSegment->Mem);
                }

                return resultForGeneration;
            }
        }

        [RuntimeExport("RhpGCHeapComputeIn")]
        internal static unsafe nuint RhpGCHeapComputeIn(
            byte* generationData,
            nuint generationSize,
            byte* dynamicData,
            nuint dynamicDataSize,
            byte* generationHistoryData,
            int generationNumber,
            int maxGeneration,
            uint useRegions,
            uint ephemeralPromotion,
            nuint generationAllocationSizeOffset,
            nuint generationCondemnedAllocatedOffset,
            nuint gcNewAllocationOffset,
            nuint newAllocationOffset,
            nuint survivedSizeOffset,
            nuint historyInOffset)
        {
            byte* generation = GenerationAddress(generationData, generationSize, generationNumber);
            byte* dynamicDataForGeneration = GenerationAddress(dynamicData, dynamicDataSize, generationNumber);
            nuint inValue = *(nuint*)(generation + (nint)generationAllocationSizeOffset);

            unchecked
            {
                if (useRegions == 0 && ephemeralPromotion != 0 && generationNumber == maxGeneration)
                {
                    inValue = 0;
                    for (int i = 0; i <= maxGeneration; i++)
                    {
                        byte* dynamicDataForSourceGeneration = GenerationAddress(dynamicData, dynamicDataSize, i);
                        nuint survivedSize = *(nuint*)(dynamicDataForSourceGeneration + (nint)survivedSizeOffset);
                        inValue += survivedSize;
                        if (i != maxGeneration)
                        {
                            *(nuint*)(generation + (nint)generationCondemnedAllocatedOffset) += survivedSize;
                        }
                    }
                }

                *(nint*)(dynamicDataForGeneration + (nint)gcNewAllocationOffset) =
                    (nint)((nuint)(*(nint*)(dynamicDataForGeneration + (nint)gcNewAllocationOffset)) - inValue);
                *(nint*)(dynamicDataForGeneration + (nint)newAllocationOffset) =
                    *(nint*)(dynamicDataForGeneration + (nint)gcNewAllocationOffset);
                *(nuint*)(generationHistoryData + (nint)historyInOffset) = inValue;
                *(nuint*)(generation + (nint)generationAllocationSizeOffset) = 0;
            }

            return inValue;
        }

        [RuntimeExport("RhpGCHeapGetGenerationFragmentation")]
        internal static unsafe nuint RhpGCHeapGetGenerationFragmentation(
            byte* generationData,
            nuint generationSize,
            int generationNumber,
            HeapSegmentPrefix* generationStartSegment,
            byte* consingGenerationAllocationPointer,
            byte* end,
            HeapSegmentPrefix* ephemeralHeapSegment,
            byte* markStackArray,
            nuint markStackBos,
            uint useRegions,
            nuint generationStartSegmentOffset,
            nuint savedAllocatedOffset,
            nuint planAllocatedOffset,
            nuint allocatedOffset,
            nuint markSize,
            nuint markLengthOffset)
        {
            nuint fragmentation = 0;
            unchecked
            {
                if (useRegions != 0)
                {
                    for (int genNum = 0; genNum <= generationNumber; genNum++)
                    {
                        byte* generation = GenerationAddress(generationData, generationSize, genNum);
                        HeapSegmentPrefix* segment = HeapSegmentReadWrite(
                            *(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset));
                        while (segment is not null)
                        {
                            fragmentation += (nuint)(SegmentField(segment, savedAllocatedOffset) -
                                SegmentField(segment, planAllocatedOffset));
                            segment = HeapSegmentNextReadWrite(segment);
                        }
                    }
                }
                else
                {
                    if (InRangeForSegment(consingGenerationAllocationPointer, ephemeralHeapSegment))
                    {
                        fragmentation = consingGenerationAllocationPointer <=
                            SegmentField(ephemeralHeapSegment, allocatedOffset) ?
                            (nuint)(end - consingGenerationAllocationPointer) :
                            0;
                    }
                    else
                    {
                        fragmentation = (nuint)(SegmentField(ephemeralHeapSegment, allocatedOffset) -
                            ephemeralHeapSegment->Mem);
                    }

                    HeapSegmentPrefix* segment = HeapSegmentReadWrite(generationStartSegment);
                    Debug.Assert(segment is not null);
                    while (segment != ephemeralHeapSegment)
                    {
                        fragmentation += (nuint)(SegmentField(segment, allocatedOffset) -
                            SegmentField(segment, planAllocatedOffset));
                        segment = HeapSegmentNextReadWrite(segment);
                        Debug.Assert(segment is not null);
                    }
                }

                for (nuint bos = 0; bos < markStackBos; bos++)
                {
                    byte* mark = markStackArray + (nint)(bos * markSize);
                    fragmentation += *(nuint*)(mark + (nint)markLengthOffset);
                }
            }

            return fragmentation;
        }

        [RuntimeExport("RhpGCHeapGetGenerationSizes")]
        internal static unsafe nuint RhpGCHeapGetGenerationSizes(
            byte* generationData,
            nuint generationSize,
            int generationNumber,
            HeapSegmentPrefix* generationStartSegment,
            byte* generationAllocationStart,
            HeapSegmentPrefix* ephemeralHeapSegment,
            uint useRegions,
            uint useSaved,
            int maxGeneration,
            nuint generationStartSegmentOffset,
            nuint allocatedOffset,
            nuint savedAllocatedOffset)
        {
            nuint result = 0;
            unchecked
            {
                if (useRegions != 0)
                {
                    int startGenerationIndex = generationNumber > maxGeneration ? generationNumber : 0;
                    for (int i = startGenerationIndex; i <= generationNumber; i++)
                    {
                        byte* generation = GenerationAddress(generationData, generationSize, i);
                        HeapSegmentPrefix* segment = HeapSegmentInRange(
                            *(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset));
                        while (segment is not null)
                        {
                            byte* end = useSaved != 0 ?
                                SegmentField(segment, savedAllocatedOffset) :
                                SegmentField(segment, allocatedOffset);
                            result += (nuint)(end - segment->Mem);
                            segment = segment->Next;
                        }
                    }
                }
                else if (generationStartSegment == ephemeralHeapSegment)
                {
                    result = (nuint)(ephemeralHeapSegment->Allocated - generationAllocationStart);
                }
                else
                {
                    HeapSegmentPrefix* segment = HeapSegmentInRange(generationStartSegment);
                    Debug.Assert(segment is not null);
                    while (segment is not null)
                    {
                        result += (nuint)(segment->Allocated - segment->Mem);
                        segment = HeapSegmentNextInRange(segment);
                    }
                }

                return result;
            }
        }

        [RuntimeExport("RhpGCHeapGetTotalHeapSize")]
        internal static unsafe nuint RhpGCHeapGetTotalHeapSize(
            byte** heapSource,
            int heapCount,
            byte* generationSource,
            nuint generationTableOffset,
            nuint generationSize,
            nuint generationStartSegmentOffset,
            nuint generationAllocationStartOffset,
            byte* ephemeralHeapSegmentLocationSource,
            nuint ephemeralHeapSegmentOffset,
            nuint alignedMinObjectSize,
            int maxGeneration,
            int totalGenerationCount,
            uint useRegions)
        {
            nuint totalHeapSize = 0;
            unchecked
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    byte* heapAddress = heapSource[heap];
                    byte* generationData = generationSource is null ?
                        heapAddress + (nint)generationTableOffset :
                        generationSource;
                    HeapSegmentPrefix** ephemeralHeapSegmentLocation = useRegions != 0 ?
                        null :
                        (HeapSegmentPrefix**)(ephemeralHeapSegmentLocationSource is null ?
                            heapAddress + (nint)ephemeralHeapSegmentOffset :
                            ephemeralHeapSegmentLocationSource);

                    byte* generation = GenerationAddress(generationData, generationSize, maxGeneration);
                    HeapSegmentPrefix* generationStartSegment = useRegions != 0 ?
                        null :
                        *(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset);
                    byte* generationAllocationStart = useRegions != 0 ?
                        null :
                        *(byte**)(generation + (nint)generationAllocationStartOffset);

                    for (int generationNumber = maxGeneration; generationNumber < totalGenerationCount; generationNumber++)
                    {
                        totalHeapSize += RhpGCHeapGetGenerationSizes(
                            generationData,
                            generationSize,
                            generationNumber,
                            generationStartSegment,
                            generationAllocationStart,
                            ephemeralHeapSegmentLocation is null ? null : *ephemeralHeapSegmentLocation,
                            useRegions,
                            0,
                            maxGeneration,
                            generationStartSegmentOffset,
                            0,
                            0);

                        if (generationNumber + 1 < totalGenerationCount && useRegions == 0)
                        {
                            generation = GenerationAddress(generationData, generationSize, generationNumber + 1);
                            generationStartSegment = *(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset);
                            generationAllocationStart = *(byte**)(generation + (nint)generationAllocationStartOffset);
                        }
                    }
                }
            }

            return totalHeapSize;
        }

        [RuntimeExport("RhpGCHeapGetTotalFragmentation")]
        internal static unsafe nuint RhpGCHeapGetTotalFragmentation(
            byte** heapSource,
            int heapCount,
            byte* generationSource,
            nuint generationTableOffset,
            nuint generationSize,
            nuint freeListSpaceOffset,
            nuint freeObjSpaceOffset,
            int totalGenerationCount)
        {
            nuint totalFragmentation = 0;
            unchecked
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    byte* generationData = generationSource is null ?
                        heapSource[heap] + (nint)generationTableOffset :
                        generationSource;
                    for (int generationNumber = 0; generationNumber < totalGenerationCount; generationNumber++)
                    {
                        byte* generation = GenerationAddress(generationData, generationSize, generationNumber);
                        totalFragmentation +=
                            *(nuint*)(generation + (nint)freeListSpaceOffset) +
                            *(nuint*)(generation + (nint)freeObjSpaceOffset);
                    }
                }
            }

            return totalFragmentation;
        }

        [RuntimeExport("RhpGCHeapGetTotalGenerationFragmentation")]
        internal static unsafe nuint RhpGCHeapGetTotalGenerationFragmentation(
            byte** heapSource,
            int heapCount,
            byte* generationSource,
            nuint generationTableOffset,
            nuint generationSize,
            nuint freeListSpaceOffset,
            nuint freeObjSpaceOffset,
            int generationNumber)
        {
            nuint totalFragmentation = 0;
            unchecked
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    byte* generationData = generationSource is null ?
                        heapSource[heap] + (nint)generationTableOffset :
                        generationSource;
                    byte* generation = GenerationAddress(generationData, generationSize, generationNumber);
                    totalFragmentation +=
                        *(nuint*)(generation + (nint)freeListSpaceOffset) +
                        *(nuint*)(generation + (nint)freeObjSpaceOffset);
                }
            }

            return totalFragmentation;
        }

        [RuntimeExport("RhpGCHeapGetTotalGenerationEstimatedReclaim")]
        internal static unsafe nuint RhpGCHeapGetTotalGenerationEstimatedReclaim(
            byte** heapSource,
            int heapCount,
            byte* dynamicDataSource,
            nuint dynamicDataTableOffset,
            nuint dynamicDataSize,
            nuint desiredAllocationOffset,
            nuint newAllocationOffset,
            nuint currentSizeOffset,
            nuint survivedOffset,
            nuint fragmentationOffset,
            int generationNumber)
        {
            nuint totalEstimatedReclaim = 0;
            unchecked
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    byte* dynamicData = dynamicDataSource is null ?
                        heapSource[heap] + (nint)dynamicDataTableOffset :
                        dynamicDataSource;
                    byte* dynamicDataForGeneration = GenerationAddress(dynamicData, dynamicDataSize, generationNumber);
                    nuint generationAllocated =
                        *(nuint*)(dynamicDataForGeneration + (nint)desiredAllocationOffset) -
                        (nuint)(*(nint*)(dynamicDataForGeneration + (nint)newAllocationOffset));
                    nuint generationTotalSize = generationAllocated +
                        *(nuint*)(dynamicDataForGeneration + (nint)currentSizeOffset);
                    nuint estimatedSurvived = (nuint)((float)generationTotalSize *
                        *(float*)(dynamicDataForGeneration + (nint)survivedOffset));
                    totalEstimatedReclaim += generationTotalSize - estimatedSurvived +
                        *(nuint*)(dynamicDataForGeneration + (nint)fragmentationOffset);
                }
            }

            return totalEstimatedReclaim;
        }

        [RuntimeExport("RhpGCHeapGetTotalGenerationSize")]
        internal static unsafe nuint RhpGCHeapGetTotalGenerationSize(
            byte** heapSource,
            int heapCount,
            byte* generationSource,
            nuint generationTableOffset,
            nuint generationSize,
            nuint generationStartSegmentOffset,
            nuint generationAllocationStartOffset,
            byte* ephemeralHeapSegmentLocationSource,
            nuint ephemeralHeapSegmentOffset,
            nuint alignedMinObjectSize,
            int generationNumber,
            int maxGeneration,
            uint useRegions)
        {
            nuint totalGenerationSize = 0;
            unchecked
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    byte* heapAddress = heapSource[heap];
                    byte* generationData = generationSource is null ?
                        heapAddress + (nint)generationTableOffset :
                        generationSource;
                    HeapSegmentPrefix** ephemeralHeapSegmentLocation = useRegions != 0 ?
                        null :
                        (HeapSegmentPrefix**)(ephemeralHeapSegmentLocationSource is null ?
                            heapAddress + (nint)ephemeralHeapSegmentOffset :
                            ephemeralHeapSegmentLocationSource);
                    totalGenerationSize += GenerationSize(
                        generationNumber,
                        generationData,
                        generationSize,
                        ephemeralHeapSegmentLocation,
                        alignedMinObjectSize,
                        useRegions,
                        generationStartSegmentOffset,
                        generationAllocationStartOffset);
                }
            }

            return totalGenerationSize;
        }

        [RuntimeExport("RhpGCHeapGetCommittedSize")]
        internal static unsafe nuint RhpGCHeapGetCommittedSize(
            byte* heapSource,
            byte* generationSource,
            nuint generationTableOffset,
            nuint generationSize,
            nuint generationStartSegmentOffset,
            nuint regionStartOffset,
            int startGenerationIndex,
            int totalGenerationCount,
            uint useRegions,
            byte* freeRegionsSource,
            nuint freeRegionsOffset,
            nuint freeRegionSize,
            nuint freeRegionCommittedSizeOffset,
            int basicFreeRegion,
            int countFreeRegionKinds,
            nuint* generationCommitted,
            nuint* generationAllocated)
        {
            byte* generationData = generationSource is null ?
                heapSource + (nint)generationTableOffset :
                generationSource;
            nuint totalCommitted = 0;
            unchecked
            {
                for (int generationNumber = startGenerationIndex;
                    generationNumber < totalGenerationCount;
                    generationNumber++)
                {
                    byte* generation = GenerationAddress(generationData, generationSize, generationNumber);
                    HeapSegmentPrefix* segment = HeapSegmentReadWrite(
                        *(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset));
                    while (segment is not null)
                    {
                        byte* start = useRegions != 0 ?
                            segment->Mem - (nint)regionStartOffset :
                            (byte*)segment;
                        nuint committed = (nuint)(segment->Committed - start);
                        nuint allocated = (nuint)(segment->Allocated - start);
                        generationCommitted[generationNumber] += committed;
                        generationAllocated[generationNumber] += allocated;
                        totalCommitted += committed;
                        segment = segment->Next;
                    }
                }

                if (useRegions != 0)
                {
                    byte* freeRegions = freeRegionsSource is null ?
                        heapSource + (nint)freeRegionsOffset :
                        freeRegionsSource;
                    for (int kind = basicFreeRegion; kind < countFreeRegionKinds; kind++)
                    {
                        totalCommitted += *(nuint*)(freeRegions +
                            (nint)((nuint)kind * freeRegionSize + freeRegionCommittedSizeOffset));
                    }
                }
            }

            return totalCommitted;
        }

        [RuntimeExport("RhpGCHeapGetThreadGapAction")]
        internal static uint RhpGCHeapGetThreadGapAction(
            nuint size,
            int generationNumber,
            int maxGeneration,
            uint concurrent,
            uint youngestGeneration)
        {
            return ThreadGapAction(size, generationNumber, maxGeneration, concurrent, youngestGeneration);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static uint ThreadGapAction(
            nuint size,
            int generationNumber,
            int maxGeneration,
            uint concurrent,
            uint youngestGeneration)
        {
            if (size == 0)
            {
                return 0;
            }

            uint action = 0;
            if (concurrent == 0 && youngestGeneration == 0)
            {
                action |= ThreadGapClear;
            }

            if (generationNumber == maxGeneration)
            {
                action |= ThreadGapReset;
            }

            return action;
        }

        [RuntimeExport("RhpGCHeapMakeFreeListInBrick")]
        internal static unsafe uint RhpGCHeapMakeFreeListInBrick(
            byte* tree,
            int freeListGenNumber,
            byte* currentGenLimit,
            byte* generationData,
            nuint generationSize,
            nuint generationAllocationStartOffset,
            byte* ephemeralReserved,
            byte* ephemeralLow,
            byte* ephemeralHigh,
            int maxGeneration,
            uint promotion,
            uint useRegions,
            uint concurrent,
            nuint alignedMinObjectSize,
            nuint pairHeaderSize,
            nuint gapHeaderSize,
            nuint nodeLeftOffset,
            nuint nodeRightOffset,
            nuint nodeGapOffset,
            uint childDivisor,
            int childMask,
            uint shortPlugs,
            nuint shortPlugClearMask,
            uint doublyLinkedFreeList,
            nuint bgcMarkBit,
            nuint freeObjInCompactBit,
            MakeFreeListAction* actions,
            uint actionCapacity,
            int* finalFreeListGenNumber,
            byte** finalCurrentGenLimit,
            byte** highestPlug)
        {
            uint actionCount = 0;
            bool success = EmitMakeFreeListNode(
                tree,
                &freeListGenNumber,
                &currentGenLimit,
                generationData,
                generationSize,
                generationAllocationStartOffset,
                ephemeralReserved,
                ephemeralLow,
                ephemeralHigh,
                maxGeneration,
                promotion,
                useRegions,
                concurrent,
                alignedMinObjectSize,
                pairHeaderSize,
                gapHeaderSize,
                nodeLeftOffset,
                nodeRightOffset,
                nodeGapOffset,
                childDivisor,
                childMask,
                shortPlugs,
                shortPlugClearMask,
                doublyLinkedFreeList,
                bgcMarkBit,
                freeObjInCompactBit,
                actions,
                &actionCount,
                actionCapacity,
                highestPlug);

            *finalFreeListGenNumber = freeListGenNumber;
            *finalCurrentGenLimit = currentGenLimit;
            return success ? actionCount : uint.MaxValue;
        }

        [RuntimeExport("RhpGCHeapShouldThreadUohGapFront")]
        internal static uint RhpGCHeapShouldThreadUohGapFront(nuint size, nuint minFreeList)
        {
            return size >= minFreeList ? 1U : 0U;
        }

        [RuntimeExport("RhpGCHeapMakeUnusedArray")]
        internal static unsafe void RhpGCHeapMakeUnusedArray(
            byte* objectAddress,
            nuint size,
            nuint freeObjectMethodTable,
            nuint numComponentsOffset,
            nuint freeObjectBaseSize,
            nuint arrayBaseSize,
            nuint minFreeList,
            nuint freeListSlotOffset,
            nuint freeListPrevOffset,
            nuint freeListPrevEmpty,
            nuint alignmentConstant,
            nuint alignedMinObjectSize,
            uint heapVerifyGc,
            uint doublyLinkedFreeList,
            uint host64Bit)
        {
            SetFreeObject(
                objectAddress,
                size,
                freeObjectMethodTable,
                numComponentsOffset,
                freeObjectBaseSize,
                arrayBaseSize,
                minFreeList,
                freeListSlotOffset,
                freeListPrevOffset,
                freeListPrevEmpty,
                heapVerifyGc,
                doublyLinkedFreeList);

            if (host64Bit == 0)
            {
                return;
            }

            nuint sizeAsObject = unchecked((nuint)(uint)(size - freeObjectBaseSize) + freeObjectBaseSize);
            if (sizeAsObject < size)
            {
                byte* currentObject = objectAddress + (nint)sizeAsObject;
                nuint remainingSize = unchecked(size - sizeAsObject);

                while (remainingSize > uint.MaxValue)
                {
                    nuint currentSize = unchecked(
                        uint.MaxValue -
                        alignmentConstant -
                        AlignObjectSize(alignedMinObjectSize, alignmentConstant));
                    SetFreeObject(
                        currentObject,
                        currentSize,
                        freeObjectMethodTable,
                        numComponentsOffset,
                        freeObjectBaseSize,
                        arrayBaseSize,
                        minFreeList,
                        freeListSlotOffset,
                        freeListPrevOffset,
                        freeListPrevEmpty,
                        heapVerifyGc,
                        doublyLinkedFreeList);
                    remainingSize = unchecked(remainingSize - currentSize);
                    currentObject += (nint)currentSize;
                }

                SetFreeObject(
                    currentObject,
                    remainingSize,
                    freeObjectMethodTable,
                    numComponentsOffset,
                    freeObjectBaseSize,
                    arrayBaseSize,
                    minFreeList,
                    freeListSlotOffset,
                    freeListPrevOffset,
                    freeListPrevEmpty,
                    heapVerifyGc,
                    doublyLinkedFreeList);
            }
        }

        [RuntimeExport("RhpGCHeapClearUnusedArray")]
        internal static unsafe void RhpGCHeapClearUnusedArray(
            byte* objectAddress,
            nuint size,
            nuint plugSkew,
            nuint freeObjectBaseSize,
            nuint alignmentConstant,
            nuint alignedMinObjectSize,
            uint host64Bit)
        {
            UnsetFreeObject(objectAddress, plugSkew, freeObjectBaseSize, 1);

            if (host64Bit == 0)
            {
                return;
            }

            nuint sizeAsObject = unchecked((nuint)(uint)(size - freeObjectBaseSize) + freeObjectBaseSize);
            if (sizeAsObject < size)
            {
                byte* currentObject = objectAddress + (nint)sizeAsObject;
                nuint remainingSize = unchecked(size - sizeAsObject);

                while (remainingSize > uint.MaxValue)
                {
                    nuint currentSize = unchecked(
                        uint.MaxValue -
                        alignmentConstant -
                        AlignObjectSize(alignedMinObjectSize, alignmentConstant));
                    UnsetFreeObject(currentObject, plugSkew, freeObjectBaseSize, 0);
                    remainingSize = unchecked(remainingSize - currentSize);
                    currentObject += (nint)currentSize;
                }

                UnsetFreeObject(currentObject, plugSkew, freeObjectBaseSize, 0);
            }
        }

        [RuntimeExport("RhpGCHeapGetResetMemoryRange")]
        internal static unsafe uint RhpGCHeapGetResetMemoryRange(
            byte* objectAddress,
            nuint size,
            nuint minFreeList,
            nuint plugSkew,
            nuint pageSize,
            nuint* pageStart,
            nuint* resetSize)
        {
            if (size <= 128 * 1024)
            {
                *pageStart = 0;
                *resetSize = 0;
                return 0;
            }

            unchecked
            {
                nuint sizeToSkip = minFreeList - plugSkew;
                nuint start = (nuint)objectAddress + sizeToSkip;
                *pageStart = (start + pageSize - 1) & ~(pageSize - 1);
                nuint end = ((nuint)objectAddress + size - sizeToSkip - plugSkew) &
                    ~(pageSize - 1);
                *resetSize = end - *pageStart;
            }

            return 1;
        }

        [RuntimeExport("RhpGCHeapUohObjectMarked")]
        internal static unsafe uint RhpGCHeapUohObjectMarked(
            byte* objectAddress,
            uint clear,
            byte* lowestAddress,
            byte* highestAddress,
            nuint objectHeaderSize,
            nuint syncBlockValueOffset,
            nuint markBit,
            nuint clearMarkedMask,
            uint pinnedBit)
        {
            return UohObjectMarked(
                objectAddress,
                clear,
                lowestAddress,
                highestAddress,
                objectHeaderSize,
                syncBlockValueOffset,
                markBit,
                clearMarkedMask,
                pinnedBit);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe uint UohObjectMarked(
            byte* objectAddress,
            uint clear,
            byte* lowestAddress,
            byte* highestAddress,
            nuint objectHeaderSize,
            nuint syncBlockValueOffset,
            nuint markBit,
            nuint clearMarkedMask,
            uint pinnedBit)
        {
            if (objectAddress < lowestAddress || objectAddress >= highestAddress)
            {
                return 1;
            }

            nuint rawMethodTable = *(nuint*)objectAddress;
            if ((rawMethodTable & markBit) == 0)
            {
                return 0;
            }

            if (clear != 0)
            {
                *(nuint*)objectAddress = rawMethodTable & ~clearMarkedMask;
                uint* syncBlockValue = (uint*)(objectAddress - (nint)objectHeaderSize +
                    (nint)syncBlockValueOffset);
                *syncBlockValue &= ~pinnedBit;
            }

            return 1;
        }

        [RuntimeExport("RhpGCHeapSweepUohSegment")]
        internal static unsafe uint RhpGCHeapSweepUohSegment(
            HeapSegmentPrefix* segment,
            byte* objectAddress,
            byte* plugEnd,
            uint resumeState,
            nuint alignmentConstant,
            nuint methodTableMask,
            nuint numComponentsOffset,
            byte* lowestAddress,
            byte* highestAddress,
            nuint objectHeaderSize,
            nuint syncBlockValueOffset,
            nuint markBit,
            nuint clearMarkedMask,
            uint pinnedBit,
            byte** gapStart,
            nuint* gapSize,
            byte** nextObjectAddress,
            byte** nextPlugEnd)
        {
            *gapStart = null;
            *gapSize = 0;
            *nextObjectAddress = objectAddress;
            *nextPlugEnd = plugEnd;
            bool continueMarkedPlug = resumeState != 0;

            while (true)
            {
                if (continueMarkedPlug)
                {
                    bool marked = true;
                    while (marked)
                    {
                        objectAddress += (nint)AlignObjectSize(
                            RawObjectSize(objectAddress, methodTableMask, numComponentsOffset),
                            alignmentConstant);
                        if (objectAddress >= segment->Allocated)
                        {
                            *nextObjectAddress = objectAddress;
                            *nextPlugEnd = objectAddress;
                            return 1;
                        }

                        marked = UohObjectMarked(
                            objectAddress,
                            1,
                            lowestAddress,
                            highestAddress,
                            objectHeaderSize,
                            syncBlockValueOffset,
                            markBit,
                            clearMarkedMask,
                            pinnedBit) != 0;
                    }

                    plugEnd = objectAddress;
                    continueMarkedPlug = false;
                }

                while (objectAddress < segment->Allocated)
                {
                    if (UohObjectMarked(
                        objectAddress,
                        1,
                        lowestAddress,
                        highestAddress,
                        objectHeaderSize,
                        syncBlockValueOffset,
                        markBit,
                        clearMarkedMask,
                        pinnedBit) != 0)
                    {
                        byte* plugStart = objectAddress;
                        if (plugStart > plugEnd)
                        {
                            *gapStart = plugEnd;
                            *gapSize = (nuint)(plugStart - plugEnd);
                            *nextObjectAddress = plugStart;
                            *nextPlugEnd = plugEnd;
                            return 0;
                        }

                        continueMarkedPlug = true;
                        break;
                    }

                    while (objectAddress < segment->Allocated &&
                        UohObjectMarked(
                            objectAddress,
                            0,
                            lowestAddress,
                            highestAddress,
                            objectHeaderSize,
                            syncBlockValueOffset,
                            markBit,
                            clearMarkedMask,
                            pinnedBit) == 0)
                    {
                        objectAddress += (nint)AlignObjectSize(
                            RawObjectSize(objectAddress, methodTableMask, numComponentsOffset),
                            alignmentConstant);
                    }
                }

                if (objectAddress >= segment->Allocated)
                {
                    *nextObjectAddress = objectAddress;
                    *nextPlugEnd = plugEnd;
                    return 1;
                }
            }
        }

        [RuntimeExport("RhpGCHeapSegClearMarkBits")]
        internal static unsafe void RhpGCHeapSegClearMarkBits(
            byte* start,
            byte* allocated,
            nuint methodTableMask,
            nuint clearMarkedMask,
            nuint numComponentsOffset,
            nuint alignmentConstant)
        {
            while (start < allocated)
            {
                nuint rawMethodTable = *(nuint*)start;
                if ((rawMethodTable & 1) != 0)
                {
                    *(nuint*)start = rawMethodTable & ~clearMarkedMask;
                }

                start += (nint)AlignObjectSize(
                    RawObjectSize(start, methodTableMask, numComponentsOffset),
                    alignmentConstant);
            }
        }

        [RuntimeExport("RhpGCHeapGetAndResetUohAllocInfo")]
        internal static unsafe ulong RhpGCHeapGetAndResetUohAllocInfo(
            byte** heapSource,
            int heapCount,
            byte* gcDataSource,
            nuint gcDataOffset,
            nuint gcHistoryGenerationDataOffset,
            nuint generationDataSize,
            nuint generationDataSizeBeforeOffset,
            byte* uohNoBgcSource,
            nuint uohNoBgcOffset,
            byte* uohBgcMarkingSource,
            nuint uohBgcMarkingOffset,
            byte* uohBgcPlanningSource,
            nuint uohBgcPlanningOffset,
            int uohStartGeneration,
            int totalGenerationCount,
            ulong* totalUohNoBgc,
            ulong* totalUohBgcMarking,
            ulong* totalUohBgcPlanning)
        {
            ulong totalNoBgc = 0;
            ulong totalBgcMarking = 0;
            ulong totalBgcPlanning = 0;

            unchecked
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    byte* heapAddress = heapSource[heap];
                    byte* gcData = gcDataSource is null ? heapAddress + (nint)gcDataOffset : gcDataSource;
                    byte* generationData = gcData + (nint)gcHistoryGenerationDataOffset;
                    nuint* uohNoBgc = (nuint*)(uohNoBgcSource is null ?
                        heapAddress + (nint)uohNoBgcOffset :
                        uohNoBgcSource);
                    nuint* uohBgcMarking = (nuint*)(uohBgcMarkingSource is null ?
                        heapAddress + (nint)uohBgcMarkingOffset :
                        uohBgcMarkingSource);
                    nuint* uohBgcPlanning = (nuint*)(uohBgcPlanningSource is null ?
                        heapAddress + (nint)uohBgcPlanningOffset :
                        uohBgcPlanningSource);

                    for (int generation = uohStartGeneration; generation < totalGenerationCount; generation++)
                    {
                        int uohIndex = generation - uohStartGeneration;
                        *(nuint*)(generationData + (nint)((nuint)generation * generationDataSize) +
                            (nint)generationDataSizeBeforeOffset) += uohBgcMarking[uohIndex];

                        totalNoBgc += uohNoBgc[uohIndex];
                        uohNoBgc[uohIndex] = 0;

                        totalBgcMarking += uohBgcMarking[uohIndex];
                        uohBgcMarking[uohIndex] = 0;

                        totalBgcPlanning += uohBgcPlanning[uohIndex];
                        uohBgcPlanning[uohIndex] = 0;
                    }
                }
            }

            *totalUohNoBgc = totalNoBgc;
            *totalUohBgcMarking = totalBgcMarking;
            *totalUohBgcPlanning = totalBgcPlanning;
            return totalNoBgc + totalBgcMarking + totalBgcPlanning;
        }

        [RuntimeExport("RhpGCHeapUpdateRecordedGenData")]
        internal static unsafe void RhpGCHeapUpdateRecordedGenData(
            LastRecordedGcInfo* gcInfo,
            byte** heapSource,
            int heapCount,
            byte* gcDataSource,
            nuint gcDataOffset,
            nuint gcHistoryGenerationDataOffset,
            nuint generationDataSize,
            nuint generationDataSizeBeforeOffset,
            nuint freeListSpaceBeforeOffset,
            nuint freeObjectSpaceBeforeOffset,
            nuint sizeAfterOffset,
            nuint freeListSpaceAfterOffset,
            nuint freeObjectSpaceAfterOffset)
        {
            RecordedGenerationInfo* recordedInfo = &gcInfo->GenInfo0;
            for (int generation = 0; generation < TotalGenerationCount; generation++)
            {
                recordedInfo[generation] = default;
            }

            unchecked
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    byte* heapAddress = heapSource[heap];
                    byte* gcData = gcDataSource is null ? heapAddress + (nint)gcDataOffset : gcDataSource;
                    byte* generationData = gcData + (nint)gcHistoryGenerationDataOffset;

                    for (int generation = 0; generation < TotalGenerationCount; generation++)
                    {
                        byte* data = generationData + (nint)((nuint)generation * generationDataSize);
                        recordedInfo[generation].SizeBefore +=
                            *(nuint*)(data + (nint)generationDataSizeBeforeOffset);
                        recordedInfo[generation].FragmentationBefore +=
                            *(nuint*)(data + (nint)freeListSpaceBeforeOffset) +
                            *(nuint*)(data + (nint)freeObjectSpaceBeforeOffset);
                        recordedInfo[generation].SizeAfter +=
                            *(nuint*)(data + (nint)sizeAfterOffset);
                        recordedInfo[generation].FragmentationAfter +=
                            *(nuint*)(data + (nint)freeListSpaceAfterOffset) +
                            *(nuint*)(data + (nint)freeObjectSpaceAfterOffset);
                    }
                }
            }
        }

        [RuntimeExport("RhpGCHeapComputeCommittedBytesPerHeap")]
        internal static unsafe nuint RhpGCHeapComputeCommittedBytesPerHeap(
            byte* heapSource,
            byte* generationSource,
            nuint generationTableOffset,
            nuint generationSize,
            nuint generationStartSegmentOffset,
            int startGeneration,
            int endGeneration,
            uint useRegions,
            nuint regionStartOffset,
            HeapSegmentPrefix* freeableSegment,
            int freeableOh,
            nuint markArrayCommittedBytes,
            nuint* committedBookkeeping)
        {
            byte* generationData = generationSource is null ?
                heapSource + (nint)generationTableOffset :
                generationSource;
            nuint totalCommitted = 0;

            unchecked
            {
                for (int generation = startGeneration; generation <= endGeneration; generation++)
                {
                    byte* generationDataForGeneration =
                        GenerationAddress(generationData, generationSize, generation);
                    HeapSegmentPrefix* segment = HeapSegmentReadWrite(
                        *(HeapSegmentPrefix**)(generationDataForGeneration + (nint)generationStartSegmentOffset));
                    AccumulateCommittedBytes(segment, GcOhUnknown, useRegions, regionStartOffset, &totalCommitted);
                }

                AccumulateCommittedBytes(freeableSegment, freeableOh, useRegions, regionStartOffset, &totalCommitted);
                *committedBookkeeping += markArrayCommittedBytes;
            }

            return totalCommitted;
        }

        [RuntimeExport("RhpGCHeapComputeCommittedBytes")]
        internal static unsafe void RhpGCHeapComputeCommittedBytes(
            byte** heapSource,
            int heapCount,
            byte* generationSource,
            nuint generationTableOffset,
            nuint generationSize,
            nuint generationStartSegmentOffset,
            HeapSegmentPrefix** freeableSohSource,
            nuint freeableSohOffset,
            HeapSegmentPrefix** freeableUohSource,
            nuint freeableUohOffset,
            byte* freeRegionsSource,
            nuint freeRegionsOffset,
            nuint freeRegionSize,
            nuint freeRegionHeadOffset,
            byte* globalRegionsToDecommitSource,
            nuint globalRegionsToDecommitOffset,
            byte* globalFreeHugeRegionsSource,
            nuint globalFreeHugeRegionsOffset,
            int countFreeRegionKinds,
            int maxGeneration,
            int totalOhCount,
            int totalGenerationCount,
            uint useRegions,
            uint backgroundGcEnabled,
            nuint regionStartOffset,
            nuint committedByOhPerHeapRefreshOffset,
            uint updateCommittedByOhPerHeapRefresh,
            int recordedFreeBucket,
            int recordedBookkeepingBucket,
            int recordedIgnoredBucket,
            nuint markArrayCommittedBytes,
            nuint cardTableCommittedBytes,
            nuint* totalCommitted,
            nuint* committedDecommit,
            nuint* committedFree,
            nuint* committedBookkeeping,
            nuint* newCurrentTotalCommitted,
            nuint* newCurrentTotalCommittedBookkeeping,
            nuint* newCommittedByOh)
        {
            unchecked
            {
                for (int oh = GcOhSoh; oh < totalOhCount; oh++)
                {
                    int startGeneration = useRegions != 0 && oh == GcOhSoh ? 0 : oh + maxGeneration;
                    int endGeneration = oh + maxGeneration;
                    nuint totalCommittedPerOh = 0;

                    for (int heap = 0; heap < heapCount; heap++)
                    {
                        byte* heapAddress = heapSource[heap];
                        nuint totalCommittedPerHeap = 0;
                        byte* generationData = generationSource is null ?
                            heapAddress + (nint)generationTableOffset :
                            generationSource;

                        for (int generation = startGeneration; generation <= endGeneration; generation++)
                        {
                            byte* generationDataForGeneration =
                                GenerationAddress(generationData, generationSize, generation);
                            HeapSegmentPrefix* segment = HeapSegmentReadWrite(
                                *(HeapSegmentPrefix**)(generationDataForGeneration + (nint)generationStartSegmentOffset));
                            AccumulateCommittedBytes(
                                segment,
                                GcOhUnknown,
                                useRegions,
                                regionStartOffset,
                                &totalCommittedPerHeap);
                        }

                        if (backgroundGcEnabled != 0 && oh == GcOhSoh)
                        {
                            AccumulateCommittedBytes(
                                freeableSohSource is null ?
                                    *(HeapSegmentPrefix**)(heapAddress + (nint)freeableSohOffset) :
                                    *freeableSohSource,
                                GcOhUnknown,
                                useRegions,
                                regionStartOffset,
                                &totalCommittedPerHeap);
                        }
                        else
                        {
                            AccumulateCommittedBytes(
                                freeableUohSource is null ?
                                    *(HeapSegmentPrefix**)(heapAddress + (nint)freeableUohOffset) :
                                    *freeableUohSource,
                                oh,
                                useRegions,
                                regionStartOffset,
                                &totalCommittedPerHeap);
                        }

                        if (updateCommittedByOhPerHeapRefresh != 0)
                        {
                            nuint* committedByOhPerHeapRefresh =
                                (nuint*)(heapAddress + (nint)committedByOhPerHeapRefreshOffset);
                            committedByOhPerHeapRefresh[oh] = totalCommittedPerHeap;
                        }

                        totalCommittedPerOh += totalCommittedPerHeap;
                    }

                    newCommittedByOh[oh] = totalCommittedPerOh;
                    *totalCommitted += totalCommittedPerOh;
                }

                if (useRegions != 0)
                {
                    nuint committedOldFree = 0;
                    *committedFree = 0;

                    for (int heap = 0; heap < heapCount; heap++)
                    {
                        byte* heapAddress = heapSource[heap];
                        byte* freeRegions = freeRegionsSource is null ?
                            heapAddress + (nint)freeRegionsOffset :
                            freeRegionsSource;
                        for (int kind = 0; kind < countFreeRegionKinds; kind++)
                        {
                            byte* freeRegionList = freeRegions + (nint)((nuint)kind * freeRegionSize);
                            HeapSegmentPrefix* segment = *(HeapSegmentPrefix**)(freeRegionList + (nint)freeRegionHeadOffset);
                            AccumulateCommittedBytes(
                                segment,
                                GcOhUnknown,
                                useRegions,
                                regionStartOffset,
                                committedFree);
                        }
                    }

                    committedOldFree += *committedFree;
                    *committedDecommit = 0;
                    for (int kind = 0; kind < countFreeRegionKinds; kind++)
                    {
                        byte* freeRegionList = globalRegionsToDecommitSource +
                            (nint)((nuint)kind * globalRegionsToDecommitOffset);
                        HeapSegmentPrefix* segment = *(HeapSegmentPrefix**)(freeRegionList + (nint)freeRegionHeadOffset);
                        AccumulateCommittedBytes(
                            segment,
                            GcOhUnknown,
                            useRegions,
                            regionStartOffset,
                            committedDecommit);
                    }

                    committedOldFree += *committedDecommit;
                    byte* globalFreeHugeRegions = globalFreeHugeRegionsSource +
                        (nint)globalFreeHugeRegionsOffset;
                    HeapSegmentPrefix* globalFreeHugeSegment =
                        *(HeapSegmentPrefix**)(globalFreeHugeRegions + (nint)freeRegionHeadOffset);
                    AccumulateCommittedBytes(
                        globalFreeHugeSegment,
                        GcOhUnknown,
                        useRegions,
                        regionStartOffset,
                        &committedOldFree);

                    newCommittedByOh[recordedFreeBucket] = committedOldFree;
                    *totalCommitted += committedOldFree;
                }
                else
                {
                    newCommittedByOh[recordedIgnoredBucket] = *committedFree = 0;
                }

                *committedBookkeeping += markArrayCommittedBytes + cardTableCommittedBytes;
                *newCurrentTotalCommittedBookkeeping = *committedBookkeeping;
                newCommittedByOh[recordedBookkeepingBucket] = *committedBookkeeping;
                *totalCommitted += *committedBookkeeping;
                *newCurrentTotalCommitted = *totalCommitted;
            }
        }

        [RuntimeExport("RhpGCHeapGetEstimatedReclaim")]
        internal static unsafe nuint RhpGCHeapGetEstimatedReclaim(
            byte* dynamicData,
            nuint desiredAllocationOffset,
            nuint newAllocationOffset,
            nuint currentSizeOffset,
            nuint survivedOffset,
            nuint fragmentationOffset)
        {
            unchecked
            {
                nuint generationAllocated = *(nuint*)(dynamicData + (nint)desiredAllocationOffset) -
                    (nuint)(*(nint*)(dynamicData + (nint)newAllocationOffset));
                nuint generationTotalSize = generationAllocated +
                    *(nuint*)(dynamicData + (nint)currentSizeOffset);
                nuint estimatedSurvived = (nuint)((float)generationTotalSize *
                    *(float*)(dynamicData + (nint)survivedOffset));
                return generationTotalSize - estimatedSurvived +
                    *(nuint*)(dynamicData + (nint)fragmentationOffset);
            }
        }

        [RuntimeExport("RhpGCHeapGetApproximateNewAllocation")]
        internal static unsafe nuint RhpGCHeapGetApproximateNewAllocation(
            byte* dynamicData,
            nuint minSizeOffset,
            nuint desiredAllocationOffset)
        {
            return ApproximateNewAllocation(dynamicData, minSizeOffset, desiredAllocationOffset);
        }

        [RuntimeExport("RhpGCHeapGetEndSpaceAfterGC")]
        internal static unsafe nuint RhpGCHeapGetEndSpaceAfterGC(
            byte* dynamicData,
            nuint minSizeOffset,
            nuint endSpaceAfterGcFl)
        {
            return EndSpaceAfterGc(dynamicData, minSizeOffset, endSpaceAfterGcFl);
        }

        [RuntimeExport("RhpGCHeapCheckAgainstHardLimit")]
        internal static uint RhpGCHeapCheckAgainstHardLimit(
            nuint spaceRequired,
            nuint heapHardLimit,
            nuint currentTotalCommitted,
            nuint numHeaps)
        {
            return CheckAgainstHardLimit(spaceRequired, heapHardLimit, currentTotalCommitted, numHeaps);
        }

        [RuntimeExport("RhpGCHeapSufficientSpaceRegionsForAllocation")]
        internal static uint RhpGCHeapSufficientSpaceRegionsForAllocation(
            nuint endSpace,
            nuint endSpaceRequired,
            nuint freeRegionsSpace,
            nuint totalCommitSpace,
            nuint heapHardLimit,
            nuint currentTotalCommitted,
            nuint numHeaps)
        {
            return SufficientSpaceRegionsForAllocation(
                endSpace,
                endSpaceRequired,
                freeRegionsSpace,
                totalCommitSpace,
                heapHardLimit,
                currentTotalCommitted,
                numHeaps);
        }

        [RuntimeExport("RhpGCHeapSufficientSpaceRegions")]
        internal static uint RhpGCHeapSufficientSpaceRegions(
            nuint endSpace,
            nuint endSpaceRequired,
            nuint freeRegionsSpace,
            nuint heapHardLimit,
            nuint currentTotalCommitted,
            nuint numHeaps)
        {
            return SufficientSpaceRegions(
                endSpace,
                endSpaceRequired,
                freeRegionsSpace,
                heapHardLimit,
                currentTotalCommitted,
                numHeaps);
        }

        [RuntimeExport("RhpGCHeapSufficientSpaceEndSeg")]
        internal static unsafe uint RhpGCHeapSufficientSpaceEndSeg(
            byte* start,
            byte* committed,
            byte* reserved,
            nuint endSpaceRequired,
            nuint heapHardLimit,
            nuint currentTotalCommitted,
            nuint numHeaps)
        {
            return SufficientSpaceEndSeg(
                start,
                committed,
                reserved,
                endSpaceRequired,
                heapHardLimit,
                currentTotalCommitted,
                numHeaps);
        }

        [RuntimeExport("RhpGCHeapEphemeralGenFit")]
        internal static unsafe uint RhpGCHeapEphemeralGenFit(
            int tuningPoint,
            uint useRegions,
            uint concurrent,
            byte* allocAllocated,
            byte* allocated,
            byte* planAllocated,
            byte* generationAllocationPointer,
            byte* ephemeralMem,
            byte* ephemeralCommitted,
            byte* ephemeralReserved,
            byte* dynamicData,
            nuint dynamicDataSize,
            nuint minSizeOffset,
            nuint desiredAllocationOffset,
            int maxGeneration,
            byte* generationPlanAllocationStart,
            byte* markStackArray,
            nuint markStackBos,
            nuint markSize,
            nuint markFirstOffset,
            nuint markLengthOffset,
            nuint gen0EndSpace,
            nuint freeRegionsSpace,
            nuint totalCommitSpace,
            nuint heapHardLimit,
            nuint currentTotalCommitted,
            nuint numHeaps,
            nuint endSpaceAfterGcFl,
            int* sufficientGen0Space)
        {
            unchecked
            {
                byte* start = null;
                if (useRegions == 0)
                {
                    if (tuningPoint is TuningDecidingCondemnedGen or TuningDecidingCompaction)
                    {
                        start = concurrent != 0 ? allocAllocated : allocated;
                    }
                    else if (tuningPoint == TuningDecidingExpansion)
                    {
                        start = planAllocated;
                    }
                    else
                    {
                        Debug.Assert(tuningPoint == TuningDecidingFullGc);
                        start = allocAllocated;
                    }

                    if (start is null)
                    {
                        Debug.Assert(tuningPoint == TuningDecidingExpansion);
                        start = generationAllocationPointer;
                        Debug.Assert(start == ephemeralMem);
                    }
                }

                if (useRegions == 0 && tuningPoint == TuningDecidingExpansion)
                {
                    Debug.Assert(useRegions == 0);
                    nuint gen0Size = ApproximateNewAllocation(
                        dynamicData,
                        minSizeOffset,
                        desiredAllocationOffset);
                    nuint ephemeralSize = gen0Size;
                    nuint generationMinimumSizes = 0;
                    for (int generation = 1; generation <= maxGeneration - 1; generation++)
                    {
                        byte* dynamicDataForGeneration = GenerationAddress(
                            dynamicData,
                            dynamicDataSize,
                            generation);
                        generationMinimumSizes += 2 *
                            *(nuint*)(dynamicDataForGeneration + (nint)minSizeOffset);
                    }

                    ephemeralSize += generationMinimumSizes;
                    if ((nuint)(ephemeralReserved - start) > ephemeralSize)
                    {
                        return 1;
                    }

                    nuint room = AlignLowerGoodSizeAllocation((nuint)(ephemeralReserved - start));
                    nuint endSegment = room;
                    nuint largestAllocation = endSpaceAfterGcFl;
                    bool largeChunkFound = false;
                    nuint bos = 0;
                    byte* gen0Start = generationPlanAllocationStart;
                    if (gen0Start is null)
                    {
                        return 0;
                    }

                    while (bos < markStackBos && !(room >= gen0Size && largeChunkFound))
                    {
                        byte* mark = markStackArray + (nint)(bos * markSize);
                        byte* plug = *(byte**)(mark + (nint)markFirstOffset);
                        if (plug >= ephemeralMem && plug < ephemeralReserved)
                        {
                            if (plug >= gen0Start)
                            {
                                nuint chunk = AlignLowerGoodSizeAllocation(
                                    *(nuint*)(mark + (nint)markLengthOffset));
                                room += chunk;
                                if (!largeChunkFound)
                                {
                                    largeChunkFound = chunk >= largestAllocation;
                                }
                            }
                        }

                        bos++;
                    }

                    if (room >= gen0Size)
                    {
                        if (largeChunkFound)
                        {
                            *sufficientGen0Space = 1;
                            return 1;
                        }

                        if (endSegment >= EndSpaceAfterGc(
                            dynamicData,
                            minSizeOffset,
                            endSpaceAfterGcFl))
                        {
                            return 1;
                        }
                    }

                    return 0;
                }

                nuint endSpace;
                if (tuningPoint is TuningDecidingCondemnedGen or TuningDecidingFullGc)
                {
                    nuint minimumEndSpace = 2 *
                        *(nuint*)(dynamicData + (nint)minSizeOffset);
                    nuint endSpaceAfterGc = EndSpaceAfterGc(
                        dynamicData,
                        minSizeOffset,
                        endSpaceAfterGcFl);
                    endSpace = minimumEndSpace > endSpaceAfterGc ?
                        minimumEndSpace :
                        endSpaceAfterGc;
                }
                else
                {
                    Debug.Assert(tuningPoint == TuningDecidingCompaction);
                    endSpace = ApproximateNewAllocation(
                        dynamicData,
                        minSizeOffset,
                        desiredAllocationOffset);
                }

                if (useRegions != 0)
                {
                    return SufficientSpaceRegions(
                        gen0EndSpace,
                        endSpace,
                        freeRegionsSpace,
                        heapHardLimit,
                        currentTotalCommitted,
                        numHeaps);
                }

                return SufficientSpaceEndSeg(
                    start,
                    ephemeralCommitted,
                    ephemeralReserved,
                    endSpace,
                    heapHardLimit,
                    currentTotalCommitted,
                    numHeaps);
            }
        }

        [RuntimeExport("RhpGCHeapApproxTotalBytesInUse")]
        internal static unsafe nuint RhpGCHeapApproxTotalBytesInUse(
            uint smallHeapOnly,
            byte** currentAllocAllocatedLocation,
            HeapSegmentPrefix** ephemeralHeapSegmentLocation,
            byte* generationData,
            nuint generationSize,
            nuint generationStartSegmentOffset,
            nuint generationAllocationStartOffset,
            nuint generationFreeListSpaceOffset,
            nuint generationFreeObjectSpaceOffset,
            nuint* backgroundSohSizeEndMark,
            int* currentGcState,
            int planningState,
            uint backgroundGcEnabled,
            int maxGeneration,
            int uohStartGeneration,
            int totalGenerationCount,
            uint useRegions,
            nuint alignedMinObjectSize)
        {
            nuint totalSize = 0;

            byte* generationZero = generationData;
            nuint generationZeroFragmentation =
                *(nuint*)(generationZero + (nint)generationFreeListSpaceOffset) +
                *(nuint*)(generationZero + (nint)generationFreeObjectSpaceOffset);
            nuint generationZeroSize = 0;
            byte* currentAllocAllocated = *currentAllocAllocatedLocation;
            if (useRegions != 0)
            {
                HeapSegmentPrefix* generationZeroSegment =
                    *(HeapSegmentPrefix**)(generationZero + (nint)generationStartSegmentOffset);
                while (generationZeroSegment is not null)
                {
                    byte* end = InRangeForSegment(currentAllocAllocated, generationZeroSegment) ?
                        currentAllocAllocated :
                        generationZeroSegment->Allocated;
                    generationZeroSize += (nuint)(end - generationZeroSegment->Mem);

                    generationZeroSegment = generationZeroSegment->Next;
                }
            }
            else
            {
                HeapSegmentPrefix* ephemeralHeapSegment = *ephemeralHeapSegmentLocation;
                generationZeroSize = (nuint)(currentAllocAllocated - ephemeralHeapSegment->Mem);
            }

            totalSize = (generationZeroSize > generationZeroFragmentation) ?
                (generationZeroSize - generationZeroFragmentation) :
                0;

            int stopGenerationIndex = maxGeneration;
            if ((backgroundGcEnabled != 0) && (ReadVolatile(currentGcState) == planningState))
            {
                byte* oldestGeneration = GenerationAddress(generationData, generationSize, maxGeneration);
                totalSize = *backgroundSohSizeEndMark -
                    *(nuint*)(oldestGeneration + (nint)generationFreeListSpaceOffset) -
                    *(nuint*)(oldestGeneration + (nint)generationFreeObjectSpaceOffset);
                stopGenerationIndex--;
            }

            for (int i = maxGeneration - 1; i <= stopGenerationIndex; i++)
            {
                byte* generation = GenerationAddress(generationData, generationSize, i);
                totalSize += GenerationSize(
                    i,
                    generationData,
                    generationSize,
                    ephemeralHeapSegmentLocation,
                    alignedMinObjectSize,
                    useRegions,
                    generationStartSegmentOffset,
                    generationAllocationStartOffset) -
                    *(nuint*)(generation + (nint)generationFreeListSpaceOffset) -
                    *(nuint*)(generation + (nint)generationFreeObjectSpaceOffset);
            }

            if (smallHeapOnly == 0)
            {
                for (int i = uohStartGeneration; i < totalGenerationCount; i++)
                {
                    byte* generation = GenerationAddress(generationData, generationSize, i);
                    totalSize += GenerationSize(
                        i,
                        generationData,
                        generationSize,
                        ephemeralHeapSegmentLocation,
                        alignedMinObjectSize,
                        useRegions,
                        generationStartSegmentOffset,
                        generationAllocationStartOffset) -
                        *(nuint*)(generation + (nint)generationFreeListSpaceOffset) -
                        *(nuint*)(generation + (nint)generationFreeObjectSpaceOffset);
                }
            }

            return totalSize;
        }

        [RuntimeExport("RhpGCHeapGetValidSegmentSize")]
        internal static nuint RhpGCHeapGetValidSegmentSize(uint largeSegment, nuint largeSegmentSize, nuint smallSegmentSize)
        {
            return largeSegment != 0 ? largeSegmentSize : smallSegmentSize;
        }

        [RuntimeExport("RhpGCHeapSetSuspensionPending")]
        internal static unsafe void RhpGCHeapSetSuspensionPending(int* suspensionPendingCount, uint suspensionPending)
        {
            if (suspensionPending != 0)
            {
                Interlocked.Increment(ref *suspensionPendingCount);
            }
            else
            {
                Interlocked.Decrement(ref *suspensionPendingCount);
            }
        }

        [RuntimeExport("RhpGCHeapGetLastGCPercentTimeInGC")]
        internal static int RhpGCHeapGetLastGCPercentTimeInGC(uint percentTimeInGC)
        {
            return (int)percentTimeInGC;
        }

        [RuntimeExport("RhpGCHeapGetLastGCGenerationSize")]
        internal static unsafe nuint RhpGCHeapGetLastGCGenerationSize(nuint* generationSizes, int generation)
        {
            return generationSizes[generation];
        }

        [RuntimeExport("RhpGCHeapGetCurrentObjSize")]
        internal static nuint RhpGCHeapGetCurrentObjSize(nuint totalSurvivedSize, nuint totalAllocatedSize)
        {
            return totalSurvivedSize + totalAllocatedSize;
        }

        [RuntimeExport("RhpGCHeapGetLastGCStartTime")]
        internal static nuint RhpGCHeapGetLastGCStartTime(ulong timeClock)
        {
            return (nuint)(timeClock / 1000);
        }

        [RuntimeExport("RhpGCHeapGetLastGCDuration")]
        internal static nuint RhpGCHeapGetLastGCDuration(nuint gcElapsedTime)
        {
            return (nuint)(gcElapsedTime / 1000);
        }

        [RuntimeExport("RhpGCHeapGetNow")]
        internal static nuint RhpGCHeapGetNow(ulong highPrecisionTimeStamp)
        {
            return (nuint)(highPrecisionTimeStamp / 1000);
        }

        [RuntimeExport("RhpGCHeapGetGenerationBudget")]
        internal static unsafe ulong RhpGCHeapGetGenerationBudget(
            byte** heapSource,
            int heapCount,
            nuint dynamicDataTableOffset,
            nuint dynamicDataSize,
            nuint desiredAllocationOffset,
            int generation)
        {
            ulong budget = 0;
            for (int i = 0; i < heapCount; i++)
            {
                byte* dynamicData = (byte*)heapSource[i] + (nint)dynamicDataTableOffset;
                dynamicData += (nint)((nuint)generation * dynamicDataSize);
                budget += (ulong)(*(nuint*)(dynamicData + (nint)desiredAllocationOffset));
            }

            return budget;
        }

        [RuntimeExport("RhpGCHeapDesiredNewAllocation")]
        internal static unsafe nuint RhpGCHeapDesiredNewAllocation(
            byte* dynamicData,
            byte* gcDataPerHeap,
            int generationNumber,
            int pass,
            int maxGeneration,
            nuint outputSize,
            nuint freeListSpace,
            uint dynamicAdaptationMode,
            int* gen0ReductionCount,
            int conserveMemSetting,
            uint bgcFlTuningTriggered,
            ulong availablePhysical,
            byte* maxGenerationDynamicData,
            nuint dynamicDataGcNewAllocationOffset,
            nuint dynamicDataSurvOffset,
            nuint dynamicDataDesiredAllocationOffset,
            nuint dynamicDataBeginDataSizeOffset,
            nuint dynamicDataCurrentSizeOffset,
            nuint dynamicDataFragmentationOffset,
            nuint dynamicDataTimeClockOffset,
            nuint dynamicDataPreviousTimeClockOffset,
            nuint dynamicDataSDataOffset,
            nuint dynamicDataMinSizeOffset,
            nuint staticDataLimitOffset,
            nuint staticDataMaxLimitOffset,
            nuint staticDataMaxSizeOffset,
            nuint historyGenerationDataOffset,
            nuint historyGenerationDataSize,
            nuint historyNewAllocationOffset,
            nuint alignmentSmall,
            nuint alignmentLarge)
        {
            byte* historyGenerationData = gcDataPerHeap +
                (nint)historyGenerationDataOffset +
                (nint)((nuint)generationNumber * historyGenerationDataSize);

            nuint beginDataSize = *(nuint*)(dynamicData + (nint)dynamicDataBeginDataSizeOffset);
            if (beginDataSize == 0)
            {
                nuint initialAllocation = *(nuint*)(dynamicData + (nint)dynamicDataMinSizeOffset);
                *(nuint*)(historyGenerationData + (nint)historyNewAllocationOffset) = initialAllocation;
                return initialAllocation;
            }

            nuint previousDesiredAllocation = *(nuint*)(dynamicData + (nint)dynamicDataDesiredAllocationOffset);
            nuint currentSize = *(nuint*)(dynamicData + (nint)dynamicDataCurrentSizeOffset);
            nuint minGcSize = *(nuint*)(dynamicData + (nint)dynamicDataMinSizeOffset);
            byte* staticData = *(byte**)(dynamicData + (nint)dynamicDataSDataOffset);
            float maxLimit = *(float*)(staticData + (nint)staticDataMaxLimitOffset);
            float limit = *(float*)(staticData + (nint)staticDataLimitOffset);
            nuint maxSize = *(nuint*)(staticData + (nint)staticDataMaxSizeOffset);
            float cst;
            float f = 0;
            nuint newAllocation;
            ulong timeSincePreviousCollection = *(ulong*)(dynamicData + (nint)dynamicDataTimeClockOffset) -
                *(ulong*)(dynamicData + (nint)dynamicDataPreviousTimeClockOffset);
            float timeSincePreviousCollectionSecs = (float)timeSincePreviousCollection * 1e-6f;
            float allocationFraction = (float)(
                previousDesiredAllocation -
                unchecked((nuint)(*(nint*)(dynamicData + (nint)dynamicDataGcNewAllocationOffset)))) /
                (float)previousDesiredAllocation;

            if (generationNumber >= maxGeneration)
            {
                nuint newSize;
                cst = (float)outputSize / (float)beginDataSize;
                if (cst > 1.0f)
                {
                    cst = 1.0f;
                }

                f = SurvToGrowth(cst, limit, maxLimit);
                if (conserveMemSetting != 0)
                {
                    float fConserve = ((10.0f / conserveMemSetting) - 1) * 0.5f + 1.0f;
                    if (fConserve < f)
                    {
                        f = fConserve;
                    }
                }

                nuint maxGrowthSize = (nuint)(maxSize / f);
                if (currentSize >= maxGrowthSize)
                {
                    newSize = maxSize;
                }
                else
                {
                    nuint growthSize = (nuint)(f * (float)currentSize);
                    if (growthSize < minGcSize)
                    {
                        growthSize = minGcSize;
                    }

                    newSize = growthSize < maxSize ? growthSize : maxSize;
                }

                if (generationNumber == maxGeneration)
                {
                    newAllocation = unchecked(newSize - currentSize);
                    if (newAllocation < minGcSize)
                    {
                        newAllocation = minGcSize;
                    }

                    newAllocation = LinearAllocationModel(
                        allocationFraction,
                        newAllocation,
                        previousDesiredAllocation,
                        timeSincePreviousCollectionSecs);

                    if (bgcFlTuningTriggered == 0 &&
                        conserveMemSetting == 0 &&
                        *(nuint*)(dynamicData + (nint)dynamicDataFragmentationOffset) >
                            (nuint)((f - 1) * (float)currentSize))
                    {
                        float denominator = (float)currentSize +
                            2 * (float)(*(nuint*)(dynamicData + (nint)dynamicDataFragmentationOffset));
                        nuint newAllocation1 = (nuint)((float)newAllocation * (float)currentSize / denominator);
                        if (newAllocation1 < minGcSize)
                        {
                            newAllocation1 = minGcSize;
                        }

                        newAllocation = newAllocation1;
                    }
                }
                else
                {
                    if (availablePhysical > 1024 * 1024)
                    {
                        availablePhysical -= 1024 * 1024;
                    }

                    ulong availableFree = availablePhysical + (ulong)freeListSpace;
                    if (availableFree > ~(nuint)0)
                    {
                        availableFree = ~(nuint)0;
                    }

                    nuint maxGenerationDesiredAllocation = *(nuint*)(
                        maxGenerationDynamicData + (nint)dynamicDataDesiredAllocationOffset);
                    nuint generationGrowth = unchecked(newSize - currentSize);
                    if (generationGrowth < maxGenerationDesiredAllocation)
                    {
                        generationGrowth = maxGenerationDesiredAllocation;
                    }

                    nuint availableAllocation = (nuint)availableFree < generationGrowth ?
                        (nuint)availableFree :
                        generationGrowth;
                    nuint minimumAllocation = currentSize / 4;
                    if (minimumAllocation < minGcSize)
                    {
                        minimumAllocation = minGcSize;
                    }

                    newAllocation = availableAllocation > minimumAllocation ?
                        availableAllocation :
                        minimumAllocation;
                    newAllocation = LinearAllocationModel(
                        allocationFraction,
                        newAllocation,
                        previousDesiredAllocation,
                        timeSincePreviousCollectionSecs);
                }
            }
            else
            {
                nuint survivors = outputSize;
                cst = (float)survivors / (float)beginDataSize;
                f = SurvToGrowth(cst, limit, maxLimit);
                nuint growthSize = (nuint)(f * (float)survivors);
                if (growthSize < minGcSize)
                {
                    growthSize = minGcSize;
                }

                newAllocation = growthSize < maxSize ? growthSize : maxSize;
                newAllocation = LinearAllocationModel(
                    allocationFraction,
                    newAllocation,
                    previousDesiredAllocation,
                    timeSincePreviousCollectionSecs);

                if (dynamicAdaptationMode != 1 && generationNumber == 0)
                {
                    if (pass == 0)
                    {
                        if (freeListSpace > minGcSize)
                        {
                            *gen0ReductionCount = 2;
                        }
                        else if (*gen0ReductionCount > 0)
                        {
                            (*gen0ReductionCount)--;
                        }
                    }

                    if (*gen0ReductionCount > 0)
                    {
                        nuint reducedMaximum = maxSize / 3;
                        if (reducedMaximum < minGcSize)
                        {
                            reducedMaximum = minGcSize;
                        }

                        if (newAllocation > reducedMaximum)
                        {
                            newAllocation = reducedMaximum;
                        }
                    }
                }
            }

            nuint newAllocationRet = Align(newAllocation, generationNumber <= maxGeneration ? alignmentSmall : alignmentLarge);
            *(nuint*)(historyGenerationData + (nint)historyNewAllocationOffset) = newAllocationRet;
            *(float*)(dynamicData + (nint)dynamicDataSurvOffset) = cst;
            return newAllocationRet;
        }

        [RuntimeExport("RhpGCHeapJoinedYoungestDesired")]
        internal static nuint RhpGCHeapJoinedYoungestDesired(
            nuint newAllocation,
            uint entryMemoryLoad,
            uint memoryLoad,
            uint maxAllowedMemoryLoad,
            ulong memoryOnePercent,
            nuint minimumYoungestDesired,
            nuint youngestDesiredThreshold,
            uint heapCount,
            nuint maxNewAllocation,
            nuint alignmentSmall)
        {
            nuint finalNewAllocation = newAllocation;
            if (newAllocation > minimumYoungestDesired)
            {
                nuint totalNewAllocation = unchecked(newAllocation * heapCount);
                nuint totalMinAllocation = unchecked(minimumYoungestDesired * heapCount);
                nuint largestMinimum = youngestDesiredThreshold > totalMinAllocation ?
                    youngestDesiredThreshold :
                    totalMinAllocation;
                if (entryMemoryLoad >= maxAllowedMemoryLoad || totalNewAllocation > largestMinimum)
                {
                    nuint finalTotal;
                    if (memoryLoad < maxAllowedMemoryLoad)
                    {
                        nuint remainMemoryLoad = unchecked(
                            (nuint)(maxAllowedMemoryLoad - memoryLoad) * (nuint)memoryOnePercent);
                        finalTotal = totalNewAllocation < remainMemoryLoad ? totalNewAllocation : remainMemoryLoad;
                    }
                    else
                    {
                        nuint totalMaxAllocation = (nuint)memoryOnePercent > totalMinAllocation ?
                            (nuint)memoryOnePercent :
                            totalMinAllocation;
                        finalTotal = totalNewAllocation < totalMaxAllocation ? totalNewAllocation : totalMaxAllocation;
                    }

                    nuint finalPerHeap = Align(finalTotal / heapCount, alignmentSmall);
                    finalNewAllocation = finalPerHeap < maxNewAllocation ? finalPerHeap : maxNewAllocation;
                }
            }

            return finalNewAllocation;
        }

        [RuntimeExport("RhpGCHeapTrimYoungestDesiredLowMemory")]
        internal static unsafe void RhpGCHeapTrimYoungestDesiredLowMemory(
            byte* dynamicData,
            nuint desiredAllocationOffset,
            nuint minSizeOffset,
            nuint committedMemory,
            long keepPercent,
            nuint alignmentSmall)
        {
            nuint candidate = Align((nuint)((double)committedMemory / 100.0 * keepPercent), alignmentSmall);
            nuint minSize = *(nuint*)(dynamicData + (nint)minSizeOffset);
            if (candidate < minSize)
            {
                candidate = minSize;
            }

            nuint current = *(nuint*)(dynamicData + (nint)desiredAllocationOffset);
            *(nuint*)(dynamicData + (nint)desiredAllocationOffset) = current < candidate ? current : candidate;
        }

        [RuntimeExport("RhpGCHeapEstimateGenerationGrowth")]
        internal static unsafe nint RhpGCHeapEstimateGenerationGrowth(
            byte* dynamicData,
            byte* generation,
            uint useRegions,
            nuint dynamicDataNewAllocationOffset,
            nuint generationStartSegmentOffset,
            nuint generationFreeListSpaceOffset,
            nuint segmentAllocatedOffset,
            nuint segmentReservedOffset,
            nuint segmentMemOffset,
            nuint segmentNextOffset)
        {
            nint newAllocation = *(nint*)(dynamicData + (nint)dynamicDataNewAllocationOffset);
            nint freeListSpace = (nint)(*(nuint*)(generation + (nint)generationFreeListSpaceOffset));
            if (useRegions == 0)
            {
                return newAllocation - freeListSpace / 2;
            }

            nint reservedNotInUse = 0;
            nint allocated = 0;
            HeapSegmentPrefix* region = HeapSegmentReadWrite(
                *(HeapSegmentPrefix**)(generation + (nint)generationStartSegmentOffset));
            while (region is not null)
            {
                allocated += (nint)(SegmentField(region, segmentAllocatedOffset) -
                    SegmentField(region, segmentMemOffset));
                reservedNotInUse += (nint)(SegmentField(region, segmentReservedOffset) -
                    SegmentField(region, segmentAllocatedOffset));
                region = *(HeapSegmentPrefix**)((byte*)region + (nint)segmentNextOffset);
            }

            double freeListFraction = allocated == 0 ? 0.0 : (double)freeListSpace / allocated;
            nint usableFreeSpace = (nint)(freeListFraction * freeListSpace);
            return newAllocation - usableFreeSpace - reservedNotInUse;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe byte* CondemnDynamicData(GenerationToCondemnInput* input, int generation)
        {
            return input->DynamicData + (nint)((nuint)generation * input->DynamicDataSize);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe bool CondemnNewAllocation(GenerationToCondemnInput* input, int generation)
        {
            return *(nint*)(CondemnDynamicData(input, generation) + (nint)input->NewAllocationOffset) <= 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe uint CondemnHighFrag(GenerationToCondemnInput* input, int generation)
        {
            return generation switch
            {
                0 => input->HighFrag0,
                1 => input->HighFrag1,
                2 => input->HighFrag2,
                3 => input->HighFrag3,
                _ => input->HighFrag4
            };
        }

        private const int CondemnGenInitial = 0;
        private const int CondemnGenFinalPerHeap = 1;
        private const int CondemnGenAllocBudget = 2;
        private const int CondemnGenTimeTuning = 3;
        private const int CondemnConditionInducedFullGc = 0;
        private const int CondemnConditionExpandFullGc = 1;
        private const int CondemnConditionLowEphemeral = 4;
        private const int CondemnConditionLowCard = 5;
        private const int CondemnConditionEphemeralHighFrag = 6;
        private const int CondemnConditionMaxHighFrag = 7;
        private const int CondemnConditionMaxHighFragEphemeral = 8;
        private const int CondemnConditionMaxHighFragMemory = 9;
        private const int CondemnConditionMaxHighFragVeryHighMemory = 10;
        private const int CondemnConditionMaxGen1 = 11;
        private const int CondemnConditionBeforeOom = 12;
        private const int CondemnConditionGen2TooSmall = 13;
        private const int CondemnConditionInducedNoForce = 14;
        private const int CondemnConditionAlmostMaxAllocation = 16;

        private const int CondemnPauseLowLatency = 2;
        private const int CondemnPauseSustainedLowLatency = 3;
        private const int CondemnReasonInduced = 1;
        private const int CondemnReasonLowMemory = 2;
        private const int CondemnReasonAllocLoh = 4;
        private const int CondemnReasonOutOfSpaceLoh = 6;
        private const int CondemnReasonInducedNoForce = 7;
        private const int CondemnReasonLowMemoryBlocking = 9;
        private const int CondemnReasonInducedCompacting = 10;
        private const int CondemnReasonLowMemoryHost = 11;
        private const int CondemnReasonLowMemoryHostBlocking = 13;
        private const int CondemnReasonInducedAggressive = 17;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint CondemnMinReclaimFragmentationThreshold(
            GenerationToCondemnInput* input,
            uint entryMemoryLoad)
        {
            uint memoryDifference = entryMemoryLoad - input->HighMemoryLoadThreshold;
            uint availableThreshold = unchecked(
                (500U - memoryDifference * 40U) * 1024U * 1024U / input->NumHeaps);
            nuint tenPercentSize = (nuint)((float)input->MaxGenerationSize * 0.10);
            ulong threePercentMemory = input->MemoryOnePercent * 3 / input->NumHeaps;
            ulong minimumThreshold = availableThreshold < tenPercentSize ?
                availableThreshold :
                (ulong)tenPercentSize;

            return (nuint)(minimumThreshold < threePercentMemory ?
                minimumThreshold :
                threePercentMemory);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint CondemnMinHighFragmentationThreshold(
            GenerationToCondemnInput* input)
        {
            nuint availableMemory = input->AvailablePhysical < 256 * 1024 * 1024 ?
                (nuint)input->AvailablePhysical :
                256 * 1024 * 1024;

            return availableMemory / input->NumHeaps;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void CondemnSetGeneration(ref uint reasons, int reason, int generation)
        {
            reasons |= unchecked((uint)generation << (reason * 2));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static void CondemnSetCondition(ref uint reasons, int condition)
        {
            reasons |= 1U << condition;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool CondemnIsInduced(int reason)
        {
            return reason is CondemnReasonInduced or
                CondemnReasonLowMemory or
                CondemnReasonInducedNoForce or
                CondemnReasonLowMemoryBlocking or
                CondemnReasonInducedCompacting or
                CondemnReasonLowMemoryHost or
                CondemnReasonLowMemoryHostBlocking or
                CondemnReasonInducedAggressive;
        }

        [RuntimeExport("RhpGCHeapGenerationToCondemn")]
        internal static unsafe void RhpGCHeapGenerationToCondemn(
            GenerationToCondemnInput* input,
            GenerationToCondemnOutput* output)
        {
            int n = input->NInitial;
            int nAlloc = n;
            int tempGeneration = n;
            bool lowEphemeralSpace = false;
            bool highFragmentation = false;
            bool veryHighMemoryLoad = false;
            bool highMemoryLoad = false;
            bool evaluateElevation = true;
            bool checkMemory = false;
            uint reasonsGen = 0;
            uint reasonsCondition = 0;
            output->BlockingCollection = 0;
            output->ElevationRequested = 0;
            output->Promotion = input->Promotion;
            output->EntryMemoryLoad = input->EntryMemoryLoad;
            output->EntryAvailablePhysical = input->EntryAvailablePhysical;

            unchecked
            {
                if (input->CheckOnly == 0)
                {
                    CondemnSetGeneration(ref reasonsGen, CondemnGenInitial, n);

                    if (input->CheckMaxGenerationAllocation != 0)
                    {
                        for (int i = input->UohStartGeneration; i < input->TotalGenerationCount; i++)
                        {
                            if (CondemnNewAllocation(input, i))
                            {
                                n = input->MaxGeneration;
                                CondemnSetGeneration(ref reasonsGen, CondemnGenAllocBudget, n);
                                break;
                            }
                        }
                    }

                    for (int i = n + 1;
                         i <= (input->CheckMaxGenerationAllocation != 0 ?
                             input->MaxGeneration :
                             input->MaxGeneration - 1);
                         i++)
                    {
                        if (CondemnNewAllocation(input, i))
                        {
                            n = i;
                        }
                        else
                        {
                            break;
                        }
                    }
                }

                if (n > tempGeneration)
                {
                    CondemnSetGeneration(ref reasonsGen, CondemnGenAllocBudget, n);
                }

                nAlloc = n;
                if (input->TimeTuningGeneration > n)
                {
                    tempGeneration = n;
                    n = input->TimeTuningGeneration;
                    CondemnSetGeneration(ref reasonsGen, CondemnGenTimeTuning, n);
                }

                if (n < input->MaxGeneration - 1 &&
                    input->GenerationSkipRatio < input->GenerationSkipRatioThreshold)
                {
                    n = input->MaxGeneration - 1;
                    output->Promotion = 1;
                    CondemnSetCondition(ref reasonsCondition, CondemnConditionLowCard);
                }

                bool lowEphemeral = input->CheckOnly != 0 ?
                    input->LowEphemeralFullFit == 0 :
                    input->LowEphemeralCondemnedFit == 0;
                if (lowEphemeral)
                {
                    lowEphemeralSpace = true;
                    n = n > input->MaxGeneration - 1 ? n : input->MaxGeneration - 1;
                    CondemnSetCondition(ref reasonsCondition, CondemnConditionLowEphemeral);
                    if (input->ProvisionalModeTriggered == 0 &&
                        (input->BackgroundGc == 0 ||
                         input->GcCanUseConcurrent == 0 ||
                         input->MaxGenerationFreeListSpace == 0) &&
                        input->HighFragElevated != 0)
                    {
                        highFragmentation = true;
                        CondemnSetCondition(ref reasonsCondition, CondemnConditionMaxHighFragEphemeral);
                    }
                }

                tempGeneration = n;
                for (int i = n + 1; i < input->MaxGeneration; i++)
                {
                    if (CondemnHighFrag(input, i) != 0)
                    {
                        n = i;
                    }
                    else
                    {
                        break;
                    }
                }

                if (lowEphemeralSpace)
                {
                    output->Promotion = 1;
                }

                if (n > tempGeneration)
                {
                    CondemnSetCondition(ref reasonsCondition, CondemnConditionEphemeralHighFrag);
                }

                if (input->CheckOnly == 0 &&
                    input->PauseMode == CondemnPauseLowLatency &&
                    !CondemnIsInduced(input->Reason))
                {
                    n = n < input->MaxGeneration - 1 ? n : input->MaxGeneration - 1;
                    evaluateElevation = false;
                    goto exit;
                }

                checkMemory = input->CheckOnly != 0 ?
                    n >= 0 :
                    n >= 1 || input->LowMemoryDetected != 0;
                if (checkMemory)
                {
                    output->EntryAvailablePhysical = input->AvailablePhysical;
                    output->EntryMemoryLoad = input->MemoryLoad;
                    if (input->MemoryLoad >= input->HighMemoryLoadThreshold ||
                        input->LowMemoryDetected != 0)
                    {
                        highMemoryLoad = true;
                        if (input->MemoryLoad >= input->VeryHighMemoryLoadThreshold ||
                            input->LowMemoryDetected != 0)
                        {
                            if (!highFragmentation)
                            {
                                byte* dynamicData = CondemnDynamicData(input, input->MaxGeneration);
                                nuint generationAllocated = *(nuint*)(dynamicData +
                                    (nint)input->DesiredAllocationOffset) -
                                    (nuint)(*(nint*)(dynamicData + (nint)input->NewAllocationOffset));
                                nuint generationTotalSize = generationAllocated +
                                    *(nuint*)(dynamicData + (nint)input->CurrentSizeOffset);
                                nuint estimatedSurvived = (nuint)((float)generationTotalSize *
                                    *(float*)(dynamicData + (nint)input->SurvOffset));
                                nuint estimatedReclaim = generationTotalSize - estimatedSurvived +
                                    *(nuint*)(dynamicData + (nint)input->FragmentationOffset);
                                nuint minimumThreshold =
                                    CondemnMinReclaimFragmentationThreshold(
                                        input,
                                        input->CheckOnly != 0 ?
                                            input->EntryMemoryLoad :
                                            output->EntryMemoryLoad);
                                highFragmentation = estimatedReclaim >= minimumThreshold;
                            }

                            veryHighMemoryLoad = true;
                        }
                        else if (!highFragmentation)
                        {
                            byte* dynamicData = CondemnDynamicData(input, input->MaxGeneration);
                            nuint currentSize = *(nuint*)(dynamicData + (nint)input->CurrentSizeOffset);
                            nuint fragmentation = *(nuint*)(dynamicData + (nint)input->FragmentationOffset);
                            float fragmentationRatio = currentSize == 0 ?
                                1.0f :
                                (fragmentation == 0 || fragmentation + currentSize == 0 ?
                                    0.0f :
                                    (float)fragmentation / (float)(fragmentation + currentSize));
                            nuint estimatedFragmentation = fragmentation +
                                (nuint)((*(nuint*)(dynamicData + (nint)input->DesiredAllocationOffset) -
                                    (nuint)(*(nint*)(dynamicData + (nint)input->NewAllocationOffset))) *
                                    fragmentationRatio);
                            nuint minimumThreshold =
                                CondemnMinHighFragmentationThreshold(input);
                            highFragmentation = estimatedFragmentation >= minimumThreshold;
                        }

                        if (highFragmentation)
                        {
                            if (highMemoryLoad)
                            {
                                CondemnSetCondition(ref reasonsCondition, CondemnConditionMaxHighFragMemory);
                            }
                            else if (veryHighMemoryLoad)
                            {
                                CondemnSetCondition(ref reasonsCondition, CondemnConditionMaxHighFragVeryHighMemory);
                            }
                        }
                    }
                }

                if (input->ShouldExpandInFullGc != 0)
                {
                    output->BlockingCollection = 1;
                    evaluateElevation = false;
                    n = input->MaxGeneration;
                    CondemnSetCondition(ref reasonsCondition, CondemnConditionExpandFullGc);
                }

                if (input->LastGcBeforeOom != 0)
                {
                    n = input->MaxGeneration;
                    output->BlockingCollection = 1;
                    if (input->Reason is CondemnReasonOutOfSpaceLoh or CondemnReasonAllocLoh)
                    {
                        evaluateElevation = false;
                    }

                    CondemnSetCondition(ref reasonsCondition, CondemnConditionBeforeOom);
                }

                if (input->CheckOnly == 0)
                {
                    if (input->NInitial == input->MaxGeneration &&
                        (input->Reason is CondemnReasonInduced or
                            CondemnReasonLowMemoryBlocking or
                            CondemnReasonInducedCompacting or
                            CondemnReasonInducedAggressive or
                            CondemnReasonLowMemoryHostBlocking) &&
                        (input->StressInduced == 0))
                    {
                        output->BlockingCollection = 1;
                        CondemnSetCondition(ref reasonsCondition, CondemnConditionInducedFullGc);
                        evaluateElevation = false;
                    }

                    if (input->Reason == CondemnReasonInducedNoForce)
                    {
                        CondemnSetCondition(ref reasonsCondition, CondemnConditionInducedNoForce);
                        evaluateElevation = false;
                    }
                }

                if (input->ProvisionalModeTriggered == 0 &&
                    evaluateElevation &&
                    (lowEphemeralSpace || highMemoryLoad || veryHighMemoryLoad))
                {
                    output->ElevationRequested = 1;
                    if (input->Host64Bit != 0 && (highMemoryLoad || veryHighMemoryLoad))
                    {
                        byte* dynamicData = CondemnDynamicData(input, input->MaxGeneration);
                        if (((float)*(nint*)(dynamicData + (nint)input->NewAllocationOffset) /
                            (float)*(nuint*)(dynamicData + (nint)input->DesiredAllocationOffset)) < 0.9)
                        {
                            n = input->MaxGeneration;
                            CondemnSetCondition(ref reasonsCondition, CondemnConditionAlmostMaxAllocation);
                        }
                    }

                    if (highFragmentation)
                    {
                        n = input->MaxGeneration;
                        if (input->BackgroundGc != 0)
                        {
                            if (highMemoryLoad || veryHighMemoryLoad)
                            {
                                output->BlockingCollection = 1;
                            }
                        }
                        else if (veryHighMemoryLoad)
                        {
                            output->BlockingCollection = 1;
                        }
                    }
                    else
                    {
                        n = n > input->MaxGeneration - 1 ? n : input->MaxGeneration - 1;
                    }
                }

                if (input->ProvisionalModeTriggered == 0 &&
                    n == input->MaxGeneration - 1 &&
                    nAlloc < input->MaxGeneration - 1 &&
                    input->BgcFlTuningEnabled == 0 &&
                    CondemnNewAllocation(input, input->MaxGeneration))
                {
                    CondemnSetCondition(ref reasonsCondition, CondemnConditionMaxGen1);
                    n = input->MaxGeneration;
                }

                if (input->ProvisionalModeTriggered == 0 &&
                    input->BgcFlTuningEnabled == 0 &&
                    n == input->MaxGeneration &&
                    CondemnHighFrag(input, n) != 0)
                {
                    CondemnSetCondition(ref reasonsCondition, CondemnConditionMaxHighFrag);
                    if (input->PauseMode != CondemnPauseSustainedLowLatency)
                    {
                        output->BlockingCollection = 1;
                    }
                }

                if (input->BackgroundGc != 0 &&
                    n == input->MaxGeneration &&
                    output->BlockingCollection == 0 &&
                    input->HeapIndex == 0 &&
                    input->BgcHeapTooSmall != 0)
                {
                    if (input->StressInduced == 0)
                    {
                        output->BlockingCollection = 1;
                    }

                    CondemnSetCondition(ref reasonsCondition, CondemnConditionGen2TooSmall);
                }

            exit:
                output->CheckMemory = checkMemory ? 1U : 0U;
                output->Generation = n;
                output->ReasonsGen = reasonsGen;
                output->ReasonsCondition = reasonsCondition;
            }
        }

        [RuntimeExport("RhpGCHeapUpdatePostGCGenerationStats")]
        internal static unsafe void RhpGCHeapUpdatePostGCGenerationStats(
            byte** heapSource,
            int heapCount,
            byte* generationSource,
            byte* dynamicDataSource,
            byte* ephemeralHeapSegmentLocationSource,
            nuint generationTableOffset,
            nuint generationSize,
            nuint generationStartSegmentOffset,
            nuint generationAllocationStartOffset,
            nuint ephemeralHeapSegmentOffset,
            nuint alignedMinObjectSize,
            nuint dynamicDataTableOffset,
            nuint dynamicDataSize,
            nuint promotedSizeOffset,
            nuint freachPreviousPromotionOffset,
            int condemnedGeneration,
            int maxGeneration,
            int lohGeneration,
            int totalGenerationCount,
            uint useRegions,
            nuint* generationSizes,
            nuint* generationPromotedSizes,
            nuint* promotedFinalizationMemory)
        {
            *promotedFinalizationMemory = 0;
            for (int generation = 0; generation < totalGenerationCount; generation++)
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    byte* heapAddress = heapSource[heap];
                    byte* generationData = generationSource is null ?
                        heapAddress + (nint)generationTableOffset :
                        generationSource;
                    HeapSegmentPrefix** ephemeralHeapSegmentLocation = useRegions != 0 ?
                        null :
                        (HeapSegmentPrefix**)(ephemeralHeapSegmentLocationSource is null ?
                            heapAddress + (nint)ephemeralHeapSegmentOffset :
                            ephemeralHeapSegmentLocationSource);
                    byte* dynamicDataAddress = (dynamicDataSource is null ?
                        heapAddress + (nint)dynamicDataTableOffset :
                        dynamicDataSource) +
                        (nint)((nuint)generation * dynamicDataSize);

                    nuint heapGenerationSize = GenerationSize(
                        generation,
                        generationData,
                        generationSize,
                        ephemeralHeapSegmentLocation,
                        alignedMinObjectSize,
                        useRegions,
                        generationStartSegmentOffset,
                        generationAllocationStartOffset);
                    generationSizes[generation] = unchecked(generationSizes[generation] + heapGenerationSize);

                    if (generation <= condemnedGeneration)
                    {
                        generationPromotedSizes[generation] = unchecked(
                            generationPromotedSizes[generation] +
                            *(nuint*)(dynamicDataAddress + (nint)promotedSizeOffset));
                    }

                    if ((generation == lohGeneration) && (condemnedGeneration == maxGeneration))
                    {
                        generationPromotedSizes[generation] = unchecked(
                            generationPromotedSizes[generation] +
                            *(nuint*)(dynamicDataAddress + (nint)promotedSizeOffset));
                    }

                    if (generation == 0)
                    {
                        *promotedFinalizationMemory = unchecked(
                            *promotedFinalizationMemory +
                            *(nuint*)(dynamicDataAddress + (nint)freachPreviousPromotionOffset));
                    }
                }
            }
        }

        [RuntimeExport("RhpGCHeapGetTotalSurvivedSize")]
        internal static unsafe nuint RhpGCHeapGetTotalSurvivedSize(
            byte** heapSource,
            int heapCount,
            byte* historySource,
            nuint historyOffset,
            nuint generationDataOffset,
            nuint generationDataSize,
            nuint sizeAfterOffset,
            nuint freeListSpaceAfterOffset,
            nuint freeObjSpaceAfterOffset,
            int totalGenerationCount)
        {
            nuint totalSurvivedSize = 0;
            unchecked
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    byte* history = historySource is null ?
                        heapSource[heap] + (nint)historyOffset :
                        historySource;
                    byte* generationData = history + (nint)generationDataOffset;
                    for (int generation = 0; generation < totalGenerationCount; generation++)
                    {
                        byte* generationEntry = generationData + (nint)((nuint)generation * generationDataSize);
                        totalSurvivedSize +=
                            *(nuint*)(generationEntry + (nint)sizeAfterOffset) -
                            *(nuint*)(generationEntry + (nint)freeListSpaceAfterOffset) -
                            *(nuint*)(generationEntry + (nint)freeObjSpaceAfterOffset);
                    }
                }
            }

            return totalSurvivedSize;
        }

        [RuntimeExport("RhpGCHeapGetTotalAllocatedSinceLastGC")]
        internal static unsafe void RhpGCHeapGetTotalAllocatedSinceLastGC(
            byte** heapSource,
            int heapCount,
            byte* allocatedSinceLastGCSource,
            nuint allocatedSinceLastGCOffset,
            int totalOhCount,
            nuint* ohAllocated)
        {
            for (int oh = 0; oh < totalOhCount; oh++)
            {
                ohAllocated[oh] = 0;
            }

            unchecked
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    nuint* allocatedSinceLastGC = (nuint*)(allocatedSinceLastGCSource is null ?
                        heapSource[heap] + (nint)allocatedSinceLastGCOffset :
                        allocatedSinceLastGCSource);
                    for (int oh = 0; oh < totalOhCount; oh++)
                    {
                        ohAllocated[oh] += allocatedSinceLastGC[oh];
                        allocatedSinceLastGC[oh] = 0;
                    }
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe nuint CurrentAllocated(
            byte* dynamicData,
            nuint dynamicDataSize,
            nuint desiredAllocationOffset,
            nuint newAllocationOffset,
            int uohStartGeneration,
            int totalGenerationCount)
        {
            unchecked
            {
                nuint currentAllocated =
                    *(nuint*)(dynamicData + (nint)desiredAllocationOffset) -
                    (nuint)(*(nint*)(dynamicData + (nint)newAllocationOffset));
                for (int generation = uohStartGeneration; generation < totalGenerationCount; generation++)
                {
                    byte* dynamicDataForGeneration = dynamicData + (nint)((nuint)generation * dynamicDataSize);
                    currentAllocated +=
                        *(nuint*)(dynamicDataForGeneration + (nint)desiredAllocationOffset) -
                        (nuint)(*(nint*)(dynamicDataForGeneration + (nint)newAllocationOffset));
                }

                return currentAllocated;
            }
        }

        [RuntimeExport("RhpGCHeapGetTotalAllocated")]
        internal static unsafe nuint RhpGCHeapGetTotalAllocated(
            byte** heapSource,
            int heapCount,
            byte* dynamicDataSource,
            nuint dynamicDataTableOffset,
            nuint dynamicDataSize,
            nuint desiredAllocationOffset,
            nuint newAllocationOffset,
            int uohStartGeneration,
            int totalGenerationCount)
        {
            nuint totalAllocated = 0;
            unchecked
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    byte* dynamicData = dynamicDataSource is null ?
                        heapSource[heap] + (nint)dynamicDataTableOffset :
                        dynamicDataSource;
                    totalAllocated += CurrentAllocated(
                        dynamicData,
                        dynamicDataSize,
                        desiredAllocationOffset,
                        newAllocationOffset,
                        uohStartGeneration,
                        totalGenerationCount);
                }
            }

            return totalAllocated;
        }

        [RuntimeExport("RhpGCHeapGetTotalPromoted")]
        internal static unsafe nuint RhpGCHeapGetTotalPromoted(
            byte** heapSource,
            int heapCount,
            byte* dynamicDataSource,
            nuint dynamicDataTableOffset,
            nuint dynamicDataSize,
            nuint promotedSizeOffset,
            int condemnedGeneration,
            int maxGeneration,
            int totalGenerationCount)
        {
            int highestGeneration = condemnedGeneration == maxGeneration ?
                totalGenerationCount - 1 :
                condemnedGeneration;
            nuint totalPromotedSize = 0;
            unchecked
            {
                for (int heap = 0; heap < heapCount; heap++)
                {
                    byte* dynamicData = dynamicDataSource is null ?
                        heapSource[heap] + (nint)dynamicDataTableOffset :
                        dynamicDataSource;
                    for (int generation = 0; generation <= highestGeneration; generation++)
                    {
                        byte* dynamicDataForGeneration = dynamicData + (nint)((nuint)generation * dynamicDataSize);
                        totalPromotedSize += *(nuint*)(dynamicDataForGeneration + (nint)promotedSizeOffset);
                    }
                }
            }

            return totalPromotedSize;
        }

        [RuntimeExport("RhpGCHeapUpdatePostGCTimeCounters")]
        internal static unsafe void RhpGCHeapUpdatePostGCTimeCounters(
            ulong* totalTimeInGC,
            ulong* totalTimeSinceLastGCEnd,
            uint* percentTimeInGCSinceLastGC,
            ulong currentPerfCounterTimer)
        {
            unchecked
            {
                *totalTimeInGC = currentPerfCounterTimer - *totalTimeInGC;
                ulong timeInGCBase = currentPerfCounterTimer - *totalTimeSinceLastGCEnd;

                if (timeInGCBase < *totalTimeInGC)
                {
                    *totalTimeInGC = 0;
                }

                while (timeInGCBase > uint.MaxValue)
                {
                    timeInGCBase >>= 8;
                    *totalTimeInGC >>= 8;
                }

                if (timeInGCBase != 0)
                {
                    *percentTimeInGCSinceLastGC = (uint)(*totalTimeInGC * 100 / timeInGCBase);
                }
                else
                {
                    *percentTimeInGCSinceLastGC = 0;
                }

                *totalTimeSinceLastGCEnd = currentPerfCounterTimer;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static float SurvToGrowth(float cst, float limit, float maxLimit)
        {
            float threshold = (maxLimit - limit) / (limit * (maxLimit - 1.0f));
            if (cst < threshold)
            {
                return (limit - limit * cst) / (1.0f - cst * limit);
            }

            return maxLimit;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static nuint Align(nuint value, nuint alignment)
        {
            return unchecked((value + alignment) & ~alignment);
        }

        private static nuint LinearAllocationModel(
            float allocationFraction,
            nuint newAllocation,
            nuint previousDesiredAllocation,
            float timeSincePreviousCollectionSecs)
        {
            if (allocationFraction < 0.95 && allocationFraction > 0.0)
            {
                const float DecayTime = 5 * 60.0f;
                float decayFactor = DecayTime <= timeSincePreviousCollectionSecs ?
                    0 :
                    (DecayTime - timeSincePreviousCollectionSecs) / DecayTime;
                float previousAllocationFactor = (1.0f - allocationFraction) * decayFactor;
                float previousAllocation = previousAllocationFactor * (float)previousDesiredAllocation;
                return (nuint)((1.0 - previousAllocationFactor) * (double)newAllocation + previousAllocation);
            }

            return newAllocation;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static unsafe int ObjectGennum(
            byte* objectAddress,
            uint useRegions,
            byte* regionMap,
            uint regionShift,
            uint regionGenMask,
            HeapSegmentPrefix** ephemeralHeapSegmentLocation,
            byte* generationData,
            nuint generationSize,
            nuint generationAllocationStartOffset,
            int maxGeneration)
        {
            if (useRegions != 0)
            {
                nuint skewedBasicRegionIndex = (nuint)objectAddress >> (int)regionShift;
                return *(regionMap + (nint)skewedBasicRegionIndex) & (int)regionGenMask;
            }

            if (InRangeForSegment(objectAddress, *ephemeralHeapSegmentLocation) &&
                (objectAddress >= *(byte**)(GenerationAddress(generationData, generationSize, maxGeneration - 1) +
                    (nint)generationAllocationStartOffset)))
            {
                for (int i = 0; i < maxGeneration - 1; i++)
                {
                    if (objectAddress >= *(byte**)(GenerationAddress(generationData, generationSize, i) +
                        (nint)generationAllocationStartOffset))
                    {
                        return i;
                    }
                }

                return maxGeneration - 1;
            }

            return maxGeneration;
        }

        [RuntimeExport("RhpGCHeapGetGenerationWithRange")]
        internal static unsafe uint RhpGCHeapGetGenerationWithRange(
            byte* objectAddress,
            HeapSegmentPrefix* segment,
            uint useRegions,
            nuint segmentGenerationOffset,
            int lohGeneration,
            int pohGeneration,
            HeapSegmentPrefix** ephemeralHeapSegmentLocation,
            byte* generationData,
            nuint generationSize,
            nuint generationAllocationStartOffset,
            int maxGeneration,
            byte** start,
            byte** allocated,
            byte** reserved)
        {
            int generation = -1;
            if (useRegions != 0)
            {
                generation = *((byte*)segment + (nint)segmentGenerationOffset);
                if (generation == maxGeneration)
                {
                    if ((segment->Flags & HeapSegmentFlagsLoh) != 0)
                    {
                        generation = lohGeneration;
                    }
                    else if ((segment->Flags & HeapSegmentFlagsPoh) != 0)
                    {
                        generation = pohGeneration;
                    }
                }

                *start = segment->Mem;
                *allocated = segment->Allocated;
                *reserved = segment->Reserved;
            }
            else
            {
                HeapSegmentPrefix* ephemeralHeapSegment = *ephemeralHeapSegmentLocation;
                if (segment == ephemeralHeapSegment)
                {
                    byte* reservedAddress = segment->Reserved;
                    byte* end = segment->Allocated;
                    for (int gen = 0; gen < maxGeneration; gen++)
                    {
                        byte* generationStart = *(byte**)(GenerationAddress(generationData, generationSize, gen) +
                            (nint)generationAllocationStartOffset);
                        if (objectAddress >= generationStart)
                        {
                            generation = gen;
                            *start = generationStart;
                            *allocated = end;
                            *reserved = reservedAddress;
                            break;
                        }

                        end = reservedAddress = generationStart;
                    }

                    if (generation == -1)
                    {
                        generation = maxGeneration;
                        *start = segment->Mem;
                        byte* generationStart = *(byte**)(GenerationAddress(generationData, generationSize, maxGeneration - 1) +
                            (nint)generationAllocationStartOffset);
                        *allocated = *reserved = generationStart;
                    }
                }
                else
                {
                    generation = maxGeneration;
                    if ((segment->Flags & HeapSegmentFlagsLoh) != 0)
                    {
                        generation = lohGeneration;
                    }
                    else if ((segment->Flags & HeapSegmentFlagsPoh) != 0)
                    {
                        generation = pohGeneration;
                    }

                    *start = segment->Mem;
                    *allocated = segment->Allocated;
                    *reserved = segment->Reserved;
                }
            }

            return (uint)generation;
        }

        [RuntimeExport("RhpGCHeapWhichGeneration")]
        internal static unsafe uint RhpGCHeapWhichGeneration(
            byte* objectAddress,
            uint useRegions,
            byte* regionMap,
            uint regionShift,
            uint regionGenMask,
            HeapSegmentPrefix** ephemeralHeapSegmentLocation,
            byte* generationData,
            nuint generationSize,
            nuint generationAllocationStartOffset,
            int maxGeneration)
        {
            return (uint)ObjectGennum(
                objectAddress,
                useRegions,
                regionMap,
                regionShift,
                regionGenMask,
                ephemeralHeapSegmentLocation,
                generationData,
                generationSize,
                generationAllocationStartOffset,
                maxGeneration);
        }

        [RuntimeExport("RhpGCHeapIsEphemeral")]
        internal static unsafe uint RhpGCHeapIsEphemeral(
            byte* objectAddress,
            uint useRegions,
            byte* regionMap,
            uint regionShift,
            uint regionGenMask,
            byte** ephemeralLowLocation,
            byte** ephemeralHighLocation,
            int maxGeneration)
        {
            if (useRegions != 0)
            {
                int generation = ObjectGennum(
                    objectAddress,
                    useRegions,
                    regionMap,
                    regionShift,
                    regionGenMask,
                    null,
                    null,
                    0,
                    0,
                    maxGeneration);
                return generation < maxGeneration ? 1U : 0U;
            }

            return (objectAddress >= *ephemeralLowLocation) && (objectAddress < *ephemeralHighLocation) ? 1U : 0U;
        }

        [RuntimeExport("RhpGCHeapInitializeYieldProcessorSpinPolicy")]
        internal static unsafe void RhpGCHeapInitializeYieldProcessorSpinPolicy(
            uint* ypSpinCountUnit,
            uint* originalSpinCountUnit,
            bool* spinCountUnitConfigP,
            uint initialSpinCountUnit,
            long spinCountUnitFromConfig,
            int dynamicAdaptationMode,
            int dynamicAdaptationToApplicationSizes,
            uint dynamicAdaptationEnabled)
        {
            *ypSpinCountUnit = initialSpinCountUnit;

            bool spinCountUnitConfig = (spinCountUnitFromConfig > 0) && (spinCountUnitFromConfig <= MaxYpSpinCountUnit);
            *spinCountUnitConfigP = spinCountUnitConfig;
            if (spinCountUnitConfig)
            {
                *ypSpinCountUnit = (uint)(int)spinCountUnitFromConfig;
            }

            *originalSpinCountUnit = *ypSpinCountUnit;

            if ((dynamicAdaptationEnabled != 0) &&
                (dynamicAdaptationMode == dynamicAdaptationToApplicationSizes) &&
                (!*spinCountUnitConfigP))
            {
                *ypSpinCountUnit = 10;
            }
        }

        [RuntimeExport("RhpGCHeapSetYieldProcessorScalingFactor")]
        internal static unsafe void RhpGCHeapSetYieldProcessorScalingFactor(
            uint* ypSpinCountUnit,
            uint* originalSpinCountUnit,
            bool* spinCountUnitConfigP,
            float scalingFactor)
        {
            if (!*spinCountUnitConfigP)
            {
                Debug.Assert(*ypSpinCountUnit != 0);
                uint savedYpSpinCountUnit = *ypSpinCountUnit;
                *ypSpinCountUnit = (uint)(*originalSpinCountUnit * scalingFactor / 9f);

                // It's very suspicious if it becomes 0 and also, we don't want to spin too much.
                if ((*ypSpinCountUnit == 0) || (*ypSpinCountUnit > MaxYpSpinCountUnit))
                {
                    *ypSpinCountUnit = savedYpSpinCountUnit;
                }
            }
        }

        [RuntimeExport("RhpGCHeapGetMemoryInfo")]
        internal static unsafe void RhpGCHeapGetMemoryInfo(
            ulong* highMemoryLoadThresholdBytes,
            ulong* totalAvailableMemoryBytes,
            ulong* lastRecordedMemLoadBytes,
            ulong* lastRecordedHeapSizeBytes,
            ulong* lastRecordedFragmentationBytes,
            ulong* totalCommittedBytes,
            ulong* promotedBytes,
            ulong* pinnedObjectCount,
            ulong* finalizationPendingCount,
            ulong* index,
            uint* generation,
            uint* pauseTimePct,
            bool* isCompaction,
            bool* isConcurrent,
            ulong* genInfoRaw,
            ulong* pauseInfoRaw,
            int kind,
            LastRecordedGcInfo* lastEphemeralGcInfo,
            LastRecordedGcInfo* lastFullBlockingGcInfo,
            LastRecordedGcInfo* lastBackgroundGcInfo,
            uint isLastRecordedBgc,
            uint highMemoryLoadThreshold,
            ulong totalPhysicalMemory,
            nuint heapHardLimit,
            uint backgroundGcEnabled)
        {
            LastRecordedGcInfo* lastGcInfo;

            if (kind == GcKindEphemeral)
            {
                lastGcInfo = lastEphemeralGcInfo;
            }
            else if (kind == GcKindFullBlocking)
            {
                lastGcInfo = lastFullBlockingGcInfo;
            }
            else if ((kind == GcKindBackground) && (backgroundGcEnabled != 0))
            {
                lastGcInfo = lastBackgroundGcInfo;
            }
            else
            {
                Debug.Assert(kind == GcKindAny);
                if ((backgroundGcEnabled != 0) && (isLastRecordedBgc != 0))
                {
                    lastGcInfo = lastBackgroundGcInfo;
                }
                else
                {
                    lastGcInfo = ReadVolatile(&lastEphemeralGcInfo->Index) > ReadVolatile(&lastFullBlockingGcInfo->Index) ?
                        lastEphemeralGcInfo :
                        lastFullBlockingGcInfo;
                }
            }

            *highMemoryLoadThresholdBytes = (ulong)(((double)highMemoryLoadThreshold) / 100 * totalPhysicalMemory);
            *totalAvailableMemoryBytes = heapHardLimit != 0 ? (ulong)heapHardLimit : totalPhysicalMemory;
            *lastRecordedMemLoadBytes = (ulong)(((double)lastGcInfo->MemoryLoad) / 100 * totalPhysicalMemory);
            *lastRecordedHeapSizeBytes = (ulong)lastGcInfo->HeapSize;
            *lastRecordedFragmentationBytes = (ulong)lastGcInfo->Fragmentation;
            *totalCommittedBytes = (ulong)lastGcInfo->TotalCommitted;
            *promotedBytes = (ulong)lastGcInfo->Promoted;
            *pinnedObjectCount = (ulong)lastGcInfo->PinnedObjects;
            *finalizationPendingCount = (ulong)lastGcInfo->FinalizePromotedObjects;
            *index = (ulong)ReadVolatile(&lastGcInfo->Index);
            *generation = lastGcInfo->CondemnedGeneration;
            *pauseTimePct = (uint)(int)(lastGcInfo->PausePercentage * 100);
            *isCompaction = lastGcInfo->Compaction != 0;
            *isConcurrent = lastGcInfo->Concurrent != 0;

            RecordedGenerationInfo* genInfo = &lastGcInfo->GenInfo0;
            int genInfoIndex = 0;
            for (int i = 0; i < TotalGenerationCount; i++)
            {
                genInfoRaw[genInfoIndex++] = (ulong)genInfo[i].SizeBefore;
                genInfoRaw[genInfoIndex++] = (ulong)genInfo[i].FragmentationBefore;
                genInfoRaw[genInfoIndex++] = (ulong)genInfo[i].SizeAfter;
                genInfoRaw[genInfoIndex++] = (ulong)genInfo[i].FragmentationAfter;
            }

            nuint* pauseDurations = &lastGcInfo->PauseDuration0;
            for (int i = 0; i < 2; i++)
            {
                pauseInfoRaw[i] = (ulong)pauseDurations[i] * 10;
            }

            if (ReadVolatile(&lastGcInfo->Index) != 0)
            {
                if (kind == GcKindEphemeral)
                {
                    Debug.Assert(lastGcInfo->CondemnedGeneration < MaxGeneration);
                }
                else if (kind == GcKindFullBlocking)
                {
                    Debug.Assert(lastGcInfo->CondemnedGeneration == MaxGeneration);
                    Debug.Assert(lastGcInfo->Concurrent == 0);
                }
                else if ((kind == GcKindBackground) && (backgroundGcEnabled != 0))
                {
                    Debug.Assert(lastGcInfo->CondemnedGeneration == MaxGeneration);
                    Debug.Assert(lastGcInfo->Concurrent != 0);
                }
            }
        }

        [RuntimeExport("RhpGCHeapGetTotalPauseDuration")]
        internal static long RhpGCHeapGetTotalPauseDuration(ulong totalSuspendedTime)
        {
            return (long)(totalSuspendedTime * 10);
        }

        [RuntimeExport("RhpGCHeapGetMemoryLoad")]
        internal static unsafe uint RhpGCHeapGetMemoryLoad(uint* exitMemoryLoad, uint* entryMemoryLoad)
        {
            uint memoryLoad = 0;
            if (*exitMemoryLoad != 0)
            {
                memoryLoad = *exitMemoryLoad;
            }
            else if (*entryMemoryLoad != 0)
            {
                memoryLoad = *entryMemoryLoad;
            }

            return memoryLoad;
        }

        [RuntimeExport("RhpGCHeapGetGcLatencyMode")]
        internal static int RhpGCHeapGetGcLatencyMode(int pauseMode)
        {
            return pauseMode;
        }

        [RuntimeExport("RhpGCHeapSetGcLatencyMode")]
        internal static unsafe int RhpGCHeapSetGcLatencyMode(
            int* settingsPauseMode,
            int* targetPauseMode,
            int newLatencyMode,
            int* savedBgcPauseMode,
            uint backgroundGcEnabled,
            int* backgroundRunning,
            uint gcCanUseConcurrent,
            uint multipleHeaps)
        {
            if (*settingsPauseMode == PauseNoGc)
            {
                return SetPauseModeNoGc;
            }

            int newMode = newLatencyMode;

            if (newMode == PauseLowLatency)
            {
                if (multipleHeaps == 0)
                {
                    *targetPauseMode = newMode;
                }
            }
            else if (newMode == PauseSustainedLowLatency)
            {
                if ((backgroundGcEnabled != 0) && (gcCanUseConcurrent != 0))
                {
                    *targetPauseMode = newMode;
                }
            }
            else
            {
                *targetPauseMode = newMode;
            }

            if ((backgroundGcEnabled != 0) && (ReadVolatile(backgroundRunning) != 0))
            {
                if (*savedBgcPauseMode != newMode)
                {
                    *savedBgcPauseMode = newMode;
                }
            }

            return SetPauseModeSuccess;
        }

        [RuntimeExport("RhpGCHeapGetLohCompactionMode")]
        internal static unsafe int RhpGCHeapGetLohCompactionMode(int* lohCompactionMode)
        {
            return *lohCompactionMode;
        }

        [RuntimeExport("RhpGCHeapSetLohCompactionMode")]
        internal static unsafe void RhpGCHeapSetLohCompactionMode(int* lohCompactionMode, int newLohCompactionMode)
        {
            *lohCompactionMode = newLohCompactionMode;
        }
    }
}
