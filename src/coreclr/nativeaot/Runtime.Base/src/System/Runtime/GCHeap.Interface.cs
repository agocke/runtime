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
        private const int CollectionNonBlocking = 0x00000001;

        private const int CollectionBlocking = 0x00000002;

        private const int CollectionOptimized = 0x00000004;

        private const int CollectionCompacting = 0x00000008;

        private const int CollectionAggressive = 0x00000010;

        private const int CollectionGcStress = unchecked((int)0x80000000);

        private const int GcReasonInduced = 1;

        private const int GcReasonLowMemory = 2;

        private const int GcReasonEmpty = 3;

        private const int GcReasonInducedNoForce = 7;

        private const int GcReasonGcStress = 8;

        private const int GcReasonLowMemoryBlocking = 9;

        private const int GcReasonInducedCompacting = 10;

        private const int GcReasonInducedAggressive = 17;

        private const uint GcCollectionFeatureHost64Bit = 0x1;

        private const uint GcCollectionFeatureMultipleHeaps = 0x2;

        private const uint GcCollectionFeatureBackgroundGc = 0x4;

        private const uint GcCollectionFeatureStressHeap = 0x8;

        private const int GcKindAny = 0;

        private const int GcKindEphemeral = 1;

        private const int GcKindFullBlocking = 2;

        private const int GcKindBackground = 3;

        private const int PauseLowLatency = 2;

        private const int PauseSustainedLowLatency = 3;

        private const int PauseNoGc = 4;

        private const int SetPauseModeSuccess = 0;

        private const int SetPauseModeNoGc = 1;

        [UnmanagedCallersOnly(EntryPoint = "RhpGCHeapCollect", CallConvs = [typeof(CallConvCdecl)])]
        internal static unsafe void RhpGCHeapCollect(
            int generation,
            uint lowMemoryP,
            int mode,
            int maxGeneration)
        {
            GarbageCollect(
                generation,
                lowMemoryP != 0,
                mode,
                maxGeneration);
        }

        private static unsafe void GarbageCollect(
            int generation,
            bool lowMemoryP,
            int mode,
            int maxGeneration)
        {
            uint features = InternalCalls.RhpGCHeapGetCollectionFeatures();
            bool multipleHeaps = (features & GcCollectionFeatureMultipleHeaps) != 0;
            bool backgroundGcEnabled = (features & GcCollectionFeatureBackgroundGc) != 0;

            if (((features & GcCollectionFeatureHost64Bit) != 0) && lowMemoryP)
            {
                nuint totalAllocated = 0;
                nuint totalDesired = 0;
                if (multipleHeaps)
                {
                    for (int heapNumber = 0; heapNumber < InternalCalls.RhpGCHeapGetNumberOfHeaps(); heapNumber++)
                    {
                        GarbageCollectData data;
                        InternalCalls.RhpGCHeapGetCollectionData(
                            heapNumber,
                            0,
                            &data.CollectionCount,
                            &data.DesiredAllocation,
                            &data.NewAllocation);
                        totalDesired = unchecked(totalDesired + *data.DesiredAllocation);
                        totalAllocated = unchecked(totalAllocated + (*data.DesiredAllocation - (nuint)(*data.NewAllocation)));
                    }
                }
                else
                {
                    GarbageCollectData data;
                    InternalCalls.RhpGCHeapGetCollectionData(
                        -1,
                        0,
                        &data.CollectionCount,
                        &data.DesiredAllocation,
                        &data.NewAllocation);
                    totalDesired = *data.DesiredAllocation;
                    totalAllocated = unchecked(*data.DesiredAllocation - (nuint)(*data.NewAllocation));
                }

                nuint memoryThreshold = (nuint)InternalCalls.RhpGCHeapGetMemoryOnePercent();
                if ((totalDesired > memoryThreshold) && (totalAllocated < memoryThreshold))
                {
                    return;
                }
            }

            int heapNumberForGenerationData = multipleHeaps ? 0 : -1;
            generation = (generation < 0) ? maxGeneration : (generation < maxGeneration ? generation : maxGeneration);
            GarbageCollectData generationData;
            InternalCalls.RhpGCHeapGetCollectionData(
                heapNumberForGenerationData,
                generation,
                &generationData.CollectionCount,
                &generationData.DesiredAllocation,
                &generationData.NewAllocation);

            if (backgroundGcEnabled && (InternalCalls.RhpGCHeapIsBackgroundRunning() != 0))
            {
                if ((mode == CollectionOptimized) || ((mode & CollectionNonBlocking) != 0))
                {
                    return;
                }

                if ((mode & CollectionBlocking) != 0)
                {
                    InternalCalls.RhpGCHeapWaitForBackground();
                    if ((mode & CollectionOptimized) != 0)
                    {
                        return;
                    }
                }
            }

            if ((mode & CollectionOptimized) != 0)
            {
                if (InternalCalls.RhpGCHeapIsGcStarted() != 0)
                {
                    return;
                }

                bool shouldCollect = false;
                bool shouldCheckUoh = generation == maxGeneration;
                if (multipleHeaps)
                {
                    for (int heapNumber = 0; heapNumber < InternalCalls.RhpGCHeapGetNumberOfHeaps(); heapNumber++)
                    {
                        GarbageCollectData data;
                        InternalCalls.RhpGCHeapGetCollectionData(
                            heapNumber,
                            generation,
                            &data.CollectionCount,
                            &data.DesiredAllocation,
                            &data.NewAllocation);
                        shouldCollect = ShouldCollectOptimized(&data, lowMemoryP);
                        if (shouldCheckUoh)
                        {
                            for (int i = UohStartGeneration; i < TotalGenerationCount && !shouldCollect; i++)
                            {
                                InternalCalls.RhpGCHeapGetCollectionData(
                                    heapNumber,
                                    i,
                                    &data.CollectionCount,
                                    &data.DesiredAllocation,
                                    &data.NewAllocation);
                                shouldCollect = ShouldCollectOptimized(&data, lowMemoryP);
                            }
                        }

                        if (shouldCollect)
                        {
                            break;
                        }
                    }
                }
                else
                {
                    shouldCollect = ShouldCollectOptimized(&generationData, lowMemoryP);
                    if (shouldCheckUoh)
                    {
                        for (int i = UohStartGeneration; i < TotalGenerationCount && !shouldCollect; i++)
                        {
                            GarbageCollectData data;
                            InternalCalls.RhpGCHeapGetCollectionData(
                                heapNumberForGenerationData,
                                i,
                                &data.CollectionCount,
                                &data.DesiredAllocation,
                                &data.NewAllocation);
                            shouldCollect = ShouldCollectOptimized(&data, lowMemoryP);
                        }
                    }
                }

                if (!shouldCollect)
                {
                    return;
                }
            }

            nuint collectionCountAtEntry = *generationData.CollectionCount;
            nuint blockingCollectionCountAtEntry = InternalCalls.RhpGCHeapGetBlockingCollectionCount();
            nuint currentCollectionCount = 0;

        retry:
            currentCollectionCount = GarbageCollectTry(
                generation,
                lowMemoryP,
                mode,
                maxGeneration,
                (features & GcCollectionFeatureStressHeap) != 0);

            if (((mode & CollectionBlocking) != 0) &&
                (generation == maxGeneration) &&
                (InternalCalls.RhpGCHeapGetBlockingCollectionCount() == blockingCollectionCountAtEntry))
            {
                if (backgroundGcEnabled && (InternalCalls.RhpGCHeapIsBackgroundRunning() != 0))
                {
                    InternalCalls.RhpGCHeapWaitForBackground();
                }

                goto retry;
            }

            if (collectionCountAtEntry == currentCollectionCount)
            {
                // While a background GC runs we only do ephemeral GCs, so the gen2 count cannot change until
                // it is done. Retrying without waiting would do ephemeral GCs back to back, which can keep the
                // background GC from ever finishing.
                if ((generation == maxGeneration) && backgroundGcEnabled && (InternalCalls.RhpGCHeapIsBackgroundRunning() != 0))
                {
                    InternalCalls.RhpGCHeapWaitForBackground();
                }

                goto retry;
            }
        }

        private static unsafe nuint GarbageCollectTry(
            int generation,
            bool lowMemoryP,
            int mode,
            int maxGeneration,
            bool stressHeapEnabled)
        {
            int gen = (generation < 0) ? maxGeneration : (generation < maxGeneration ? generation : maxGeneration);

            int reason = GcReasonEmpty;

            if (lowMemoryP)
            {
                if ((mode & CollectionBlocking) != 0)
                {
                    reason = GcReasonLowMemoryBlocking;
                }
                else
                {
                    reason = GcReasonLowMemory;
                }
            }
            else
            {
                reason = GcReasonInduced;
            }

            if (reason == GcReasonInduced)
            {
                if ((mode & CollectionAggressive) != 0)
                {
                    reason = GcReasonInducedAggressive;
                }
                else if ((mode & CollectionCompacting) != 0)
                {
                    reason = GcReasonInducedCompacting;
                }
                else if ((mode & CollectionNonBlocking) != 0)
                {
                    reason = GcReasonInducedNoForce;
                }
                else if (stressHeapEnabled && ((mode & CollectionGcStress) != 0))
                {
                    reason = GcReasonGcStress;
                }
            }

            return InternalCalls.RhpGCHeapGarbageCollectGeneration((uint)gen, reason);
        }

        private static unsafe bool ShouldCollectOptimized(GarbageCollectData* data, bool lowMemoryP)
        {
            if (*data->NewAllocation < 0)
            {
                return true;
            }

            if (((float)*data->NewAllocation / (float)*data->DesiredAllocation) < (lowMemoryP ? 0.7 : 0.3))
            {
                return true;
            }

            return false;
        }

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
