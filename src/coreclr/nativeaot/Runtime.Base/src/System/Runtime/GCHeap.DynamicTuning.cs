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
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeStaticData
        {
            internal nuint MinSize;
            internal nuint MaxSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct DynamicDataInitGeneration
        {
            internal NativeStaticData** StaticData;
            internal nuint* MinSize;
            internal nuint* GcClock;
            internal ulong* TimeClock;
            internal ulong* PreviousTimeClock;
            internal nuint* CurrentSize;
            internal nuint* PromotedSize;
            internal nuint* CollectionCount;
            internal nint* NewAllocation;
            internal nint* GcNewAllocation;
            internal nuint* DesiredAllocation;
            internal nuint* Fragmentation;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct DynamicDataInitSnapshot
        {
            internal DynamicDataInitGeneration* Generations;
            internal NativeStaticData* StaticDataTable;
            internal nuint StaticDataSize;
            internal int TotalGenerationCount;
            internal int LatencyLevelCount;
            internal int LatencyLevel;
            internal int LatencyLevelFirst;
            internal int HeapNumber;
            internal int NumberOfHeaps;
            internal long* NowRawTimestamp;
            internal double* QpfUs;
            internal ulong* ProcessStartTime;
            internal nuint* SmoothedDesiredTotal;
            internal ulong* LastSuspendedEndTime;
            internal ulong* StartRawTimestamp;
            internal nuint* LastGcEndTimeUs;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal unsafe struct StaticDataInitSnapshot
        {
            internal nuint Gen0SizeConfig;
            internal nuint Gen0MaxSizeConfig;
            internal nuint Gen1MaxSizeConfig;
            internal nuint Gen0CacheSize;
            internal nuint TrueCacheSize;
            internal nuint Gen0CacheSizeForLog;
            internal nuint TrueCacheSizeForLog;
            internal ulong TotalPhysicalMemory;
            internal nuint SohSegmentSize;
            internal nuint MinSegmentSizeShift;
            internal nuint AlignmentMask;
            internal int NumberOfHeaps;
            internal int IsGen0ConfigInvalid;
            internal int IsServerGc;
            internal int MultipleHeaps;
            internal int UseConcurrentGc;
            internal int IsHost64Bit;
            internal int DynamicAdaptationToApplicationSizes;
            internal int StressRegions;
            internal int HeapHardLimit;
            internal nuint* LlcSize;
            internal nuint* Gen0MinBudgetFromConfig;
            internal nuint* Gen0MaxBudgetFromConfig;
            internal nuint* DynamicMinGen0NewAllocation;
            internal nuint* DynamicMaxGen0NewAllocation;
            internal nuint StaticDataSize;
            internal int TotalGenerationCount;
            internal int LatencyLevelFirst;
            internal int LatencyLevelLast;
            internal NativeStaticData* StaticDataTable;
            internal nuint Gen0MinSize;
            internal nuint Gen0MaxSize;
            internal nuint Gen1MaxSize;
            internal nuint Gen0SizeBeforeMemoryLimit;
            internal nuint Gen0SizeAcrossHeapsForLog;
            internal ulong PhysicalMemorySixthForLog;
            internal nuint Gen0MinSizeBeforeSegmentLimit;
            internal nuint Gen0MinSizeSegmentLimit;
            internal nuint Gen0MaxSizeBeforeSegmentLimit;
            internal nuint Gen0MaxSizeSegmentLimit;
            internal nuint Gen1MaxSizeBeforeSegmentLimit;
            internal nuint Gen1MaxSizeSegmentLimit;
            internal int LogGen0MinSegmentLimit;
        }

        private const int GcOhSoh = 0;

        private const int GcOhLoh = 1;

        private const int GcOhPoh = 2;

        private const int GcOhUnknown = -1;

        [RuntimeExport("RhpGCHeapInitializeDynamicData")]
        internal static unsafe void RhpGCHeapInitializeDynamicData(DynamicDataInitSnapshot* snapshot)
        {
            Debug.Assert(snapshot is not null);
            Debug.Assert(snapshot->Generations is not null);
            Debug.Assert(snapshot->StaticDataTable is not null);
            Debug.Assert(snapshot->NowRawTimestamp is not null);
            Debug.Assert(snapshot->QpfUs is not null);
            Debug.Assert(snapshot->ProcessStartTime is not null);
            Debug.Assert(snapshot->SmoothedDesiredTotal is not null);

            long nowRawTimestamp = *snapshot->NowRawTimestamp;
            if (snapshot->StartRawTimestamp is not null)
            {
                *snapshot->StartRawTimestamp = unchecked((ulong)nowRawTimestamp);
            }

            ulong now = (ulong)((double)nowRawTimestamp * *snapshot->QpfUs);
            int latencyLevelIndex = snapshot->LatencyLevel - snapshot->LatencyLevelFirst;
            Debug.Assert((uint)latencyLevelIndex < (uint)snapshot->LatencyLevelCount);

            nint staticDataSize = (nint)snapshot->StaticDataSize;
            NativeStaticData* pauseModeStaticData = (NativeStaticData*)((byte*)snapshot->StaticDataTable +
                (nint)latencyLevelIndex * snapshot->TotalGenerationCount * staticDataSize);

            for (int i = 0; i < snapshot->TotalGenerationCount; i++)
            {
                DynamicDataInitGeneration* generation = &snapshot->Generations[i];
                NativeStaticData* staticData = (NativeStaticData*)((byte*)pauseModeStaticData + (nint)i * staticDataSize);
                *generation->StaticData = staticData;
                *generation->MinSize = staticData->MinSize;
            }

            if (snapshot->HeapNumber == 0)
            {
                *snapshot->ProcessStartTime = now;
                *snapshot->SmoothedDesiredTotal = unchecked(
                    snapshot->Generations[0].MinSize[0] * (nuint)snapshot->NumberOfHeaps);

                if (snapshot->LastSuspendedEndTime is not null)
                {
                    *snapshot->LastSuspendedEndTime = now;
                }

                if (snapshot->LastGcEndTimeUs is not null)
                {
                    *snapshot->LastGcEndTimeUs = unchecked((nuint)now);
                }
            }

            for (int i = 0; i < snapshot->TotalGenerationCount; i++)
            {
                DynamicDataInitGeneration* generation = &snapshot->Generations[i];
                *generation->GcClock = 0;
                *generation->TimeClock = now;
                *generation->PreviousTimeClock = now;
                *generation->CurrentSize = 0;
                *generation->PromotedSize = 0;
                *generation->CollectionCount = 0;
                nint newAllocation = unchecked((nint)(*generation->MinSize));
                *generation->NewAllocation = newAllocation;
                *generation->GcNewAllocation = newAllocation;
                *generation->DesiredAllocation = unchecked((nuint)newAllocation);
                *generation->Fragmentation = 0;
            }
        }

        [RuntimeExport("RhpGCHeapInitializeStaticData")]
        internal static unsafe void RhpGCHeapInitializeStaticData(StaticDataInitSnapshot* snapshot)
        {
            Debug.Assert(snapshot is not null);
            Debug.Assert(snapshot->LlcSize is not null);
            Debug.Assert(snapshot->StaticDataTable is not null);

            nuint gen0MinSize = snapshot->Gen0SizeConfig;
            if (snapshot->IsGen0ConfigInvalid != 0)
            {
                nuint trueSize;
                nuint gen0Size;
                if (snapshot->IsServerGc != 0)
                {
                    gen0Size = Max(snapshot->Gen0CacheSize, (nuint)(256 * 1024));
                    trueSize = Max(snapshot->TrueCacheSize, (nuint)(256 * 1024));
                }
                else
                {
                    trueSize = snapshot->TrueCacheSize;
                    gen0Size = Max(unchecked(trueSize * (nuint)4 / 5), (nuint)(256 * 1024));
                    trueSize = Max(trueSize, (nuint)(256 * 1024));
                }

                *snapshot->LlcSize = trueSize;

                if (snapshot->DynamicAdaptationToApplicationSizes != 0)
                {
                    gen0Size = Min(gen0Size, (nuint)(4 * 1024 * 1024));
                }

                snapshot->Gen0SizeBeforeMemoryLimit = gen0Size;
                snapshot->Gen0SizeAcrossHeapsForLog = unchecked(gen0Size * (nuint)snapshot->NumberOfHeaps);
                snapshot->PhysicalMemorySixthForLog = snapshot->TotalPhysicalMemory / 6;

                while ((ulong)unchecked(gen0Size * (nuint)snapshot->NumberOfHeaps) >
                    snapshot->TotalPhysicalMemory / 6)
                {
                    gen0Size /= 2;
                    if (gen0Size <= trueSize)
                    {
                        gen0Size = trueSize;
                        break;
                    }
                }

                gen0MinSize = gen0Size;
            }
            else if (snapshot->Gen0MinBudgetFromConfig is not null)
            {
                *snapshot->Gen0MinBudgetFromConfig = gen0MinSize;
            }

            nuint segmentSize = snapshot->SohSegmentSize;
            Debug.Assert(segmentSize != 0);

            if (gen0MinSize >= (segmentSize / 2))
            {
                gen0MinSize = segmentSize / 2;
            }

            if (snapshot->IsGen0ConfigInvalid != 0)
            {
                if (snapshot->HeapHardLimit != 0)
                {
                    nuint segmentLimit = segmentSize / 8;
                    if (gen0MinSize >= segmentLimit)
                    {
                        snapshot->Gen0MinSizeBeforeSegmentLimit = gen0MinSize;
                        snapshot->Gen0MinSizeSegmentLimit = segmentLimit;
                        snapshot->LogGen0MinSegmentLimit = 1;
                        gen0MinSize = segmentLimit;
                    }
                }

                gen0MinSize = unchecked(gen0MinSize / 8 * 5);
            }

            if (snapshot->StressRegions != 0)
            {
                gen0MinSize = unchecked(((nuint)1 << (int)snapshot->MinSegmentSizeShift) * 3);
            }

            gen0MinSize = Align(gen0MinSize, snapshot->AlignmentMask);

            nuint gen0MaxSize;
            if (snapshot->Gen0MaxSizeConfig != 0)
            {
                gen0MaxSize = snapshot->Gen0MaxSizeConfig;
                if (snapshot->Gen0MaxBudgetFromConfig is not null)
                {
                    *snapshot->Gen0MaxBudgetFromConfig = gen0MaxSize;
                }
            }
            else
            {
                if (snapshot->MultipleHeaps != 0)
                {
                    gen0MaxSize = Max(
                        (nuint)(6 * 1024 * 1024),
                        Min(Align(segmentSize / 2, snapshot->AlignmentMask), (nuint)(200 * 1024 * 1024)));
                }
                else if (snapshot->UseConcurrentGc != 0)
                {
                    gen0MaxSize = (nuint)(6 * 1024 * 1024);
                }
                else
                {
                    gen0MaxSize = Max(
                        (nuint)(6 * 1024 * 1024),
                        Min(Align(segmentSize / 2, snapshot->AlignmentMask), (nuint)(200 * 1024 * 1024)));
                }

                gen0MaxSize = Max(gen0MinSize, gen0MaxSize);

                if (snapshot->HeapHardLimit != 0)
                {
                    snapshot->Gen0MaxSizeBeforeSegmentLimit = gen0MaxSize;
                    snapshot->Gen0MaxSizeSegmentLimit = segmentSize / 4;
                    gen0MaxSize = Min(gen0MaxSize, snapshot->Gen0MaxSizeSegmentLimit);
                }
            }

            gen0MaxSize = Align(gen0MaxSize, snapshot->AlignmentMask);
            gen0MinSize = Min(gen0MinSize, gen0MaxSize);

            nuint gen1MaxSize = snapshot->MultipleHeaps != 0 ?
                Max((nuint)(6 * 1024 * 1024), Align(segmentSize / 2, snapshot->AlignmentMask)) :
                snapshot->UseConcurrentGc != 0 ?
                    (nuint)(6 * 1024 * 1024) :
                    Max((nuint)(6 * 1024 * 1024), Align(segmentSize / 2, snapshot->AlignmentMask));

            if ((snapshot->IsHost64Bit == 0) && (snapshot->HeapHardLimit != 0))
            {
                snapshot->Gen1MaxSizeBeforeSegmentLimit = gen1MaxSize;
                snapshot->Gen1MaxSizeSegmentLimit = segmentSize / 2;
                gen1MaxSize = Min(gen1MaxSize, snapshot->Gen1MaxSizeSegmentLimit);
            }

            if (snapshot->Gen1MaxSizeConfig != 0)
            {
                gen1MaxSize = Min(gen1MaxSize, snapshot->Gen1MaxSizeConfig);
            }

            gen1MaxSize = Align(gen1MaxSize, snapshot->AlignmentMask);

            snapshot->Gen0MinSize = gen0MinSize;
            snapshot->Gen0MaxSize = gen0MaxSize;
            snapshot->Gen1MaxSize = gen1MaxSize;

            int latencyLevelCount = snapshot->LatencyLevelLast - snapshot->LatencyLevelFirst + 1;
            for (int i = 0; i < latencyLevelCount; i++)
            {
                nuint dataIndex = unchecked((nuint)i * (nuint)snapshot->TotalGenerationCount);
                byte* staticData = (byte*)snapshot->StaticDataTable +
                    (nint)unchecked(dataIndex * snapshot->StaticDataSize);
                NativeStaticData* gen0Data = (NativeStaticData*)staticData;
                NativeStaticData* gen1Data = (NativeStaticData*)(staticData + (nint)snapshot->StaticDataSize);
                gen0Data->MinSize = gen0MinSize;
                gen0Data->MaxSize = gen0MaxSize;
                gen1Data->MaxSize = gen1MaxSize;
            }

            if (snapshot->DynamicAdaptationToApplicationSizes != 0)
            {
                Debug.Assert(snapshot->DynamicMinGen0NewAllocation is not null);
                Debug.Assert(snapshot->DynamicMaxGen0NewAllocation is not null);
                *snapshot->DynamicMinGen0NewAllocation = gen0MinSize;
                if (snapshot->Gen0MaxSizeConfig != 0)
                {
                    *snapshot->DynamicMaxGen0NewAllocation = gen0MaxSize;
                }
            }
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
        private static nuint Min(nuint left, nuint right)
        {
            return left < right ? left : right;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static nuint Max(nuint left, nuint right)
        {
            return left > right ? left : right;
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

    }
}
