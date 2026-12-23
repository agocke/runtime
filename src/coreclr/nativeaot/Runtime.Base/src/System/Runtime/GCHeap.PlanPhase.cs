// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;

using Debug = System.Runtime.GCDebug;

namespace System.Runtime
{
    internal static partial class RuntimeExports
    {
        private const int TuningDecidingCondemnedGen = 0;

        private const int TuningDecidingFullGc = 1;

        private const int TuningDecidingCompaction = 2;

        private const int TuningDecidingExpansion = 3;

        private const int CompactHighFrag = 1;

        private const int CompactHighMemFrag = 8;

        private const int CompactVeryHighMemFrag = 9;

        private const nuint HeapSegmentFlagsInRange = 2;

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

    }
}
