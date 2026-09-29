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

    }
}
